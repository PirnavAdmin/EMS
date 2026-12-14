using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Services.Logistics
{
    public interface ILogisticsReportService
    {
        Task<LogisticsReportDashboardDto> GetDashboardAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<ShipmentTrendDto>> GetShipmentTrendsAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<RevenueExpenseDto>> GetRevenueExpensesAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<ShipmentStatusDto>> GetShipmentStatusDistributionAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<VehicleUtilizationDto>> GetVehicleUtilizationAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<DriverPerformanceDto>> GetDriverPerformanceAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<DeliveryPerformanceDto>> GetDeliveryPerformanceAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<CustomerPerformanceDto>> GetCustomerPerformanceAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<TransporterPerformanceDto>> GetTransporterPerformanceAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportPagedResponseDto<ShipmentReportDto>> GetShipmentsReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportPagedResponseDto<TripExpenseReportDto>> GetTripExpensesReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportPagedResponseDto<DriverPerformanceDto>> GetDriversReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportPagedResponseDto<VehicleReportDto>> GetVehiclesReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportPagedResponseDto<CustomerReportDto>> GetCustomersReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportPagedResponseDto<TransporterPerformanceDto>> GetTransportersReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportPagedResponseDto<ProfitabilityReportDto>> GetProfitabilityReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportPagedResponseDto<PendingDeliveryReportDto>> GetPendingDeliveriesReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportPagedResponseDto<PaymentReportDto>> GetPaymentsReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportPagedResponseDto<FuelConsumptionReportDto>> GetFuelConsumptionReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportPagedResponseDto<BranchPerformanceReportDto>> GetBranchPerformanceReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportPagedResponseDto<DeliveryDelayReportDto>> GetDeliveryDelaysReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportFiltersMasterDto> GetFilterMasterDataAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken = default);
    }
}
