using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class LogisticsSettingsService : ILogisticsSettingsService
    {
        private readonly AppDbContext _context;
        private readonly IAuditLogService _auditLogService;

        public LogisticsSettingsService(AppDbContext context, IAuditLogService auditLogService)
        {
            _context = context;
            _auditLogService = auditLogService;
        }

        public async Task<LogisticsSettingsDto> GetSettingsAsync(int organizationId, string actor)
        {
            var settings = await _context.LogisticsSettings
                .FirstOrDefaultAsync(s => s.OrganizationId == organizationId);

            if (settings == null)
            {
                settings = new LogisticsSettings
                {
                    OrganizationId = organizationId,
                    CreatedBy = actor,
                    UpdatedBy = actor,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                _context.LogisticsSettings.Add(settings);
                await _context.SaveChangesAsync();
            }

            return MapToDto(settings);
        }

        public async Task<LogisticsSettingsDto> UpdateSettingsAsync(
            int organizationId,
            string actor,
            UpdateLogisticsSettingsDto dto,
            ClaimsPrincipal? user = null)
        {
            var settings = await _context.LogisticsSettings
                .FirstOrDefaultAsync(s => s.OrganizationId == organizationId);

            var isNew = settings == null;
            if (settings == null)
            {
                settings = new LogisticsSettings
                {
                    OrganizationId = organizationId,
                    CreatedBy = actor,
                    CreatedAt = DateTime.UtcNow
                };
                _context.LogisticsSettings.Add(settings);
            }

            var oldSnapshot = isNew ? null : MapToDto(settings);

            settings.BlockDispatchOnExpiredVehicleDoc = dto.BlockDispatchOnExpiredVehicleDoc;
            settings.BlockDispatchOnExpiredLicense = dto.BlockDispatchOnExpiredDriverLicence ?? dto.BlockDispatchOnExpiredLicense;
            settings.BlockDispatchOnFailedInspection = dto.BlockDispatchOnFailedInspection;
            settings.RequireActiveDutyLog = dto.RequireActiveDutyLog;
            settings.RequirePreDispatchInspection = dto.RequirePreDispatchInspection;
            settings.AllowRateOverride = dto.AllowRateOverride;
            settings.DocumentExpiryAlertDays = dto.ExpiryAlertDays1 ?? dto.DocumentExpiryAlertDays;
            settings.LicenseExpiryAlertDays = dto.LicenseExpiryAlertDays;
            settings.MaintenanceAlertDays = dto.ExpiryAlertDays2 ?? dto.MaintenanceAlertDays;
            settings.DefaultCurrency = dto.DefaultCurrency.Trim().ToUpperInvariant();
            settings.DefaultDistanceUnit = dto.DefaultDistanceUnit.Trim().ToUpperInvariant();
            settings.DefaultWeightUnit = dto.DefaultWeightUnit.Trim().ToUpperInvariant();
            settings.DefaultGeofenceRadiusMeters = dto.DefaultGeofenceRadiusMeters;
            settings.UpdatedBy = actor;
            settings.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            var newSnapshot = MapToDto(settings);
            if (isNew)
            {
                await _auditLogService.LogCreateAsync("LogisticsSettings", nameof(LogisticsSettings), settings.Id.ToString(),
                    "Initialized logistics settings", newSnapshot, user: user);
            }
            else
            {
                await _auditLogService.LogUpdateAsync("LogisticsSettings", nameof(LogisticsSettings), settings.Id.ToString(),
                    "Updated logistics settings", oldSnapshot, newSnapshot, user: user);
            }

            return newSnapshot;
        }

        private static LogisticsSettingsDto MapToDto(LogisticsSettings s) => new()
        {
            Id = s.Id,
            OrganizationId = s.OrganizationId,
            BlockDispatchOnExpiredVehicleDoc = s.BlockDispatchOnExpiredVehicleDoc,
            BlockDispatchOnExpiredLicense = s.BlockDispatchOnExpiredLicense,
            BlockDispatchOnFailedInspection = s.BlockDispatchOnFailedInspection,
            RequireActiveDutyLog = s.RequireActiveDutyLog,
            RequirePreDispatchInspection = s.RequirePreDispatchInspection,
            AllowRateOverride = s.AllowRateOverride,
            DocumentExpiryAlertDays = s.DocumentExpiryAlertDays,
            LicenseExpiryAlertDays = s.LicenseExpiryAlertDays,
            MaintenanceAlertDays = s.MaintenanceAlertDays,
            DefaultCurrency = s.DefaultCurrency,
            DefaultDistanceUnit = s.DefaultDistanceUnit,
            DefaultWeightUnit = s.DefaultWeightUnit,
            DefaultGeofenceRadiusMeters = s.DefaultGeofenceRadiusMeters,
            UpdatedAt = s.UpdatedAt
        };
    }
}
