using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class LogisticsExpiryAlertService : ILogisticsExpiryAlertService
    {
        private readonly AppDbContext _context;
        private readonly IAdminNotificationService _adminNotificationService;
        private readonly IUserNotificationService _userNotificationService;
        private readonly IAuditLogService _auditLogService;

        public LogisticsExpiryAlertService(
            AppDbContext context,
            IAdminNotificationService adminNotificationService,
            IUserNotificationService userNotificationService,
            IAuditLogService auditLogService)
        {
            _context = context;
            _adminNotificationService = adminNotificationService;
            _userNotificationService = userNotificationService;
            _auditLogService = auditLogService;
        }

        public async Task<List<ExpiryAlertDto>> GetAlertsAsync(int organizationId, string? entityType = null, bool unacknowledgedOnly = false)
        {
            var q = _context.LogisticsExpiryAlerts
                .AsNoTracking()
                .Where(a => a.OrganizationId == organizationId);

            if (!string.IsNullOrWhiteSpace(entityType))
            {
                var et = entityType.Trim().ToUpperInvariant();
                if (et == "VEHICLE")
                {
                    q = q.Where(a => a.EntityType == "VEHICLE_DOC" || a.EntityType == "VEHICLE_MAINTENANCE");
                }
                else if (et == "DRIVER")
                {
                    q = q.Where(a => a.EntityType == "DRIVER_LICENCE");
                }
                else
                {
                    q = q.Where(a => a.EntityType == et);
                }
            }

            if (unacknowledgedOnly)
            {
                q = q.Where(a => !a.IsAcknowledged);
            }

            return await q
                .OrderBy(a => a.DaysRemaining)
                .ThenByDescending(a => a.NotifiedAt)
                .Select(a => MapAlert(a))
                .ToListAsync();
        }

        public async Task<int> ScanOrganizationAlertsAsync(int organizationId, string actor = "system", CancellationToken cancellationToken = default)
        {
            var settings = await _context.LogisticsSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.OrganizationId == organizationId, cancellationToken);

            int docWindow = settings?.DocumentExpiryAlertDays ?? 30;
            int licWindow = settings?.LicenseExpiryAlertDays ?? 30;
            int maintWindow = settings?.MaintenanceAlertDays ?? 15;
            var today = DateTime.UtcNow.Date;
            var createdCount = 0;

            var vehicles = await _context.LogisticsVehicles
                .AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted)
                .ToDictionaryAsync(v => v.Id, v => v.RegistrationNumber, cancellationToken);

            var docs = await _context.LogisticsVehicleDocuments
                .AsNoTracking()
                .Where(d => d.OrganizationId == organizationId && !d.IsDeleted && d.ExpiryDate != null)
                .ToListAsync(cancellationToken);

            foreach (var doc in docs)
            {
                var dueDate = doc.ExpiryDate!.Value.Date;
                var days = (dueDate - today).Days;
                var level = ResolveAlertLevel(days, docWindow);
                if (level == null) continue;

                vehicles.TryGetValue(doc.VehicleId, out var regNo);
                var title = $"Vehicle {regNo ?? doc.VehicleId.ToString()} - {doc.DocumentType} ({level})";
                if (await CreateAlertIfNewAsync(organizationId, "VEHICLE_DOC", doc.Id, doc.VehicleId, null, title, dueDate, days, level, actor, null, cancellationToken))
                {
                    createdCount++;
                }
            }

            var drivers = await _context.LogisticsDriverProfiles
                .AsNoTracking()
                .Where(d => d.OrganizationId == organizationId && !d.IsDeleted)
                .ToDictionaryAsync(d => d.Id, cancellationToken);

            var licences = await _context.LogisticsDriverLicences
                .AsNoTracking()
                .Where(l => l.OrganizationId == organizationId && !l.IsDeleted)
                .ToListAsync(cancellationToken);

            foreach (var lic in licences)
            {
                var dueDate = lic.ExpiryDate.Date;
                var days = (dueDate - today).Days;
                var level = ResolveAlertLevel(days, licWindow);
                if (level == null) continue;

                drivers.TryGetValue(lic.DriverProfileId, out var driverProfile);
                var title = $"Driver {driverProfile?.DriverCode ?? lic.DriverProfileId.ToString()} - Licence {lic.LicenceNumber} ({level})";
                if (await CreateAlertIfNewAsync(organizationId, "DRIVER_LICENCE", lic.Id, null, lic.DriverProfileId, title, dueDate, days, level, actor, driverProfile?.EmployeeId, cancellationToken))
                {
                    createdCount++;
                }
            }

            var maintenanceList = await _context.LogisticsVehicleMaintenance
                .AsNoTracking()
                .Where(m => m.OrganizationId == organizationId
                            && !m.IsDeleted
                            && m.Status != "COMPLETED"
                            && m.Status != "CANCELLED"
                            && m.NextServiceDueDate != null)
                .ToListAsync(cancellationToken);

            foreach (var maint in maintenanceList)
            {
                var dueDate = maint.NextServiceDueDate!.Value.Date;
                var days = (dueDate - today).Days;
                var level = ResolveAlertLevel(days, maintWindow);
                if (level == null) continue;

                vehicles.TryGetValue(maint.VehicleId, out var regNo);
                var title = $"Vehicle {regNo ?? maint.VehicleId.ToString()} - Service Due ({level})";
                if (await CreateAlertIfNewAsync(organizationId, "VEHICLE_MAINTENANCE", maint.Id, maint.VehicleId, null, title, dueDate, days, level, actor, null, cancellationToken))
                {
                    createdCount++;
                }
            }

            if (createdCount > 0)
            {
                await _context.SaveChangesAsync(cancellationToken);
            }

            return createdCount;
        }

        public async Task<ExpiryAlertDto> AcknowledgeAlertAsync(int organizationId, int alertId, string actor, ClaimsPrincipal? user = null)
        {
            var alert = await _context.LogisticsExpiryAlerts
                .FirstOrDefaultAsync(a => a.OrganizationId == organizationId && a.Id == alertId)
                ?? throw new KeyNotFoundException("Expiry alert not found.");

            alert.IsAcknowledged = true;
            alert.AcknowledgedBy = actor;
            alert.AcknowledgedAt = DateTime.UtcNow;
            alert.UpdatedBy = actor;
            alert.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var dto = MapAlert(alert);
            await _auditLogService.LogActionAsync("RESOLVE_ALERT", "ComplianceAndSafety", nameof(LogisticsExpiryAlert),
                alert.Id.ToString(), $"Resolved expiry alert: {alert.Title}", newValues: dto, user: user);
            return dto;
        }

        private async Task<bool> CreateAlertIfNewAsync(
            int organizationId,
            string entityType,
            int entityId,
            int? vehicleId,
            int? driverProfileId,
            string title,
            DateTime dueDate,
            int daysRemaining,
            string alertLevel,
            string actor,
            string? notifyEmployeeId,
            CancellationToken cancellationToken)
        {
            var exists = await _context.LogisticsExpiryAlerts.AnyAsync(a =>
                a.OrganizationId == organizationId &&
                a.EntityType == entityType &&
                a.EntityId == entityId &&
                a.AlertLevel == alertLevel &&
                a.DueDate.Date == dueDate.Date,
                cancellationToken);

            if (exists) return false;

            var alert = new LogisticsExpiryAlert
            {
                OrganizationId = organizationId,
                EntityType = entityType,
                EntityId = entityId,
                VehicleId = vehicleId,
                DriverProfileId = driverProfileId,
                Title = title,
                DueDate = dueDate,
                DaysRemaining = daysRemaining,
                AlertLevel = alertLevel,
                IsAcknowledged = false,
                NotifiedAt = DateTime.UtcNow,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsExpiryAlerts.Add(alert);

            var msg = daysRemaining < 0
                ? $"{title} expired on {dueDate:yyyy-MM-dd}."
                : $"{title} is due on {dueDate:yyyy-MM-dd} ({daysRemaining} day(s) remaining).";

            try
            {
                await _adminNotificationService.CreateNotification("Logistics Compliance Expiry Alert", msg, organizationId);
                if (!string.IsNullOrWhiteSpace(notifyEmployeeId))
                {
                    await _userNotificationService.CreateNotification(new UserNotificationDto
                    {
                        Employee_Id = notifyEmployeeId,
                        Title = "Driver Licence Expiry Alert",
                        Message = msg
                    });
                }
            }
            catch
            {
                // Keep expiry alert persistence resilient if notification dispatch encounters transient issues
            }

            return true;
        }

        private static string? ResolveAlertLevel(int daysRemaining, int configuredMaxWindow)
        {
            if (daysRemaining < 0) return "EXPIRED";
            if (daysRemaining > Math.Max(configuredMaxWindow, 30)) return null;
            if (daysRemaining <= 7) return "D7";
            if (daysRemaining <= 15) return "D15";
            if (daysRemaining <= Math.Max(configuredMaxWindow, 30)) return "D30";
            return null;
        }

        private static ExpiryAlertDto MapAlert(LogisticsExpiryAlert a) => new()
        {
            Id = a.Id,
            EntityType = a.EntityType,
            EntityId = a.EntityId,
            VehicleId = a.VehicleId,
            DriverProfileId = a.DriverProfileId,
            Title = a.Title,
            DueDate = a.DueDate,
            DaysRemaining = a.DaysRemaining,
            AlertLevel = a.AlertLevel,
            IsAcknowledged = a.IsAcknowledged,
            AcknowledgedBy = a.AcknowledgedBy,
            AcknowledgedAt = a.AcknowledgedAt,
            NotifiedAt = a.NotifiedAt
        };
    }
}
