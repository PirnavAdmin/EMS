using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Repositories.Logistics;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class LogisticsReportService : ILogisticsReportService
    {
        private readonly ILogisticsReportRepository _repository;
        private readonly ILogisticsReportAccessResolver _accessResolver;

        public LogisticsReportService(
            ILogisticsReportRepository repository,
            ILogisticsReportAccessResolver accessResolver)
        {
            _repository = repository;
            _accessResolver = accessResolver;
        }

        public async Task<LogisticsReportDashboardDto> GetDashboardAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            ValidateFilter(filter);
            var access = await _accessResolver.ResolveAsync(user, filter.BranchId, requireFinancialAccess: false, cancellationToken);

            var currentKpi = await _repository.GetKpiSummaryAsync(
                access.OrganizationId,
                access.EffectiveBranchId,
                filter,
                includeFinancials: access.HasFinancialAccess,
                cancellationToken);

            var currency = await _repository.GetDefaultCurrencyAsync(access.OrganizationId, cancellationToken);

            var dashboard = new LogisticsReportDashboardDto
            {
                TotalShipments = currentKpi.TotalShipments,
                CompletedShipments = currentKpi.CompletedShipments,
                InTransitShipments = currentKpi.InTransitShipments,
                PendingShipments = currentKpi.PendingShipments,
                CancelledShipments = currentKpi.CancelledShipments,
                TotalRevenue = currentKpi.TotalRevenue,
                TotalExpenses = currentKpi.TotalExpenses,
                GrossProfit = currentKpi.GrossProfit,
                OutstandingPayments = currentKpi.OutstandingPayments,
                OnTimeDeliveryPercentage = currentKpi.OnTimeDeliveryPercentage,
                HasFinancialAccess = access.HasFinancialAccess,
                Currency = currency
            };

            if (filter.FromDate.HasValue && filter.ToDate.HasValue)
            {
                var fromDate = filter.FromDate.Value.Date;
                var toDate = filter.ToDate.Value.Date;
                int periodDays = (toDate - fromDate).Days + 1;

                var prevTo = fromDate.AddDays(-1);
                var prevFrom = prevTo.AddDays(-(periodDays - 1));

                bool hasHistorical = await _repository.HasHistoricalShipmentOrInvoiceDataAsync(
                    access.OrganizationId,
                    access.EffectiveBranchId,
                    prevFrom,
                    fromDate,
                    cancellationToken);

                if (hasHistorical)
                {
                    var prevFilter = CloneFilterWithDates(filter, prevFrom, prevTo);
                    var prevKpi = await _repository.GetKpiSummaryAsync(
                        access.OrganizationId,
                        access.EffectiveBranchId,
                        prevFilter,
                        includeFinancials: access.HasFinancialAccess,
                        cancellationToken);

                    dashboard.PreviousPeriodComparison = new LogisticsDashboardComparisonDto
                    {
                        HasReliableHistoricalData = true,
                        PreviousFromDate = prevFrom,
                        PreviousToDate = prevTo,
                        PreviousTotalShipments = prevKpi.TotalShipments,
                        PreviousCompletedShipments = prevKpi.CompletedShipments,
                        PreviousTotalRevenue = prevKpi.TotalRevenue,
                        PreviousTotalExpenses = prevKpi.TotalExpenses,
                        PreviousGrossProfit = prevKpi.GrossProfit,
                        PreviousOnTimeDeliveryPercentage = prevKpi.OnTimeDeliveryPercentage,
                        TotalShipmentsChangePercentage = CalculatePercentChange(prevKpi.TotalShipments, currentKpi.TotalShipments),
                        CompletedShipmentsChangePercentage = CalculatePercentChange(prevKpi.CompletedShipments, currentKpi.CompletedShipments),
                        RevenueChangePercentage = access.HasFinancialAccess
                            ? CalculatePercentChange(prevKpi.TotalRevenue, currentKpi.TotalRevenue)
                            : null,
                        ExpensesChangePercentage = access.HasFinancialAccess
                            ? CalculatePercentChange(prevKpi.TotalExpenses, currentKpi.TotalExpenses)
                            : null,
                        GrossProfitChangePercentage = access.HasFinancialAccess
                            ? CalculatePercentChange(prevKpi.GrossProfit, currentKpi.GrossProfit)
                            : null,
                        OnTimeDeliveryChangePoints = Math.Round(currentKpi.OnTimeDeliveryPercentage - prevKpi.OnTimeDeliveryPercentage, 2)
                    };
                }
                else
                {
                    dashboard.PreviousPeriodComparison = new LogisticsDashboardComparisonDto
                    {
                        HasReliableHistoricalData = false,
                        PreviousFromDate = prevFrom,
                        PreviousToDate = prevTo
                    };
                }
            }

            return dashboard;
        }

        public async Task<List<ShipmentTrendDto>> GetShipmentTrendsAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            ValidateFilter(filter);
            var access = await _accessResolver.ResolveAsync(user, filter.BranchId, requireFinancialAccess: false, cancellationToken);
            return await _repository.GetShipmentTrendsAsync(access.OrganizationId, access.EffectiveBranchId, filter, cancellationToken);
        }

        public async Task<List<RevenueExpenseDto>> GetRevenueExpensesAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            ValidateFilter(filter);
            var access = await _accessResolver.ResolveAsync(user, filter.BranchId, requireFinancialAccess: true, cancellationToken);
            return await _repository.GetRevenueExpensesAsync(access.OrganizationId, access.EffectiveBranchId, filter, cancellationToken);
        }

        public async Task<List<ShipmentStatusDto>> GetShipmentStatusDistributionAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            ValidateFilter(filter);
            var access = await _accessResolver.ResolveAsync(user, filter.BranchId, requireFinancialAccess: false, cancellationToken);
            return await _repository.GetShipmentStatusDistributionAsync(access.OrganizationId, access.EffectiveBranchId, filter, cancellationToken);
        }

        public async Task<List<VehicleUtilizationDto>> GetVehicleUtilizationAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            ValidateFilter(filter);
            var access = await _accessResolver.ResolveAsync(user, filter.BranchId, requireFinancialAccess: false, cancellationToken);
            return await _repository.GetVehicleUtilizationAsync(access.OrganizationId, access.EffectiveBranchId, filter, cancellationToken);
        }

        public async Task<List<DriverPerformanceDto>> GetDriverPerformanceAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            ValidateFilter(filter);
            var access = await _accessResolver.ResolveAsync(user, filter.BranchId, requireFinancialAccess: false, cancellationToken);
            return await _repository.GetDriverPerformanceAsync(access.OrganizationId, access.EffectiveBranchId, filter, cancellationToken);
        }

        public async Task<List<DeliveryPerformanceDto>> GetDeliveryPerformanceAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            ValidateFilter(filter);
            var access = await _accessResolver.ResolveAsync(user, filter.BranchId, requireFinancialAccess: false, cancellationToken);
            return await _repository.GetDeliveryPerformanceAsync(access.OrganizationId, access.EffectiveBranchId, filter, cancellationToken);
        }

        public async Task<List<CustomerPerformanceDto>> GetCustomerPerformanceAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            ValidateFilter(filter);
            var access = await _accessResolver.ResolveAsync(user, filter.BranchId, requireFinancialAccess: true, cancellationToken);
            return await _repository.GetCustomerPerformanceAsync(access.OrganizationId, access.EffectiveBranchId, filter, cancellationToken);
        }

        public async Task<List<TransporterPerformanceDto>> GetTransporterPerformanceAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            ValidateFilter(filter);
            var access = await _accessResolver.ResolveAsync(user, filter.BranchId, requireFinancialAccess: true, cancellationToken);
            return await _repository.GetTransporterPerformanceAsync(access.OrganizationId, access.EffectiveBranchId, filter, cancellationToken);
        }

        public Task<LogisticsReportPagedResponseDto<ShipmentReportDto>> GetShipmentsReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
            ExecutePagedReportAsync(
                user, filter, requireFinancialAccess: false,
                (orgId, branchId, f, ct) => _repository.GetShipmentReportAsync(orgId, branchId, f, applyPagination: true, null, ct),
                cancellationToken);

        public Task<LogisticsReportPagedResponseDto<TripExpenseReportDto>> GetTripExpensesReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
            ExecutePagedReportAsync(
                user, filter, requireFinancialAccess: true,
                (orgId, branchId, f, ct) => _repository.GetTripExpenseReportAsync(orgId, branchId, f, applyPagination: true, null, ct),
                cancellationToken);

        public Task<LogisticsReportPagedResponseDto<DriverPerformanceDto>> GetDriversReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
            ExecutePagedReportAsync(
                user, filter, requireFinancialAccess: false,
                (orgId, branchId, f, ct) => _repository.GetDriversReportAsync(orgId, branchId, f, applyPagination: true, null, ct),
                cancellationToken);

        public Task<LogisticsReportPagedResponseDto<VehicleReportDto>> GetVehiclesReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
            ExecutePagedReportAsync(
                user, filter, requireFinancialAccess: false,
                (orgId, branchId, f, ct) => _repository.GetVehiclesReportAsync(orgId, branchId, f, applyPagination: true, null, ct),
                cancellationToken);

        public Task<LogisticsReportPagedResponseDto<CustomerReportDto>> GetCustomersReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
            ExecutePagedReportAsync(
                user, filter, requireFinancialAccess: true,
                (orgId, branchId, f, ct) => _repository.GetCustomersReportAsync(orgId, branchId, f, applyPagination: true, null, ct),
                cancellationToken);

        public Task<LogisticsReportPagedResponseDto<TransporterPerformanceDto>> GetTransportersReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
            ExecutePagedReportAsync(
                user, filter, requireFinancialAccess: true,
                (orgId, branchId, f, ct) => _repository.GetTransportersReportAsync(orgId, branchId, f, applyPagination: true, null, ct),
                cancellationToken);

        public Task<LogisticsReportPagedResponseDto<ProfitabilityReportDto>> GetProfitabilityReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
            ExecutePagedReportAsync(
                user, filter, requireFinancialAccess: true,
                (orgId, branchId, f, ct) => _repository.GetProfitabilityReportAsync(orgId, branchId, f, applyPagination: true, null, ct),
                cancellationToken);

        public Task<LogisticsReportPagedResponseDto<PendingDeliveryReportDto>> GetPendingDeliveriesReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
            ExecutePagedReportAsync(
                user, filter, requireFinancialAccess: false,
                (orgId, branchId, f, ct) => _repository.GetPendingDeliveriesReportAsync(orgId, branchId, f, applyPagination: true, null, ct),
                cancellationToken);

        public Task<LogisticsReportPagedResponseDto<PaymentReportDto>> GetPaymentsReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
            ExecutePagedReportAsync(
                user, filter, requireFinancialAccess: true,
                (orgId, branchId, f, ct) => _repository.GetPaymentsReportAsync(orgId, branchId, f, applyPagination: true, null, ct),
                cancellationToken);

        public Task<LogisticsReportPagedResponseDto<FuelConsumptionReportDto>> GetFuelConsumptionReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
            ExecutePagedReportAsync(
                user, filter, requireFinancialAccess: false,
                (orgId, branchId, f, ct) => _repository.GetFuelConsumptionReportAsync(orgId, branchId, f, applyPagination: true, null, ct),
                cancellationToken);

        public Task<LogisticsReportPagedResponseDto<BranchPerformanceReportDto>> GetBranchPerformanceReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
            ExecutePagedReportAsync(
                user, filter, requireFinancialAccess: true,
                (orgId, branchId, f, ct) => _repository.GetBranchPerformanceReportAsync(orgId, branchId, f, applyPagination: true, null, ct),
                cancellationToken);

        public Task<LogisticsReportPagedResponseDto<DeliveryDelayReportDto>> GetDeliveryDelaysReportAsync(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
            ExecutePagedReportAsync(
                user, filter, requireFinancialAccess: false,
                (orgId, branchId, f, ct) => _repository.GetDeliveryDelaysReportAsync(orgId, branchId, f, applyPagination: true, null, ct),
                cancellationToken);

        public async Task<LogisticsReportFiltersMasterDto> GetFilterMasterDataAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken = default)
        {
            var access = await _accessResolver.ResolveAsync(user, requestedBranchId: null, requireFinancialAccess: false, cancellationToken);
            return await _repository.GetFilterMasterDataAsync(
                access.OrganizationId,
                access.RestrictedBranchId,
                access.HasFinancialAccess,
                cancellationToken);
        }

        private async Task<LogisticsReportPagedResponseDto<T>> ExecutePagedReportAsync<T>(
            ClaimsPrincipal user,
            LogisticsReportFilterDto filter,
            bool requireFinancialAccess,
            Func<int, int?, LogisticsReportFilterDto, CancellationToken, Task<(List<T> Items, int TotalRecords)>> queryFunc,
            CancellationToken cancellationToken)
        {
            ValidateFilter(filter);
            var access = await _accessResolver.ResolveAsync(user, filter.BranchId, requireFinancialAccess, cancellationToken);

            var (items, totalRecords) = await queryFunc(access.OrganizationId, access.EffectiveBranchId, filter, cancellationToken);
            int totalPages = totalRecords == 0 ? 0 : (int)Math.Ceiling((double)totalRecords / filter.PageSize);

            return new LogisticsReportPagedResponseDto<T>
            {
                Success = true,
                Message = "Report retrieved successfully",
                Data = items,
                Pagination = new ReportPaginationDto
                {
                    PageNumber = filter.PageNumber,
                    PageSize = filter.PageSize,
                    TotalRecords = totalRecords,
                    TotalPages = totalPages
                }
            };
        }

        public static void ValidateFilter(LogisticsReportFilterDto filter)
        {
            if (filter == null) throw new ArgumentNullException(nameof(filter));

            var results = new List<ValidationResult>();
            var ctx = new ValidationContext(filter);
            if (!Validator.TryValidateObject(filter, ctx, results, validateAllProperties: true))
            {
                throw new ArgumentException(string.Join(" ", results.Select(r => r.ErrorMessage)));
            }
        }

        private static LogisticsReportFilterDto CloneFilterWithDates(
            LogisticsReportFilterDto source,
            DateTime fromDate,
            DateTime toDate)
        {
            return new LogisticsReportFilterDto
            {
                FromDate = fromDate,
                ToDate = toDate,
                BranchId = source.BranchId,
                LocationId = source.LocationId,
                TransporterId = source.TransporterId,
                VehicleId = source.VehicleId,
                DriverId = source.DriverId,
                CustomerId = source.CustomerId,
                ShipmentStatus = source.ShipmentStatus,
                PaymentStatus = source.PaymentStatus,
                DeliveryStatus = source.DeliveryStatus,
                Search = source.Search,
                PageNumber = 1,
                PageSize = source.PageSize
            };
        }

        private static decimal? CalculatePercentChange(decimal? previous, decimal? current)
        {
            if (!previous.HasValue || !current.HasValue || previous.Value == 0m)
                return null;

            return Math.Round((current.Value - previous.Value) / Math.Abs(previous.Value) * 100m, 2);
        }
    }
}
