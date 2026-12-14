namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class DashboardApiResponseDto<T>
    {
        public bool Success { get; set; } = true;
        public string Message { get; set; } = string.Empty;
        public T Data { get; set; } = default!;
        public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
    }

    public class DashboardPagedResponseDto<T>
    {
        public bool Success { get; set; } = true;
        public string Message { get; set; } = string.Empty;
        public List<T> Data { get; set; } = new();
        public ReportPaginationDto Pagination { get; set; } = new();
        public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
    }

    public class DashboardKpiMetricDto
    {
        public decimal? Value { get; set; }
        public decimal? PreviousValue { get; set; }
        public decimal? ChangePercentage { get; set; }
        public int? Numerator { get; set; }
        public int? Denominator { get; set; }
        public string Unit { get; set; } = "count";
        public bool IsAvailable { get; set; } = true;
        public string? UnavailableReason { get; set; }
        public string? Formula { get; set; }
    }

    public class DashboardAppliedFiltersDto
    {
        public int OrganizationId { get; set; }
        public int? BranchId { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public string? TripStatus { get; set; }
        public string? DispatchStatus { get; set; }
        public string? DeliveryStatus { get; set; }
        public int? DriverId { get; set; }
        public int? VehicleId { get; set; }
        public int? CustomerId { get; set; }
        public string? Search { get; set; }
    }

    public class DashboardOverviewDto
    {
        public int TotalActiveOperations { get; set; }
        public int OpenOperationalAlerts { get; set; }
        public int TripsCreatedToday { get; set; }
        public int DispatchedToday { get; set; }
        public int VehiclesAvailable { get; set; }
        public int DriversAvailable { get; set; }
        public string RefreshMode { get; set; } = "POLLING";
        public int RecommendedRefreshSeconds { get; set; } = 60;
    }

    public class TripKpiSummaryDto
    {
        public DashboardKpiMetricDto TotalTrips { get; set; } = new();
        public DashboardKpiMetricDto TripsCreatedToday { get; set; } = new();
        public DashboardKpiMetricDto ActiveTrips { get; set; } = new();
        public DashboardKpiMetricDto TripsInProgress { get; set; } = new();
        public DashboardKpiMetricDto PendingTrips { get; set; } = new();
        public DashboardKpiMetricDto CompletedTrips { get; set; } = new();
        public DashboardKpiMetricDto CancelledTrips { get; set; } = new();
        public DashboardKpiMetricDto DelayedTrips { get; set; } = new();
        public DashboardKpiMetricDto TripsAwaitingDispatch { get; set; } = new();
        public DashboardKpiMetricDto TripsAwaitingDeliveryCompletion { get; set; } = new();
    }

    public class DispatchKpiSummaryDto
    {
        public DashboardKpiMetricDto TotalDispatches { get; set; } = new();
        public DashboardKpiMetricDto PendingDispatches { get; set; } = new();
        public DashboardKpiMetricDto ApprovedDispatches { get; set; } = new();
        public DashboardKpiMetricDto DispatchedToday { get; set; } = new();
        public DashboardKpiMetricDto ActiveDispatches { get; set; } = new();
        public DashboardKpiMetricDto DispatchesCompleted { get; set; } = new();
        public DashboardKpiMetricDto DispatchesDelayed { get; set; } = new();
        public DashboardKpiMetricDto DispatchesAwaitingAssignment { get; set; } = new();
    }

    public class FleetKpiSummaryDto
    {
        public DashboardKpiMetricDto TotalVehicles { get; set; } = new();
        public DashboardKpiMetricDto AvailableVehicles { get; set; } = new();
        public DashboardKpiMetricDto VehiclesAssigned { get; set; } = new();
        public DashboardKpiMetricDto VehiclesInTransit { get; set; } = new();
        public DashboardKpiMetricDto VehiclesUnderMaintenance { get; set; } = new();
        public DashboardKpiMetricDto InactiveVehicles { get; set; } = new();
        public DashboardKpiMetricDto BlockedVehicles { get; set; } = new();
        public DashboardKpiMetricDto VehicleUtilizationPercentage { get; set; } = new();
    }

    public class DriverKpiSummaryDto
    {
        public DashboardKpiMetricDto TotalDrivers { get; set; } = new();
        public DashboardKpiMetricDto AvailableDrivers { get; set; } = new();
        public DashboardKpiMetricDto AssignedDrivers { get; set; } = new();
        public DashboardKpiMetricDto DriversOnTrip { get; set; } = new();
        public DashboardKpiMetricDto DriversInactive { get; set; } = new();
        public DashboardKpiMetricDto DriversUnavailable { get; set; } = new();
    }

    public class DeliveryKpiSummaryDto
    {
        public DashboardKpiMetricDto TotalDeliveries { get; set; } = new();
        public DashboardKpiMetricDto PendingDeliveries { get; set; } = new();
        public DashboardKpiMetricDto InTransitDeliveries { get; set; } = new();
        public DashboardKpiMetricDto DeliveredSuccessfully { get; set; } = new();
        public DashboardKpiMetricDto DelayedDeliveries { get; set; } = new();
        public DashboardKpiMetricDto FailedDeliveries { get; set; } = new();
        public DashboardKpiMetricDto OnTimeDeliveryPercentage { get; set; } = new();
    }

    public class OperationalPerformanceKpiDto
    {
        public DashboardKpiMetricDto OnTimeDispatchPercentage { get; set; } = new();
        public DashboardKpiMetricDto OnTimeDeliveryPercentage { get; set; } = new();
        public DashboardKpiMetricDto AverageTripDurationHours { get; set; } = new();
        public DashboardKpiMetricDto AverageDeliveryDelayMinutes { get; set; } = new();
        public DashboardKpiMetricDto VehicleUtilizationPercentage { get; set; } = new();
        public DashboardKpiMetricDto TripCompletionPercentage { get; set; } = new();
        public DashboardKpiMetricDto DispatchCompletionPercentage { get; set; } = new();
        public DashboardKpiMetricDto DeliverySuccessPercentage { get; set; } = new();
    }

    public class LogisticsDashboardResponseDto
    {
        public DashboardOverviewDto Overview { get; set; } = new();
        public TripKpiSummaryDto TripMetrics { get; set; } = new();
        public DispatchKpiSummaryDto DispatchMetrics { get; set; } = new();
        public FleetKpiSummaryDto FleetMetrics { get; set; } = new();
        public DriverKpiSummaryDto DriverMetrics { get; set; } = new();
        public DeliveryKpiSummaryDto DeliveryMetrics { get; set; } = new();
        public OperationalPerformanceKpiDto PerformanceMetrics { get; set; } = new();
        public List<DashboardActivityDto> RecentActivities { get; set; } = new();
        public List<DashboardAlertDto> OperationalAlerts { get; set; } = new();
        public DashboardAlertSummaryDto AlertSummary { get; set; } = new();
        public DashboardAppliedFiltersDto AppliedFilters { get; set; } = new();
        public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
    }

    public class DashboardAllKpisDto
    {
        public TripKpiSummaryDto Trips { get; set; } = new();
        public DispatchKpiSummaryDto Dispatches { get; set; } = new();
        public FleetKpiSummaryDto Fleet { get; set; } = new();
        public DriverKpiSummaryDto Drivers { get; set; } = new();
        public DeliveryKpiSummaryDto Deliveries { get; set; } = new();
        public OperationalPerformanceKpiDto Performance { get; set; } = new();
        public DashboardAppliedFiltersDto AppliedFilters { get; set; } = new();
        public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
    }

    public class DashboardTripItemDto
    {
        public int TripId { get; set; }
        public string TripNumber { get; set; } = string.Empty;
        public DateTime TripDate { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public int? VehicleId { get; set; }
        public string? VehicleNumber { get; set; }
        public int? DriverId { get; set; }
        public string? DriverName { get; set; }
        public string? OriginName { get; set; }
        public string? DestinationName { get; set; }
        public string TripStatus { get; set; } = string.Empty;
        public DateTime? ScheduledStartDate { get; set; }
        public DateTime? ActualStartDate { get; set; }
        public DateTime? ExpectedArrivalDate { get; set; }
        public DateTime? ActualArrivalDate { get; set; }
        public bool IsDelayed { get; set; }
        public string? DelayReason { get; set; }
        public decimal PlannedDistanceKm { get; set; }
        public decimal? ActualDistanceKm { get; set; }
        public int LinkedShipmentCount { get; set; }
    }

    public class DashboardTripOverviewDto
    {
        public DashboardTripItemDto Trip { get; set; } = new();
        public List<DashboardDispatchItemDto> LinkedDispatches { get; set; } = new();
        public List<DashboardActivityDto> TimelineEvents { get; set; } = new();
    }

    public class DashboardDispatchItemDto
    {
        public int DispatchId { get; set; }
        public string DispatchNumber { get; set; } = string.Empty;
        public int? BookingId { get; set; }
        public int? TripId { get; set; }
        public string? TripNumber { get; set; }
        public int CustomerId { get; set; }
        public string? CustomerName { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public int? VehicleId { get; set; }
        public string? VehicleNumber { get; set; }
        public int? DriverId { get; set; }
        public string? DriverName { get; set; }
        public string? Origin { get; set; }
        public string? Destination { get; set; }
        public DateTime BookingDate { get; set; }
        public DateTime? DispatchedAt { get; set; }
        public DateTime? ExpectedDeliveryDate { get; set; }
        public DateTime? ActualDeliveryDate { get; set; }
        public string DispatchStatus { get; set; } = string.Empty;
        public string DeliveryStatus { get; set; } = string.Empty;
        public bool IsDelayed { get; set; }
        public string? DelayReason { get; set; }
        public DateTime LastStatusUpdatedAt { get; set; }
    }

    public class DashboardDispatchOverviewDto
    {
        public DashboardDispatchItemDto Dispatch { get; set; } = new();
        public List<DashboardActivityDto> StatusHistory { get; set; } = new();
        public List<DashboardDeliveryItemDto> DeliveryRecords { get; set; } = new();
    }

    public class DashboardFleetVehicleItemDto
    {
        public int VehicleId { get; set; }
        public string VehicleCode { get; set; } = string.Empty;
        public string RegistrationNumber { get; set; } = string.Empty;
        public string? VehicleTypeName { get; set; }
        public string CurrentStatus { get; set; } = string.Empty;
        public string? StatusReason { get; set; }
        public int? HomeLocationId { get; set; }
        public string? HomeLocationName { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public bool IsActive { get; set; }
        public bool IsAssignedToDriver { get; set; }
        public string? AssignedDriverName { get; set; }
        public int ActiveTripCount { get; set; }
        public string? ActiveTripNumber { get; set; }
    }

    public class FleetUtilizationItemDto
    {
        public int VehicleId { get; set; }
        public string RegistrationNumber { get; set; } = string.Empty;
        public string? VehicleTypeName { get; set; }
        public string CurrentStatus { get; set; } = string.Empty;
        public int TotalTripsInPeriod { get; set; }
        public int CompletedTripsInPeriod { get; set; }
        public decimal TotalDistanceKm { get; set; }
        public bool IsCurrentlyUtilized { get; set; }
    }

    public class FleetMaintenanceItemDto
    {
        public int MaintenanceId { get; set; }
        public string MaintenanceCode { get; set; } = string.Empty;
        public int VehicleId { get; set; }
        public string RegistrationNumber { get; set; } = string.Empty;
        public string MaintenanceType { get; set; } = string.Empty;
        public DateTime ScheduledDate { get; set; }
        public DateTime? CompletedDate { get; set; }
        public string Status { get; set; } = string.Empty;
        public string VehicleCurrentStatus { get; set; } = string.Empty;
    }

    public class DashboardDriverItemDto
    {
        public int DriverId { get; set; }
        public string DriverCode { get; set; } = string.Empty;
        public string EmployeeId { get; set; } = string.Empty;
        public string DriverName { get; set; } = string.Empty;
        public string AvailabilityStatus { get; set; } = string.Empty;
        public int? HomeLocationId { get; set; }
        public string? HomeLocationName { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public bool IsActive { get; set; }
        public bool HasActiveVehicleAssignment { get; set; }
        public string? AssignedVehicleNumber { get; set; }
        public string? ActiveTripNumber { get; set; }
    }

    public class DashboardDeliveryItemDto
    {
        public int ShipmentId { get; set; }
        public string ShipmentNumber { get; set; } = string.Empty;
        public int? TripId { get; set; }
        public string? TripNumber { get; set; }
        public int? CustomerId { get; set; }
        public string? CustomerName { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string? Origin { get; set; }
        public string? Destination { get; set; }
        public string? DriverName { get; set; }
        public string? VehicleNumber { get; set; }
        public DateTime? ExpectedDeliveryDate { get; set; }
        public DateTime? ActualDeliveryDate { get; set; }
        public string DeliveryStatus { get; set; } = string.Empty;
        public string ShipmentStatus { get; set; } = string.Empty;
        public string? DeliveryOutcome { get; set; }
        public int? DelayMinutes { get; set; }
        public string? DelayReason { get; set; }
        public bool? IsOnTime { get; set; }
    }

    public class DashboardActiveOperationsDto
    {
        public List<DashboardTripItemDto> ActiveTrips { get; set; } = new();
        public List<DashboardDispatchItemDto> ActiveDispatches { get; set; } = new();
        public List<DashboardDispatchItemDto> PendingDispatches { get; set; } = new();
        public List<DashboardTripItemDto> DelayedTrips { get; set; } = new();
        public List<DashboardDeliveryItemDto> PendingDeliveries { get; set; } = new();
        public List<DashboardFleetVehicleItemDto> VehicleStatuses { get; set; } = new();
        public List<DashboardDriverItemDto> DriverStatuses { get; set; } = new();
        public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
    }

    public class DashboardBranchPerformanceDto
    {
        public int? BranchId { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public int TotalTrips { get; set; }
        public int ActiveTrips { get; set; }
        public int CompletedTrips { get; set; }
        public int DelayedTrips { get; set; }
        public int TotalDispatches { get; set; }
        public int PendingDispatches { get; set; }
        public int DeliveredCount { get; set; }
        public int DelayedDeliveries { get; set; }
        public decimal? OnTimeDeliveryPercentage { get; set; }
        public int AvailableVehicles { get; set; }
        public int TotalVehicles { get; set; }
        public int AvailableDrivers { get; set; }
        public int TotalDrivers { get; set; }
    }

    public class DashboardActivityDto
    {
        public string EventType { get; set; } = string.Empty;
        public int ReferenceId { get; set; }
        public string ReferenceNumber { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public DateTime EventDateTime { get; set; }
        public string? Actor { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    public class DashboardAlertDto
    {
        public string AlertType { get; set; } = string.Empty;
        public string Severity { get; set; } = "WARNING"; // CRITICAL, HIGH, WARNING, INFO
        public int ReferenceId { get; set; }
        public string ReferenceNumber { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public DateTime CreatedDateTime { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string? RecommendedAction { get; set; }
    }

    public class DashboardAlertSummaryDto
    {
        public int TotalAlerts { get; set; }
        public int CriticalCount { get; set; }
        public int HighCount { get; set; }
        public int WarningCount { get; set; }
        public int InfoCount { get; set; }
        public int DelayedTripsCount { get; set; }
        public int OverdueDeliveriesCount { get; set; }
        public int PendingDispatchesCount { get; set; }
        public int MaintenanceUnavailableCount { get; set; }
        public int UnassignedActiveTripsCount { get; set; }
        public int DriverConflictsOrExpiryAlertsCount { get; set; }
    }

    public class DashboardExportResult
    {
        public byte[] Content { get; set; } = Array.Empty<byte>();
        public string ContentType { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
    }
}
