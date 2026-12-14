using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Repositories.Logistics
{
    public interface ILogisticsReportRepository
    {
        Task<LogisticsReportKpiDto> GetKpiSummaryAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool includeFinancials,
            CancellationToken cancellationToken = default);

        Task<bool> HasHistoricalShipmentOrInvoiceDataAsync(
            int organizationId,
            int? effectiveBranchId,
            DateTime fromUtc,
            DateTime toExclusiveUtc,
            CancellationToken cancellationToken = default);

        Task<string> GetDefaultCurrencyAsync(
            int organizationId,
            CancellationToken cancellationToken = default);

        Task<List<ShipmentTrendDto>> GetShipmentTrendsAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<RevenueExpenseDto>> GetRevenueExpensesAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<ShipmentStatusDto>> GetShipmentStatusDistributionAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<VehicleUtilizationDto>> GetVehicleUtilizationAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<DriverPerformanceDto>> GetDriverPerformanceAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<DeliveryPerformanceDto>> GetDeliveryPerformanceAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<CustomerPerformanceDto>> GetCustomerPerformanceAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<TransporterPerformanceDto>> GetTransporterPerformanceAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<(List<ShipmentReportDto> Items, int TotalRecords)> GetShipmentReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default);

        Task<(List<TripExpenseReportDto> Items, int TotalRecords)> GetTripExpenseReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default);

        Task<(List<DriverPerformanceDto> Items, int TotalRecords)> GetDriversReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default);

        Task<(List<VehicleReportDto> Items, int TotalRecords)> GetVehiclesReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default);

        Task<(List<CustomerReportDto> Items, int TotalRecords)> GetCustomersReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default);

        Task<(List<TransporterPerformanceDto> Items, int TotalRecords)> GetTransportersReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default);

        Task<(List<ProfitabilityReportDto> Items, int TotalRecords)> GetProfitabilityReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default);

        Task<(List<PendingDeliveryReportDto> Items, int TotalRecords)> GetPendingDeliveriesReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default);

        Task<(List<PaymentReportDto> Items, int TotalRecords)> GetPaymentsReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default);

        Task<(List<FuelConsumptionReportDto> Items, int TotalRecords)> GetFuelConsumptionReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default);

        Task<(List<BranchPerformanceReportDto> Items, int TotalRecords)> GetBranchPerformanceReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default);

        Task<(List<DeliveryDelayReportDto> Items, int TotalRecords)> GetDeliveryDelaysReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportFiltersMasterDto> GetFilterMasterDataAsync(
            int organizationId,
            int? restrictedBranchId,
            bool hasFinancialAccess,
            CancellationToken cancellationToken = default);
    }
}
