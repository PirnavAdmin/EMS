using System.Collections.Concurrent;
using System.Data;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Repositories.Logistics
{
    public partial class LogisticsDashboardRepository : ILogisticsDashboardRepository
    {
        private static readonly string[] ActiveTripStatuses = { "PLANNED", "DISPATCHED", "IN_TRANSIT", "DELAYED" };
        private static readonly string[] InProgressTripStatuses = { "DISPATCHED", "IN_TRANSIT", "DELAYED" };
        private static readonly string[] PendingDispatchStatuses = { "PENDING", "BOOKED", "ASSIGNED" };
        private static readonly string[] ActiveDispatchStatuses = { "DISPATCHED", "IN_TRANSIT", "OUT_FOR_DELIVERY" };
        private static readonly string[] CompletedDispatchStatuses = { "DELIVERED", "COMPLETED" };
        private static readonly string[] FailedDeliveryOutcomes = { "FAILED", "REJECTED" };

        private sealed record DashboardSchemaCompatibility(
            bool VehicleTypeUsesTypeName,
            bool AssignmentUsesLegacyColumns,
            bool ExpiryAlertUsesLegacyColumns);

        private sealed record ActiveAssignmentRow(int DriverProfileId, int VehicleId);
        private sealed record ExpiryAlertRow(
            int Id, string EntityType, int EntityId, int? VehicleId, int? DriverProfileId,
            string Title, DateTime DueDate, int DaysRemaining, string AlertLevel, DateTime CreatedAt);

        private sealed record BranchLookupRow(int Id, string Name, string? Code);
        private sealed record LocationLookupRow(int Id, string Name, int? BranchId);

        private static readonly ConcurrentDictionary<string, DashboardSchemaCompatibility> SchemaCache = new();

        private readonly AppDbContext _context;

        public LogisticsDashboardRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<LogisticsDashboardResponseDto> GetMainDashboardAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var kpis = await GetAllKpisAsync(organizationId, effectiveBranchId, filter, ct);

            var alertFilter = ClonePagedFilter(filter, 1, 15);
            var alertsPaged = await GetOperationalAlertsAsync(organizationId, effectiveBranchId, alertFilter, ct);
            var alertSummary = await GetAlertSummaryAsync(organizationId, effectiveBranchId, filter, ct);

            var activityFilter = ClonePagedFilter(filter, 1, 15);
            var activitiesPaged = await GetRecentActivitiesAsync(organizationId, effectiveBranchId, activityFilter, ct);

            return new LogisticsDashboardResponseDto
            {
                Overview = new DashboardOverviewDto
                {
                    TotalActiveOperations = (int)(kpis.Trips.ActiveTrips.Value ?? 0) + (int)(kpis.Dispatches.ActiveDispatches.Value ?? 0),
                    OpenOperationalAlerts = alertSummary.TotalAlerts,
                    TripsCreatedToday = (int)(kpis.Trips.TripsCreatedToday.Value ?? 0),
                    DispatchedToday = (int)(kpis.Dispatches.DispatchedToday.Value ?? 0),
                    VehiclesAvailable = (int)(kpis.Fleet.AvailableVehicles.Value ?? 0),
                    DriversAvailable = (int)(kpis.Drivers.AvailableDrivers.Value ?? 0),
                    RefreshMode = "POLLING",
                    RecommendedRefreshSeconds = 60
                },
                TripMetrics = kpis.Trips,
                DispatchMetrics = kpis.Dispatches,
                FleetMetrics = kpis.Fleet,
                DriverMetrics = kpis.Drivers,
                DeliveryMetrics = kpis.Deliveries,
                PerformanceMetrics = kpis.Performance,
                RecentActivities = activitiesPaged.Data,
                OperationalAlerts = alertsPaged.Data,
                AlertSummary = alertSummary,
                AppliedFilters = kpis.AppliedFilters,
                GeneratedAt = DateTime.UtcNow
            };
        }

        public async Task<DashboardAllKpisDto> GetAllKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var trips = await GetTripKpisAsync(organizationId, effectiveBranchId, filter, ct);
            var dispatches = await GetDispatchKpisAsync(organizationId, effectiveBranchId, filter, ct);
            var fleet = await GetFleetKpisAsync(organizationId, effectiveBranchId, filter, ct);
            var drivers = await GetDriverKpisAsync(organizationId, effectiveBranchId, filter, ct);
            var deliveries = await GetDeliveryKpisAsync(organizationId, effectiveBranchId, filter, ct);
            var performance = await GetPerformanceKpisAsync(organizationId, effectiveBranchId, filter, ct);

            return new DashboardAllKpisDto
            {
                Trips = trips,
                Dispatches = dispatches,
                Fleet = fleet,
                Drivers = drivers,
                Deliveries = deliveries,
                Performance = performance,
                AppliedFilters = BuildAppliedFilters(organizationId, effectiveBranchId, filter),
                GeneratedAt = DateTime.UtcNow
            };
        }

        public async Task<TripKpiSummaryDto> GetTripKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var nowUtc = DateTime.UtcNow;
            var todayStart = nowUtc.Date;
            var tomorrowStart = todayStart.AddDays(1);

            var current = await ComputeTripCountsAsync(organizationId, effectiveBranchId, filter, todayStart, tomorrowStart, nowUtc, ct);

            TripCounts? prev = null;
            if (TryGetPreviousPeriod(filter, out var prevFrom, out var prevTo))
            {
                var prevFilter = CloneDateRange(filter, prevFrom, prevTo);
                bool hasHist = await BuildTripsQuery(organizationId, effectiveBranchId, prevFilter).AnyAsync(ct);
                if (hasHist)
                {
                    prev = await ComputeTripCountsAsync(organizationId, effectiveBranchId, prevFilter, todayStart, tomorrowStart, nowUtc, ct);
                }
            }

            return new TripKpiSummaryDto
            {
                TotalTrips = CountMetric(current.Total, prev?.Total, "All non-deleted trips matching filters"),
                TripsCreatedToday = CountMetric(current.CreatedToday, null, "Trips with CreatedAt in current UTC day"),
                ActiveTrips = CountMetric(current.Active, prev?.Active, "Trips with status in PLANNED, DISPATCHED, IN_TRANSIT, DELAYED"),
                TripsInProgress = CountMetric(current.InProgress, prev?.InProgress, "Trips with status in DISPATCHED, IN_TRANSIT, DELAYED"),
                PendingTrips = CountMetric(current.Pending, prev?.Pending, "Trips with status = PLANNED"),
                CompletedTrips = CountMetric(current.Completed, prev?.Completed, "Trips with status = COMPLETED"),
                CancelledTrips = CountMetric(current.Cancelled, prev?.Cancelled, "Trips with status = CANCELLED"),
                DelayedTrips = CountMetric(current.Delayed, prev?.Delayed, "Non-cancelled trips marked DELAYED or exceeding ExpectedArrivalDate"),
                TripsAwaitingDispatch = CountMetric(current.Pending, prev?.Pending, "Trips with status = PLANNED awaiting dispatch"),
                TripsAwaitingDeliveryCompletion = CountMetric(current.AwaitingDelivery, prev?.AwaitingDelivery, "In-progress trips missing arrival or having non-completed shipments")
            };
        }

        public async Task<DispatchKpiSummaryDto> GetDispatchKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var nowUtc = DateTime.UtcNow;
            var todayStart = nowUtc.Date;
            var tomorrowStart = todayStart.AddDays(1);

            var current = await ComputeDispatchCountsAsync(organizationId, effectiveBranchId, filter, todayStart, tomorrowStart, nowUtc, ct);

            DispatchCounts? prev = null;
            if (TryGetPreviousPeriod(filter, out var prevFrom, out var prevTo))
            {
                var prevFilter = CloneDateRange(filter, prevFrom, prevTo);
                bool hasHist = await BuildShipmentsQuery(organizationId, effectiveBranchId, prevFilter, applyDeliveryFilter: false).AnyAsync(ct);
                if (hasHist)
                {
                    prev = await ComputeDispatchCountsAsync(organizationId, effectiveBranchId, prevFilter, todayStart, tomorrowStart, nowUtc, ct);
                }
            }

            return new DispatchKpiSummaryDto
            {
                TotalDispatches = CountMetric(current.Total, prev?.Total, "Non-deleted shipment dispatch records matching filters"),
                PendingDispatches = CountMetric(current.Pending, prev?.Pending, "Dispatches in PENDING, BOOKED, or ASSIGNED status"),
                ApprovedDispatches = new DashboardKpiMetricDto
                {
                    Value = null,
                    Unit = "count",
                    IsAvailable = false,
                    UnavailableReason = "Existing LogisticsShipment schema does not define a separate dispatch approval workflow status."
                },
                DispatchedToday = CountMetric(current.DispatchedToday, null, "Non-cancelled dispatches with DispatchedAt in current UTC day"),
                ActiveDispatches = CountMetric(current.Active, prev?.Active, "Dispatches in DISPATCHED, IN_TRANSIT, or OUT_FOR_DELIVERY status"),
                DispatchesCompleted = CountMetric(current.Completed, prev?.Completed, "Dispatches in DELIVERED or COMPLETED status"),
                DispatchesDelayed = CountMetric(current.Delayed, prev?.Delayed, "Non-cancelled dispatches marked DELAYED or exceeding ExpectedDeliveryDate"),
                DispatchesAwaitingAssignment = CountMetric(current.AwaitingAssignment, prev?.AwaitingAssignment, "PENDING or BOOKED dispatches missing VehicleId or DriverProfileId")
            };
        }

        public async Task<FleetKpiSummaryDto> GetFleetKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var branchLocIds = await GetBranchLocationIdsAsync(organizationId, effectiveBranchId, ct);

            var vehQuery = _context.LogisticsVehicles
                .AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted);

            if (effectiveBranchId.HasValue)
            {
                vehQuery = vehQuery.Where(v => v.HomeLocationId.HasValue && branchLocIds.Contains(v.HomeLocationId.Value));
            }
            if (filter.VehicleId.HasValue)
            {
                vehQuery = vehQuery.Where(v => v.Id == filter.VehicleId.Value);
            }

            var vehicles = await vehQuery
                .Select(v => new { v.Id, v.CurrentStatus, v.IsActive })
                .ToListAsync(ct);

            var activeAssignments = await LoadActiveAssignmentsAsync(organizationId, ct);
            var activeTripVehicleIds = await _context.LogisticsTrips
                .AsNoTracking()
                .Where(t => t.OrganizationId == organizationId && !t.IsDeleted &&
                            t.VehicleId.HasValue && ActiveTripStatuses.Contains(t.TripStatus))
                .Select(t => t.VehicleId!.Value)
                .Distinct()
                .ToListAsync(ct);

            var vehicleIdsSet = vehicles.Select(v => v.Id).ToHashSet();
            var assignedVehicleIds = activeAssignments
                .Select(a => a.VehicleId)
                .Where(id => vehicleIdsSet.Contains(id))
                .ToHashSet();
            foreach (var vid in activeTripVehicleIds)
            {
                if (vehicleIdsSet.Contains(vid)) assignedVehicleIds.Add(vid);
            }

            int total = vehicles.Count;
            int available = vehicles.Count(v => v.IsActive && v.CurrentStatus == "AVAILABLE");
            int inTransit = vehicles.Count(v => v.IsActive && v.CurrentStatus == "ON_TRIP");
            int maintenance = vehicles.Count(v => v.CurrentStatus == "UNDER_MAINTENANCE");
            int blocked = vehicles.Count(v => v.CurrentStatus == "BLOCKED");
            int inactive = vehicles.Count(v => !v.IsActive || v.CurrentStatus == "INACTIVE");
            int assigned = assignedVehicleIds.Count;

            int eligibleFleet = vehicles.Count(v => v.IsActive && v.CurrentStatus != "INACTIVE");
            var utilizedIds = vehicles
                .Where(v => v.IsActive && v.CurrentStatus != "INACTIVE" &&
                            (v.CurrentStatus == "ON_TRIP" || assignedVehicleIds.Contains(v.Id)))
                .Select(v => v.Id)
                .Distinct()
                .Count();

            return new FleetKpiSummaryDto
            {
                TotalVehicles = CountMetric(total, null, "Total non-deleted vehicles in scope"),
                AvailableVehicles = CountMetric(available, null, "Active vehicles with CurrentStatus = AVAILABLE"),
                VehiclesAssigned = CountMetric(assigned, null, "Distinct vehicles with active driver assignment or active non-completed trip"),
                VehiclesInTransit = CountMetric(inTransit, null, "Active vehicles with CurrentStatus = ON_TRIP"),
                VehiclesUnderMaintenance = CountMetric(maintenance, null, "Vehicles with CurrentStatus = UNDER_MAINTENANCE"),
                InactiveVehicles = CountMetric(inactive, null, "Vehicles with IsActive = false or CurrentStatus = INACTIVE"),
                BlockedVehicles = CountMetric(blocked, null, "Vehicles with CurrentStatus = BLOCKED"),
                VehicleUtilizationPercentage = PercentageMetric(
                    utilizedIds,
                    eligibleFleet,
                    "Vehicles in ON_TRIP or active assignment / Eligible active fleet vehicles * 100",
                    "No eligible active vehicles in scope")
            };
        }

        public async Task<DriverKpiSummaryDto> GetDriverKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var branchLocIds = await GetBranchLocationIdsAsync(organizationId, effectiveBranchId, ct);

            var drvQuery = _context.LogisticsDriverProfiles
                .AsNoTracking()
                .Where(d => d.OrganizationId == organizationId && !d.IsDeleted);

            if (effectiveBranchId.HasValue)
            {
                drvQuery = drvQuery.Where(d => d.HomeLocationId.HasValue && branchLocIds.Contains(d.HomeLocationId.Value));
            }
            if (filter.DriverId.HasValue)
            {
                drvQuery = drvQuery.Where(d => d.Id == filter.DriverId.Value);
            }

            var drivers = await drvQuery
                .Select(d => new { d.Id, d.AvailabilityStatus, d.IsActive })
                .ToListAsync(ct);

            var activeAssignments = await LoadActiveAssignmentsAsync(organizationId, ct);
            var activeTripDriverIds = await _context.LogisticsTrips
                .AsNoTracking()
                .Where(t => t.OrganizationId == organizationId && !t.IsDeleted &&
                            t.DriverProfileId.HasValue && ActiveTripStatuses.Contains(t.TripStatus))
                .Select(t => t.DriverProfileId!.Value)
                .Distinct()
                .ToListAsync(ct);

            var driverIdsSet = drivers.Select(d => d.Id).ToHashSet();
            var assignedIds = activeAssignments.Select(a => a.DriverProfileId).Where(id => driverIdsSet.Contains(id)).ToHashSet();
            foreach (var did in activeTripDriverIds)
            {
                if (driverIdsSet.Contains(did)) assignedIds.Add(did);
            }

            int total = drivers.Count;
            int available = drivers.Count(d => d.IsActive && (d.AvailabilityStatus == "AVAILABLE" || d.AvailabilityStatus == "ON_DUTY"));
            int onTrip = drivers.Count(d => d.IsActive && d.AvailabilityStatus == "ON_TRIP");
            int inactive = drivers.Count(d => !d.IsActive || d.AvailabilityStatus == "SUSPENDED");
            int unavailable = drivers.Count(d => !d.IsActive || d.AvailabilityStatus == "OFF_DUTY" || d.AvailabilityStatus == "SUSPENDED");

            return new DriverKpiSummaryDto
            {
                TotalDrivers = CountMetric(total, null, "Total non-deleted driver profiles in scope"),
                AvailableDrivers = CountMetric(available, null, "Active drivers with AvailabilityStatus in AVAILABLE or ON_DUTY"),
                AssignedDrivers = CountMetric(assignedIds.Count, null, "Distinct drivers with active vehicle assignment or active non-completed trip"),
                DriversOnTrip = CountMetric(onTrip, null, "Active drivers with AvailabilityStatus = ON_TRIP"),
                DriversInactive = CountMetric(inactive, null, "Drivers with IsActive = false or AvailabilityStatus = SUSPENDED"),
                DriversUnavailable = CountMetric(unavailable, null, "Drivers with IsActive = false or AvailabilityStatus in OFF_DUTY, SUSPENDED")
            };
        }

        public async Task<DeliveryKpiSummaryDto> GetDeliveryKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var nowUtc = DateTime.UtcNow;
            var current = await ComputeDeliveryCountsAsync(organizationId, effectiveBranchId, filter, nowUtc, ct);

            DeliveryCounts? prev = null;
            if (TryGetPreviousPeriod(filter, out var prevFrom, out var prevTo))
            {
                var prevFilter = CloneDateRange(filter, prevFrom, prevTo);
                bool hasHist = await BuildShipmentsQuery(organizationId, effectiveBranchId, prevFilter, applyDeliveryFilter: true).AnyAsync(ct);
                if (hasHist)
                {
                    prev = await ComputeDeliveryCountsAsync(organizationId, effectiveBranchId, prevFilter, nowUtc, ct);
                }
            }

            var currentPct = PercentageMetric(
                current.OnTimeEligibleCount,
                current.EligibleDeadlineCount,
                "Deliveries completed on or before ExpectedDeliveryDate / Eligible deliveries with ExpectedDeliveryDate * 100",
                "No completed deliveries with ExpectedDeliveryDate in period");

            if (prev != null && prev.EligibleDeadlineCount > 0)
            {
                var prevPct = Math.Round((decimal)prev.OnTimeEligibleCount / prev.EligibleDeadlineCount * 100m, 2);
                currentPct.PreviousValue = prevPct;
                if (currentPct.Value.HasValue)
                {
                    currentPct.ChangePercentage = Math.Round(currentPct.Value.Value - prevPct, 2);
                }
            }

            return new DeliveryKpiSummaryDto
            {
                TotalDeliveries = CountMetric(current.TotalNonCancelled, prev?.TotalNonCancelled, "Non-cancelled delivery/shipment records matching filters"),
                PendingDeliveries = CountMetric(current.Pending, prev?.Pending, "Pending deliveries awaiting dispatch/transit"),
                InTransitDeliveries = CountMetric(current.InTransit, prev?.InTransit, "Deliveries currently in transit or out for delivery"),
                DeliveredSuccessfully = CountMetric(current.DeliveredSuccessfully, prev?.DeliveredSuccessfully, "Deliveries verified as DELIVERED/COMPLETED (not inferred from Trip completion)"),
                DelayedDeliveries = CountMetric(current.Delayed, prev?.Delayed, "Deliveries marked DELAYED or past ExpectedDeliveryDate"),
                FailedDeliveries = CountMetric(current.Failed, prev?.Failed, "Deliveries marked FAILED or with DeliveryRecord outcome FAILED/REJECTED"),
                OnTimeDeliveryPercentage = currentPct
            };
        }

        public async Task<OperationalPerformanceKpiDto> GetPerformanceKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var nowUtc = DateTime.UtcNow;
            var todayStart = nowUtc.Date;
            var tomorrowStart = todayStart.AddDays(1);

            var tripCounts = await ComputeTripCountsAsync(organizationId, effectiveBranchId, filter, todayStart, tomorrowStart, nowUtc, ct);
            var dispatchCounts = await ComputeDispatchCountsAsync(organizationId, effectiveBranchId, filter, todayStart, tomorrowStart, nowUtc, ct);
            var deliveryCounts = await ComputeDeliveryCountsAsync(organizationId, effectiveBranchId, filter, nowUtc, ct);
            var fleet = await GetFleetKpisAsync(organizationId, effectiveBranchId, filter, ct);

            // Trip duration & On-time dispatch
            var tripsPerfRows = await BuildTripsQuery(organizationId, effectiveBranchId, filter)
                .Where(t => t.TripStatus != "CANCELLED")
                .Select(t => new
                {
                    t.TripStatus,
                    t.ScheduledStartDate,
                    t.ActualStartDate,
                    t.ActualArrivalDate
                })
                .ToListAsync(ct);

            var dispatchDeadlineRows = tripsPerfRows
                .Where(t => t.ScheduledStartDate.HasValue && t.ActualStartDate.HasValue)
                .ToList();
            int onTimeDispatchCount = dispatchDeadlineRows.Count(t => t.ActualStartDate!.Value <= t.ScheduledStartDate!.Value);

            var durationHoursList = tripsPerfRows
                .Where(t => t.TripStatus == "COMPLETED" &&
                            t.ActualStartDate.HasValue &&
                            t.ActualArrivalDate.HasValue &&
                            t.ActualArrivalDate.Value >= t.ActualStartDate.Value)
                .Select(t => (decimal)(t.ActualArrivalDate!.Value - t.ActualStartDate!.Value).TotalHours)
                .ToList();

            var onTimeDispatchMetric = PercentageMetric(
                onTimeDispatchCount,
                dispatchDeadlineRows.Count,
                "Non-cancelled trips with ActualStartDate <= ScheduledStartDate / Non-cancelled trips with both ScheduledStartDate and ActualStartDate * 100",
                "No trips with both ScheduledStartDate and ActualStartDate");

            var onTimeDeliveryMetric = PercentageMetric(
                deliveryCounts.OnTimeEligibleCount,
                deliveryCounts.EligibleDeadlineCount,
                "Completed deliveries on or before ExpectedDeliveryDate / Eligible deliveries with ExpectedDeliveryDate * 100",
                "No completed deliveries with ExpectedDeliveryDate");

            var avgTripDurationMetric = durationHoursList.Count > 0
                ? new DashboardKpiMetricDto
                {
                    Value = Math.Round(durationHoursList.Average(), 2),
                    Numerator = durationHoursList.Count,
                    Denominator = durationHoursList.Count,
                    Unit = "hours",
                    IsAvailable = true,
                    Formula = "AVG(ActualArrivalDate - ActualStartDate) in hours across completed trips with both timestamps"
                }
                : new DashboardKpiMetricDto
                {
                    Value = null,
                    Unit = "hours",
                    IsAvailable = false,
                    UnavailableReason = "No completed trips with both ActualStartDate and ActualArrivalDate",
                    Formula = "AVG(ActualArrivalDate - ActualStartDate) in hours across completed trips with both timestamps"
                };

            var avgDelayMetric = deliveryCounts.DelayMinutesSamples.Count > 0
                ? new DashboardKpiMetricDto
                {
                    Value = Math.Round(deliveryCounts.DelayMinutesSamples.Average(), 2),
                    Numerator = deliveryCounts.DelayMinutesSamples.Count,
                    Denominator = deliveryCounts.DelayMinutesSamples.Count,
                    Unit = "minutes",
                    IsAvailable = true,
                    Formula = "AVG(delay minutes) across delayed deliveries with recorded DelayMinutes or ActualDeliveryDate > ExpectedDeliveryDate"
                }
                : new DashboardKpiMetricDto
                {
                    Value = null,
                    Unit = "minutes",
                    IsAvailable = false,
                    UnavailableReason = "No delayed delivery timestamps or DelayMinutes recorded",
                    Formula = "AVG(delay minutes) across delayed deliveries with recorded DelayMinutes or ActualDeliveryDate > ExpectedDeliveryDate"
                };

            int eligibleTrips = Math.Max(0, tripCounts.Total - tripCounts.Cancelled);
            var tripCompMetric = PercentageMetric(
                tripCounts.Completed,
                eligibleTrips,
                "Completed trips / (Total trips - Cancelled trips) * 100",
                "No non-cancelled trips in period");

            int eligibleDispatches = Math.Max(0, dispatchCounts.Total - dispatchCounts.Cancelled);
            var dispatchCompMetric = PercentageMetric(
                dispatchCounts.Completed,
                eligibleDispatches,
                "Completed dispatches / (Total dispatches - Cancelled dispatches) * 100",
                "No non-cancelled dispatches in period");

            int terminalDeliveries = deliveryCounts.DeliveredSuccessfully + deliveryCounts.Failed;
            var deliverySuccessMetric = PercentageMetric(
                deliveryCounts.DeliveredSuccessfully,
                terminalDeliveries,
                "Delivered successfully / (Delivered successfully + Failed deliveries) * 100",
                "No completed or failed delivery outcomes in period");

            return new OperationalPerformanceKpiDto
            {
                OnTimeDispatchPercentage = onTimeDispatchMetric,
                OnTimeDeliveryPercentage = onTimeDeliveryMetric,
                AverageTripDurationHours = avgTripDurationMetric,
                AverageDeliveryDelayMinutes = avgDelayMetric,
                VehicleUtilizationPercentage = fleet.VehicleUtilizationPercentage,
                TripCompletionPercentage = tripCompMetric,
                DispatchCompletionPercentage = dispatchCompMetric,
                DeliverySuccessPercentage = deliverySuccessMetric
            };
        }
    }
}
