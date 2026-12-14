using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public partial class DriverSettlementService
    {
        // ================= A. DASHBOARD APIS =================

        public async Task<ExpensesDashboardDto> GetDashboardAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            return new ExpensesDashboardDto
            {
                ExpenseSummary = await GetExpenseSummaryAsync(user, query, ct),
                AdvanceSummary = await GetAdvanceSummaryAsync(user, query, ct),
                SettlementSummary = await GetSettlementSummaryAsync(user, query, ct),
                PendingApprovals = await GetPendingApprovalsSummaryAsync(user, query, ct),
                DriverPayableRecoverableSummary = await ComputeOutstandingDriverBalancesInternalAsync(access.OrganizationId, effectiveBranchId, query, ct),
                RecentExpenses = await GetRecentExpensesAsync(user, query, ct),
                RecentSettlements = await GetRecentSettlementsAsync(user, query, ct),
                CurrencyCode = await _repository.GetDefaultCurrencyAsync(access.OrganizationId, ct)
            };
        }

        public async Task<ExpenseStatisticsDto> GetExpenseSummaryAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var expenses = await BuildFilteredExpensesQuery(access.OrganizationId, effectiveBranchId, query).ToListAsync(ct);

            var catIds = expenses.Where(e => e.ExpenseCategoryId.HasValue).Select(e => e.ExpenseCategoryId!.Value).Distinct().ToList();
            var catNames = catIds.Count == 0
                ? new Dictionary<int, string>()
                : await _context.LogisticsExpenseCategories.AsNoTracking()
                    .Where(c => c.OrganizationId == access.OrganizationId && catIds.Contains(c.Id))
                    .ToDictionaryAsync(c => c.Id, c => c.CategoryName, ct);

            var byCat = expenses
                .GroupBy(e => new
                {
                    e.ExpenseCategoryId,
                    e.ExpenseCategory,
                    Name = e.ExpenseCategoryId.HasValue && catNames.TryGetValue(e.ExpenseCategoryId.Value, out var n) ? n : e.ExpenseCategory
                })
                .Select(g => new ExpenseCategoryReportDto
                {
                    CategoryId = g.Key.ExpenseCategoryId,
                    ExpenseType = g.Key.ExpenseCategory,
                    CategoryName = g.Key.Name,
                    ExpenseCount = g.Count(),
                    BaseAmount = Math.Round(g.Sum(x => x.BaseAmount > 0m || x.TaxAmount > 0m ? x.BaseAmount : Math.Max(0m, x.Amount - x.TaxAmount)), 2),
                    TaxAmount = Math.Round(g.Sum(x => x.TaxAmount), 2),
                    TotalAmount = Math.Round(g.Sum(x => x.Amount), 2)
                })
                .OrderByDescending(x => x.TotalAmount)
                .ToList();

            return new ExpenseStatisticsDto
            {
                TotalCount = expenses.Count,
                TotalAmount = Math.Round(expenses.Sum(e => e.Amount), 2),
                ApprovedAmount = Math.Round(expenses.Where(e => e.ApprovalStatus == "APPROVED").Sum(e => e.Amount), 2),
                PendingApprovalAmount = Math.Round(expenses.Where(e => e.ApprovalStatus == "SUBMITTED").Sum(e => e.Amount), 2),
                RejectedAmount = Math.Round(expenses.Where(e => e.ApprovalStatus == "REJECTED").Sum(e => e.Amount), 2),
                DraftAmount = Math.Round(expenses.Where(e => e.ApprovalStatus == "DRAFT").Sum(e => e.Amount), 2),
                DriverPaidAmount = Math.Round(expenses.Where(e => e.PaidBy == "DRIVER").Sum(e => e.Amount), 2),
                CompanyPaidAmount = Math.Round(expenses.Where(e => e.PaidBy == "COMPANY").Sum(e => e.Amount), 2),
                ByCategory = byCat
            };
        }

        public async Task<DriverAdvanceSummaryDto> GetAdvanceSummaryAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var advances = await LoadFilteredAdvancesAsync(access.OrganizationId, effectiveBranchId, query, ct);

            decimal issued = Math.Round(advances.Sum(a => a.IssuedAmount), 2);
            decimal adjusted = Math.Round(advances.Sum(a => a.AdjustedAmount), 2);

            return new DriverAdvanceSummaryDto
            {
                TotalRequests = advances.Count,
                TotalRequestedAmount = Math.Round(advances.Sum(a => a.RequestedAmount), 2),
                TotalApprovedAmount = Math.Round(advances.Sum(a => a.ApprovedAmount), 2),
                TotalIssuedAmount = issued,
                TotalAdjustedAmount = adjusted,
                TotalUnadjustedBalance = Math.Round(Math.Max(0m, issued - adjusted), 2)
            };
        }

        public async Task<SettlementSummaryMetricsDto> GetSettlementSummaryAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var settlements = await LoadFilteredSettlementsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var active = settlements.Where(s => s.SettlementStatus != "REJECTED" && s.SettlementStatus != "CANCELLED").ToList();

            return new SettlementSummaryMetricsDto
            {
                TotalSettlements = active.Count,
                ClosedSettlements = active.Count(s => s.SettlementStatus == "CLOSED"),
                TotalApprovedExpenses = Math.Round(active.Sum(s => s.TotalApprovedExpenses), 2),
                TotalAdvancesIssued = Math.Round(active.Sum(s => s.TotalAdvancesIssued), 2),
                TotalNetPayable = Math.Round(active.Sum(s => s.NetPayable), 2),
                TotalNetRecoverable = Math.Round(active.Sum(s => s.NetRecoverable), 2),
                TotalPaidOut = Math.Round(active.Sum(s => s.PaidAmount), 2),
                TotalRecovered = Math.Round(active.Sum(s => s.RecoveredAmount), 2),
                OutstandingPayable = Math.Round(active.Sum(s => s.OutstandingPayable), 2),
                OutstandingRecoverable = Math.Round(active.Sum(s => s.OutstandingRecoverable), 2)
            };
        }

        public async Task<PendingApprovalsSummaryDto> GetPendingApprovalsSummaryAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var expQ = BuildFilteredExpensesQuery(access.OrganizationId, effectiveBranchId, new LogisticsExpenseQueryDto
            {
                BranchId = effectiveBranchId, TripId = query.TripId, DriverId = query.DriverId, VehicleId = query.VehicleId,
                FromDate = query.FromDate, ToDate = query.ToDate
            }).Where(e => e.ApprovalStatus == "SUBMITTED");

            var pendingExps = await expQ.Select(e => e.Amount).ToListAsync(ct);

            var pendingAdvs = await LoadFilteredAdvancesAsync(access.OrganizationId, effectiveBranchId, new LogisticsExpenseQueryDto
            {
                BranchId = effectiveBranchId, TripId = query.TripId, DriverId = query.DriverId, VehicleId = query.VehicleId,
                FromDate = query.FromDate, ToDate = query.ToDate, Status = "REQUESTED"
            }, ct);

            var pendingSets = await LoadFilteredSettlementsAsync(access.OrganizationId, effectiveBranchId, new LogisticsExpenseQueryDto
            {
                BranchId = effectiveBranchId, TripId = query.TripId, DriverId = query.DriverId, VehicleId = query.VehicleId,
                FromDate = query.FromDate, ToDate = query.ToDate, Status = "SUBMITTED"
            }, ct);

            return new PendingApprovalsSummaryDto
            {
                PendingExpensesCount = pendingExps.Count,
                PendingExpensesAmount = Math.Round(pendingExps.Sum(), 2),
                PendingAdvancesCount = pendingAdvs.Count,
                PendingAdvancesAmount = Math.Round(pendingAdvs.Sum(a => a.RequestedAmount), 2),
                PendingSettlementsCount = pendingSets.Count,
                PendingSettlementsPayableAmount = Math.Round(pendingSets.Sum(s => s.NetPayable), 2)
            };
        }

        public async Task<List<OutstandingDriverBalanceDto>> GetDriverPayableRecoverableSummaryAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            return await ComputeOutstandingDriverBalancesInternalAsync(access.OrganizationId, effectiveBranchId, query, ct);
        }

        public async Task<List<TripExpenseDetailDto>> GetRecentExpensesAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var items = await BuildFilteredExpensesQuery(access.OrganizationId, effectiveBranchId, query)
                .OrderByDescending(e => e.ExpenseDate).ThenByDescending(e => e.Id)
                .Take(10)
                .ToListAsync(ct);

            return await MapExpenseDtosAsync(access.OrganizationId, items, ct);
        }

        public async Task<List<DriverSettlementDto>> GetRecentSettlementsAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var q = _context.LogisticsDriverSettlements.AsNoTracking()
                .Where(s => s.OrganizationId == access.OrganizationId && !s.IsDeleted);

            if (effectiveBranchId.HasValue) q = q.Where(s => s.BranchId == effectiveBranchId.Value);
            if (query.TripId.HasValue) q = q.Where(s => s.TripId == query.TripId.Value);
            if (query.DriverId.HasValue) q = q.Where(s => s.DriverProfileId == query.DriverId.Value);
            if (query.VehicleId.HasValue) q = q.Where(s => s.VehicleId == query.VehicleId.Value);
            if (!string.IsNullOrWhiteSpace(query.Status)) q = q.Where(s => s.SettlementStatus == query.Status.Trim().ToUpperInvariant());

            var items = await q.OrderByDescending(s => s.SettlementDate).ThenByDescending(s => s.Id).Take(10).ToListAsync(ct);
            return await MapSettlementDtosAsync(access.OrganizationId, items, ct);
        }

        // ================= G. 12 REPORT APIS =================

        public Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetTripExpenseReportAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
            => GetExpensesAsync(user, query, ct);

        public async Task<ExpensePagedResponseDto<DriverExpenseReportDto>> GetDriverExpenseReportAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var expenses = await BuildFilteredExpensesQuery(access.OrganizationId, effectiveBranchId, query)
                .Where(e => e.DriverProfileId != null)
                .ToListAsync(ct);

            var driverMap = await _repository.GetDriverNameMapAsync(access.OrganizationId, ct);

            var rows = expenses
                .GroupBy(e => e.DriverProfileId!.Value)
                .Select(g => new DriverExpenseReportDto
                {
                    DriverId = g.Key,
                    DriverName = driverMap.TryGetValue(g.Key, out var drv) ? drv.Name : $"Driver #{g.Key}",
                    ExpenseCount = g.Count(),
                    DriverPaidAmount = Math.Round(g.Where(x => x.PaidBy == "DRIVER").Sum(x => x.Amount), 2),
                    CompanyPaidAmount = Math.Round(g.Where(x => x.PaidBy == "COMPANY").Sum(x => x.Amount), 2),
                    TotalExpenseAmount = Math.Round(g.Sum(x => x.Amount), 2),
                    ApprovedAmount = Math.Round(g.Where(x => x.ApprovalStatus == "APPROVED").Sum(x => x.Amount), 2),
                    PendingAmount = Math.Round(g.Where(x => x.ApprovalStatus == "SUBMITTED").Sum(x => x.Amount), 2)
                })
                .OrderByDescending(r => r.TotalExpenseAmount)
                .ToList();

            return PaginateList(rows, query, "Driver expense report retrieved successfully");
        }

        public async Task<ExpensePagedResponseDto<ExpenseCategoryReportDto>> GetExpenseCategoryReportAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var stats = await GetExpenseSummaryAsync(user, query, ct);
            return PaginateList(stats.ByCategory, query, "Expense category report retrieved successfully");
        }

        public Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetPendingExpenseApprovalReportAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            query.Status = "SUBMITTED";
            return GetExpensesAsync(user, query, ct);
        }

        public Task<ExpensePagedResponseDto<DriverAdvanceDto>> GetDriverAdvanceReportAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
            => GetAdvancesAsync(user, query, ct);

        public async Task<ExpensePagedResponseDto<AdvanceUtilizationReportDto>> GetAdvanceUtilizationReportAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var advances = (await LoadFilteredAdvancesAsync(access.OrganizationId, effectiveBranchId, query, ct))
                .Where(a => a.IssuedAmount > 0m)
                .ToList();

            var driverMap = await _repository.GetDriverNameMapAsync(access.OrganizationId, ct);
            var tripMap = await _repository.GetTripNumberMapAsync(access.OrganizationId, ct);

            var rows = advances.Select(a =>
            {
                decimal unused = Math.Round(Math.Max(0m, a.IssuedAmount - a.AdjustedAmount), 2);
                decimal utilPct = a.IssuedAmount > 0m ? Math.Round(a.AdjustedAmount / a.IssuedAmount * 100m, 2) : 0m;

                return new AdvanceUtilizationReportDto
                {
                    DriverAdvanceId = a.Id,
                    AdvanceNumber = a.AdvanceNumber,
                    DriverId = a.DriverProfileId,
                    DriverName = driverMap.TryGetValue(a.DriverProfileId, out var drv) ? drv.Name : $"Driver #{a.DriverProfileId}",
                    TripId = a.TripId,
                    TripNumber = a.TripId.HasValue && tripMap.TryGetValue(a.TripId.Value, out var tn) ? tn : null,
                    AdvanceDate = a.AdvanceDate,
                    IssuedAmount = a.IssuedAmount,
                    AdjustedAmount = a.AdjustedAmount,
                    UnusedBalance = unused,
                    UtilizationPercentage = utilPct,
                    Status = a.Status
                };
            }).OrderByDescending(r => r.AdvanceDate).ToList();

            return PaginateList(rows, query, "Advance utilization report retrieved successfully");
        }

        public Task<ExpensePagedResponseDto<DriverSettlementDto>> GetDriverSettlementReportAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
            => GetSettlementsAsync(user, query, ct);

        public async Task<ExpensePagedResponseDto<DriverSettlementDto>> GetDriverPayableReportAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var items = (await LoadFilteredSettlementsAsync(access.OrganizationId, effectiveBranchId, query, ct))
                .Where(s => s.SettlementStatus != "REJECTED" && s.SettlementStatus != "CANCELLED" && s.NetPayable > 0m)
                .OrderByDescending(s => s.OutstandingPayable).ThenByDescending(s => s.SettlementDate)
                .ToList();

            var mapped = await MapSettlementDtosAsync(access.OrganizationId, items, ct);
            return PaginateList(mapped, query, "Driver payable settlements report retrieved successfully");
        }

        public async Task<ExpensePagedResponseDto<DriverSettlementDto>> GetDriverRecoverableReportAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var items = (await LoadFilteredSettlementsAsync(access.OrganizationId, effectiveBranchId, query, ct))
                .Where(s => s.SettlementStatus != "REJECTED" && s.SettlementStatus != "CANCELLED" && s.NetRecoverable > 0m)
                .OrderByDescending(s => s.OutstandingRecoverable).ThenByDescending(s => s.SettlementDate)
                .ToList();

            var mapped = await MapSettlementDtosAsync(access.OrganizationId, items, ct);
            return PaginateList(mapped, query, "Driver recoverable settlements report retrieved successfully");
        }

        public Task<ExpensePagedResponseDto<SettlementPaymentDto>> GetSettlementPaymentReportAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
            => GetSettlementPaymentsAsync(user, query, ct);

        public async Task<ExpensePagedResponseDto<BranchExpenseReportDto>> GetBranchExpenseReportAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var expenses = await BuildFilteredExpensesQuery(access.OrganizationId, effectiveBranchId, query).ToListAsync(ct);
            var advances = await LoadFilteredAdvancesAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var settlements = await LoadFilteredSettlementsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var branchMap = await _repository.GetBranchNameMapAsync(access.OrganizationId, ct);

            var branchIds = expenses.Where(e => e.BranchId.HasValue).Select(e => e.BranchId!.Value)
                .Concat(advances.Where(a => a.BranchId.HasValue).Select(a => a.BranchId!.Value))
                .Concat(settlements.Where(s => s.BranchId.HasValue).Select(s => s.BranchId!.Value))
                .Distinct()
                .ToList();

            var rows = branchIds.Select(bid =>
            {
                var bExps = expenses.Where(e => e.BranchId == bid).ToList();
                var bAdvs = advances.Where(a => a.BranchId == bid).ToList();
                var bSets = settlements.Where(s => s.BranchId == bid && s.SettlementStatus != "REJECTED" && s.SettlementStatus != "CANCELLED").ToList();

                return new BranchExpenseReportDto
                {
                    BranchId = bid,
                    BranchName = branchMap.TryGetValue(bid, out var bn) ? bn : $"Branch #{bid}",
                    ExpenseCount = bExps.Count,
                    TotalExpenses = Math.Round(bExps.Sum(e => e.Amount), 2),
                    ApprovedExpenses = Math.Round(bExps.Where(e => e.ApprovalStatus == "APPROVED").Sum(e => e.Amount), 2),
                    AdvancesIssued = Math.Round(bAdvs.Sum(a => a.IssuedAmount), 2),
                    SettlementNetPayable = Math.Round(bSets.Sum(s => s.NetPayable), 2)
                };
            }).OrderByDescending(r => r.TotalExpenses).ToList();

            return PaginateList(rows, query, "Branch-wise expense report retrieved successfully");
        }

        public async Task<ExpensePagedResponseDto<MonthlyExpenseReportDto>> GetMonthlyExpenseReportAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var expenses = await BuildFilteredExpensesQuery(access.OrganizationId, effectiveBranchId, query).ToListAsync(ct);
            var advances = await LoadFilteredAdvancesAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var settlements = (await LoadFilteredSettlementsAsync(access.OrganizationId, effectiveBranchId, query, ct))
                .Where(s => s.SettlementStatus != "REJECTED" && s.SettlementStatus != "CANCELLED").ToList();

            var periods = new HashSet<(int Year, int Month)>();
            foreach (var e in expenses) periods.Add((e.ExpenseDate.Year, e.ExpenseDate.Month));
            foreach (var a in advances) periods.Add((a.AdvanceDate.Year, a.AdvanceDate.Month));
            foreach (var s in settlements) periods.Add((s.SettlementDate.Year, s.SettlementDate.Month));

            var rows = periods.OrderBy(p => p.Year).ThenBy(p => p.Month).Select(p =>
            {
                var mExp = expenses.Where(e => e.ExpenseDate.Year == p.Year && e.ExpenseDate.Month == p.Month).ToList();
                var mAdv = advances.Where(a => a.AdvanceDate.Year == p.Year && a.AdvanceDate.Month == p.Month).ToList();
                var mSet = settlements.Where(s => s.SettlementDate.Year == p.Year && s.SettlementDate.Month == p.Month).ToList();

                return new MonthlyExpenseReportDto
                {
                    Period = $"{p.Year:D4}-{p.Month:D2}",
                    ExpenseCount = mExp.Count,
                    TotalExpenses = Math.Round(mExp.Sum(e => e.Amount), 2),
                    ApprovedExpenses = Math.Round(mExp.Where(e => e.ApprovalStatus == "APPROVED").Sum(e => e.Amount), 2),
                    AdvancesIssued = Math.Round(mAdv.Sum(a => a.IssuedAmount), 2),
                    SettlementsPayable = Math.Round(mSet.Sum(s => s.NetPayable), 2),
                    SettlementsRecoverable = Math.Round(mSet.Sum(s => s.NetRecoverable), 2)
                };
            }).ToList();

            return PaginateList(rows, query, "Monthly expense summary retrieved successfully");
        }

        // ================= PRIVATE DASHBOARD / REPORT HELPERS =================

        private async Task<List<DriverAdvance>> LoadFilteredAdvancesAsync(
            int organizationId, int? effectiveBranchId, LogisticsExpenseQueryDto query, CancellationToken ct)
        {
            var q = _context.LogisticsDriverAdvances.AsNoTracking()
                .Where(a => a.OrganizationId == organizationId && !a.IsDeleted);

            if (effectiveBranchId.HasValue) q = q.Where(a => a.BranchId == effectiveBranchId.Value);
            if (query.TripId.HasValue) q = q.Where(a => a.TripId == query.TripId.Value);
            if (query.DriverId.HasValue) q = q.Where(a => a.DriverProfileId == query.DriverId.Value);
            if (query.VehicleId.HasValue) q = q.Where(a => a.VehicleId == query.VehicleId.Value);
            if (query.EffectiveFromUtc.HasValue) q = q.Where(a => a.AdvanceDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue) q = q.Where(a => a.AdvanceDate < query.EffectiveToExclusiveUtc.Value);
            if (!string.IsNullOrWhiteSpace(query.Status)) q = q.Where(a => a.Status == query.Status.Trim().ToUpperInvariant());

            return await q.ToListAsync(ct);
        }

        private async Task<List<DriverSettlement>> LoadFilteredSettlementsAsync(
            int organizationId, int? effectiveBranchId, LogisticsExpenseQueryDto query, CancellationToken ct)
        {
            var q = _context.LogisticsDriverSettlements.AsNoTracking()
                .Where(s => s.OrganizationId == organizationId && !s.IsDeleted);

            if (effectiveBranchId.HasValue) q = q.Where(s => s.BranchId == effectiveBranchId.Value);
            if (query.TripId.HasValue) q = q.Where(s => s.TripId == query.TripId.Value);
            if (query.DriverId.HasValue) q = q.Where(s => s.DriverProfileId == query.DriverId.Value);
            if (query.VehicleId.HasValue) q = q.Where(s => s.VehicleId == query.VehicleId.Value);
            if (query.EffectiveFromUtc.HasValue) q = q.Where(s => s.SettlementDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue) q = q.Where(s => s.SettlementDate < query.EffectiveToExclusiveUtc.Value);
            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                var st = query.Status.Trim().ToUpperInvariant();
                q = q.Where(s => s.SettlementStatus == st || s.PaymentStatus == st);
            }

            return await q.ToListAsync(ct);
        }

        private async Task<List<OutstandingDriverBalanceDto>> ComputeOutstandingDriverBalancesInternalAsync(
            int organizationId, int? effectiveBranchId, LogisticsExpenseQueryDto query, CancellationToken ct)
        {
            var settlements = (await LoadFilteredSettlementsAsync(organizationId, effectiveBranchId, query, ct))
                .Where(s => s.SettlementStatus != "REJECTED" && s.SettlementStatus != "CANCELLED")
                .ToList();

            var advances = (await LoadFilteredAdvancesAsync(organizationId, effectiveBranchId, query, ct))
                .Where(a => a.Status != "REJECTED" && a.Status != "CANCELLED")
                .ToList();

            var driverMap = await _repository.GetDriverNameMapAsync(organizationId, ct);
            var driverIds = settlements.Select(s => s.DriverProfileId)
                .Concat(advances.Select(a => a.DriverProfileId))
                .Distinct()
                .ToList();

            return driverIds.Select(did =>
            {
                var dSets = settlements.Where(s => s.DriverProfileId == did).ToList();
                var dAdvs = advances.Where(a => a.DriverProfileId == did).ToList();

                return new OutstandingDriverBalanceDto
                {
                    DriverId = did,
                    DriverName = driverMap.TryGetValue(did, out var drv) ? drv.Name : $"Driver #{did}",
                    SettlementCount = dSets.Count,
                    TotalNetPayable = Math.Round(dSets.Sum(s => s.NetPayable), 2),
                    TotalPaid = Math.Round(dSets.Sum(s => s.PaidAmount), 2),
                    OutstandingPayable = Math.Round(dSets.Sum(s => s.OutstandingPayable), 2),
                    TotalNetRecoverable = Math.Round(dSets.Sum(s => s.NetRecoverable), 2),
                    TotalRecovered = Math.Round(dSets.Sum(s => s.RecoveredAmount), 2),
                    OutstandingRecoverable = Math.Round(dSets.Sum(s => s.OutstandingRecoverable), 2),
                    AvailableAdvanceBalance = Math.Round(dAdvs.Sum(a => Math.Max(0m, a.IssuedAmount - a.AdjustedAmount)), 2)
                };
            }).OrderByDescending(b => b.OutstandingPayable + b.OutstandingRecoverable).ToList();
        }

        private static ExpensePagedResponseDto<T> PaginateList<T>(List<T> items, LogisticsExpenseQueryDto query, string message)
        {
            var pageItems = items.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
            return BuildPagedResponse(pageItems, query.Page, query.PageSize, items.Count, message);
        }
    }
}
