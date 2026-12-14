using System.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Repositories.Logistics
{
    public partial class LogisticsDashboardRepository
    {
        private sealed record TripCounts(
            int Total, int CreatedToday, int Active, int InProgress,
            int Pending, int Completed, int Cancelled, int Delayed, int AwaitingDelivery);

        private sealed record DispatchCounts(
            int Total, int Pending, int DispatchedToday, int Active,
            int Completed, int Cancelled, int Delayed, int AwaitingAssignment);

        private sealed record DeliveryCounts(
            int TotalNonCancelled, int Pending, int InTransit, int DeliveredSuccessfully,
            int Delayed, int Failed, int OnTimeEligibleCount, int EligibleDeadlineCount,
            List<decimal> DelayMinutesSamples);

        public async Task<List<DashboardBranchPerformanceDto>> GetBranchPerformanceAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var nowUtc = DateTime.UtcNow;
            var branchMap = await LoadBranchesMapAsync(organizationId, ct);
            var locMap = await LoadLocationsMapAsync(organizationId, ct);

            var trips = await BuildTripsQuery(organizationId, effectiveBranchId, filter)
                .Select(t => new { t.Id, t.BranchId, t.TripStatus, t.ExpectedArrivalDate, t.ActualArrivalDate })
                .ToListAsync(ct);

            var shipments = await BuildShipmentsQuery(organizationId, effectiveBranchId, filter, applyDeliveryFilter: false)
                .Select(s => new { s.Id, s.BranchId, s.ShipmentStatus, s.DeliveryStatus, s.ExpectedDeliveryDate, s.ActualDeliveryDate })
                .ToListAsync(ct);

            var branchLocLookup = locMap.Values.ToDictionary(l => l.Id, l => l.BranchId);

            var vehicles = await _context.LogisticsVehicles.AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted)
                .Select(v => new { v.Id, v.HomeLocationId, v.CurrentStatus, v.IsActive })
                .ToListAsync(ct);

            var drivers = await _context.LogisticsDriverProfiles.AsNoTracking()
                .Where(d => d.OrganizationId == organizationId && !d.IsDeleted)
                .Select(d => new { d.Id, d.HomeLocationId, d.AvailabilityStatus, d.IsActive })
                .ToListAsync(ct);

            var branchIds = branchMap.Keys
                .Where(id => !effectiveBranchId.HasValue || id == effectiveBranchId.Value)
                .OrderBy(id => branchMap[id].Name)
                .Cast<int?>()
                .ToList();

            if (!effectiveBranchId.HasValue &&
                (trips.Any(t => !t.BranchId.HasValue) || shipments.Any(s => !s.BranchId.HasValue)))
            {
                branchIds.Add(null); // Unassigned branch bucket for transparency when admin views org-wide
            }

            var list = new List<DashboardBranchPerformanceDto>();
            foreach (var bid in branchIds)
            {
                var bTrips = trips.Where(t => t.BranchId == bid).ToList();
                var bShips = shipments.Where(s => s.BranchId == bid).ToList();
                var bVehs = vehicles.Where(v => v.HomeLocationId.HasValue &&
                                                branchLocLookup.TryGetValue(v.HomeLocationId.Value, out var vb) && vb == bid).ToList();
                var bDrvs = drivers.Where(d => d.HomeLocationId.HasValue &&
                                               branchLocLookup.TryGetValue(d.HomeLocationId.Value, out var db) && db == bid).ToList();

                var eligibleOnTime = bShips.Where(s => s.ShipmentStatus != "CANCELLED" &&
                                                       (CompletedDispatchStatuses.Contains(s.ShipmentStatus) || s.DeliveryStatus == "DELIVERED") &&
                                                       s.ExpectedDeliveryDate.HasValue && s.ActualDeliveryDate.HasValue).ToList();
                int onTime = eligibleOnTime.Count(s => s.ActualDeliveryDate!.Value <= s.ExpectedDeliveryDate!.Value);

                list.Add(new DashboardBranchPerformanceDto
                {
                    BranchId = bid,
                    BranchName = bid.HasValue && branchMap.TryGetValue(bid.Value, out var bInfo) ? bInfo.Name : "Unassigned",
                    TotalTrips = bTrips.Count,
                    ActiveTrips = bTrips.Count(t => ActiveTripStatuses.Contains(t.TripStatus)),
                    CompletedTrips = bTrips.Count(t => t.TripStatus == "COMPLETED"),
                    DelayedTrips = bTrips.Count(t => t.TripStatus == "DELAYED" ||
                                                     (t.TripStatus != "CANCELLED" && t.TripStatus != "COMPLETED" && t.ExpectedArrivalDate.HasValue && t.ExpectedArrivalDate.Value < nowUtc)),
                    TotalDispatches = bShips.Count,
                    PendingDispatches = bShips.Count(s => PendingDispatchStatuses.Contains(s.ShipmentStatus)),
                    DeliveredCount = bShips.Count(s => CompletedDispatchStatuses.Contains(s.ShipmentStatus) || s.DeliveryStatus == "DELIVERED"),
                    DelayedDeliveries = bShips.Count(s => s.DeliveryStatus == "DELAYED" ||
                                                          (s.ShipmentStatus != "CANCELLED" && !CompletedDispatchStatuses.Contains(s.ShipmentStatus) && s.ExpectedDeliveryDate.HasValue && s.ExpectedDeliveryDate.Value < nowUtc)),
                    OnTimeDeliveryPercentage = eligibleOnTime.Count > 0 ? Math.Round((decimal)onTime / eligibleOnTime.Count * 100m, 2) : null,
                    AvailableVehicles = bVehs.Count(v => v.IsActive && v.CurrentStatus == "AVAILABLE"),
                    TotalVehicles = bVehs.Count,
                    AvailableDrivers = bDrvs.Count(d => d.IsActive && (d.AvailabilityStatus == "AVAILABLE" || d.AvailabilityStatus == "ON_DUTY")),
                    TotalDrivers = bDrvs.Count
                });
            }

            return list;
        }

        public async Task<DashboardPagedResponseDto<DashboardActivityDto>> GetRecentActivitiesAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var branchMap = await LoadBranchesMapAsync(organizationId, ct);
            var events = new List<DashboardActivityDto>();

            // 1. Shipment status change history (authoritative dispatch/delivery events)
            var histRows = await (from h in _context.LogisticsShipmentStatusHistory.AsNoTracking()
                                  join s in _context.LogisticsShipments.AsNoTracking() on h.ShipmentId equals s.Id
                                  where h.OrganizationId == organizationId && s.OrganizationId == organizationId && !s.IsDeleted
                                  select new { h.ShipmentId, s.ShipmentNumber, s.BranchId, h.PreviousStatus, h.NewStatus, h.ChangedAt, h.ChangedBy, h.Remarks })
                .Where(x => !effectiveBranchId.HasValue || x.BranchId == effectiveBranchId.Value)
                .OrderByDescending(x => x.ChangedAt)
                .Take(40)
                .ToListAsync(ct);

            foreach (var h in histRows)
            {
                events.Add(new DashboardActivityDto
                {
                    EventType = h.NewStatus == "DELIVERED" || h.NewStatus == "COMPLETED" ? "DELIVERY_COMPLETED"
                              : h.NewStatus == "DISPATCHED" ? "VEHICLE_DISPATCHED"
                              : h.NewStatus == "CANCELLED" ? "DISPATCH_CANCELLED"
                              : "DISPATCH_STATUS_" + h.NewStatus,
                    ReferenceId = h.ShipmentId,
                    ReferenceNumber = h.ShipmentNumber,
                    Description = string.IsNullOrWhiteSpace(h.Remarks)
                        ? $"Shipment {h.ShipmentNumber} moved from {h.PreviousStatus ?? "N/A"} to {h.NewStatus}"
                        : h.Remarks,
                    EventDateTime = h.ChangedAt,
                    Actor = h.ChangedBy,
                    BranchId = h.BranchId,
                    BranchName = h.BranchId.HasValue ? (branchMap.TryGetValue(h.BranchId.Value, out var bn) ? bn.Name : null) : null,
                    Status = h.NewStatus
                });
            }

            // 2. Trip lifecycle events (created / started / completed)
            var tripRows = await BuildTripsQuery(organizationId, effectiveBranchId, filter)
                .OrderByDescending(t => t.UpdatedAt)
                .Take(40)
                .Select(t => new { t.Id, t.TripNumber, t.BranchId, t.TripStatus, t.CreatedAt, t.UpdatedAt, t.ActualStartDate, t.ActualArrivalDate, t.CreatedBy, t.UpdatedBy })
                .ToListAsync(ct);

            foreach (var t in tripRows)
            {
                DateTime evtTime = t.ActualArrivalDate ?? t.ActualStartDate ?? t.UpdatedAt;
                string evtType = t.TripStatus switch
                {
                    "COMPLETED" => "TRIP_COMPLETED",
                    "CANCELLED" => "TRIP_CANCELLED",
                    "DISPATCHED" => "TRIP_DISPATCHED",
                    "IN_TRANSIT" => "TRIP_STARTED",
                    "DELAYED" => "TRIP_DELAYED",
                    _ => "TRIP_CREATED"
                };

                events.Add(new DashboardActivityDto
                {
                    EventType = evtType,
                    ReferenceId = t.Id,
                    ReferenceNumber = t.TripNumber,
                    Description = $"Trip {t.TripNumber} is currently {t.TripStatus}",
                    EventDateTime = evtTime,
                    Actor = t.UpdatedBy ?? t.CreatedBy,
                    BranchId = t.BranchId,
                    BranchName = t.BranchId.HasValue && branchMap.TryGetValue(t.BranchId.Value, out var bn) ? bn.Name : null,
                    Status = t.TripStatus
                });
            }

            // 3. Logistics AuditLogs when admin/system has no branch restriction
            if (!effectiveBranchId.HasValue)
            {
                var auditRows = await _context.AuditLogs.AsNoTracking()
                    .Where(a => a.OrganizationId == organizationId && a.Module.StartsWith("Logistics"))
                    .OrderByDescending(a => a.CreatedAt)
                    .Take(30)
                    .Select(a => new { a.Id, a.Action, a.Module, a.EntityId, a.Description, a.UserName, a.UserId, a.CreatedAt })
                    .ToListAsync(ct);

                foreach (var a in auditRows)
                {
                    int.TryParse(a.EntityId, out var refId);
                    events.Add(new DashboardActivityDto
                    {
                        EventType = $"{a.Module}_{a.Action}".ToUpperInvariant(),
                        ReferenceId = refId,
                        ReferenceNumber = a.EntityId ?? a.Id.ToString(),
                        Description = a.Description ?? $"{a.Action} on {a.Module}",
                        EventDateTime = a.CreatedAt,
                        Actor = a.UserName ?? a.UserId,
                        Status = a.Action
                    });
                }
            }

            if (filter.FromDate.HasValue)
                events = events.Where(e => e.EventDateTime >= filter.FromDate.Value.Date).ToList();
            if (filter.ToDate.HasValue)
                events = events.Where(e => e.EventDateTime < filter.ToDate.Value.Date.AddDays(1)).ToList();
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                events = events.Where(e =>
                    e.ReferenceNumber.ToLower().Contains(term) ||
                    e.Description.ToLower().Contains(term) ||
                    e.EventType.ToLower().Contains(term)).ToList();
            }

            var ordered = events
                .OrderByDescending(e => e.EventDateTime)
                .ToList();

            var paged = ordered
                .Skip((filter.PageNumber - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .ToList();

            return BuildPagedResponse("Recent activities retrieved successfully", paged, ordered.Count, filter);
        }

        public async Task<DashboardPagedResponseDto<DashboardAlertDto>> GetOperationalAlertsAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var allAlerts = await BuildOperationalAlertsListAsync(organizationId, effectiveBranchId, filter, ct);

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                allAlerts = allAlerts.Where(a =>
                    a.ReferenceNumber.ToLower().Contains(term) ||
                    a.Description.ToLower().Contains(term) ||
                    a.AlertType.ToLower().Contains(term)).ToList();
            }

            var paged = allAlerts
                .Skip((filter.PageNumber - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .ToList();

            return BuildPagedResponse("Operational alerts retrieved successfully", paged, allAlerts.Count, filter);
        }

        public async Task<DashboardAlertSummaryDto> GetAlertSummaryAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var alerts = await BuildOperationalAlertsListAsync(organizationId, effectiveBranchId, filter, ct);

            return new DashboardAlertSummaryDto
            {
                TotalAlerts = alerts.Count,
                CriticalCount = alerts.Count(a => a.Severity == "CRITICAL"),
                HighCount = alerts.Count(a => a.Severity == "HIGH"),
                WarningCount = alerts.Count(a => a.Severity == "WARNING"),
                InfoCount = alerts.Count(a => a.Severity == "INFO"),
                DelayedTripsCount = alerts.Count(a => a.AlertType == "DELAYED_TRIP"),
                OverdueDeliveriesCount = alerts.Count(a => a.AlertType == "OVERDUE_DELIVERY"),
                PendingDispatchesCount = alerts.Count(a => a.AlertType == "PENDING_DISPATCH"),
                MaintenanceUnavailableCount = alerts.Count(a => a.AlertType == "VEHICLE_MAINTENANCE_UNAVAILABLE"),
                UnassignedActiveTripsCount = alerts.Count(a => a.AlertType == "UNASSIGNED_ACTIVE_TRIP"),
                DriverConflictsOrExpiryAlertsCount = alerts.Count(a => a.AlertType == "DRIVER_CONFLICT" || a.AlertType == "COMPLIANCE_EXPIRY")
            };
        }

        private async Task<List<DashboardAlertDto>> BuildOperationalAlertsListAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct)
        {
            var nowUtc = DateTime.UtcNow;
            var branchMap = await LoadBranchesMapAsync(organizationId, ct);
            var locMap = await LoadLocationsMapAsync(organizationId, ct);
            var branchLocIds = await GetBranchLocationIdsAsync(organizationId, effectiveBranchId, ct);
            var alerts = new List<DashboardAlertDto>();

            var activeTrips = await BuildTripsQuery(organizationId, effectiveBranchId, filter)
                .Where(t => ActiveTripStatuses.Contains(t.TripStatus))
                .Select(t => new { t.Id, t.TripNumber, t.BranchId, t.TripStatus, t.ExpectedArrivalDate, t.VehicleId, t.DriverProfileId, t.CreatedAt, t.DelayReason })
                .ToListAsync(ct);

            foreach (var t in activeTrips)
            {
                string? bName = t.BranchId.HasValue && branchMap.TryGetValue(t.BranchId.Value, out var bn) ? bn.Name : null;

                if (t.TripStatus == "DELAYED" || (t.ExpectedArrivalDate.HasValue && t.ExpectedArrivalDate.Value < nowUtc))
                {
                    alerts.Add(new DashboardAlertDto
                    {
                        AlertType = "DELAYED_TRIP",
                        Severity = "HIGH",
                        ReferenceId = t.Id,
                        ReferenceNumber = t.TripNumber,
                        Description = string.IsNullOrWhiteSpace(t.DelayReason)
                            ? $"Trip {t.TripNumber} is delayed (status: {t.TripStatus})."
                            : $"Trip {t.TripNumber} delayed: {t.DelayReason}",
                        CreatedDateTime = t.ExpectedArrivalDate ?? t.CreatedAt,
                        BranchId = t.BranchId,
                        BranchName = bName,
                        RecommendedAction = "Review trip route ETA and notify customer/branch operations."
                    });
                }

                if (!t.VehicleId.HasValue || !t.DriverProfileId.HasValue)
                {
                    alerts.Add(new DashboardAlertDto
                    {
                        AlertType = "UNASSIGNED_ACTIVE_TRIP",
                        Severity = "CRITICAL",
                        ReferenceId = t.Id,
                        ReferenceNumber = t.TripNumber,
                        Description = $"Active trip {t.TripNumber} is missing {(!t.VehicleId.HasValue && !t.DriverProfileId.HasValue ? "vehicle and driver" : !t.VehicleId.HasValue ? "vehicle" : "driver")} assignment.",
                        CreatedDateTime = t.CreatedAt,
                        BranchId = t.BranchId,
                        BranchName = bName,
                        RecommendedAction = "Assign an eligible vehicle and driver before dispatch."
                    });
                }
            }

            // Overdue deliveries & pending dispatches
            var openShipments = await BuildShipmentsQuery(organizationId, effectiveBranchId, filter, applyDeliveryFilter: false)
                .Where(s => s.ShipmentStatus != "CANCELLED" && !CompletedDispatchStatuses.Contains(s.ShipmentStatus))
                .Select(s => new { s.Id, s.ShipmentNumber, s.BranchId, s.ShipmentStatus, s.DeliveryStatus, s.ExpectedDeliveryDate, s.LastStatusUpdatedAt })
                .ToListAsync(ct);

            foreach (var s in openShipments)
            {
                string? bName = s.BranchId.HasValue && branchMap.TryGetValue(s.BranchId.Value, out var bn) ? bn.Name : null;
                if (s.DeliveryStatus == "DELAYED" || (s.ExpectedDeliveryDate.HasValue && s.ExpectedDeliveryDate.Value < nowUtc))
                {
                    alerts.Add(new DashboardAlertDto
                    {
                        AlertType = "OVERDUE_DELIVERY",
                        Severity = "CRITICAL",
                        ReferenceId = s.Id,
                        ReferenceNumber = s.ShipmentNumber,
                        Description = $"Shipment {s.ShipmentNumber} exceeded expected delivery date ({s.ExpectedDeliveryDate:yyyy-MM-dd HH:mm}).",
                        CreatedDateTime = s.ExpectedDeliveryDate ?? s.LastStatusUpdatedAt,
                        BranchId = s.BranchId,
                        BranchName = bName,
                        RecommendedAction = "Escalate delivery completion or update delay reason."
                    });
                }
                else if (PendingDispatchStatuses.Contains(s.ShipmentStatus))
                {
                    alerts.Add(new DashboardAlertDto
                    {
                        AlertType = "PENDING_DISPATCH",
                        Severity = "WARNING",
                        ReferenceId = s.Id,
                        ReferenceNumber = s.ShipmentNumber,
                        Description = $"Shipment {s.ShipmentNumber} is awaiting dispatch ({s.ShipmentStatus}).",
                        CreatedDateTime = s.LastStatusUpdatedAt,
                        BranchId = s.BranchId,
                        BranchName = bName,
                        RecommendedAction = "Allocate trip, vehicle, and driver to dispatch shipment."
                    });
                }
            }

            // Vehicles unavailable due to maintenance or blocked
            var maintVehs = await _context.LogisticsVehicles.AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted &&
                            (v.CurrentStatus == "UNDER_MAINTENANCE" || v.CurrentStatus == "BLOCKED"))
                .Select(v => new { v.Id, v.RegistrationNumber, v.CurrentStatus, v.StatusReason, v.HomeLocationId, v.UpdatedAt })
                .ToListAsync(ct);

            foreach (var v in maintVehs)
            {
                if (effectiveBranchId.HasValue && (!v.HomeLocationId.HasValue || !branchLocIds.Contains(v.HomeLocationId.Value)))
                    continue;
                int? bId = v.HomeLocationId.HasValue && locMap.TryGetValue(v.HomeLocationId.Value, out var loc) ? loc.BranchId : null;
                alerts.Add(new DashboardAlertDto
                {
                    AlertType = "VEHICLE_MAINTENANCE_UNAVAILABLE",
                    Severity = v.CurrentStatus == "BLOCKED" ? "HIGH" : "WARNING",
                    ReferenceId = v.Id,
                    ReferenceNumber = v.RegistrationNumber,
                    Description = $"Vehicle {v.RegistrationNumber} is unavailable ({v.CurrentStatus}). {v.StatusReason}".Trim(),
                    CreatedDateTime = v.UpdatedAt,
                    BranchId = bId,
                    BranchName = bId.HasValue && branchMap.TryGetValue(bId.Value, out var bn) ? bn.Name : null,
                    RecommendedAction = "Complete maintenance or clear compliance block before assigning trips."
                });
            }

            // Driver availability conflict: driver flagged OFF_DUTY / SUSPENDED while assigned to an active trip
            var conflictedDrivers = (from t in activeTrips
                                     where t.DriverProfileId.HasValue
                                     select t).ToList();
            if (conflictedDrivers.Count > 0)
            {
                var drvIds = conflictedDrivers.Select(t => t.DriverProfileId!.Value).Distinct().ToList();
                var unavailDrivers = await _context.LogisticsDriverProfiles.AsNoTracking()
                    .Where(d => d.OrganizationId == organizationId && !d.IsDeleted && drvIds.Contains(d.Id) &&
                                (!d.IsActive || d.AvailabilityStatus == "OFF_DUTY" || d.AvailabilityStatus == "SUSPENDED"))
                    .Select(d => new { d.Id, d.DriverCode, d.AvailabilityStatus, d.UpdatedAt })
                    .ToDictionaryAsync(d => d.Id, ct);

                foreach (var t in conflictedDrivers)
                {
                    if (unavailDrivers.TryGetValue(t.DriverProfileId!.Value, out var drv))
                    {
                        alerts.Add(new DashboardAlertDto
                        {
                            AlertType = "DRIVER_CONFLICT",
                            Severity = "CRITICAL",
                            ReferenceId = t.Id,
                            ReferenceNumber = t.TripNumber,
                            Description = $"Trip {t.TripNumber} has driver {drv.DriverCode} whose availability status is {drv.AvailabilityStatus}.",
                            CreatedDateTime = drv.UpdatedAt,
                            BranchId = t.BranchId,
                            BranchName = t.BranchId.HasValue && branchMap.TryGetValue(t.BranchId.Value, out var bn) ? bn.Name : null,
                            RecommendedAction = "Reassign an available driver to prevent dispatch disruption."
                        });
                    }
                }
            }

            // Existing compliance expiry alerts (unacknowledged)
            var expiryAlerts = await LoadExpiryAlertsAsync(organizationId, ct);
            foreach (var ea in expiryAlerts)
            {
                alerts.Add(new DashboardAlertDto
                {
                    AlertType = "COMPLIANCE_EXPIRY",
                    Severity = ea.AlertLevel == "EXPIRED" ? "CRITICAL" : "HIGH",
                    ReferenceId = ea.EntityId,
                    ReferenceNumber = $"{ea.EntityType}-{ea.EntityId}",
                    Description = $"{ea.Title} (Due: {ea.DueDate:yyyy-MM-dd}, {ea.DaysRemaining} days)",
                    CreatedDateTime = ea.CreatedAt,
                    RecommendedAction = "Renew and verify compliance document before next dispatch."
                });
            }

            static int SeverityRank(string s) => s switch { "CRITICAL" => 0, "HIGH" => 1, "WARNING" => 2, _ => 3 };

            return alerts
                .OrderBy(a => SeverityRank(a.Severity))
                .ThenByDescending(a => a.CreatedDateTime)
                .ToList();
        }
    }
}
