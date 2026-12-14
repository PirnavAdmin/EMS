using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Services.Logistics
{
    public interface ILogisticsDashboardService
    {
        Task<LogisticsDashboardResponseDto> GetMainDashboardAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);
        Task<DashboardAllKpisDto> GetAllKpisAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);
        Task<TripKpiSummaryDto> GetTripKpisAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);
        Task<DispatchKpiSummaryDto> GetDispatchKpisAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);
        Task<FleetKpiSummaryDto> GetFleetKpisAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);
        Task<DriverKpiSummaryDto> GetDriverKpisAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);
        Task<DeliveryKpiSummaryDto> GetDeliveryKpisAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);
        Task<OperationalPerformanceKpiDto> GetPerformanceKpisAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);

        Task<DashboardActiveOperationsDto> GetActiveOperationsAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);
        Task<DashboardPagedResponseDto<DashboardTripItemDto>> GetTripsListAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, string mode, CancellationToken ct = default);
        Task<DashboardTripOverviewDto?> GetTripOverviewAsync(ClaimsPrincipal user, int tripId, CancellationToken ct = default);

        Task<DashboardPagedResponseDto<DashboardDispatchItemDto>> GetDispatchesListAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, string mode, CancellationToken ct = default);
        Task<DashboardDispatchOverviewDto?> GetDispatchOverviewAsync(ClaimsPrincipal user, int dispatchId, CancellationToken ct = default);

        Task<DashboardPagedResponseDto<DashboardFleetVehicleItemDto>> GetFleetVehiclesListAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, string mode, CancellationToken ct = default);
        Task<DashboardPagedResponseDto<FleetUtilizationItemDto>> GetFleetUtilizationAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);
        Task<DashboardPagedResponseDto<FleetMaintenanceItemDto>> GetFleetMaintenanceAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);

        Task<DashboardPagedResponseDto<DashboardDriverItemDto>> GetDriversListAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, string mode, CancellationToken ct = default);
        Task<DashboardPagedResponseDto<DashboardDeliveryItemDto>> GetDeliveriesListAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, string mode, CancellationToken ct = default);
        Task<List<DashboardBranchPerformanceDto>> GetBranchPerformanceAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);

        Task<DashboardPagedResponseDto<DashboardActivityDto>> GetRecentActivitiesAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);
        Task<DashboardPagedResponseDto<DashboardAlertDto>> GetOperationalAlertsAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);
        Task<DashboardAlertSummaryDto> GetAlertSummaryAsync(ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default);
    }
}
