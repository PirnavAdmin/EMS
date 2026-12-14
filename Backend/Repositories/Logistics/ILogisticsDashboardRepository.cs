using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Repositories.Logistics
{
    public interface ILogisticsDashboardRepository
    {
        Task<LogisticsDashboardResponseDto> GetMainDashboardAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<DashboardAllKpisDto> GetAllKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<TripKpiSummaryDto> GetTripKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<DispatchKpiSummaryDto> GetDispatchKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<FleetKpiSummaryDto> GetFleetKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<DriverKpiSummaryDto> GetDriverKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<DeliveryKpiSummaryDto> GetDeliveryKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<OperationalPerformanceKpiDto> GetPerformanceKpisAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<DashboardActiveOperationsDto> GetActiveOperationsAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<DashboardPagedResponseDto<DashboardTripItemDto>> GetTripsListAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            string mode, // all, active, delayed, completed, recent
            CancellationToken ct = default);

        Task<DashboardTripOverviewDto?> GetTripOverviewAsync(
            int organizationId,
            int? effectiveBranchId,
            int tripId,
            CancellationToken ct = default);

        Task<DashboardPagedResponseDto<DashboardDispatchItemDto>> GetDispatchesListAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            string mode, // all, active, pending, recent
            CancellationToken ct = default);

        Task<DashboardDispatchOverviewDto?> GetDispatchOverviewAsync(
            int organizationId,
            int? effectiveBranchId,
            int dispatchId,
            CancellationToken ct = default);

        Task<DashboardPagedResponseDto<DashboardFleetVehicleItemDto>> GetFleetVehiclesListAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            string mode, // all, availability, in-transit
            CancellationToken ct = default);

        Task<DashboardPagedResponseDto<FleetUtilizationItemDto>> GetFleetUtilizationAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<DashboardPagedResponseDto<FleetMaintenanceItemDto>> GetFleetMaintenanceAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<DashboardPagedResponseDto<DashboardDriverItemDto>> GetDriversListAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            string mode, // all, availability, assigned, on-trip
            CancellationToken ct = default);

        Task<DashboardPagedResponseDto<DashboardDeliveryItemDto>> GetDeliveriesListAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            string mode, // all, pending, delayed, completed
            CancellationToken ct = default);

        Task<List<DashboardBranchPerformanceDto>> GetBranchPerformanceAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<DashboardPagedResponseDto<DashboardActivityDto>> GetRecentActivitiesAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<DashboardPagedResponseDto<DashboardAlertDto>> GetOperationalAlertsAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);

        Task<DashboardAlertSummaryDto> GetAlertSummaryAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);
    }
}
