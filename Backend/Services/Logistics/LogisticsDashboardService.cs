using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Repositories.Logistics;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class LogisticsDashboardService : ILogisticsDashboardService
    {
        private readonly ILogisticsDashboardRepository _repository;
        private readonly ILogisticsReportAccessResolver _accessResolver;

        public LogisticsDashboardService(
            ILogisticsDashboardRepository repository,
            ILogisticsReportAccessResolver accessResolver)
        {
            _repository = repository;
            _accessResolver = accessResolver;
        }

        public async Task<LogisticsDashboardResponseDto> GetMainDashboardAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetMainDashboardAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<DashboardAllKpisDto> GetAllKpisAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetAllKpisAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<TripKpiSummaryDto> GetTripKpisAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetTripKpisAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<DispatchKpiSummaryDto> GetDispatchKpisAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetDispatchKpisAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<FleetKpiSummaryDto> GetFleetKpisAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetFleetKpisAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<DriverKpiSummaryDto> GetDriverKpisAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetDriverKpisAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<DeliveryKpiSummaryDto> GetDeliveryKpisAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetDeliveryKpisAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<OperationalPerformanceKpiDto> GetPerformanceKpisAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetPerformanceKpisAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<DashboardActiveOperationsDto> GetActiveOperationsAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetActiveOperationsAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<DashboardPagedResponseDto<DashboardTripItemDto>> GetTripsListAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, string mode, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetTripsListAsync(access.OrganizationId, access.EffectiveBranchId, filter, mode, ct);
        }

        public async Task<DashboardTripOverviewDto?> GetTripOverviewAsync(
            ClaimsPrincipal user, int tripId, CancellationToken ct = default)
        {
            var filter = new LogisticsDashboardFilterDto();
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetTripOverviewAsync(access.OrganizationId, access.EffectiveBranchId, tripId, ct);
        }

        public async Task<DashboardPagedResponseDto<DashboardDispatchItemDto>> GetDispatchesListAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, string mode, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetDispatchesListAsync(access.OrganizationId, access.EffectiveBranchId, filter, mode, ct);
        }

        public async Task<DashboardDispatchOverviewDto?> GetDispatchOverviewAsync(
            ClaimsPrincipal user, int dispatchId, CancellationToken ct = default)
        {
            var filter = new LogisticsDashboardFilterDto();
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetDispatchOverviewAsync(access.OrganizationId, access.EffectiveBranchId, dispatchId, ct);
        }

        public async Task<DashboardPagedResponseDto<DashboardFleetVehicleItemDto>> GetFleetVehiclesListAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, string mode, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetFleetVehiclesListAsync(access.OrganizationId, access.EffectiveBranchId, filter, mode, ct);
        }

        public async Task<DashboardPagedResponseDto<FleetUtilizationItemDto>> GetFleetUtilizationAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetFleetUtilizationAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<DashboardPagedResponseDto<FleetMaintenanceItemDto>> GetFleetMaintenanceAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetFleetMaintenanceAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<DashboardPagedResponseDto<DashboardDriverItemDto>> GetDriversListAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, string mode, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetDriversListAsync(access.OrganizationId, access.EffectiveBranchId, filter, mode, ct);
        }

        public async Task<DashboardPagedResponseDto<DashboardDeliveryItemDto>> GetDeliveriesListAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, string mode, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetDeliveriesListAsync(access.OrganizationId, access.EffectiveBranchId, filter, mode, ct);
        }

        public async Task<List<DashboardBranchPerformanceDto>> GetBranchPerformanceAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetBranchPerformanceAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<DashboardPagedResponseDto<DashboardActivityDto>> GetRecentActivitiesAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetRecentActivitiesAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<DashboardPagedResponseDto<DashboardAlertDto>> GetOperationalAlertsAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetOperationalAlertsAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        public async Task<DashboardAlertSummaryDto> GetAlertSummaryAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct = default)
        {
            var access = await ResolveAndValidateAsync(user, filter, ct);
            return await _repository.GetAlertSummaryAsync(access.OrganizationId, access.EffectiveBranchId, filter, ct);
        }

        private async Task<LogisticsReportAccessContext> ResolveAndValidateAsync(
            ClaimsPrincipal user, LogisticsDashboardFilterDto filter, CancellationToken ct)
        {
            var ctx = new ValidationContext(filter);
            var results = new List<ValidationResult>();
            if (!Validator.TryValidateObject(filter, ctx, results, validateAllProperties: true))
            {
                throw new ArgumentException(string.Join(" ", results.Select(r => r.ErrorMessage)));
            }

            return await _accessResolver.ResolveAsync(user, filter.BranchId, requireFinancialAccess: false, ct);
        }
    }
}
