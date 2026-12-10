using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Helpers.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class ComplianceService : IComplianceService
    {
        private readonly AppDbContext _context;
        private readonly INumberSequenceService _sequenceService;
        private readonly IAuditLogService _auditLogService;

        public ComplianceService(
            AppDbContext context,
            INumberSequenceService sequenceService,
            IAuditLogService auditLogService)
        {
            _context = context;
            _sequenceService = sequenceService;
            _auditLogService = auditLogService;
        }

        public async Task<List<InspectionTemplateDto>> GetTemplatesAsync(int organizationId)
        {
            return await _context.LogisticsInspectionTemplates
                .AsNoTracking()
                .Where(t => t.OrganizationId == organizationId && !t.IsDeleted)
                .OrderBy(t => t.TemplateName)
                .Select(t => new InspectionTemplateDto
                {
                    Id = t.Id,
                    TemplateCode = t.TemplateCode,
                    TemplateName = t.TemplateName,
                    InspectionType = t.InspectionType,
                    VehicleTypeId = t.VehicleTypeId,
                    ChecklistItemsJson = t.ChecklistItemsJson,
                    IsActive = t.IsActive
                })
                .ToListAsync();
        }

        public async Task<InspectionTemplateDto> CreateTemplateAsync(int organizationId, string actor, SaveInspectionTemplateDto dto, ClaimsPrincipal? user = null)
        {
            var code = LogisticsTenantHelper.NormalizeCode(dto.TemplateCode);
            if (await _context.LogisticsInspectionTemplates.AnyAsync(t => t.OrganizationId == organizationId && !t.IsDeleted && t.TemplateCode == code))
                throw new InvalidOperationException($"Template code '{code}' already exists.");

            var entity = new InspectionChecklistTemplate
            {
                OrganizationId = organizationId,
                TemplateCode = code,
                TemplateName = dto.TemplateName.Trim(),
                InspectionType = string.IsNullOrWhiteSpace(dto.InspectionType) ? "PRE_DISPATCH" : dto.InspectionType.Trim().ToUpperInvariant(),
                VehicleTypeId = dto.VehicleTypeId,
                ChecklistItemsJson = string.IsNullOrWhiteSpace(dto.ChecklistItemsJson) ? "[]" : dto.ChecklistItemsJson.Trim(),
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsInspectionTemplates.Add(entity);
            await _context.SaveChangesAsync();

            var result = new InspectionTemplateDto
            {
                Id = entity.Id,
                TemplateCode = entity.TemplateCode,
                TemplateName = entity.TemplateName,
                InspectionType = entity.InspectionType,
                VehicleTypeId = entity.VehicleTypeId,
                ChecklistItemsJson = entity.ChecklistItemsJson,
                IsActive = entity.IsActive
            };
            await _auditLogService.LogCreateAsync("ComplianceAndSafety", nameof(InspectionChecklistTemplate), entity.Id.ToString(),
                $"Created inspection template {entity.TemplateCode}", result, user: user);
            return result;
        }

        public async Task<InspectionTemplateDto> UpdateTemplateAsync(int organizationId, int id, string actor, SaveInspectionTemplateDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsInspectionTemplates
                .FirstOrDefaultAsync(t => t.OrganizationId == organizationId && t.Id == id && !t.IsDeleted)
                ?? throw new KeyNotFoundException("Inspection template not found.");

            var code = LogisticsTenantHelper.NormalizeCode(dto.TemplateCode);
            if (await _context.LogisticsInspectionTemplates.AnyAsync(t => t.OrganizationId == organizationId && !t.IsDeleted && t.Id != id && t.TemplateCode == code))
                throw new InvalidOperationException($"Template code '{code}' already exists.");

            entity.TemplateCode = code;
            entity.TemplateName = dto.TemplateName.Trim();
            entity.InspectionType = string.IsNullOrWhiteSpace(dto.InspectionType) ? "PRE_DISPATCH" : dto.InspectionType.Trim().ToUpperInvariant();
            entity.VehicleTypeId = dto.VehicleTypeId;
            entity.ChecklistItemsJson = string.IsNullOrWhiteSpace(dto.ChecklistItemsJson) ? "[]" : dto.ChecklistItemsJson.Trim();
            entity.IsActive = dto.IsActive;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            var result = new InspectionTemplateDto
            {
                Id = entity.Id,
                TemplateCode = entity.TemplateCode,
                TemplateName = entity.TemplateName,
                InspectionType = entity.InspectionType,
                VehicleTypeId = entity.VehicleTypeId,
                ChecklistItemsJson = entity.ChecklistItemsJson,
                IsActive = entity.IsActive
            };
            await _auditLogService.LogUpdateAsync("ComplianceAndSafety", nameof(InspectionChecklistTemplate), entity.Id.ToString(),
                $"Updated inspection template {entity.TemplateCode}", null, result, user: user);
            return result;
        }

        public async Task DeleteTemplateAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsInspectionTemplates
                .FirstOrDefaultAsync(t => t.OrganizationId == organizationId && t.Id == id && !t.IsDeleted)
                ?? throw new KeyNotFoundException("Inspection template not found.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("ComplianceAndSafety", nameof(InspectionChecklistTemplate), entity.Id.ToString(),
                $"Deleted inspection template {entity.TemplateCode}", user: user);
        }

        public async Task<List<VehicleInspectionDto>> GetInspectionsAsync(int organizationId, int? vehicleId = null)
        {
            var q = _context.LogisticsVehicleInspections
                .AsNoTracking()
                .Where(i => i.OrganizationId == organizationId && !i.IsDeleted);
            if (vehicleId.HasValue) q = q.Where(i => i.VehicleId == vehicleId.Value);

            var list = await q.OrderByDescending(i => i.InspectionDate).ThenByDescending(i => i.Id).ToListAsync();
            var regs = await _context.LogisticsVehicles.AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted)
                .ToDictionaryAsync(v => v.Id, v => v.RegistrationNumber);

            return list.Select(i => MapInspection(i, regs.TryGetValue(i.VehicleId, out var r) ? r : null)).ToList();
        }

        public async Task<VehicleInspectionDto> CreateInspectionAsync(int organizationId, string actor, CreateVehicleInspectionDto dto, ClaimsPrincipal? user = null)
        {
            var vehicle = await _context.LogisticsVehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == dto.VehicleId && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle not found.");

            var code = await _sequenceService.GenerateNextCodeAsync(organizationId, "INSP", actor, "INSP-");
            var statusValue = NormalizeInspectionStatus(dto.OverallStatus ?? dto.OverallResult);
            var blocks = statusValue == "FAILED" && dto.BlocksDispatch;

            var entity = new VehicleInspection
            {
                OrganizationId = organizationId,
                InspectionCode = code,
                VehicleId = dto.VehicleId,
                TemplateId = dto.TemplateId,
                InspectorName = LogisticsTenantHelper.TrimOrNull(dto.InspectorName) ?? actor,
                InspectionDate = dto.InspectionDate ?? DateTime.UtcNow,
                OdometerKm = dto.OdometerKm ?? vehicle.OdometerKm,
                ChecklistResultsJson = LogisticsTenantHelper.TrimOrNull(dto.ChecklistResultsJson),
                OverallStatus = statusValue,
                BlocksDispatch = blocks,
                BlockCleared = !blocks,
                Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes),
                IsActive = true,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsVehicleInspections.Add(entity);

            if (blocks)
            {
                vehicle.CurrentStatus = "BLOCKED";
                vehicle.StatusReason = $"Failed inspection {code}";
                vehicle.UpdatedBy = actor;
                vehicle.UpdatedAt = DateTime.UtcNow;
            }
            else if (statusValue == "PASSED")
            {
                var priorBlocks = await _context.LogisticsVehicleInspections
                    .Where(i => i.OrganizationId == organizationId && !i.IsDeleted && i.VehicleId == vehicle.Id && i.BlocksDispatch && !i.BlockCleared)
                    .ToListAsync();
                foreach (var b in priorBlocks)
                {
                    b.BlockCleared = true;
                    b.BlockClearedBy = actor;
                    b.BlockClearedAt = DateTime.UtcNow;
                }
                if (vehicle.CurrentStatus == "BLOCKED")
                {
                    await RestoreVehicleIfNoBlockersAsync(organizationId, vehicle, actor);
                }
            }

            await _context.SaveChangesAsync();

            var mapped = MapInspection(entity, vehicle.RegistrationNumber);
            await _auditLogService.LogCreateAsync("ComplianceAndSafety", nameof(VehicleInspection), entity.Id.ToString(),
                $"Logged inspection {entity.InspectionCode} ({entity.OverallStatus}) for {vehicle.RegistrationNumber}", mapped, user: user);
            return mapped;
        }

        public async Task<VehicleInspectionDto> UpdateInspectionAsync(int organizationId, int id, string actor, CreateVehicleInspectionDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsVehicleInspections
                .FirstOrDefaultAsync(i => i.OrganizationId == organizationId && i.Id == id && !i.IsDeleted)
                ?? throw new KeyNotFoundException("Inspection record not found.");

            var vehicle = await _context.LogisticsVehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == entity.VehicleId && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle not found.");

            var statusValue = NormalizeInspectionStatus(dto.OverallStatus ?? dto.OverallResult ?? entity.OverallStatus);
            entity.TemplateId = dto.TemplateId;
            entity.InspectorName = LogisticsTenantHelper.TrimOrNull(dto.InspectorName) ?? entity.InspectorName;
            if (dto.InspectionDate.HasValue) entity.InspectionDate = dto.InspectionDate.Value;
            if (dto.OdometerKm.HasValue) entity.OdometerKm = dto.OdometerKm.Value;
            entity.ChecklistResultsJson = LogisticsTenantHelper.TrimOrNull(dto.ChecklistResultsJson);
            entity.OverallStatus = statusValue;
            entity.BlocksDispatch = statusValue == "FAILED" && dto.BlocksDispatch;
            entity.BlockCleared = !entity.BlocksDispatch;
            entity.Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes);
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            if (entity.BlocksDispatch)
            {
                vehicle.CurrentStatus = "BLOCKED";
                vehicle.StatusReason = $"Failed inspection {entity.InspectionCode}";
                vehicle.UpdatedBy = actor;
                vehicle.UpdatedAt = DateTime.UtcNow;
            }
            else if (vehicle.CurrentStatus == "BLOCKED")
            {
                await RestoreVehicleIfNoBlockersAsync(organizationId, vehicle, actor);
            }

            await _context.SaveChangesAsync();

            var mapped = MapInspection(entity, vehicle.RegistrationNumber);
            await _auditLogService.LogUpdateAsync("ComplianceAndSafety", nameof(VehicleInspection), entity.Id.ToString(),
                $"Updated inspection {entity.InspectionCode}", null, mapped, user: user);
            return mapped;
        }

        public async Task<VehicleInspectionDto> ClearInspectionBlockAsync(int organizationId, int inspectionId, string actor, string? notes = null, ClaimsPrincipal? user = null)
        {
            var inspection = await _context.LogisticsVehicleInspections
                .FirstOrDefaultAsync(i => i.OrganizationId == organizationId && i.Id == inspectionId && !i.IsDeleted)
                ?? throw new KeyNotFoundException("Inspection record not found.");

            inspection.BlockCleared = true;
            inspection.BlockClearedBy = actor;
            inspection.BlockClearedAt = DateTime.UtcNow;
            inspection.SignoffBy = actor;
            inspection.SignoffAt = DateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(notes)) inspection.SignoffNotes = notes.Trim();
            inspection.UpdatedBy = actor;
            inspection.UpdatedAt = DateTime.UtcNow;

            var vehicle = await _context.LogisticsVehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == inspection.VehicleId && !v.IsDeleted);

            await _context.SaveChangesAsync();

            if (vehicle != null && vehicle.CurrentStatus == "BLOCKED")
            {
                await RestoreVehicleIfNoBlockersAsync(organizationId, vehicle, actor);
                await _context.SaveChangesAsync();
            }

            var mapped = MapInspection(inspection, vehicle?.RegistrationNumber);
            await _auditLogService.LogActionAsync("SIGNOFF_INSPECTION", "ComplianceAndSafety", nameof(VehicleInspection),
                inspection.Id.ToString(), $"Signed off / cleared dispatch block on {inspection.InspectionCode}", newValues: mapped, user: user);
            return mapped;
        }

        public async Task DeleteInspectionAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var inspection = await _context.LogisticsVehicleInspections
                .FirstOrDefaultAsync(i => i.OrganizationId == organizationId && i.Id == id && !i.IsDeleted)
                ?? throw new KeyNotFoundException("Inspection record not found.");

            inspection.IsDeleted = true;
            inspection.IsActive = false;
            inspection.UpdatedBy = actor;
            inspection.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var vehicle = await _context.LogisticsVehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == inspection.VehicleId && !v.IsDeleted);
            if (vehicle != null && vehicle.CurrentStatus == "BLOCKED")
            {
                await RestoreVehicleIfNoBlockersAsync(organizationId, vehicle, actor);
                await _context.SaveChangesAsync();
            }

            await _auditLogService.LogDeleteAsync("ComplianceAndSafety", nameof(VehicleInspection), inspection.Id.ToString(),
                $"Deleted inspection {inspection.InspectionCode}", user: user);
        }

        public async Task<List<IncidentDto>> GetIncidentsAsync(int organizationId)
        {
            var list = await _context.LogisticsIncidents
                .AsNoTracking()
                .Where(i => i.OrganizationId == organizationId && !i.IsDeleted)
                .OrderByDescending(i => i.IncidentDate)
                .ToListAsync();

            var regs = await _context.LogisticsVehicles.AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted)
                .ToDictionaryAsync(v => v.Id, v => v.RegistrationNumber);
            var drvNames = await GetDriverNameMapAsync(organizationId);

            return list.Select(i => MapIncident(i,
                i.VehicleId.HasValue && regs.TryGetValue(i.VehicleId.Value, out var r) ? r : null,
                i.DriverProfileId.HasValue && drvNames.TryGetValue(i.DriverProfileId.Value, out var dn) ? dn : null)).ToList();
        }

        public async Task<IncidentDto> CreateIncidentAsync(int organizationId, string actor, SaveIncidentDto dto, ClaimsPrincipal? user = null)
        {
            var code = await _sequenceService.GenerateNextCodeAsync(organizationId, "INC", actor, "INC-");
            var entity = new LogisticsIncident
            {
                OrganizationId = organizationId,
                IncidentCode = code,
                VehicleId = dto.VehicleId,
                DriverProfileId = dto.DriverProfileId,
                TripReference = LogisticsTenantHelper.TrimOrNull(dto.TripReference),
                IncidentDate = dto.IncidentDate ?? DateTime.UtcNow,
                IncidentType = dto.IncidentType.Trim().ToUpperInvariant(),
                Severity = dto.Severity.Trim().ToUpperInvariant(),
                LocationDescription = LogisticsTenantHelper.TrimOrNull(dto.LocationDescription),
                Description = dto.Description.Trim(),
                Status = string.IsNullOrWhiteSpace(dto.Status) ? "OPEN" : dto.Status.Trim().ToUpperInvariant(),
                ResolutionNotes = LogisticsTenantHelper.TrimOrNull(dto.ResolutionNotes),
                IsActive = true,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsIncidents.Add(entity);
            await _context.SaveChangesAsync();

            var created = (await GetIncidentsAsync(organizationId)).First(x => x.Id == entity.Id);
            await _auditLogService.LogCreateAsync("ComplianceAndSafety", nameof(LogisticsIncident), entity.Id.ToString(),
                $"Reported incident {entity.IncidentCode}", created, user: user);
            return created;
        }

        public async Task<IncidentDto> UpdateIncidentAsync(int organizationId, int id, string actor, SaveIncidentDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsIncidents
                .FirstOrDefaultAsync(i => i.OrganizationId == organizationId && i.Id == id && !i.IsDeleted)
                ?? throw new KeyNotFoundException("Incident not found.");

            entity.VehicleId = dto.VehicleId;
            entity.DriverProfileId = dto.DriverProfileId;
            entity.TripReference = LogisticsTenantHelper.TrimOrNull(dto.TripReference);
            entity.IncidentType = dto.IncidentType.Trim().ToUpperInvariant();
            entity.Severity = dto.Severity.Trim().ToUpperInvariant();
            entity.LocationDescription = LogisticsTenantHelper.TrimOrNull(dto.LocationDescription);
            entity.Description = dto.Description.Trim();
            entity.Status = string.IsNullOrWhiteSpace(dto.Status) ? entity.Status : dto.Status.Trim().ToUpperInvariant();
            entity.ResolutionNotes = LogisticsTenantHelper.TrimOrNull(dto.ResolutionNotes);
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            var updated = (await GetIncidentsAsync(organizationId)).First(x => x.Id == entity.Id);
            await _auditLogService.LogUpdateAsync("ComplianceAndSafety", nameof(LogisticsIncident), entity.Id.ToString(),
                $"Updated incident {entity.IncidentCode}", null, updated, user: user);
            return updated;
        }

        public async Task<IncidentDto> UpdateIncidentStatusAsync(int organizationId, int id, string actor, string status, string? resolutionNotes = null, ClaimsPrincipal? user = null)
        {
            var normalized = status.Trim().ToUpperInvariant();
            if (normalized == "CLOSED")
            {
                return await CloseIncidentAsync(organizationId, id, actor, resolutionNotes, user);
            }

            var entity = await _context.LogisticsIncidents
                .FirstOrDefaultAsync(i => i.OrganizationId == organizationId && i.Id == id && !i.IsDeleted)
                ?? throw new KeyNotFoundException("Incident not found.");

            entity.Status = normalized;
            if (!string.IsNullOrWhiteSpace(resolutionNotes)) entity.ResolutionNotes = resolutionNotes.Trim();
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var updated = (await GetIncidentsAsync(organizationId)).First(x => x.Id == entity.Id);
            await _auditLogService.LogActionAsync("INCIDENT_STATUS", "ComplianceAndSafety", nameof(LogisticsIncident),
                entity.Id.ToString(), $"Incident {entity.IncidentCode} status set to {normalized}", newValues: updated, user: user);
            return updated;
        }

        public async Task<IncidentDto> CloseIncidentAsync(int organizationId, int id, string actor, string? resolutionNotes, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsIncidents
                .FirstOrDefaultAsync(i => i.OrganizationId == organizationId && i.Id == id && !i.IsDeleted)
                ?? throw new KeyNotFoundException("Incident not found.");

            entity.Status = "CLOSED";
            if (!string.IsNullOrWhiteSpace(resolutionNotes)) entity.ResolutionNotes = resolutionNotes.Trim();
            entity.ClosedBy = actor;
            entity.ClosedAt = DateTime.UtcNow;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var updated = (await GetIncidentsAsync(organizationId)).First(x => x.Id == entity.Id);
            await _auditLogService.LogActionAsync("CLOSE_INCIDENT", "ComplianceAndSafety", nameof(LogisticsIncident),
                entity.Id.ToString(), $"Closed incident {entity.IncidentCode}", newValues: updated, user: user);
            return updated;
        }

        public async Task DeleteIncidentAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsIncidents
                .FirstOrDefaultAsync(i => i.OrganizationId == organizationId && i.Id == id && !i.IsDeleted)
                ?? throw new KeyNotFoundException("Incident not found.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("ComplianceAndSafety", nameof(LogisticsIncident), entity.Id.ToString(),
                $"Deleted incident {entity.IncidentCode}", user: user);
        }

        public async Task<List<InsuranceClaimDto>> GetClaimsAsync(int organizationId)
        {
            var list = await _context.LogisticsInsuranceClaims
                .AsNoTracking()
                .Where(c => c.OrganizationId == organizationId && !c.IsDeleted)
                .OrderByDescending(c => c.ClaimDate)
                .ToListAsync();

            var regs = await _context.LogisticsVehicles.AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted)
                .ToDictionaryAsync(v => v.Id, v => v.RegistrationNumber);

            return list.Select(c => new InsuranceClaimDto
            {
                Id = c.Id,
                ClaimCode = c.ClaimCode,
                IncidentId = c.IncidentId,
                VehicleId = c.VehicleId,
                VehicleRegistrationNumber = regs.TryGetValue(c.VehicleId, out var r) ? r : null,
                PolicyNumber = c.PolicyNumber,
                InsurerName = c.InsurerName,
                ClaimDate = c.ClaimDate,
                ClaimAmount = c.ClaimAmount,
                ApprovedAmount = c.ApprovedAmount,
                Status = c.Status,
                ApprovedBy = c.ApprovedBy,
                ApprovedAt = c.ApprovedAt,
                Notes = c.Notes
            }).ToList();
        }

        public async Task<InsuranceClaimDto> CreateClaimAsync(int organizationId, string actor, SaveInsuranceClaimDto dto, ClaimsPrincipal? user = null)
        {
            var vehicleExists = await _context.LogisticsVehicles
                .AnyAsync(v => v.OrganizationId == organizationId && v.Id == dto.VehicleId && !v.IsDeleted);
            if (!vehicleExists) throw new KeyNotFoundException("Vehicle not found.");

            var code = await _sequenceService.GenerateNextCodeAsync(organizationId, "CLM", actor, "CLM-");
            var entity = new InsuranceClaim
            {
                OrganizationId = organizationId,
                ClaimCode = code,
                IncidentId = dto.IncidentId,
                VehicleId = dto.VehicleId,
                PolicyNumber = LogisticsTenantHelper.TrimOrNull(dto.PolicyNumber),
                InsurerName = LogisticsTenantHelper.TrimOrNull(dto.InsurerName),
                ClaimDate = dto.ClaimDate ?? DateTime.UtcNow,
                ClaimAmount = dto.ClaimAmount,
                ApprovedAmount = dto.ApprovedAmount,
                Status = string.IsNullOrWhiteSpace(dto.Status) ? "SUBMITTED" : dto.Status.Trim().ToUpperInvariant(),
                Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes),
                IsActive = true,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsInsuranceClaims.Add(entity);
            await _context.SaveChangesAsync();

            var created = (await GetClaimsAsync(organizationId)).First(c => c.Id == entity.Id);
            await _auditLogService.LogCreateAsync("ComplianceAndSafety", nameof(InsuranceClaim), entity.Id.ToString(),
                $"Submitted insurance claim {entity.ClaimCode}", created, user: user);
            return created;
        }

        public async Task<InsuranceClaimDto> UpdateClaimAsync(int organizationId, int id, string actor, SaveInsuranceClaimDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsInsuranceClaims
                .FirstOrDefaultAsync(c => c.OrganizationId == organizationId && c.Id == id && !c.IsDeleted)
                ?? throw new KeyNotFoundException("Insurance claim not found.");

            entity.IncidentId = dto.IncidentId;
            entity.VehicleId = dto.VehicleId;
            entity.PolicyNumber = LogisticsTenantHelper.TrimOrNull(dto.PolicyNumber);
            entity.InsurerName = LogisticsTenantHelper.TrimOrNull(dto.InsurerName);
            entity.ClaimAmount = dto.ClaimAmount;
            entity.ApprovedAmount = dto.ApprovedAmount;
            entity.Status = string.IsNullOrWhiteSpace(dto.Status) ? entity.Status : dto.Status.Trim().ToUpperInvariant();
            entity.Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes);
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            return (await GetClaimsAsync(organizationId)).First(c => c.Id == entity.Id);
        }

        public async Task<InsuranceClaimDto> UpdateClaimStatusAsync(int organizationId, int id, string actor, string status, string? notes = null, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsInsuranceClaims
                .FirstOrDefaultAsync(c => c.OrganizationId == organizationId && c.Id == id && !c.IsDeleted)
                ?? throw new KeyNotFoundException("Insurance claim not found.");

            var normalized = status.Trim().ToUpperInvariant();
            entity.Status = normalized;
            if (normalized == "APPROVED")
            {
                entity.ApprovedAmount ??= entity.ClaimAmount;
                entity.ApprovedBy = actor;
                entity.ApprovedAt = DateTime.UtcNow;
            }
            if (!string.IsNullOrWhiteSpace(notes)) entity.Notes = notes.Trim();
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var updated = (await GetClaimsAsync(organizationId)).First(c => c.Id == entity.Id);
            await _auditLogService.LogActionAsync("CLAIM_STATUS", "ComplianceAndSafety", nameof(InsuranceClaim),
                entity.Id.ToString(), $"Claim {entity.ClaimCode} status set to {normalized}", newValues: updated, user: user);
            return updated;
        }

        public async Task<InsuranceClaimDto> ApproveClaimAsync(int organizationId, int id, string actor, decimal? approvedAmount, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsInsuranceClaims
                .FirstOrDefaultAsync(c => c.OrganizationId == organizationId && c.Id == id && !c.IsDeleted)
                ?? throw new KeyNotFoundException("Insurance claim not found.");

            entity.Status = "APPROVED";
            entity.ApprovedAmount = approvedAmount ?? entity.ClaimAmount;
            entity.ApprovedBy = actor;
            entity.ApprovedAt = DateTime.UtcNow;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            var updated = (await GetClaimsAsync(organizationId)).First(c => c.Id == entity.Id);
            await _auditLogService.LogActionAsync("APPROVE_CLAIM", "ComplianceAndSafety", nameof(InsuranceClaim),
                entity.Id.ToString(), $"Approved insurance claim {entity.ClaimCode}", newValues: updated, user: user);
            return updated;
        }

        public async Task DeleteClaimAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsInsuranceClaims
                .FirstOrDefaultAsync(c => c.OrganizationId == organizationId && c.Id == id && !c.IsDeleted)
                ?? throw new KeyNotFoundException("Insurance claim not found.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("ComplianceAndSafety", nameof(InsuranceClaim), entity.Id.ToString(),
                $"Deleted insurance claim {entity.ClaimCode}", user: user);
        }

        public async Task<List<SafetyViolationDto>> GetViolationsAsync(int organizationId)
        {
            var list = await _context.LogisticsSafetyViolations
                .AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted)
                .OrderByDescending(v => v.ViolationDate)
                .ToListAsync();

            var regs = await _context.LogisticsVehicles.AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted)
                .ToDictionaryAsync(v => v.Id, v => v.RegistrationNumber);
            var drvNames = await GetDriverNameMapAsync(organizationId);

            return list.Select(v => new SafetyViolationDto
            {
                Id = v.Id,
                ViolationCode = v.ViolationCode,
                DriverProfileId = v.DriverProfileId,
                DriverName = v.DriverProfileId.HasValue && drvNames.TryGetValue(v.DriverProfileId.Value, out var dn) ? dn : null,
                VehicleId = v.VehicleId,
                VehicleRegistrationNumber = v.VehicleId.HasValue && regs.TryGetValue(v.VehicleId.Value, out var r) ? r : null,
                ViolationDate = v.ViolationDate,
                ViolationType = v.ViolationType,
                Severity = v.Severity,
                PenaltyAmount = v.PenaltyAmount,
                DemeritPoints = v.DemeritPoints,
                Description = v.Description,
                Status = v.Status,
                ClosedBy = v.ClosedBy,
                ClosedAt = v.ClosedAt
            }).ToList();
        }

        public async Task<SafetyViolationDto> CreateViolationAsync(int organizationId, string actor, SaveSafetyViolationDto dto, ClaimsPrincipal? user = null)
        {
            var code = await _sequenceService.GenerateNextCodeAsync(organizationId, "VIOL", actor, "VIOL-");
            var entity = new SafetyViolation
            {
                OrganizationId = organizationId,
                ViolationCode = code,
                DriverProfileId = dto.DriverProfileId,
                VehicleId = dto.VehicleId,
                ViolationDate = dto.ViolationDate ?? DateTime.UtcNow,
                ViolationType = dto.ViolationType.Trim().ToUpperInvariant(),
                Severity = dto.Severity.Trim().ToUpperInvariant(),
                PenaltyAmount = dto.PenaltyAmount,
                DemeritPoints = dto.DemeritPoints,
                Description = dto.Description.Trim(),
                Status = string.IsNullOrWhiteSpace(dto.Status) ? "OPEN" : dto.Status.Trim().ToUpperInvariant(),
                IsActive = true,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsSafetyViolations.Add(entity);
            await _context.SaveChangesAsync();

            var created = (await GetViolationsAsync(organizationId)).First(v => v.Id == entity.Id);
            await _auditLogService.LogCreateAsync("ComplianceAndSafety", nameof(SafetyViolation), entity.Id.ToString(),
                $"Recorded safety violation {entity.ViolationCode}", created, user: user);
            return created;
        }

        public async Task<SafetyViolationDto> UpdateViolationAsync(int organizationId, int id, string actor, SaveSafetyViolationDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsSafetyViolations
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == id && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Safety violation not found.");

            entity.DriverProfileId = dto.DriverProfileId;
            entity.VehicleId = dto.VehicleId;
            entity.ViolationType = dto.ViolationType.Trim().ToUpperInvariant();
            entity.Severity = dto.Severity.Trim().ToUpperInvariant();
            entity.PenaltyAmount = dto.PenaltyAmount;
            entity.DemeritPoints = dto.DemeritPoints;
            entity.Description = dto.Description.Trim();
            entity.Status = string.IsNullOrWhiteSpace(dto.Status) ? entity.Status : dto.Status.Trim().ToUpperInvariant();
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            return (await GetViolationsAsync(organizationId)).First(v => v.Id == entity.Id);
        }

        public async Task<SafetyViolationDto> UpdateViolationStatusAsync(int organizationId, int id, string actor, string status, ClaimsPrincipal? user = null)
        {
            var normalized = status.Trim().ToUpperInvariant();
            if (normalized == "CLOSED")
            {
                return await CloseViolationAsync(organizationId, id, actor, user);
            }

            var entity = await _context.LogisticsSafetyViolations
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == id && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Safety violation not found.");

            entity.Status = normalized;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var updated = (await GetViolationsAsync(organizationId)).First(v => v.Id == entity.Id);
            await _auditLogService.LogActionAsync("VIOLATION_STATUS", "ComplianceAndSafety", nameof(SafetyViolation),
                entity.Id.ToString(), $"Violation {entity.ViolationCode} status set to {normalized}", newValues: updated, user: user);
            return updated;
        }

        public async Task<SafetyViolationDto> CloseViolationAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsSafetyViolations
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == id && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Safety violation not found.");

            entity.Status = "CLOSED";
            entity.ClosedBy = actor;
            entity.ClosedAt = DateTime.UtcNow;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var updated = (await GetViolationsAsync(organizationId)).First(v => v.Id == entity.Id);
            await _auditLogService.LogActionAsync("CLOSE_VIOLATION", "ComplianceAndSafety", nameof(SafetyViolation),
                entity.Id.ToString(), $"Closed safety violation {entity.ViolationCode}", newValues: updated, user: user);
            return updated;
        }

        public async Task DeleteViolationAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsSafetyViolations
                .FirstOrDefaultAsync(v => v.OrganizationId == organizationId && v.Id == id && !v.IsDeleted)
                ?? throw new KeyNotFoundException("Safety violation not found.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("ComplianceAndSafety", nameof(SafetyViolation), entity.Id.ToString(),
                $"Deleted safety violation {entity.ViolationCode}", user: user);
        }

        private async Task RestoreVehicleIfNoBlockersAsync(int organizationId, Vehicle vehicle, string actor)
        {
            var otherOpenBlock = await _context.LogisticsVehicleInspections
                .AnyAsync(i => i.OrganizationId == organizationId && !i.IsDeleted && i.VehicleId == vehicle.Id && i.BlocksDispatch && !i.BlockCleared);

            if (otherOpenBlock) return;

            var settings = await _context.LogisticsSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.OrganizationId == organizationId);

            bool blockExpiredDocs = settings?.BlockDispatchOnExpiredVehicleDoc ?? true;
            var hasExpiredDoc = blockExpiredDocs && await _context.LogisticsVehicleDocuments
                .AnyAsync(d => d.OrganizationId == organizationId && d.VehicleId == vehicle.Id && !d.IsDeleted && d.IsMandatory
                               && d.ExpiryDate.HasValue && d.ExpiryDate.Value.Date < DateTime.UtcNow.Date);

            if (hasExpiredDoc)
            {
                vehicle.StatusReason = "Blocked by expired mandatory vehicle document";
                return;
            }

            var inProgressMaint = await _context.LogisticsVehicleMaintenance
                .AnyAsync(m => m.OrganizationId == organizationId && !m.IsDeleted && m.VehicleId == vehicle.Id && m.Status == "IN_PROGRESS");

            vehicle.CurrentStatus = inProgressMaint
                ? "UNDER_MAINTENANCE"
                : (vehicle.IsActive ? "AVAILABLE" : "INACTIVE");
            vehicle.StatusReason = null;
            vehicle.UpdatedBy = actor;
            vehicle.UpdatedAt = DateTime.UtcNow;
        }

        private static string NormalizeInspectionStatus(string? raw)
        {
            return (raw ?? "PASSED").Trim().ToUpperInvariant() switch
            {
                "FAIL" or "FAILED" => "FAILED",
                "PASS" or "PASSED" => "PASSED",
                "CONDITIONAL" => "CONDITIONAL",
                var other => other
            };
        }

        private async Task<Dictionary<int, string>> GetDriverNameMapAsync(int organizationId)
        {
            var profiles = await _context.LogisticsDriverProfiles.AsNoTracking()
                .Where(p => p.OrganizationId == organizationId && !p.IsDeleted)
                .Select(p => new { p.Id, p.EmployeeId, p.DriverCode })
                .ToListAsync();
            var empNames = await _context.Employees.AsNoTracking()
                .Where(e => e.OrganizationId == organizationId)
                .ToDictionaryAsync(e => e.Employee_Id, e => e.Name);
            return profiles.ToDictionary(p => p.Id, p => empNames.TryGetValue(p.EmployeeId, out var name) ? name : p.DriverCode);
        }

        private static VehicleInspectionDto MapInspection(VehicleInspection i, string? regNo) => new()
        {
            Id = i.Id,
            InspectionCode = i.InspectionCode,
            VehicleId = i.VehicleId,
            VehicleRegistrationNumber = regNo,
            TemplateId = i.TemplateId,
            InspectorName = i.InspectorName,
            InspectionDate = i.InspectionDate,
            OdometerKm = i.OdometerKm,
            ChecklistResultsJson = i.ChecklistResultsJson,
            OverallStatus = i.OverallStatus,
            BlocksDispatch = i.BlocksDispatch,
            BlockCleared = i.BlockCleared,
            BlockClearedBy = i.BlockClearedBy,
            BlockClearedAt = i.BlockClearedAt,
            SignoffBy = i.SignoffBy,
            SignoffAt = i.SignoffAt,
            SignoffNotes = i.SignoffNotes,
            Notes = i.Notes
        };

        private static IncidentDto MapIncident(LogisticsIncident i, string? regNo, string? driverName) => new()
        {
            Id = i.Id,
            IncidentCode = i.IncidentCode,
            VehicleId = i.VehicleId,
            VehicleRegistrationNumber = regNo,
            DriverProfileId = i.DriverProfileId,
            DriverName = driverName,
            TripReference = i.TripReference,
            IncidentDate = i.IncidentDate,
            IncidentType = i.IncidentType,
            Severity = i.Severity,
            LocationDescription = i.LocationDescription,
            Description = i.Description,
            Status = i.Status,
            ResolutionNotes = i.ResolutionNotes,
            ClosedBy = i.ClosedBy,
            ClosedAt = i.ClosedAt
        };
    }
}
