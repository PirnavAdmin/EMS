using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Helpers.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class DriverService : IDriverService
    {
        private static readonly string[] AllowedExtensions = { ".pdf", ".jpg", ".jpeg", ".png", ".webp" };

        private readonly AppDbContext _context;
        private readonly INumberSequenceService _sequenceService;
        private readonly IAuditLogService _auditLogService;
        private readonly IWebHostEnvironment _env;

        public DriverService(
            AppDbContext context,
            INumberSequenceService sequenceService,
            IAuditLogService auditLogService,
            IWebHostEnvironment env)
        {
            _context = context;
            _sequenceService = sequenceService;
            _auditLogService = auditLogService;
            _env = env;
        }

        public async Task<List<EligibleDriverEmployeeDto>> GetEligibleEmployeesAsync(int organizationId)
        {
            var existingEmployeeIds = await _context.LogisticsDriverProfiles
                .AsNoTracking()
                .Where(d => d.OrganizationId == organizationId && !d.IsDeleted)
                .Select(d => d.EmployeeId)
                .ToListAsync();

            var departments = await _context.Departments
                .AsNoTracking()
                .Where(d => d.OrganizationId == organizationId || d.OrganizationId == 0)
                .ToListAsync();

            var deptById = departments.ToDictionary(d => d.Id);
            var deptByCode = departments
                .Where(d => !string.IsNullOrWhiteSpace(d.Department_Id))
                .GroupBy(d => d.Department_Id!.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            bool IsLogisticsDept(string? deptCode, string? deptName)
            {
                if (!string.IsNullOrWhiteSpace(deptCode) && deptByCode.TryGetValue(deptCode.Trim(), out var current))
                {
                    var visited = new HashSet<int>();
                    while (current != null && visited.Add(current.Id))
                    {
                        if (!string.IsNullOrWhiteSpace(current.DepartmentName) &&
                            current.DepartmentName.Contains("Logistics", StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                        if (!current.ParentDepartmentId.HasValue || !deptById.TryGetValue(current.ParentDepartmentId.Value, out var parent))
                        {
                            break;
                        }
                        current = parent;
                    }
                }
                return !string.IsNullOrWhiteSpace(deptName) &&
                       deptName.Contains("Logistics", StringComparison.OrdinalIgnoreCase);
            }

            var employees = await _context.Employees
                .AsNoTracking()
                .Where(e => e.OrganizationId == organizationId
                            && e.Status == "Active"
                            && !existingEmployeeIds.Contains(e.Employee_Id))
                .OrderBy(e => e.Name)
                .ToListAsync();

            return employees
                .Select(e => new EligibleDriverEmployeeDto
                {
                    EmployeeId = e.Employee_Id,
                    Name = e.Name,
                    Email = e.Email,
                    Department = e.Department,
                    RoleName = e.RoleName,
                    IsLogisticsDepartment = IsLogisticsDept(e.Department_Id, e.Department)
                })
                .OrderByDescending(e => e.IsLogisticsDepartment)
                .ThenBy(e => e.Name)
                .ToList();
        }

        public async Task<List<DriverProfileDto>> GetDriversAsync(int organizationId)
        {
            var profiles = await _context.LogisticsDriverProfiles
                .AsNoTracking()
                .Where(d => d.OrganizationId == organizationId && !d.IsDeleted)
                .OrderBy(d => d.DriverCode)
                .ToListAsync();

            var empIds = profiles.Select(p => p.EmployeeId).Distinct().ToList();
            var empMap = await _context.Employees
                .AsNoTracking()
                .Where(e => e.OrganizationId == organizationId && empIds.Contains(e.Employee_Id))
                .ToDictionaryAsync(e => e.Employee_Id);

            var locNames = await _context.LogisticsLocations
                .AsNoTracking()
                .Where(l => l.OrganizationId == organizationId && !l.IsDeleted)
                .ToDictionaryAsync(l => l.Id, l => l.LocationName);

            return profiles.Select(p =>
            {
                empMap.TryGetValue(p.EmployeeId, out var emp);
                return MapProfile(p, emp, p.HomeLocationId.HasValue && locNames.TryGetValue(p.HomeLocationId.Value, out var ln) ? ln : null);
            }).ToList();
        }

        public async Task<DriverProfileDto?> GetDriverByIdAsync(int organizationId, int id)
        {
            var p = await _context.LogisticsDriverProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.OrganizationId == organizationId && d.Id == id && !d.IsDeleted);
            if (p == null) return null;

            var emp = await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.OrganizationId == organizationId && e.Employee_Id == p.EmployeeId);

            string? locName = null;
            if (p.HomeLocationId.HasValue)
            {
                locName = await _context.LogisticsLocations
                    .AsNoTracking()
                    .Where(l => l.OrganizationId == organizationId && l.Id == p.HomeLocationId.Value && !l.IsDeleted)
                    .Select(l => l.LocationName)
                    .FirstOrDefaultAsync();
            }

            return MapProfile(p, emp, locName);
        }

        public async Task<DriverProfileDto> CreateDriverAsync(int organizationId, string actor, SaveDriverProfileDto dto, ClaimsPrincipal? user = null)
        {
            var empId = dto.EmployeeId.Trim();
            var employee = await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.OrganizationId == organizationId && e.Employee_Id == empId)
                ?? throw new InvalidOperationException("Selected Employee does not belong to your organization.");

            if (await _context.LogisticsDriverProfiles.AnyAsync(d => d.OrganizationId == organizationId && !d.IsDeleted && d.EmployeeId == empId))
                throw new InvalidOperationException($"Employee '{employee.Name}' already has a driver profile.");

            var code = string.IsNullOrWhiteSpace(dto.DriverCode)
                ? await _sequenceService.GenerateNextCodeAsync(organizationId, "DRV", actor, "DRV-")
                : LogisticsTenantHelper.NormalizeCode(dto.DriverCode);

            if (await _context.LogisticsDriverProfiles.AnyAsync(d => d.OrganizationId == organizationId && !d.IsDeleted && d.DriverCode == code))
                throw new InvalidOperationException($"Driver code '{code}' already exists.");

            var profile = new DriverProfile
            {
                OrganizationId = organizationId,
                EmployeeId = empId,
                DriverCode = code,
                EmergencyContactName = LogisticsTenantHelper.TrimOrNull(dto.EmergencyContactName),
                EmergencyContactPhone = LogisticsTenantHelper.TrimOrNull(dto.EmergencyContactPhone),
                BloodGroup = LogisticsTenantHelper.TrimOrNull(dto.BloodGroup),
                HomeLocationId = dto.HomeLocationId,
                AvailabilityStatus = string.IsNullOrWhiteSpace(dto.AvailabilityStatus) ? "AVAILABLE" : dto.AvailabilityStatus.Trim().ToUpperInvariant(),
                ExperienceYears = dto.ExperienceYears ?? 0,
                IsHazmatCertified = dto.IsHazmatCertified,
                Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes),
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsDriverProfiles.Add(profile);
            await _context.SaveChangesAsync();

            var created = (await GetDriverByIdAsync(organizationId, profile.Id))!;
            await _auditLogService.LogCreateAsync("DriverManagement", nameof(DriverProfile), profile.Id.ToString(),
                $"Onboarded employee {employee.Name} ({employee.Employee_Id}) as driver {profile.DriverCode}", created, user: user);
            return created;
        }

        public async Task<DriverProfileDto> UpdateDriverAsync(int organizationId, int id, string actor, SaveDriverProfileDto dto, ClaimsPrincipal? user = null)
        {
            var profile = await _context.LogisticsDriverProfiles
                .FirstOrDefaultAsync(d => d.OrganizationId == organizationId && d.Id == id && !d.IsDeleted)
                ?? throw new KeyNotFoundException("Driver profile not found.");

            var oldSnapshot = new { profile.AvailabilityStatus, profile.IsHazmatCertified, profile.IsActive };

            profile.EmergencyContactName = LogisticsTenantHelper.TrimOrNull(dto.EmergencyContactName);
            profile.EmergencyContactPhone = LogisticsTenantHelper.TrimOrNull(dto.EmergencyContactPhone);
            profile.BloodGroup = LogisticsTenantHelper.TrimOrNull(dto.BloodGroup);
            profile.HomeLocationId = dto.HomeLocationId;
            profile.AvailabilityStatus = string.IsNullOrWhiteSpace(dto.AvailabilityStatus) ? profile.AvailabilityStatus : dto.AvailabilityStatus.Trim().ToUpperInvariant();
            profile.ExperienceYears = dto.ExperienceYears ?? 0;
            profile.IsHazmatCertified = dto.IsHazmatCertified;
            profile.Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes);
            profile.IsActive = dto.IsActive;
            profile.UpdatedBy = actor;
            profile.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            var updated = (await GetDriverByIdAsync(organizationId, profile.Id))!;
            await _auditLogService.LogUpdateAsync("DriverManagement", nameof(DriverProfile), profile.Id.ToString(),
                $"Updated driver {profile.DriverCode}", oldSnapshot, updated, user: user);
            return updated;
        }

        public async Task<DriverProfileDto> UpdateDriverStatusAsync(int organizationId, int id, string actor, string status, string? notes = null, ClaimsPrincipal? user = null)
        {
            var profile = await _context.LogisticsDriverProfiles
                .FirstOrDefaultAsync(d => d.OrganizationId == organizationId && d.Id == id && !d.IsDeleted)
                ?? throw new KeyNotFoundException("Driver profile not found.");

            var prev = profile.AvailabilityStatus;
            profile.AvailabilityStatus = status.Trim().ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(notes)) profile.Notes = notes.Trim();
            profile.UpdatedBy = actor;
            profile.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var updated = (await GetDriverByIdAsync(organizationId, profile.Id))!;
            await _auditLogService.LogActionAsync("STATUS_CHANGE", "DriverManagement", nameof(DriverProfile),
                profile.Id.ToString(), $"Driver {profile.DriverCode} status changed {prev} -> {profile.AvailabilityStatus}",
                newValues: updated, user: user);
            return updated;
        }

        public async Task DeleteDriverAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var profile = await _context.LogisticsDriverProfiles
                .FirstOrDefaultAsync(d => d.OrganizationId == organizationId && d.Id == id && !d.IsDeleted)
                ?? throw new KeyNotFoundException("Driver profile not found.");

            profile.IsDeleted = true;
            profile.IsActive = false;
            profile.AvailabilityStatus = "OFF_DUTY";
            profile.UpdatedBy = actor;
            profile.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("DriverManagement", nameof(DriverProfile), profile.Id.ToString(),
                $"Deleted driver {profile.DriverCode}", new { profile.Id, profile.DriverCode, profile.EmployeeId }, user: user);
        }

        public async Task<List<DriverLicenceDto>> GetLicencesAsync(int organizationId, int driverProfileId)
        {
            await EnsureDriverExistsAsync(organizationId, driverProfileId);
            return await _context.LogisticsDriverLicences
                .AsNoTracking()
                .Where(l => l.OrganizationId == organizationId && l.DriverProfileId == driverProfileId && !l.IsDeleted)
                .OrderByDescending(l => l.ExpiryDate)
                .Select(l => MapLicence(l))
                .ToListAsync();
        }

        public async Task<DriverLicenceDto> AddLicenceAsync(int organizationId, int driverProfileId, string actor, SaveDriverLicenceDto dto, ClaimsPrincipal? user = null)
        {
            await EnsureDriverExistsAsync(organizationId, driverProfileId);

            if (dto.IssueDate.HasValue && dto.ExpiryDate.Date < dto.IssueDate.Value.Date)
                throw new InvalidOperationException("Licence ExpiryDate cannot be earlier than IssueDate.");

            string? savedPath = null;
            string? originalName = null;

            if (dto.File != null && dto.File.Length > 0)
            {
                var ext = Path.GetExtension(dto.File.FileName).ToLowerInvariant();
                if (!AllowedExtensions.Contains(ext))
                    throw new InvalidOperationException("Unsupported licence file type.");
                if (dto.File.Length > 10 * 1024 * 1024)
                    throw new InvalidOperationException("File exceeds 10 MB limit.");

                var webRoot = string.IsNullOrWhiteSpace(_env.WebRootPath)
                    ? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")
                    : _env.WebRootPath;

                var targetFolder = Path.Combine(webRoot, "uploads", "logistics", organizationId.ToString(), "drivers", driverProfileId.ToString());
                Directory.CreateDirectory(targetFolder);

                var fileName = $"{Guid.NewGuid():N}{ext}";
                var fullPath = Path.Combine(targetFolder, fileName);
                await using (var stream = new FileStream(fullPath, FileMode.Create))
                {
                    await dto.File.CopyToAsync(stream);
                }

                savedPath = $"/uploads/logistics/{organizationId}/drivers/{driverProfileId}/{fileName}";
                originalName = Path.GetFileName(dto.File.FileName);
            }

            var licence = new DriverLicence
            {
                OrganizationId = organizationId,
                DriverProfileId = driverProfileId,
                LicenceNumber = LogisticsTenantHelper.NormalizeCode(dto.LicenceNumber),
                LicenceClass = dto.LicenceClass.Trim().ToUpperInvariant(),
                IssuingAuthority = LogisticsTenantHelper.TrimOrNull(dto.IssuingAuthority),
                IssueDate = dto.IssueDate?.Date,
                ExpiryDate = dto.ExpiryDate.Date,
                HazmatEndorsementExpiry = dto.HazmatEndorsementExpiry?.Date,
                FilePath = savedPath,
                OriginalFileName = originalName,
                VerificationStatus = "PENDING",
                IsActive = true,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsDriverLicences.Add(licence);
            await _context.SaveChangesAsync();

            var mapped = MapLicence(licence);
            await _auditLogService.LogCreateAsync("DriverManagement", nameof(DriverLicence), licence.Id.ToString(),
                $"Added driver licence {licence.LicenceNumber} ({licence.LicenceClass})", mapped, user: user);
            return mapped;
        }

        public async Task<DriverLicenceDto> VerifyLicenceAsync(int organizationId, int licenceId, string actor, VerifyDocumentDto dto, ClaimsPrincipal? user = null)
        {
            var licence = await _context.LogisticsDriverLicences
                .FirstOrDefaultAsync(l => l.OrganizationId == organizationId && l.Id == licenceId && !l.IsDeleted)
                ?? throw new KeyNotFoundException("Driver licence not found.");

            var status = dto.VerificationStatus.Trim().ToUpperInvariant();
            if (status != "VERIFIED" && status != "REJECTED")
                throw new InvalidOperationException("VerificationStatus must be VERIFIED or REJECTED.");

            licence.VerificationStatus = status;
            licence.VerifiedBy = actor;
            licence.VerifiedAt = DateTime.UtcNow;
            licence.RejectionReason = status == "REJECTED" ? LogisticsTenantHelper.TrimOrNull(dto.RejectionReason) : null;
            licence.UpdatedBy = actor;
            licence.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            await _auditLogService.LogActionAsync(status, "DriverManagement", nameof(DriverLicence), licence.Id.ToString(),
                $"Driver licence {licence.LicenceNumber} marked {status}", user: user);

            return MapLicence(licence);
        }

        public async Task DeleteLicenceAsync(int organizationId, int licenceId, string actor, ClaimsPrincipal? user = null)
        {
            var licence = await _context.LogisticsDriverLicences
                .FirstOrDefaultAsync(l => l.OrganizationId == organizationId && l.Id == licenceId && !l.IsDeleted)
                ?? throw new KeyNotFoundException("Driver licence not found.");

            licence.IsDeleted = true;
            licence.IsActive = false;
            licence.UpdatedBy = actor;
            licence.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("DriverManagement", nameof(DriverLicence), licence.Id.ToString(),
                $"Deleted driver licence {licence.LicenceNumber}", MapLicence(licence), user: user);
        }

        public async Task<List<DriverVehicleAssignmentDto>> GetAssignmentsAsync(int organizationId, int driverProfileId)
        {
            await EnsureDriverExistsAsync(organizationId, driverProfileId);
            var list = await _context.LogisticsDriverVehicleAssignments
                .AsNoTracking()
                .Where(a => a.OrganizationId == organizationId && a.DriverProfileId == driverProfileId)
                .OrderByDescending(a => a.AssignedFrom)
                .ToListAsync();

            var regs = await _context.LogisticsVehicles
                .AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted)
                .ToDictionaryAsync(v => v.Id, v => v.RegistrationNumber);

            return list.Select(a => new DriverVehicleAssignmentDto
            {
                Id = a.Id,
                DriverProfileId = a.DriverProfileId,
                VehicleId = a.VehicleId,
                VehicleRegistrationNumber = regs.TryGetValue(a.VehicleId, out var r) ? r : null,
                IsPrimary = a.IsPrimary,
                AssignedFrom = a.AssignedFrom,
                AssignedTo = a.AssignedTo,
                Status = a.Status,
                Notes = a.Notes
            }).ToList();
        }

        public async Task<DriverVehicleAssignmentDto> AssignVehicleAsync(int organizationId, int driverProfileId, string actor, CreateDriverAssignmentDto dto, ClaimsPrincipal? user = null)
        {
            await EnsureDriverExistsAsync(organizationId, driverProfileId);

            var vehicle = await _context.LogisticsVehicles
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == dto.VehicleId && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle not found in your organization.");

            if (dto.IsPrimary)
            {
                var driverBusy = await _context.LogisticsDriverVehicleAssignments
                    .AnyAsync(a => a.OrganizationId == organizationId && a.DriverProfileId == driverProfileId && a.IsPrimary && a.Status == "ACTIVE");
                if (driverBusy)
                    throw new InvalidOperationException("Driver already has an ACTIVE primary vehicle assignment. Release it first.");

                var vehicleBusy = await _context.LogisticsDriverVehicleAssignments
                    .AnyAsync(a => a.OrganizationId == organizationId && a.VehicleId == dto.VehicleId && a.IsPrimary && a.Status == "ACTIVE");
                if (vehicleBusy)
                    throw new InvalidOperationException($"Vehicle '{vehicle.RegistrationNumber}' already has an ACTIVE primary driver assignment.");
            }

            var assignment = new DriverVehicleAssignment
            {
                OrganizationId = organizationId,
                DriverProfileId = driverProfileId,
                VehicleId = dto.VehicleId,
                IsPrimary = dto.IsPrimary,
                AssignedFrom = dto.AssignedFrom ?? DateTime.UtcNow,
                Status = "ACTIVE",
                Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes),
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsDriverVehicleAssignments.Add(assignment);
            await _context.SaveChangesAsync();

            var result = new DriverVehicleAssignmentDto
            {
                Id = assignment.Id,
                DriverProfileId = assignment.DriverProfileId,
                VehicleId = assignment.VehicleId,
                VehicleRegistrationNumber = vehicle.RegistrationNumber,
                IsPrimary = assignment.IsPrimary,
                AssignedFrom = assignment.AssignedFrom,
                AssignedTo = assignment.AssignedTo,
                Status = assignment.Status,
                Notes = assignment.Notes
            };

            await _auditLogService.LogCreateAsync("DriverManagement", nameof(DriverVehicleAssignment), assignment.Id.ToString(),
                $"Assigned vehicle {vehicle.RegistrationNumber} to driver #{driverProfileId}", result, user: user);

            return result;
        }

        public async Task<DriverVehicleAssignmentDto> ReleaseAssignmentAsync(int organizationId, int assignmentId, string actor, ClaimsPrincipal? user = null)
        {
            var assignment = await _context.LogisticsDriverVehicleAssignments
                .FirstOrDefaultAsync(a => a.OrganizationId == organizationId && a.Id == assignmentId)
                ?? throw new KeyNotFoundException("Vehicle assignment not found.");

            assignment.Status = "RELEASED";
            assignment.AssignedTo = DateTime.UtcNow;
            assignment.UpdatedBy = actor;
            assignment.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var reg = await _context.LogisticsVehicles.AsNoTracking()
                .Where(v => v.Id == assignment.VehicleId)
                .Select(v => v.RegistrationNumber)
                .FirstOrDefaultAsync();

            var dto = new DriverVehicleAssignmentDto
            {
                Id = assignment.Id,
                DriverProfileId = assignment.DriverProfileId,
                VehicleId = assignment.VehicleId,
                VehicleRegistrationNumber = reg,
                IsPrimary = assignment.IsPrimary,
                AssignedFrom = assignment.AssignedFrom,
                AssignedTo = assignment.AssignedTo,
                Status = assignment.Status,
                Notes = assignment.Notes
            };

            await _auditLogService.LogActionAsync("RELEASE_ASSIGNMENT", "DriverManagement", nameof(DriverVehicleAssignment),
                assignment.Id.ToString(), $"Released vehicle assignment #{assignment.Id}", newValues: dto, user: user);

            return dto;
        }

        public async Task<List<DriverDutyLogDto>> GetDutyLogsAsync(int organizationId, int driverProfileId)
        {
            await EnsureDriverExistsAsync(organizationId, driverProfileId);
            var list = await _context.LogisticsDriverDutyLogs
                .AsNoTracking()
                .Where(d => d.OrganizationId == organizationId && d.DriverProfileId == driverProfileId)
                .OrderByDescending(d => d.DutyStartAt)
                .ToListAsync();

            var regs = await _context.LogisticsVehicles
                .AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted)
                .ToDictionaryAsync(v => v.Id, v => v.RegistrationNumber);

            return list.Select(d => new DriverDutyLogDto
            {
                Id = d.Id,
                DriverProfileId = d.DriverProfileId,
                VehicleId = d.VehicleId,
                VehicleRegistrationNumber = d.VehicleId.HasValue && regs.TryGetValue(d.VehicleId.Value, out var r) ? r : null,
                DutyStartAt = d.DutyStartAt,
                DutyEndAt = d.DutyEndAt,
                TotalMinutes = d.TotalMinutes,
                ShiftType = d.ShiftType,
                Status = d.Status,
                Notes = d.Notes
            }).ToList();
        }

        public async Task<DriverDutyLogDto> StartDutyAsync(int organizationId, int driverProfileId, string actor, StartDriverDutyDto dto, ClaimsPrincipal? user = null)
        {
            var profile = await _context.LogisticsDriverProfiles
                .FirstOrDefaultAsync(d => d.OrganizationId == organizationId && d.Id == driverProfileId && !d.IsDeleted)
                ?? throw new KeyNotFoundException("Driver profile not found.");

            var openExists = await _context.LogisticsDriverDutyLogs
                .AnyAsync(d => d.OrganizationId == organizationId && d.DriverProfileId == driverProfileId && d.Status == "OPEN");
            if (openExists)
                throw new InvalidOperationException("Driver already has an OPEN duty log. End it before starting a new shift.");

            var log = new DriverDutyLog
            {
                OrganizationId = organizationId,
                DriverProfileId = driverProfileId,
                VehicleId = dto.VehicleId,
                DutyStartAt = dto.DutyStartAt ?? DateTime.UtcNow,
                ShiftType = string.IsNullOrWhiteSpace(dto.ShiftType) ? "REGULAR" : dto.ShiftType.Trim().ToUpperInvariant(),
                Status = "OPEN",
                Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes),
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsDriverDutyLogs.Add(log);

            if (profile.AvailabilityStatus == "AVAILABLE" || profile.AvailabilityStatus == "OFF_DUTY")
            {
                profile.AvailabilityStatus = "ON_DUTY";
                profile.UpdatedBy = actor;
                profile.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();

            var result = new DriverDutyLogDto
            {
                Id = log.Id,
                DriverProfileId = log.DriverProfileId,
                VehicleId = log.VehicleId,
                DutyStartAt = log.DutyStartAt,
                ShiftType = log.ShiftType,
                Status = log.Status,
                Notes = log.Notes
            };

            await _auditLogService.LogCreateAsync("DriverManagement", nameof(DriverDutyLog), log.Id.ToString(),
                $"Started duty log for driver {profile.DriverCode}", result, user: user);
            return result;
        }

        public async Task<DriverDutyLogDto> EndDutyAsync(int organizationId, int dutyLogId, string actor, EndDriverDutyDto dto, ClaimsPrincipal? user = null)
        {
            var log = await _context.LogisticsDriverDutyLogs
                .FirstOrDefaultAsync(d => d.OrganizationId == organizationId && d.Id == dutyLogId)
                ?? throw new KeyNotFoundException("Duty log not found.");

            if (log.Status == "CLOSED")
                throw new InvalidOperationException("Duty log is already closed.");

            var endAt = dto.DutyEndAt ?? DateTime.UtcNow;
            if (endAt < log.DutyStartAt)
                throw new InvalidOperationException("DutyEndAt cannot be earlier than DutyStartAt.");

            log.DutyEndAt = endAt;
            log.TotalMinutes = (int)Math.Round((endAt - log.DutyStartAt).TotalMinutes);
            log.Status = "CLOSED";
            if (!string.IsNullOrWhiteSpace(dto.Notes)) log.Notes = dto.Notes.Trim();
            log.UpdatedBy = actor;
            log.UpdatedAt = DateTime.UtcNow;

            var profile = await _context.LogisticsDriverProfiles
                .FirstOrDefaultAsync(p => p.OrganizationId == organizationId && p.Id == log.DriverProfileId && !p.IsDeleted);
            if (profile != null && profile.AvailabilityStatus == "ON_DUTY")
            {
                profile.AvailabilityStatus = "AVAILABLE";
                profile.UpdatedBy = actor;
                profile.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();

            var result = new DriverDutyLogDto
            {
                Id = log.Id,
                DriverProfileId = log.DriverProfileId,
                VehicleId = log.VehicleId,
                DutyStartAt = log.DutyStartAt,
                DutyEndAt = log.DutyEndAt,
                TotalMinutes = log.TotalMinutes,
                ShiftType = log.ShiftType,
                Status = log.Status,
                Notes = log.Notes
            };

            await _auditLogService.LogActionAsync("END_DUTY", "DriverManagement", nameof(DriverDutyLog), log.Id.ToString(),
                $"Ended duty log #{log.Id} ({log.TotalMinutes} mins)", newValues: result, user: user);

            return result;
        }

        private async Task EnsureDriverExistsAsync(int organizationId, int driverProfileId)
        {
            var exists = await _context.LogisticsDriverProfiles
                .AnyAsync(d => d.OrganizationId == organizationId && d.Id == driverProfileId && !d.IsDeleted);
            if (!exists) throw new KeyNotFoundException("Driver profile not found.");
        }

        private static DriverProfileDto MapProfile(DriverProfile p, Employee? emp, string? locName) => new()
        {
            Id = p.Id,
            EmployeeId = p.EmployeeId,
            EmployeeName = emp?.Name ?? p.EmployeeId,
            EmployeeEmail = emp?.Email,
            DepartmentName = emp?.Department,
            RoleName = emp?.RoleName,
            EmployeeStatus = emp?.Status,
            DriverCode = p.DriverCode,
            EmergencyContactName = p.EmergencyContactName,
            EmergencyContactPhone = p.EmergencyContactPhone,
            BloodGroup = p.BloodGroup,
            HomeLocationId = p.HomeLocationId,
            HomeLocationName = locName,
            AvailabilityStatus = p.AvailabilityStatus,
            ExperienceYears = (int)p.ExperienceYears,
            IsHazmatCertified = p.IsHazmatCertified,
            Notes = p.Notes,
            IsActive = p.IsActive
        };

        private static DriverLicenceDto MapLicence(DriverLicence l) => new()
        {
            Id = l.Id,
            DriverProfileId = l.DriverProfileId,
            LicenceNumber = l.LicenceNumber,
            LicenceClass = l.LicenceClass,
            IssuingAuthority = l.IssuingAuthority,
            IssueDate = l.IssueDate,
            ExpiryDate = l.ExpiryDate,
            HazmatEndorsementExpiry = l.HazmatEndorsementExpiry,
            FilePath = l.FilePath,
            OriginalFileName = l.OriginalFileName,
            VerificationStatus = l.VerificationStatus,
            VerifiedBy = l.VerifiedBy,
            VerifiedAt = l.VerifiedAt,
            RejectionReason = l.RejectionReason
        };
    }
}
