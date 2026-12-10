using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Helpers.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class FleetService : IFleetService
    {
        private static readonly string[] AllowedExtensions = { ".pdf", ".jpg", ".jpeg", ".png", ".webp", ".doc", ".docx" };

        private readonly AppDbContext _context;
        private readonly INumberSequenceService _sequenceService;
        private readonly IAuditLogService _auditLogService;
        private readonly IWebHostEnvironment _env;

        public FleetService(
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

        public async Task<List<VehicleDto>> GetVehiclesAsync(int organizationId, string? status = null)
        {
            var query = _context.LogisticsVehicles
                .AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted);

            if (!string.IsNullOrWhiteSpace(status))
            {
                var st = status.Trim().ToUpperInvariant();
                query = query.Where(v => v.CurrentStatus == st);
            }

            var vehicles = await query.OrderBy(v => v.RegistrationNumber).ToListAsync();
            var vtNames = await _context.LogisticsVehicleTypes.AsNoTracking()
                .Where(vt => vt.OrganizationId == organizationId && !vt.IsDeleted)
                .ToDictionaryAsync(vt => vt.Id, vt => vt.Name);
            var locNames = await _context.LogisticsLocations.AsNoTracking()
                .Where(l => l.OrganizationId == organizationId && !l.IsDeleted)
                .ToDictionaryAsync(l => l.Id, l => l.LocationName);

            return vehicles.Select(v => MapVehicle(v, vtNames, locNames)).ToList();
        }

        public async Task<VehicleDto?> GetVehicleByIdAsync(int organizationId, int id)
        {
            var v = await _context.LogisticsVehicles
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == id && !x.IsDeleted);
            if (v == null) return null;

            var vtNames = await _context.LogisticsVehicleTypes.AsNoTracking()
                .Where(vt => vt.OrganizationId == organizationId && !vt.IsDeleted)
                .ToDictionaryAsync(vt => vt.Id, vt => vt.Name);
            var locNames = await _context.LogisticsLocations.AsNoTracking()
                .Where(l => l.OrganizationId == organizationId && !l.IsDeleted)
                .ToDictionaryAsync(l => l.Id, l => l.LocationName);

            return MapVehicle(v, vtNames, locNames);
        }

        public async Task<VehicleDto> CreateVehicleAsync(int organizationId, string actor, SaveVehicleDto dto, ClaimsPrincipal? user = null)
        {
            var reg = LogisticsTenantHelper.NormalizeCode(dto.RegistrationNumber);
            if (await _context.LogisticsVehicles.AnyAsync(v => v.OrganizationId == organizationId && !v.IsDeleted && v.RegistrationNumber == reg))
                throw new InvalidOperationException($"Registration number '{reg}' already exists.");

            var code = string.IsNullOrWhiteSpace(dto.VehicleCode)
                ? await _sequenceService.GenerateNextCodeAsync(organizationId, "VEH", actor, "VEH-")
                : LogisticsTenantHelper.NormalizeCode(dto.VehicleCode);

            if (await _context.LogisticsVehicles.AnyAsync(v => v.OrganizationId == organizationId && !v.IsDeleted && v.VehicleCode == code))
                throw new InvalidOperationException($"Vehicle code '{code}' already exists.");

            var entity = new Vehicle
            {
                OrganizationId = organizationId,
                VehicleCode = code,
                RegistrationNumber = reg,
                VehicleTypeId = dto.VehicleTypeId,
                Make = LogisticsTenantHelper.TrimOrNull(dto.Make),
                Model = LogisticsTenantHelper.TrimOrNull(dto.Model),
                ModelYear = dto.ModelYear,
                VinChassisNumber = LogisticsTenantHelper.TrimOrNull(dto.VinChassisNumber),
                EngineNumber = LogisticsTenantHelper.TrimOrNull(dto.EngineNumber),
                FuelType = string.IsNullOrWhiteSpace(dto.FuelType) ? "DIESEL" : dto.FuelType.Trim().ToUpperInvariant(),
                OwnershipType = string.IsNullOrWhiteSpace(dto.OwnershipType) ? "OWNED" : dto.OwnershipType.Trim().ToUpperInvariant(),
                OdometerKm = dto.OdometerKm,
                CurrentStatus = dto.IsActive ? "AVAILABLE" : "INACTIVE",
                HomeLocationId = dto.HomeLocationId,
                Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes),
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsVehicles.Add(entity);
            await _context.SaveChangesAsync();

            var created = (await GetVehicleByIdAsync(organizationId, entity.Id))!;
            await _auditLogService.LogCreateAsync("FleetManagement", nameof(Vehicle), entity.Id.ToString(),
                $"Created vehicle {entity.RegistrationNumber}", created, user: user);
            return created;
        }

        public async Task<VehicleDto> UpdateVehicleAsync(int organizationId, int id, string actor, SaveVehicleDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsVehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == id && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle not found.");

            var reg = LogisticsTenantHelper.NormalizeCode(dto.RegistrationNumber);
            if (await _context.LogisticsVehicles.AnyAsync(v => v.OrganizationId == organizationId && !v.IsDeleted && v.Id != id && v.RegistrationNumber == reg))
                throw new InvalidOperationException($"Registration number '{reg}' already exists.");

            var code = string.IsNullOrWhiteSpace(dto.VehicleCode)
                ? entity.VehicleCode
                : LogisticsTenantHelper.NormalizeCode(dto.VehicleCode);

            if (await _context.LogisticsVehicles.AnyAsync(v => v.OrganizationId == organizationId && !v.IsDeleted && v.Id != id && v.VehicleCode == code))
                throw new InvalidOperationException($"Vehicle code '{code}' already exists.");

            var oldSnapshot = new { entity.VehicleCode, entity.RegistrationNumber, entity.OdometerKm, entity.CurrentStatus, entity.IsActive };

            entity.VehicleCode = code;
            entity.RegistrationNumber = reg;
            entity.VehicleTypeId = dto.VehicleTypeId;
            entity.Make = LogisticsTenantHelper.TrimOrNull(dto.Make);
            entity.Model = LogisticsTenantHelper.TrimOrNull(dto.Model);
            entity.ModelYear = dto.ModelYear;
            entity.VinChassisNumber = LogisticsTenantHelper.TrimOrNull(dto.VinChassisNumber);
            entity.EngineNumber = LogisticsTenantHelper.TrimOrNull(dto.EngineNumber);
            entity.FuelType = string.IsNullOrWhiteSpace(dto.FuelType) ? "DIESEL" : dto.FuelType.Trim().ToUpperInvariant();
            entity.OwnershipType = string.IsNullOrWhiteSpace(dto.OwnershipType) ? "OWNED" : dto.OwnershipType.Trim().ToUpperInvariant();
            if (dto.OdometerKm > entity.OdometerKm)
            {
                entity.OdometerKm = dto.OdometerKm;
            }
            entity.HomeLocationId = dto.HomeLocationId;
            entity.Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes);
            entity.IsActive = dto.IsActive;
            if (!dto.IsActive) entity.CurrentStatus = "INACTIVE";
            else if (entity.CurrentStatus == "INACTIVE") entity.CurrentStatus = "AVAILABLE";
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            var updated = (await GetVehicleByIdAsync(organizationId, entity.Id))!;
            await _auditLogService.LogUpdateAsync("FleetManagement", nameof(Vehicle), entity.Id.ToString(),
                $"Updated vehicle {entity.RegistrationNumber}", oldSnapshot, updated, user: user);
            return updated;
        }

        public async Task DeleteVehicleAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsVehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == id && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle not found.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.CurrentStatus = "INACTIVE";
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("FleetManagement", nameof(Vehicle), entity.Id.ToString(),
                $"Deleted vehicle {entity.RegistrationNumber}", new { entity.Id, entity.RegistrationNumber }, user: user);
        }

        public async Task<VehicleDto> UpdateVehicleStatusAsync(int organizationId, int id, string actor, UpdateVehicleStatusDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsVehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == id && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle not found.");

            var prev = entity.CurrentStatus;
            entity.CurrentStatus = dto.CurrentStatus.Trim().ToUpperInvariant();
            entity.StatusReason = LogisticsTenantHelper.TrimOrNull(dto.Reason);
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogActionAsync("STATUS_CHANGE", "FleetManagement", nameof(Vehicle), entity.Id.ToString(),
                $"Vehicle {entity.RegistrationNumber} status changed {prev} -> {entity.CurrentStatus}. {dto.Reason}",
                user: user);

            return (await GetVehicleByIdAsync(organizationId, entity.Id))!;
        }

        public async Task<List<VehicleDocumentDto>> GetVehicleDocumentsAsync(int organizationId, int vehicleId)
        {
            await EnsureVehicleExistsAsync(organizationId, vehicleId);
            return await _context.LogisticsVehicleDocuments
                .AsNoTracking()
                .Where(d => d.OrganizationId == organizationId && d.VehicleId == vehicleId && !d.IsDeleted)
                .OrderByDescending(d => d.CreatedAt)
                .Select(d => MapDocument(d))
                .ToListAsync();
        }

        public async Task<VehicleDocumentDto> AddVehicleDocumentAsync(int organizationId, int vehicleId, string actor, UploadVehicleDocumentDto dto, ClaimsPrincipal? user = null)
        {
            await EnsureVehicleExistsAsync(organizationId, vehicleId);

            string? savedRelativePath = null;
            string? originalFileName = null;

            if (dto.File != null && dto.File.Length > 0)
            {
                var ext = Path.GetExtension(dto.File.FileName).ToLowerInvariant();
                if (!AllowedExtensions.Contains(ext))
                    throw new InvalidOperationException("Unsupported file type. Allowed: pdf, jpg, jpeg, png, webp, doc, docx.");

                if (dto.File.Length > 10 * 1024 * 1024)
                    throw new InvalidOperationException("File exceeds 10 MB size limit.");

                var webRoot = GetWebRoot();
                var targetFolder = Path.Combine(webRoot, "uploads", "logistics", organizationId.ToString(), "vehicles", vehicleId.ToString());
                Directory.CreateDirectory(targetFolder);

                var fileName = $"{Guid.NewGuid():N}{ext}";
                var fullPath = Path.Combine(targetFolder, fileName);
                await using (var stream = new FileStream(fullPath, FileMode.Create))
                {
                    await dto.File.CopyToAsync(stream);
                }

                savedRelativePath = $"/uploads/logistics/{organizationId}/vehicles/{vehicleId}/{fileName}";
                originalFileName = Path.GetFileName(dto.File.FileName);
            }

            var doc = new VehicleDocument
            {
                OrganizationId = organizationId,
                VehicleId = vehicleId,
                DocumentType = dto.DocumentType.Trim().ToUpperInvariant(),
                DocumentNumber = LogisticsTenantHelper.TrimOrNull(dto.DocumentNumber),
                IssuingAuthority = LogisticsTenantHelper.TrimOrNull(dto.IssuingAuthority),
                IssueDate = dto.IssueDate?.Date,
                ExpiryDate = dto.ExpiryDate?.Date,
                IsMandatory = dto.IsMandatory,
                FilePath = savedRelativePath,
                OriginalFileName = originalFileName,
                VerificationStatus = "PENDING",
                IsActive = true,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsVehicleDocuments.Add(doc);
            await _context.SaveChangesAsync();

            var mapped = MapDocument(doc);
            await _auditLogService.LogCreateAsync("FleetManagement", nameof(VehicleDocument), doc.Id.ToString(),
                $"Uploaded {doc.DocumentType} for vehicle #{vehicleId}", mapped, user: user);
            return mapped;
        }

        public async Task<VehicleDocumentDto> VerifyVehicleDocumentAsync(int organizationId, int documentId, string actor, VerifyDocumentDto dto, ClaimsPrincipal? user = null)
        {
            var doc = await _context.LogisticsVehicleDocuments
                .FirstOrDefaultAsync(d => d.OrganizationId == organizationId && d.Id == documentId && !d.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle document not found.");

            var status = dto.VerificationStatus.Trim().ToUpperInvariant();
            if (status != "VERIFIED" && status != "REJECTED")
                throw new InvalidOperationException("VerificationStatus must be VERIFIED or REJECTED.");

            doc.VerificationStatus = status;
            doc.VerifiedBy = actor;
            doc.VerifiedAt = DateTime.UtcNow;
            doc.RejectionReason = status == "REJECTED" ? LogisticsTenantHelper.TrimOrNull(dto.RejectionReason) : null;
            doc.UpdatedBy = actor;
            doc.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            await _auditLogService.LogActionAsync(status, "FleetManagement", nameof(VehicleDocument), doc.Id.ToString(),
                $"Vehicle document #{doc.Id} marked {status}", user: user);

            return MapDocument(doc);
        }

        public async Task<(string FullPath, string FileName, string ContentType)> GetVehicleDocumentFileAsync(int organizationId, int documentId)
        {
            var doc = await _context.LogisticsVehicleDocuments
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.OrganizationId == organizationId && d.Id == documentId && !d.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle document not found.");

            if (string.IsNullOrWhiteSpace(doc.FilePath))
                throw new KeyNotFoundException("No file has been uploaded for this document.");

            var webRoot = GetWebRoot();
            var orgPrefix = Path.GetFullPath(Path.Combine(webRoot, "uploads", "logistics", organizationId.ToString()));
            var rel = doc.FilePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.Combine(webRoot, rel));

            if (!fullPath.StartsWith(orgPrefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
                throw new KeyNotFoundException("Document file not found on disk.");

            var provider = new FileExtensionContentTypeProvider();
            if (!provider.TryGetContentType(fullPath, out var contentType))
            {
                contentType = "application/octet-stream";
            }

            return (fullPath, doc.OriginalFileName ?? Path.GetFileName(fullPath), contentType);
        }

        public async Task DeleteVehicleDocumentAsync(int organizationId, int documentId, string actor, ClaimsPrincipal? user = null)
        {
            var doc = await _context.LogisticsVehicleDocuments
                .FirstOrDefaultAsync(d => d.OrganizationId == organizationId && d.Id == documentId && !d.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle document not found.");

            doc.IsDeleted = true;
            doc.IsActive = false;
            doc.UpdatedBy = actor;
            doc.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("FleetManagement", nameof(VehicleDocument), doc.Id.ToString(),
                $"Deleted vehicle document {doc.DocumentType}", MapDocument(doc), user: user);
        }

        public async Task<List<VehicleMaintenanceDto>> GetVehicleMaintenanceAsync(int organizationId, int? vehicleId = null)
        {
            var query = _context.LogisticsVehicleMaintenance
                .AsNoTracking()
                .Where(m => m.OrganizationId == organizationId && !m.IsDeleted);

            if (vehicleId.HasValue)
            {
                query = query.Where(m => m.VehicleId == vehicleId.Value);
            }

            var records = await query.OrderByDescending(m => m.ScheduledDate).ToListAsync();
            var regMap = await _context.LogisticsVehicles.AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted)
                .ToDictionaryAsync(v => v.Id, v => v.RegistrationNumber);

            return records.Select(m => MapMaintenance(m, regMap.TryGetValue(m.VehicleId, out var r) ? r : null)).ToList();
        }

        public async Task<VehicleMaintenanceDto> StartMaintenanceAsync(int organizationId, int vehicleId, string actor, CreateVehicleMaintenanceDto dto, ClaimsPrincipal? user = null)
        {
            var vehicle = await _context.LogisticsVehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == vehicleId && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle not found.");

            var code = string.IsNullOrWhiteSpace(dto.MaintenanceCode)
                ? await _sequenceService.GenerateNextCodeAsync(organizationId, "MNT", actor, "MNT-")
                : LogisticsTenantHelper.NormalizeCode(dto.MaintenanceCode);

            var status = !string.IsNullOrWhiteSpace(dto.Status)
                ? dto.Status.Trim().ToUpperInvariant()
                : (dto.StartImmediately ? "IN_PROGRESS" : "SCHEDULED");
            var now = DateTime.UtcNow;

            var record = new VehicleMaintenance
            {
                OrganizationId = organizationId,
                MaintenanceCode = code,
                VehicleId = vehicleId,
                MaintenanceType = dto.MaintenanceType.Trim().ToUpperInvariant(),
                ServiceProvider = LogisticsTenantHelper.TrimOrNull(dto.ServiceProvider),
                Description = dto.Description.Trim(),
                ScheduledDate = dto.ScheduledDate ?? now,
                StartDate = status == "IN_PROGRESS" ? now : null,
                OdometerAtServiceKm = dto.OdometerAtServiceKm ?? vehicle.OdometerKm,
                EstimatedCost = dto.EstimatedCost,
                ActualCost = dto.ActualCost,
                NextServiceDueDate = dto.NextServiceDueDate?.Date,
                NextServiceDueOdometerKm = dto.NextServiceDueOdometerKm,
                Status = status,
                Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes),
                IsActive = true,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.LogisticsVehicleMaintenance.Add(record);

            if (status == "IN_PROGRESS" && vehicle.CurrentStatus != "BLOCKED")
            {
                vehicle.CurrentStatus = "UNDER_MAINTENANCE";
                vehicle.StatusReason = $"Maintenance {code} in progress";
                vehicle.UpdatedBy = actor;
                vehicle.UpdatedAt = now;
            }

            await _context.SaveChangesAsync();

            var mapped = MapMaintenance(record, vehicle.RegistrationNumber);
            await _auditLogService.LogCreateAsync("FleetManagement", nameof(VehicleMaintenance), record.Id.ToString(),
                $"Created maintenance {record.MaintenanceCode} ({status}) for {vehicle.RegistrationNumber}", mapped, user: user);
            return mapped;
        }

        public async Task<VehicleMaintenanceDto> UpdateMaintenanceAsync(int organizationId, int maintenanceId, string actor, CreateVehicleMaintenanceDto dto, ClaimsPrincipal? user = null)
        {
            var record = await _context.LogisticsVehicleMaintenance
                .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.Id == maintenanceId && !m.IsDeleted)
                ?? throw new KeyNotFoundException("Maintenance record not found.");

            record.MaintenanceType = dto.MaintenanceType.Trim().ToUpperInvariant();
            record.ServiceProvider = LogisticsTenantHelper.TrimOrNull(dto.ServiceProvider);
            record.Description = dto.Description.Trim();
            if (dto.ScheduledDate.HasValue) record.ScheduledDate = dto.ScheduledDate.Value;
            if (dto.OdometerAtServiceKm.HasValue) record.OdometerAtServiceKm = dto.OdometerAtServiceKm.Value;
            if (dto.EstimatedCost.HasValue) record.EstimatedCost = dto.EstimatedCost.Value;
            if (dto.ActualCost.HasValue) record.ActualCost = dto.ActualCost.Value;
            record.NextServiceDueDate = dto.NextServiceDueDate?.Date;
            record.NextServiceDueOdometerKm = dto.NextServiceDueOdometerKm;
            record.Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes);
            record.UpdatedBy = actor;
            record.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            if (!string.IsNullOrWhiteSpace(dto.Status) && !string.Equals(dto.Status.Trim(), record.Status, StringComparison.OrdinalIgnoreCase))
            {
                return await UpdateMaintenanceStatusAsync(organizationId, maintenanceId, actor, dto.Status, dto.Notes, user);
            }

            var reg = await _context.LogisticsVehicles.AsNoTracking()
                .Where(v => v.Id == record.VehicleId)
                .Select(v => v.RegistrationNumber)
                .FirstOrDefaultAsync();

            var mapped = MapMaintenance(record, reg);
            await _auditLogService.LogUpdateAsync("FleetManagement", nameof(VehicleMaintenance), record.Id.ToString(),
                $"Updated maintenance {record.MaintenanceCode}", null, mapped, user: user);
            return mapped;
        }

        public async Task<VehicleMaintenanceDto> UpdateMaintenanceStatusAsync(int organizationId, int maintenanceId, string actor, string status, string? notes = null, ClaimsPrincipal? user = null)
        {
            var normalized = status.Trim().ToUpperInvariant();
            if (normalized == "COMPLETED")
            {
                return await CompleteMaintenanceAsync(organizationId, maintenanceId, actor, new CompleteVehicleMaintenanceDto { Notes = notes }, user);
            }

            var record = await _context.LogisticsVehicleMaintenance
                .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.Id == maintenanceId && !m.IsDeleted)
                ?? throw new KeyNotFoundException("Maintenance record not found.");

            var vehicle = await _context.LogisticsVehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == record.VehicleId && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle not found.");

            record.Status = normalized;
            if (normalized == "IN_PROGRESS")
            {
                record.StartDate ??= DateTime.UtcNow;
                if (vehicle.CurrentStatus != "BLOCKED")
                {
                    vehicle.CurrentStatus = "UNDER_MAINTENANCE";
                    vehicle.StatusReason = $"Maintenance {record.MaintenanceCode} in progress";
                }
            }
            if (!string.IsNullOrWhiteSpace(notes)) record.Notes = notes.Trim();
            record.UpdatedBy = actor;
            record.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            await ReconcileVehicleStatusAfterMaintenanceAsync(organizationId, vehicle, actor);
            await _context.SaveChangesAsync();

            var mapped = MapMaintenance(record, vehicle.RegistrationNumber);
            await _auditLogService.LogActionAsync("MAINTENANCE_STATUS", "FleetManagement", nameof(VehicleMaintenance),
                record.Id.ToString(), $"Maintenance {record.MaintenanceCode} status set to {normalized}", newValues: mapped, user: user);
            return mapped;
        }

        public async Task<VehicleMaintenanceDto> CompleteMaintenanceAsync(int organizationId, int maintenanceId, string actor, CompleteVehicleMaintenanceDto dto, ClaimsPrincipal? user = null)
        {
            var record = await _context.LogisticsVehicleMaintenance
                .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.Id == maintenanceId && !m.IsDeleted)
                ?? throw new KeyNotFoundException("Maintenance record not found.");

            var vehicle = await _context.LogisticsVehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == record.VehicleId && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle not found.");

            var now = DateTime.UtcNow;
            record.Status = "COMPLETED";
            record.CompletedDate = now;
            record.StartDate ??= now;
            if (dto.ActualCost.HasValue) record.ActualCost = dto.ActualCost.Value;
            if (dto.OdometerAtServiceKm.HasValue)
            {
                record.OdometerAtServiceKm = dto.OdometerAtServiceKm.Value;
                if (dto.OdometerAtServiceKm.Value > vehicle.OdometerKm)
                    vehicle.OdometerKm = dto.OdometerAtServiceKm.Value;
            }
            if (dto.NextServiceDueDate.HasValue) record.NextServiceDueDate = dto.NextServiceDueDate.Value.Date;
            if (dto.NextServiceDueOdometerKm.HasValue) record.NextServiceDueOdometerKm = dto.NextServiceDueOdometerKm.Value;
            if (!string.IsNullOrWhiteSpace(dto.Notes)) record.Notes = dto.Notes.Trim();
            record.UpdatedBy = actor;
            record.UpdatedAt = now;

            await _context.SaveChangesAsync();
            await ReconcileVehicleStatusAfterMaintenanceAsync(organizationId, vehicle, actor);
            await _context.SaveChangesAsync();

            var mapped = MapMaintenance(record, vehicle.RegistrationNumber);
            await _auditLogService.LogActionAsync("COMPLETE_MAINTENANCE", "FleetManagement", nameof(VehicleMaintenance),
                record.Id.ToString(), $"Completed maintenance {record.MaintenanceCode} for {vehicle.RegistrationNumber}; status={vehicle.CurrentStatus}",
                newValues: mapped, user: user);

            return mapped;
        }

        public async Task DeleteMaintenanceAsync(int organizationId, int maintenanceId, string actor, ClaimsPrincipal? user = null)
        {
            var record = await _context.LogisticsVehicleMaintenance
                .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.Id == maintenanceId && !m.IsDeleted)
                ?? throw new KeyNotFoundException("Maintenance record not found.");

            record.IsDeleted = true;
            record.IsActive = false;
            record.UpdatedBy = actor;
            record.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var vehicle = await _context.LogisticsVehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == record.VehicleId && !v.IsDeleted);
            if (vehicle != null)
            {
                await ReconcileVehicleStatusAfterMaintenanceAsync(organizationId, vehicle, actor);
                await _context.SaveChangesAsync();
            }

            await _auditLogService.LogDeleteAsync("FleetManagement", nameof(VehicleMaintenance), record.Id.ToString(),
                $"Deleted maintenance {record.MaintenanceCode}", user: user);
        }

        public async Task<List<FuelLogDto>> GetFuelLogsAsync(int organizationId, int? vehicleId = null)
        {
            var q = _context.LogisticsFuelLogs
                .AsNoTracking()
                .Where(f => f.OrganizationId == organizationId && !f.IsDeleted);
            if (vehicleId.HasValue)
            {
                await EnsureVehicleExistsAsync(organizationId, vehicleId.Value);
                q = q.Where(f => f.VehicleId == vehicleId.Value);
            }

            return await q
                .OrderByDescending(f => f.FuelDate)
                .ThenByDescending(f => f.Id)
                .Select(f => MapFuelLog(f))
                .ToListAsync();
        }

        public async Task<FuelLogDto> AddFuelLogAsync(int organizationId, int vehicleId, string actor, CreateFuelLogDto dto, ClaimsPrincipal? user = null)
        {
            var vehicle = await _context.LogisticsVehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == vehicleId && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle not found.");

            var lastFuelOdometer = await _context.LogisticsFuelLogs
                .AsNoTracking()
                .Where(f => f.OrganizationId == organizationId && f.VehicleId == vehicleId && !f.IsDeleted)
                .OrderByDescending(f => f.FuelDate)
                .ThenByDescending(f => f.Id)
                .Select(f => (decimal?)f.OdometerKm)
                .FirstOrDefaultAsync();

            var prevOdometer = lastFuelOdometer ?? vehicle.OdometerKm;
            var distanceCovered = dto.OdometerKm > prevOdometer ? Math.Round(dto.OdometerKm - prevOdometer, 2) : 0m;
            decimal? mileage = dto.QuantityLiters > 0 && distanceCovered > 0
                ? Math.Round(distanceCovered / dto.QuantityLiters, 2)
                : null;

            var totalCost = Math.Round(dto.QuantityLiters * dto.PricePerLiter, 2);

            var log = new FuelLog
            {
                OrganizationId = organizationId,
                VehicleId = vehicleId,
                FuelDate = dto.FuelDate ?? DateTime.UtcNow,
                FuelStation = LogisticsTenantHelper.TrimOrNull(dto.FuelStation),
                FuelType = string.IsNullOrWhiteSpace(dto.FuelType) ? vehicle.FuelType : dto.FuelType.Trim().ToUpperInvariant(),
                QuantityLiters = dto.QuantityLiters,
                PricePerLiter = dto.PricePerLiter,
                TotalCost = totalCost,
                PreviousOdometerKm = prevOdometer,
                OdometerKm = dto.OdometerKm,
                DistanceCoveredKm = distanceCovered,
                CalculatedMileageKmPerL = mileage,
                IsFullTank = dto.IsFullTank,
                ReceiptReference = LogisticsTenantHelper.TrimOrNull(dto.ReceiptReference),
                Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes),
                IsActive = true,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsFuelLogs.Add(log);

            if (dto.OdometerKm > vehicle.OdometerKm)
            {
                vehicle.OdometerKm = dto.OdometerKm;
                vehicle.UpdatedBy = actor;
                vehicle.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();

            var mapped = MapFuelLog(log);
            await _auditLogService.LogCreateAsync("FleetManagement", nameof(FuelLog), log.Id.ToString(),
                $"Added fuel log for {vehicle.RegistrationNumber} ({log.QuantityLiters}L, {distanceCovered} km)", mapped, user: user);
            return mapped;
        }

        public async Task<FuelLogDto> UpdateFuelLogAsync(int organizationId, int fuelLogId, string actor, CreateFuelLogDto dto, ClaimsPrincipal? user = null)
        {
            var log = await _context.LogisticsFuelLogs
                .FirstOrDefaultAsync(f => f.OrganizationId == organizationId && f.Id == fuelLogId && !f.IsDeleted)
                ?? throw new KeyNotFoundException("Fuel log not found.");

            log.FuelDate = dto.FuelDate ?? log.FuelDate;
            log.FuelStation = LogisticsTenantHelper.TrimOrNull(dto.FuelStation);
            log.FuelType = string.IsNullOrWhiteSpace(dto.FuelType) ? log.FuelType : dto.FuelType.Trim().ToUpperInvariant();
            log.QuantityLiters = dto.QuantityLiters;
            log.PricePerLiter = dto.PricePerLiter;
            log.TotalCost = Math.Round(dto.QuantityLiters * dto.PricePerLiter, 2);
            log.OdometerKm = dto.OdometerKm;
            log.DistanceCoveredKm = dto.OdometerKm > log.PreviousOdometerKm ? Math.Round(dto.OdometerKm - log.PreviousOdometerKm, 2) : 0m;
            log.CalculatedMileageKmPerL = dto.QuantityLiters > 0 && log.DistanceCoveredKm > 0
                ? Math.Round(log.DistanceCoveredKm / dto.QuantityLiters, 2)
                : null;
            log.IsFullTank = dto.IsFullTank;
            log.ReceiptReference = LogisticsTenantHelper.TrimOrNull(dto.ReceiptReference);
            log.Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes);
            log.UpdatedBy = actor;
            log.UpdatedAt = DateTime.UtcNow;

            var vehicle = await _context.LogisticsVehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == log.VehicleId && !v.IsDeleted);
            if (vehicle != null && dto.OdometerKm > vehicle.OdometerKm)
            {
                vehicle.OdometerKm = dto.OdometerKm;
                vehicle.UpdatedBy = actor;
                vehicle.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();

            var mapped = MapFuelLog(log);
            await _auditLogService.LogUpdateAsync("FleetManagement", nameof(FuelLog), log.Id.ToString(),
                $"Updated fuel log #{log.Id}", null, mapped, user: user);
            return mapped;
        }

        public async Task DeleteFuelLogAsync(int organizationId, int fuelLogId, string actor, ClaimsPrincipal? user = null)
        {
            var log = await _context.LogisticsFuelLogs
                .FirstOrDefaultAsync(f => f.OrganizationId == organizationId && f.Id == fuelLogId && !f.IsDeleted)
                ?? throw new KeyNotFoundException("Fuel log not found.");

            log.IsDeleted = true;
            log.IsActive = false;
            log.UpdatedBy = actor;
            log.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("FleetManagement", nameof(FuelLog), fuelLogId.ToString(),
                $"Deleted fuel log #{fuelLogId}", MapFuelLog(log), user: user);
        }

        private async Task ReconcileVehicleStatusAfterMaintenanceAsync(int organizationId, Vehicle vehicle, string actor)
        {
            var otherInProgress = await _context.LogisticsVehicleMaintenance
                .AnyAsync(m => m.OrganizationId == organizationId && m.VehicleId == vehicle.Id && !m.IsDeleted && m.Status == "IN_PROGRESS");

            if (otherInProgress)
            {
                vehicle.CurrentStatus = "UNDER_MAINTENANCE";
                return;
            }

            var hasBlockingInspection = await _context.LogisticsVehicleInspections
                .AnyAsync(i => i.OrganizationId == organizationId && i.VehicleId == vehicle.Id && !i.IsDeleted && i.BlocksDispatch && !i.BlockCleared);

            var settings = await _context.LogisticsSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.OrganizationId == organizationId);

            bool blockExpiredDocs = settings?.BlockDispatchOnExpiredVehicleDoc ?? true;
            var hasExpiredDoc = blockExpiredDocs && await _context.LogisticsVehicleDocuments
                .AnyAsync(d => d.OrganizationId == organizationId && d.VehicleId == vehicle.Id && !d.IsDeleted && d.IsMandatory
                               && d.ExpiryDate.HasValue && d.ExpiryDate.Value.Date < DateTime.UtcNow.Date);

            if (hasBlockingInspection || hasExpiredDoc)
            {
                vehicle.CurrentStatus = "BLOCKED";
                vehicle.StatusReason = hasBlockingInspection
                    ? "Blocked by failed vehicle inspection"
                    : "Blocked by expired mandatory vehicle document";
            }
            else if (vehicle.CurrentStatus == "UNDER_MAINTENANCE")
            {
                vehicle.CurrentStatus = vehicle.IsActive ? "AVAILABLE" : "INACTIVE";
                vehicle.StatusReason = null;
            }

            vehicle.UpdatedBy = actor;
            vehicle.UpdatedAt = DateTime.UtcNow;
        }

        private string GetWebRoot()
        {
            return string.IsNullOrWhiteSpace(_env.WebRootPath)
                ? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")
                : _env.WebRootPath;
        }

        private async Task EnsureVehicleExistsAsync(int organizationId, int vehicleId)
        {
            var exists = await _context.LogisticsVehicles
                .AnyAsync(v => v.OrganizationId == organizationId && v.Id == vehicleId && !v.IsDeleted);
            if (!exists) throw new KeyNotFoundException("Vehicle not found.");
        }

        private static VehicleDto MapVehicle(Vehicle v, Dictionary<int, string> vtNames, Dictionary<int, string> locNames) => new()
        {
            Id = v.Id,
            VehicleCode = v.VehicleCode,
            RegistrationNumber = v.RegistrationNumber,
            VehicleTypeId = v.VehicleTypeId,
            VehicleTypeName = v.VehicleTypeId.HasValue && vtNames.TryGetValue(v.VehicleTypeId.Value, out var vtn) ? vtn : null,
            Make = v.Make,
            Model = v.Model,
            ModelYear = v.ModelYear,
            VinChassisNumber = v.VinChassisNumber,
            EngineNumber = v.EngineNumber,
            FuelType = v.FuelType,
            OwnershipType = v.OwnershipType,
            OdometerKm = v.OdometerKm,
            CurrentStatus = v.CurrentStatus,
            StatusReason = v.StatusReason,
            HomeLocationId = v.HomeLocationId,
            HomeLocationName = v.HomeLocationId.HasValue && locNames.TryGetValue(v.HomeLocationId.Value, out var ln) ? ln : null,
            Notes = v.Notes,
            IsActive = v.IsActive
        };

        private static VehicleDocumentDto MapDocument(VehicleDocument d) => new()
        {
            Id = d.Id,
            VehicleId = d.VehicleId,
            DocumentType = d.DocumentType,
            DocumentNumber = d.DocumentNumber,
            IssuingAuthority = d.IssuingAuthority,
            IssueDate = d.IssueDate,
            ExpiryDate = d.ExpiryDate,
            IsMandatory = d.IsMandatory,
            FilePath = d.FilePath,
            OriginalFileName = d.OriginalFileName,
            VerificationStatus = d.VerificationStatus,
            VerifiedBy = d.VerifiedBy,
            VerifiedAt = d.VerifiedAt,
            RejectionReason = d.RejectionReason
        };

        private static VehicleMaintenanceDto MapMaintenance(VehicleMaintenance m, string? regNo) => new()
        {
            Id = m.Id,
            MaintenanceCode = m.MaintenanceCode,
            VehicleId = m.VehicleId,
            VehicleRegistrationNumber = regNo,
            MaintenanceType = m.MaintenanceType,
            ServiceProvider = m.ServiceProvider,
            Description = m.Description,
            ScheduledDate = m.ScheduledDate,
            StartDate = m.StartDate,
            CompletedDate = m.CompletedDate,
            OdometerAtServiceKm = m.OdometerAtServiceKm,
            EstimatedCost = m.EstimatedCost,
            ActualCost = m.ActualCost,
            NextServiceDueDate = m.NextServiceDueDate,
            NextServiceDueOdometerKm = m.NextServiceDueOdometerKm,
            Status = m.Status,
            Notes = m.Notes
        };

        private static FuelLogDto MapFuelLog(FuelLog f) => new()
        {
            Id = f.Id,
            VehicleId = f.VehicleId,
            FuelDate = f.FuelDate,
            FuelStation = f.FuelStation,
            FuelType = f.FuelType,
            QuantityLiters = f.QuantityLiters,
            PricePerLiter = f.PricePerLiter,
            TotalCost = f.TotalCost,
            PreviousOdometerKm = f.PreviousOdometerKm,
            OdometerKm = f.OdometerKm,
            DistanceCoveredKm = f.DistanceCoveredKm,
            CalculatedMileageKmPerL = f.CalculatedMileageKmPerL,
            IsFullTank = f.IsFullTank,
            ReceiptReference = f.ReceiptReference,
            Notes = f.Notes
        };
    }
}
