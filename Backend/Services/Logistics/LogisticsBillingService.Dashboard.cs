using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Repositories.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public partial class LogisticsBillingService
    {
        private sealed class FinalizedInvoiceSnapshot
        {
            public LogisticsInvoice Invoice { get; init; } = null!;
            public string CustomerName { get; init; } = string.Empty;
            public string CustomerCode { get; init; } = string.Empty;
            public string? CustomerGstin { get; init; }
            public string? BranchName { get; init; }
            public decimal CreditAmount { get; init; }
            public decimal DebitAmount { get; init; }
            public decimal NetAmount { get; init; }
            public decimal PaidAmount { get; init; }
            public decimal OutstandingAmount { get; init; }
            public string EffectivePaymentStatus { get; init; } = string.Empty;
            public int OverdueDays { get; init; }
            public string AgeingBucket { get; init; } = string.Empty;
        }

        // ================= A. DASHBOARD KPIs & ANALYTICS =================

        public async Task<BillingDashboardKpiDto> GetDashboardAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var invoices = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var bills = await LoadFinalizedTransporterBillsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var currency = await _helper.GetDefaultCurrencyAsync(access.OrganizationId, ct);

            decimal totalInvValue = Math.Round(invoices.Sum(x => x.NetAmount), 2);
            decimal paidAmt = Math.Round(invoices.Sum(x => x.PaidAmount), 2);
            decimal outstandingAmt = Math.Round(invoices.Sum(x => x.OutstandingAmount), 2);
            decimal overdueAmt = Math.Round(invoices.Where(x => x.OverdueDays > 0).Sum(x => x.OutstandingAmount), 2);

            decimal cgstTotal = Math.Round(invoices.Sum(x => x.Invoice.CgstAmount), 2);
            decimal sgstTotal = Math.Round(invoices.Sum(x => x.Invoice.SgstAmount), 2);
            decimal igstTotal = Math.Round(invoices.Sum(x => x.Invoice.IgstAmount), 2);
            decimal totalTax = Math.Round(invoices.Sum(x => x.Invoice.TaxAmount), 2);

            decimal totalTransPayable = Math.Round(bills.Sum(GetEffectiveBillPayable), 2);
            decimal totalTransPaid = Math.Round(bills.Sum(b => b.PaidAmount), 2);
            decimal pendingTrans = Math.Round(bills.Sum(b => Math.Max(0m, GetEffectiveBillPayable(b) - b.PaidAmount)), 2);

            return new BillingDashboardKpiDto
            {
                TotalInvoices = invoices.Count,
                TotalInvoiceValue = totalInvValue,
                PaidAmount = paidAmt,
                OutstandingAmount = outstandingAmt,
                OverdueAmount = overdueAmt,
                TotalTransporterBills = bills.Count,
                TotalTransporterPayable = totalTransPayable,
                TotalTransporterPaid = totalTransPaid,
                PendingTransporterPayments = pendingTrans,
                TotalTaxAmount = totalTax,
                CgstTotal = cgstTotal,
                SgstTotal = sgstTotal,
                IgstTotal = igstTotal,
                Currency = currency
            };
        }

        public async Task<List<BillingMonthlyTrendDto>> GetMonthlyTrendAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var invoices = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var bills = await LoadFinalizedTransporterBillsAsync(access.OrganizationId, effectiveBranchId, query, ct);

            var custPaysQuery = _context.LogisticsInvoicePayments.AsNoTracking()
                .Where(p => p.OrganizationId == access.OrganizationId &&
                            !p.IsDeleted &&
                            LogisticsBillingHelper.ValidInvoicePaymentStatuses.Contains(p.PaymentStatus));

            if (effectiveBranchId.HasValue)
            {
                var br = effectiveBranchId.Value;
                custPaysQuery = custPaysQuery.Where(p => p.Invoice != null && p.Invoice.BranchId == br);
            }
            if (query.EffectiveFromUtc.HasValue)
                custPaysQuery = custPaysQuery.Where(p => p.PaymentDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue)
                custPaysQuery = custPaysQuery.Where(p => p.PaymentDate < query.EffectiveToExclusiveUtc.Value);
            if (query.CustomerId.HasValue)
                custPaysQuery = custPaysQuery.Where(p => p.CustomerId == query.CustomerId.Value);

            var rawCustPays = query.TransporterId.HasValue
                ? new List<(DateTime PaymentDate, decimal Amount)>()
                : (await custPaysQuery.Select(p => new { p.Id, p.PaymentDate, p.Amount, p.ExternalTransactionRef }).ToListAsync(ct))
                    .DeduplicatePaymentsByRef(x => x.Id, x => x.PaymentDate, x => x.Amount, x => x.ExternalTransactionRef);

            var transPaysQuery = _context.LogisticsTransporterPayments.AsNoTracking()
                .Where(p => p.OrganizationId == access.OrganizationId && !p.IsDeleted && p.Status != "REVERSED");

            if (effectiveBranchId.HasValue)
                transPaysQuery = transPaysQuery.Where(p => p.BranchId == effectiveBranchId.Value);
            if (query.EffectiveFromUtc.HasValue)
                transPaysQuery = transPaysQuery.Where(p => p.PaymentDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue)
                transPaysQuery = transPaysQuery.Where(p => p.PaymentDate < query.EffectiveToExclusiveUtc.Value);
            if (query.TransporterId.HasValue)
                transPaysQuery = transPaysQuery.Where(p => p.TransporterId == query.TransporterId.Value);

            var rawTransPays = query.CustomerId.HasValue
                ? new List<(DateTime PaymentDate, decimal Amount)>()
                : (await transPaysQuery.Select(p => new { p.PaymentDate, p.AmountPaid }).ToListAsync(ct))
                    .Select(x => (PaymentDate: x.PaymentDate, Amount: x.AmountPaid)).ToList();

            var periods = new HashSet<(int Year, int Month)>();
            foreach (var i in invoices) periods.Add((i.Invoice.InvoiceDate.Year, i.Invoice.InvoiceDate.Month));
            foreach (var b in bills) periods.Add((b.SettlementDate.Year, b.SettlementDate.Month));
            foreach (var cp in rawCustPays) periods.Add((cp.PaymentDate.Year, cp.PaymentDate.Month));
            foreach (var tp in rawTransPays) periods.Add((tp.PaymentDate.Year, tp.PaymentDate.Month));

            return periods.OrderBy(p => p.Year).ThenBy(p => p.Month).Select(p =>
            {
                var monthInv = invoices.Where(i => i.Invoice.InvoiceDate.Year == p.Year && i.Invoice.InvoiceDate.Month == p.Month).ToList();
                var monthBills = bills.Where(b => b.SettlementDate.Year == p.Year && b.SettlementDate.Month == p.Month).ToList();
                var collected = rawCustPays.Where(c => c.PaymentDate.Year == p.Year && c.PaymentDate.Month == p.Month).Sum(c => c.Amount);
                var transPaid = rawTransPays.Where(t => t.PaymentDate.Year == p.Year && t.PaymentDate.Month == p.Month).Sum(t => t.Amount);

                return new BillingMonthlyTrendDto
                {
                    Period = $"{p.Year:D4}-{p.Month:D2}",
                    InvoiceCount = monthInv.Count,
                    TotalBilled = Math.Round(monthInv.Sum(i => i.NetAmount), 2),
                    TotalCollected = Math.Round(collected, 2),
                    TransporterBilled = Math.Round(monthBills.Sum(GetEffectiveBillPayable), 2),
                    TransporterPaid = Math.Round(transPaid, 2),
                    TotalTax = Math.Round(monthInv.Sum(i => i.Invoice.TaxAmount), 2)
                };
            }).ToList();
        }

        public async Task<List<BillingPaymentStatusDto>> GetPaymentStatusDistributionAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var invoices = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);

            int totalCount = invoices.Count;
            return invoices
                .GroupBy(i => i.EffectivePaymentStatus)
                .Select(g => new BillingPaymentStatusDto
                {
                    PaymentStatus = g.Key,
                    InvoiceCount = g.Count(),
                    TotalAmount = Math.Round(g.Sum(x => x.NetAmount), 2),
                    PaidAmount = Math.Round(g.Sum(x => x.PaidAmount), 2),
                    OutstandingAmount = Math.Round(g.Sum(x => x.OutstandingAmount), 2),
                    Percentage = totalCount > 0 ? Math.Round((decimal)g.Count() / totalCount * 100m, 2) : 0m
                })
                .OrderByDescending(x => x.TotalAmount)
                .ToList();
        }

        public async Task<List<BillingCustomerSummaryDto>> GetDashboardCustomerSummaryAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var invoices = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);

            return BuildCustomerSummaries(invoices)
                .OrderByDescending(c => c.TotalBilled)
                .ToList();
        }

        public async Task<List<BillingTransporterSummaryDto>> GetDashboardTransporterSummaryAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var bills = await LoadFinalizedTransporterBillsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var transMap = await GetTransporterMapAsync(access.OrganizationId, ct);

            return BuildTransporterSummaries(bills, transMap)
                .OrderByDescending(t => t.TotalPayable)
                .ToList();
        }

        public async Task<BillingAgeingSummaryDto> GetDashboardAgeingSummaryAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var invoices = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var outstandingInvoices = invoices.Where(i => i.OutstandingAmount > 0m).ToList();
            return BuildReceivablesAgeingSummary(outstandingInvoices);
        }

        // ================= H. OUTSTANDING RECEIVABLES =================

        public async Task<LogisticsBillingPagedResponseDto<ReceivableInvoiceDto>> GetReceivablesAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var snapshots = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);

            var list = snapshots
                .Where(s => s.OutstandingAmount > 0m)
                .Select(MapReceivableDto);

            list = ApplyReceivableSorting(list, query.SortBy, query.IsDescending);
            return PaginateSequence(list, query, "Outstanding receivables retrieved successfully");
        }

        public async Task<LogisticsBillingPagedResponseDto<BillingCustomerSummaryDto>> GetCustomerReceivablesAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var snapshots = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);

            var summaries = BuildCustomerSummaries(snapshots)
                .Where(c => c.OutstandingAmount > 0m)
                .OrderByDescending(c => c.OutstandingAmount);

            return PaginateSequence(summaries, query, "Customer-wise outstanding receivables retrieved successfully");
        }

        public async Task<BillingAgeingSummaryDto> GetReceivablesAgeingAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
            => await GetDashboardAgeingSummaryAsync(user, query, ct);

        public async Task<LogisticsBillingPagedResponseDto<ReceivableInvoiceDto>> GetReceivablesAgeingDetailsAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var snapshots = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);

            var items = snapshots
                .Where(s => s.OutstandingAmount > 0m)
                .Select(MapReceivableDto);

            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                var bucketFilter = query.Status.Trim().ToUpperInvariant();
                items = items.Where(x => x.AgeingBucket.ToUpperInvariant() == bucketFilter);
            }

            items = items.OrderByDescending(x => x.OverdueDays).ThenByDescending(x => x.OutstandingAmount);
            return PaginateSequence(items, query, "Receivables ageing details retrieved successfully");
        }

        public async Task<LogisticsBillingPagedResponseDto<ReceivableInvoiceDto>> GetOverdueReceivablesAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var snapshots = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);

            var items = snapshots
                .Where(s => s.OutstandingAmount > 0m && s.OverdueDays > 0)
                .Select(MapReceivableDto)
                .OrderByDescending(x => x.OverdueDays)
                .ThenByDescending(x => x.OutstandingAmount);

            return PaginateSequence(items, query, "Overdue invoices retrieved successfully");
        }

        public async Task<CustomerStatementDto> GetCustomerStatementAsync(
            ClaimsPrincipal user,
            int customerId,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var customer = await _helper.GetCustomerSnapshotAsync(access.OrganizationId, customerId, ct)
                ?? throw new KeyNotFoundException("Customer not found in this organization.");

            query.CustomerId = customerId;
            var invoices = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var currency = await _helper.GetDefaultCurrencyAsync(access.OrganizationId, ct);

            var ledger = new List<(DateTime Date, int Order, string Type, string Number, string Desc, decimal Debit, decimal Credit)>();
            foreach (var inv in invoices)
            {
                ledger.Add((inv.Invoice.InvoiceDate, 1, "INVOICE", inv.Invoice.InvoiceNumber, inv.Invoice.Notes ?? "Freight Invoice", inv.Invoice.TotalAmount, 0m));
            }

            var invIds = invoices.Select(i => i.Invoice.Id).ToList();
            if (invIds.Count > 0)
            {
                var adjs = await _context.LogisticsInvoiceAdjustments.AsNoTracking()
                    .Where(a => a.OrganizationId == access.OrganizationId && !a.IsDeleted && invIds.Contains(a.InvoiceId) && a.ApprovalStatus == "APPROVED")
                    .ToListAsync(ct);

                foreach (var adj in adjs)
                {
                    bool isDebit = adj.AdjustmentType == "DEBIT_NOTE";
                    ledger.Add((adj.AdjustmentDate, 2, adj.AdjustmentType, adj.AdjustmentNumber, adj.Reason ?? adj.AdjustmentType,
                        isDebit ? adj.Amount : 0m, isDebit ? 0m : adj.Amount));
                }
            }

            var custPaymentsQuery = _context.LogisticsCustomerPayments.AsNoTracking()
                .Where(p => p.OrganizationId == access.OrganizationId && !p.IsDeleted && p.CustomerId == customerId && p.Status != "DRAFT" && p.Status != "REVERSED");
            if (effectiveBranchId.HasValue) custPaymentsQuery = custPaymentsQuery.Where(p => p.BranchId == effectiveBranchId.Value);
            if (query.EffectiveFromUtc.HasValue) custPaymentsQuery = custPaymentsQuery.Where(p => p.PaymentDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue) custPaymentsQuery = custPaymentsQuery.Where(p => p.PaymentDate < query.EffectiveToExclusiveUtc.Value);

            var receipts = await custPaymentsQuery.ToListAsync(ct);
            foreach (var r in receipts)
            {
                ledger.Add((r.PaymentDate, 3, "RECEIPT", r.ReceiptNumber, r.Remarks ?? $"Payment ({r.PaymentMethod})", 0m, r.AmountReceived));
            }

            decimal running = 0m;
            var lines = new List<CustomerStatementLineDto>();
            foreach (var row in ledger.OrderBy(x => x.Date).ThenBy(x => x.Order).ThenBy(x => x.Number))
            {
                running = Math.Round(running + row.Debit - row.Credit, 2);
                lines.Add(new CustomerStatementLineDto
                {
                    Date = row.Date,
                    DocumentType = row.Type,
                    DocumentNumber = row.Number,
                    Description = row.Desc,
                    Debit = Math.Round(row.Debit, 2),
                    Credit = Math.Round(row.Credit, 2),
                    RunningBalance = running
                });
            }

            return new CustomerStatementDto
            {
                CustomerId = customer.Id,
                CustomerName = customer.CustomerName,
                CustomerGstin = customer.TaxNumber,
                Currency = currency,
                TotalInvoiced = Math.Round(invoices.Sum(i => i.Invoice.TotalAmount), 2),
                TotalDebitNotes = Math.Round(invoices.Sum(i => i.DebitAmount), 2),
                TotalCreditNotes = Math.Round(invoices.Sum(i => i.CreditAmount), 2),
                TotalPayments = Math.Round(receipts.Sum(r => r.AmountReceived), 2),
                ClosingBalance = Math.Round(running, 2),
                Lines = lines
            };
        }

        // ================= I. OUTSTANDING TRANSPORTER PAYABLES =================

        public async Task<LogisticsBillingPagedResponseDto<PayableBillDto>> GetPayablesAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var bills = await LoadFinalizedTransporterBillsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var transMap = await GetTransporterMapAsync(access.OrganizationId, ct);
            var branchMap = await GetBranchNameMapAsync(access.OrganizationId, ct);
            var tripMap = await GetTripNumberMapAsync(access.OrganizationId, ct);

            var list = bills
                .Select(b => MapPayableDto(b, transMap, branchMap, tripMap))
                .Where(p => p.OutstandingAmount > 0m)
                .OrderByDescending(p => p.BillDate);

            return PaginateSequence(list, query, "Outstanding transporter payables retrieved successfully");
        }

        public async Task<LogisticsBillingPagedResponseDto<BillingTransporterSummaryDto>> GetTransporterPayablesAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var bills = await LoadFinalizedTransporterBillsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var transMap = await GetTransporterMapAsync(access.OrganizationId, ct);

            var list = BuildTransporterSummaries(bills, transMap)
                .Where(t => t.OutstandingAmount > 0m)
                .OrderByDescending(t => t.OutstandingAmount);

            return PaginateSequence(list, query, "Transporter-wise payables retrieved successfully");
        }

        public async Task<BillingAgeingSummaryDto> GetPayablesAgeingAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var bills = await LoadFinalizedTransporterBillsAsync(access.OrganizationId, effectiveBranchId, query, ct);

            var today = DateTime.UtcNow.Date;
            var summary = new BillingAgeingSummaryDto();
            foreach (var b in bills)
            {
                decimal outAmt = Math.Round(Math.Max(0m, GetEffectiveBillPayable(b) - b.PaidAmount), 2);
                if (outAmt <= 0m) continue;

                var refDate = (b.DueDate ?? b.SettlementDate).Date;
                int overdue = Math.Max(0, (today - refDate).Days);
                AddToAgeingSummary(summary, overdue, outAmt);
            }
            summary.TotalOutstanding = Math.Round(summary.NotDue + summary.Bucket0To30Days + summary.Bucket31To60Days + summary.Bucket61To90Days + summary.BucketAbove90Days, 2);
            return summary;
        }

        public async Task<LogisticsBillingPagedResponseDto<PayableBillDto>> GetOverduePayablesAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var bills = await LoadFinalizedTransporterBillsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var transMap = await GetTransporterMapAsync(access.OrganizationId, ct);
            var branchMap = await GetBranchNameMapAsync(access.OrganizationId, ct);
            var tripMap = await GetTripNumberMapAsync(access.OrganizationId, ct);

            var list = bills
                .Select(b => MapPayableDto(b, transMap, branchMap, tripMap))
                .Where(p => p.OutstandingAmount > 0m && p.OverdueDays > 0)
                .OrderByDescending(p => p.OverdueDays);

            return PaginateSequence(list, query, "Overdue transporter bills retrieved successfully");
        }

        public async Task<TransporterStatementDto> GetTransporterStatementAsync(
            ClaimsPrincipal user,
            int transporterId,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var transporter = await _context.LogisticsTransporters.AsNoTracking()
                .Where(t => t.OrganizationId == access.OrganizationId && t.Id == transporterId && !t.IsDeleted)
                .Select(t => new { t.Id, t.TransporterName, t.TaxNumber })
                .FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Transporter not found in this organization.");

            query.TransporterId = transporterId;
            var bills = await LoadFinalizedTransporterBillsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var currency = await _helper.GetDefaultCurrencyAsync(access.OrganizationId, ct);

            var paysQuery = _context.LogisticsTransporterPayments.AsNoTracking()
                .Where(p => p.OrganizationId == access.OrganizationId && !p.IsDeleted && p.TransporterId == transporterId && p.Status != "REVERSED");
            if (effectiveBranchId.HasValue) paysQuery = paysQuery.Where(p => p.BranchId == effectiveBranchId.Value);
            if (query.EffectiveFromUtc.HasValue) paysQuery = paysQuery.Where(p => p.PaymentDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue) paysQuery = paysQuery.Where(p => p.PaymentDate < query.EffectiveToExclusiveUtc.Value);

            var payments = await paysQuery.ToListAsync(ct);

            var ledger = new List<(DateTime Date, int Order, string Type, string Number, string Desc, decimal BillAmt, decimal PaidAmt)>();
            foreach (var b in bills)
            {
                ledger.Add((b.SettlementDate, 1, "TRANSPORTER_BILL", b.SettlementNumber, b.Notes ?? "Transporter Freight Bill", GetEffectiveBillPayable(b), 0m));
            }
            foreach (var p in payments)
            {
                ledger.Add((p.PaymentDate, 2, "TRANSPORTER_PAYMENT", p.VoucherNumber, p.Remarks ?? $"Payment ({p.PaymentMethod})", 0m, p.AmountPaid));
            }

            decimal running = 0m;
            var lines = new List<TransporterStatementLineDto>();
            foreach (var item in ledger.OrderBy(x => x.Date).ThenBy(x => x.Order).ThenBy(x => x.Number))
            {
                running = Math.Round(running + item.BillAmt - item.PaidAmt, 2);
                lines.Add(new TransporterStatementLineDto
                {
                    Date = item.Date,
                    DocumentType = item.Type,
                    DocumentNumber = item.Number,
                    Description = item.Desc,
                    BillAmount = Math.Round(item.BillAmt, 2),
                    PaidAmount = Math.Round(item.PaidAmt, 2),
                    RunningBalance = running
                });
            }

            return new TransporterStatementDto
            {
                TransporterId = transporter.Id,
                TransporterName = transporter.TransporterName,
                TaxNumber = transporter.TaxNumber,
                Currency = currency,
                TotalBilled = Math.Round(bills.Sum(GetEffectiveBillPayable), 2),
                TotalPaid = Math.Round(payments.Sum(p => p.AmountPaid), 2),
                ClosingPayable = Math.Round(running, 2),
                Lines = lines
            };
        }

        // ================= J. TAX & GST APIS =================

        public async Task<BillingTaxSummaryDto> GetTaxSummaryAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var invoices = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var bills = await LoadFinalizedTransporterBillsAsync(access.OrganizationId, effectiveBranchId, query, ct);

            var invIds = invoices.Select(i => i.Invoice.Id).ToList();
            var postedAdjs = invIds.Count == 0
                ? new List<LogisticsInvoiceAdjustment>()
                : await _context.LogisticsInvoiceAdjustments.AsNoTracking()
                    .Where(a => a.OrganizationId == access.OrganizationId && !a.IsDeleted && invIds.Contains(a.InvoiceId) && a.ApprovalStatus == "APPROVED")
                    .ToListAsync(ct);

            decimal cnTax = Math.Round(postedAdjs.Where(a => a.AdjustmentType == "CREDIT_NOTE").Sum(a => a.TaxAmount), 2);
            decimal dnTax = Math.Round(postedAdjs.Where(a => a.AdjustmentType == "DEBIT_NOTE").Sum(a => a.TaxAmount), 2);
            decimal totalTax = Math.Round(invoices.Sum(i => i.Invoice.TaxAmount), 2);

            return new BillingTaxSummaryDto
            {
                InvoiceCount = invoices.Count,
                TaxableAmount = Math.Round(invoices.Sum(i => GetEffectiveTaxable(i.Invoice)), 2),
                CgstAmount = Math.Round(invoices.Sum(i => i.Invoice.CgstAmount), 2),
                SgstAmount = Math.Round(invoices.Sum(i => i.Invoice.SgstAmount), 2),
                IgstAmount = Math.Round(invoices.Sum(i => i.Invoice.IgstAmount), 2),
                TotalTaxAmount = totalTax,
                CreditNoteTaxAmount = cnTax,
                DebitNoteTaxAmount = dnTax,
                NetTaxLiability = Math.Round(totalTax - cnTax + dnTax, 2),
                TransporterInputTaxAmount = Math.Round(bills.Sum(b => b.TaxAmount), 2)
            };
        }

        public async Task<List<BillingMonthlyTaxDto>> GetMonthlyTaxAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var invoices = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);

            return invoices
                .GroupBy(i => new { i.Invoice.InvoiceDate.Year, i.Invoice.InvoiceDate.Month })
                .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
                .Select(g => new BillingMonthlyTaxDto
                {
                    Period = $"{g.Key.Year:D4}-{g.Key.Month:D2}",
                    InvoiceCount = g.Count(),
                    TaxableAmount = Math.Round(g.Sum(x => GetEffectiveTaxable(x.Invoice)), 2),
                    CgstAmount = Math.Round(g.Sum(x => x.Invoice.CgstAmount), 2),
                    SgstAmount = Math.Round(g.Sum(x => x.Invoice.SgstAmount), 2),
                    IgstAmount = Math.Round(g.Sum(x => x.Invoice.IgstAmount), 2),
                    TotalTax = Math.Round(g.Sum(x => x.Invoice.TaxAmount), 2)
                })
                .ToList();
        }

        public async Task<LogisticsBillingPagedResponseDto<BillingCustomerTaxDto>> GetCustomerWiseTaxAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var invoices = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);

            var rows = invoices
                .GroupBy(i => new { i.Invoice.CustomerId, i.CustomerName, i.CustomerGstin })
                .Select(g => new BillingCustomerTaxDto
                {
                    CustomerId = g.Key.CustomerId,
                    CustomerName = g.Key.CustomerName,
                    CustomerGstin = g.Key.CustomerGstin,
                    InvoiceCount = g.Count(),
                    TaxableAmount = Math.Round(g.Sum(x => GetEffectiveTaxable(x.Invoice)), 2),
                    CgstAmount = Math.Round(g.Sum(x => x.Invoice.CgstAmount), 2),
                    SgstAmount = Math.Round(g.Sum(x => x.Invoice.SgstAmount), 2),
                    IgstAmount = Math.Round(g.Sum(x => x.Invoice.IgstAmount), 2),
                    TotalTax = Math.Round(g.Sum(x => x.Invoice.TaxAmount), 2)
                })
                .OrderByDescending(x => x.TotalTax);

            return PaginateSequence(rows, query, "Customer-wise tax summary retrieved successfully");
        }

        public async Task<LogisticsBillingPagedResponseDto<BillingInvoiceTaxDto>> GetInvoiceWiseTaxAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var invoices = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);

            var rows = invoices
                .OrderByDescending(i => i.Invoice.InvoiceDate)
                .Select(i => new BillingInvoiceTaxDto
                {
                    InvoiceId = i.Invoice.Id,
                    InvoiceNumber = i.Invoice.InvoiceNumber,
                    InvoiceDate = i.Invoice.InvoiceDate,
                    CustomerId = i.Invoice.CustomerId,
                    CustomerName = i.CustomerName,
                    CustomerGstin = i.Invoice.CustomerGstin ?? i.CustomerGstin,
                    GstSupplyType = i.Invoice.GstSupplyType,
                    TaxableAmount = Math.Round(GetEffectiveTaxable(i.Invoice), 2),
                    CgstAmount = i.Invoice.CgstAmount,
                    SgstAmount = i.Invoice.SgstAmount,
                    IgstAmount = i.Invoice.IgstAmount,
                    TotalTax = i.Invoice.TaxAmount,
                    GrandTotal = i.Invoice.TotalAmount
                });

            return PaginateSequence(rows, query, "Invoice-wise tax summary retrieved successfully");
        }

        // ================= K. BILLING REPORTS (12 ENDPOINTS) =================

        public async Task<LogisticsBillingPagedResponseDto<BillingCustomerSummaryDto>> GetCustomerWiseReportAsync(
            ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);
            var invoices = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var list = BuildCustomerSummaries(invoices).OrderByDescending(x => x.TotalBilled);
            return PaginateSequence(list, query, "Customer-wise billing report retrieved successfully");
        }

        public async Task<LogisticsBillingPagedResponseDto<BillingMonthlyTrendDto>> GetMonthlyReportAsync(
            ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
        {
            var list = await GetMonthlyTrendAsync(user, query, ct);
            return PaginateSequence(list, query, "Monthly billing report retrieved successfully");
        }

        public async Task<LogisticsBillingPagedResponseDto<LogisticsInvoiceListDto>> GetInvoiceRegisterReportAsync(
            ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
            => await GetInvoicesAsync(user, query, ct);

        public async Task<LogisticsBillingPagedResponseDto<CustomerPaymentDto>> GetCollectionReportAsync(
            ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
            => await GetCustomerPaymentsAsync(user, query, ct);

        public async Task<LogisticsBillingPagedResponseDto<ReceivableInvoiceDto>> GetOutstandingReportAsync(
            ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
            => await GetReceivablesAsync(user, query, ct);

        public async Task<LogisticsBillingPagedResponseDto<ReceivableInvoiceDto>> GetOverdueReportAsync(
            ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
            => await GetOverdueReceivablesAsync(user, query, ct);

        public async Task<LogisticsBillingPagedResponseDto<TransporterBillDto>> GetTransporterBillsReportAsync(
            ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
            => await GetTransporterBillsAsync(user, query, ct);

        public async Task<LogisticsBillingPagedResponseDto<TransporterPaymentDto>> GetTransporterPaymentsReportAsync(
            ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
            => await GetTransporterPaymentsAsync(user, query, ct);

        public async Task<LogisticsBillingPagedResponseDto<BillingMonthlyTaxDto>> GetGstReportAsync(
            ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
        {
            var list = await GetMonthlyTaxAsync(user, query, ct);
            return PaginateSequence(list, query, "GST summary report retrieved successfully");
        }

        public async Task<LogisticsBillingPagedResponseDto<BillingNoteDto>> GetAdjustmentRegisterReportAsync(
            ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var adjQuery = _context.LogisticsInvoiceAdjustments.AsNoTracking()
                .Where(a => a.OrganizationId == access.OrganizationId && !a.IsDeleted);

            if (effectiveBranchId.HasValue)
            {
                var br = effectiveBranchId.Value;
                adjQuery = adjQuery.Where(a => a.BranchId == br || (a.BranchId == null && a.Invoice != null && a.Invoice.BranchId == br));
            }
            if (query.EffectiveFromUtc.HasValue)
                adjQuery = adjQuery.Where(a => a.AdjustmentDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue)
                adjQuery = adjQuery.Where(a => a.AdjustmentDate < query.EffectiveToExclusiveUtc.Value);
            if (query.CustomerId.HasValue)
                adjQuery = adjQuery.Where(a => a.CustomerId == query.CustomerId.Value || (a.Invoice != null && a.Invoice.CustomerId == query.CustomerId.Value));
            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                var st = query.Status.Trim().ToUpperInvariant();
                adjQuery = adjQuery.Where(a => a.WorkflowStatus == st || a.ApprovalStatus == st);
            }
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                adjQuery = adjQuery.Where(a => a.AdjustmentNumber.ToLower().Contains(term) || (a.Reason != null && a.Reason.ToLower().Contains(term)));
            }

            adjQuery = adjQuery.OrderByDescending(a => a.AdjustmentDate).ThenByDescending(a => a.Id);
            int total = await adjQuery.CountAsync(ct);

            var rows = await adjQuery
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(a => new
                {
                    Note = a,
                    InvoiceNumber = a.Invoice != null ? a.Invoice.InvoiceNumber : string.Empty,
                    CustomerName = a.Invoice != null && a.Invoice.Customer != null ? a.Invoice.Customer.CustomerName : string.Empty
                })
                .ToListAsync(ct);

            var data = rows.Select(r => MapNoteDto(r.Note, r.InvoiceNumber, r.CustomerName)).ToList();
            return BuildPagedResponse(data, query.Page, query.PageSize, total, "Adjustment register retrieved successfully");
        }

        public async Task<LogisticsBillingPagedResponseDto<ShipmentRevenueReportDto>> GetShipmentRevenueReportAsync(
            ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var shipQuery = _context.LogisticsShipments.AsNoTracking()
                .Where(s => s.OrganizationId == access.OrganizationId && !s.IsDeleted && s.ShipmentStatus != "CANCELLED");

            if (effectiveBranchId.HasValue)
                shipQuery = shipQuery.Where(s => s.BranchId == effectiveBranchId.Value);
            if (query.EffectiveFromUtc.HasValue)
                shipQuery = shipQuery.Where(s => s.BookingDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue)
                shipQuery = shipQuery.Where(s => s.BookingDate < query.EffectiveToExclusiveUtc.Value);
            if (query.CustomerId.HasValue)
                shipQuery = shipQuery.Where(s => s.CustomerId == query.CustomerId.Value);
            if (query.TransporterId.HasValue)
                shipQuery = shipQuery.Where(s => s.TransporterId == query.TransporterId.Value);
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                shipQuery = shipQuery.Where(s => s.ShipmentNumber.ToLower().Contains(term) || (s.Customer != null && s.Customer.CustomerName.ToLower().Contains(term)));
            }

            var shipments = await shipQuery
                .OrderByDescending(s => s.BookingDate)
                .Select(s => new
                {
                    s.Id,
                    s.ShipmentNumber,
                    s.BookingDate,
                    s.CustomerId,
                    CustomerName = s.Customer != null ? s.Customer.CustomerName : string.Empty,
                    Origin = s.OriginName ?? string.Empty,
                    Destination = s.DestinationName ?? string.Empty,
                    s.FreightAmount
                })
                .ToListAsync(ct);

            var snapshots = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, new LogisticsBillingQueryDto
            {
                CustomerId = query.CustomerId,
                TransporterId = query.TransporterId,
                BranchId = effectiveBranchId
            }, ct);

            var rows = shipments.Select(s =>
            {
                var linked = snapshots.Where(i => i.Invoice.ShipmentId == s.Id).ToList();
                decimal invoiced = Math.Round(linked.Sum(i => i.NetAmount), 2);
                decimal paid = Math.Round(linked.Sum(i => i.PaidAmount), 2);
                decimal outstanding = Math.Round(linked.Sum(i => i.OutstandingAmount), 2);

                return new ShipmentRevenueReportDto
                {
                    ShipmentId = s.Id,
                    ShipmentNumber = s.ShipmentNumber,
                    BookingDate = s.BookingDate,
                    CustomerId = s.CustomerId,
                    CustomerName = s.CustomerName,
                    Origin = s.Origin,
                    Destination = s.Destination,
                    QuotedFreight = s.FreightAmount,
                    InvoicedAmount = invoiced,
                    PaidAmount = paid,
                    OutstandingAmount = outstanding,
                    InvoiceCount = linked.Count
                };
            });

            return PaginateSequence(rows, query, "Shipment-wise revenue report retrieved successfully");
        }

        public async Task<LogisticsBillingPagedResponseDto<TripRevenueReportDto>> GetTripRevenueReportAsync(
            ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var tripQuery = _context.LogisticsTrips.AsNoTracking()
                .Where(t => t.OrganizationId == access.OrganizationId && !t.IsDeleted && t.TripStatus != "CANCELLED");

            if (effectiveBranchId.HasValue)
                tripQuery = tripQuery.Where(t => t.BranchId == effectiveBranchId.Value);
            if (query.EffectiveFromUtc.HasValue)
                tripQuery = tripQuery.Where(t => t.TripDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue)
                tripQuery = tripQuery.Where(t => t.TripDate < query.EffectiveToExclusiveUtc.Value);
            if (query.TransporterId.HasValue)
                tripQuery = tripQuery.Where(t => t.TransporterId == query.TransporterId.Value);
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                tripQuery = tripQuery.Where(t => t.TripNumber.ToLower().Contains(term));
            }

            var trips = await tripQuery
                .OrderByDescending(t => t.TripDate)
                .Select(t => new
                {
                    t.Id,
                    t.TripNumber,
                    t.TripDate,
                    VehicleNumber = t.Vehicle != null ? t.Vehicle.RegistrationNumber : null,
                    TransporterName = t.Transporter != null ? t.Transporter.TransporterName : null,
                    t.TransporterFreightAmount
                })
                .ToListAsync(ct);

            var snapshots = await LoadFinalizedInvoiceSnapshotsAsync(access.OrganizationId, effectiveBranchId, new LogisticsBillingQueryDto
            {
                CustomerId = query.CustomerId,
                TransporterId = query.TransporterId,
                BranchId = effectiveBranchId
            }, ct);

            var bills = await LoadFinalizedTransporterBillsAsync(access.OrganizationId, effectiveBranchId, new LogisticsBillingQueryDto
            {
                TransporterId = query.TransporterId,
                BranchId = effectiveBranchId
            }, ct);

            var rows = trips.Select(t =>
            {
                var linkedInvoices = snapshots.Where(i => i.Invoice.TripId == t.Id).ToList();
                var linkedBill = bills.FirstOrDefault(b => b.TripId == t.Id);
                decimal invRev = Math.Round(linkedInvoices.Sum(i => i.NetAmount), 2);
                decimal transCost = Math.Round(linkedBill != null ? GetEffectiveBillPayable(linkedBill) : t.TransporterFreightAmount, 2);

                return new TripRevenueReportDto
                {
                    TripId = t.Id,
                    TripNumber = t.TripNumber,
                    TripDate = t.TripDate,
                    VehicleNumber = t.VehicleNumber,
                    TransporterName = t.TransporterName,
                    InvoicedRevenue = invRev,
                    TransporterCost = transCost,
                    NetMargin = Math.Round(invRev - transCost, 2),
                    InvoiceCount = linkedInvoices.Count
                };
            });

            return PaginateSequence(rows, query, "Trip-wise revenue report retrieved successfully");
        }

        // ================= PRIVATE ANALYTICS & PROJECTION HELPERS =================

        private async Task<List<FinalizedInvoiceSnapshot>> LoadFinalizedInvoiceSnapshotsAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsBillingQueryDto query,
            CancellationToken ct)
        {
            var baseQuery = BuildFilteredInvoicesQuery(organizationId, effectiveBranchId, query)
                .Where(i => LogisticsBillingHelper.FinalizedInvoiceStatuses.Contains(i.InvoiceStatus));

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                baseQuery = baseQuery.Where(i =>
                    i.InvoiceNumber.ToLower().Contains(term) ||
                    (i.Customer != null && i.Customer.CustomerName.ToLower().Contains(term)));
            }

            var raw = await baseQuery
                .Select(i => new
                {
                    Invoice = i,
                    CustomerName = i.Customer != null ? i.Customer.CustomerName : string.Empty,
                    CustomerCode = i.Customer != null ? i.Customer.CustomerCode : string.Empty,
                    CustomerGstin = i.Customer != null ? i.Customer.TaxNumber : null
                })
                .ToListAsync(ct);

            var branchMap = await GetBranchNameMapAsync(organizationId, ct);
            var invIds = raw.Select(r => r.Invoice.Id).ToList();

            var adjustments = invIds.Count == 0
                ? new List<LogisticsInvoiceAdjustment>()
                : await _context.LogisticsInvoiceAdjustments.AsNoTracking()
                    .Where(a => a.OrganizationId == organizationId && !a.IsDeleted && invIds.Contains(a.InvoiceId))
                    .ToListAsync(ct);

            var payments = invIds.Count == 0
                ? new List<LogisticsInvoicePayment>()
                : await _context.LogisticsInvoicePayments.AsNoTracking()
                    .Where(p => p.OrganizationId == organizationId && !p.IsDeleted && invIds.Contains(p.InvoiceId))
                    .ToListAsync(ct);

            var today = DateTime.UtcNow.Date;
            var results = new List<FinalizedInvoiceSnapshot>(raw.Count);

            foreach (var r in raw)
            {
                var invAdj = adjustments.Where(a => a.InvoiceId == r.Invoice.Id);
                var invPay = payments.Where(p => p.InvoiceId == r.Invoice.Id);
                var (netAmount, paidAmount, outstanding, creditAmt, debitAmt, payStatus) =
                    LogisticsBillingHelper.ComputeInvoiceBalances(r.Invoice, invAdj, invPay);

                if (!string.IsNullOrWhiteSpace(query.PaymentStatus))
                {
                    var reqPs = query.PaymentStatus.Trim().ToUpperInvariant();
                    if (!string.Equals(payStatus, reqPs, StringComparison.OrdinalIgnoreCase)) continue;
                }

                int overdueDays = r.Invoice.DueDate.HasValue && outstanding > 0m
                    ? Math.Max(0, (today - r.Invoice.DueDate.Value.Date).Days)
                    : 0;

                results.Add(new FinalizedInvoiceSnapshot
                {
                    Invoice = r.Invoice,
                    CustomerName = r.CustomerName,
                    CustomerCode = r.CustomerCode,
                    CustomerGstin = r.CustomerGstin,
                    BranchName = r.Invoice.BranchId.HasValue && branchMap.TryGetValue(r.Invoice.BranchId.Value, out var bn) ? bn : null,
                    CreditAmount = creditAmt,
                    DebitAmount = debitAmt,
                    NetAmount = netAmount,
                    PaidAmount = paidAmount,
                    OutstandingAmount = outstanding,
                    EffectivePaymentStatus = payStatus,
                    OverdueDays = overdueDays,
                    AgeingBucket = GetAgeingBucketLabel(overdueDays)
                });
            }

            return results;
        }

        private async Task<List<TransporterSettlement>> LoadFinalizedTransporterBillsAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsBillingQueryDto query,
            CancellationToken ct)
        {
            var billsQuery = _context.LogisticsTransporterSettlements.AsNoTracking()
                .Where(s => s.OrganizationId == organizationId &&
                            !s.IsDeleted &&
                            LogisticsBillingHelper.FinalizedBillStatuses.Contains(s.Status));

            if (effectiveBranchId.HasValue)
                billsQuery = billsQuery.Where(s => s.BranchId == effectiveBranchId.Value);
            if (query.EffectiveFromUtc.HasValue)
                billsQuery = billsQuery.Where(s => s.SettlementDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue)
                billsQuery = billsQuery.Where(s => s.SettlementDate < query.EffectiveToExclusiveUtc.Value);
            if (query.TransporterId.HasValue)
                billsQuery = billsQuery.Where(s => s.TransporterId == query.TransporterId.Value);
            if (query.CustomerId.HasValue)
                billsQuery = billsQuery.Where(_ => false); // Customer filter excludes transporter-only payables
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                billsQuery = billsQuery.Where(s =>
                    s.SettlementNumber.ToLower().Contains(term) ||
                    (s.Transporter != null && s.Transporter.TransporterName.ToLower().Contains(term)));
            }

            return await billsQuery.ToListAsync(ct);
        }

        private static List<BillingCustomerSummaryDto> BuildCustomerSummaries(List<FinalizedInvoiceSnapshot> snapshots)
        {
            return snapshots
                .GroupBy(s => new { s.Invoice.CustomerId, s.CustomerCode, s.CustomerName })
                .Select(g => new BillingCustomerSummaryDto
                {
                    CustomerId = g.Key.CustomerId,
                    CustomerCode = g.Key.CustomerCode,
                    CustomerName = g.Key.CustomerName,
                    InvoiceCount = g.Count(),
                    TotalBilled = Math.Round(g.Sum(x => x.Invoice.TotalAmount), 2),
                    CreditAdjustments = Math.Round(g.Sum(x => x.CreditAmount), 2),
                    DebitAdjustments = Math.Round(g.Sum(x => x.DebitAmount), 2),
                    PaidAmount = Math.Round(g.Sum(x => x.PaidAmount), 2),
                    OutstandingAmount = Math.Round(g.Sum(x => x.OutstandingAmount), 2),
                    OverdueAmount = Math.Round(g.Where(x => x.OverdueDays > 0).Sum(x => x.OutstandingAmount), 2)
                })
                .ToList();
        }

        private static List<BillingTransporterSummaryDto> BuildTransporterSummaries(
            List<TransporterSettlement> bills,
            Dictionary<int, (string Code, string Name)> transMap)
        {
            var today = DateTime.UtcNow.Date;
            return bills
                .GroupBy(b => b.TransporterId)
                .Select(g =>
                {
                    var (code, name) = transMap.TryGetValue(g.Key, out var info) ? info : (string.Empty, $"Transporter #{g.Key}");
                    return new BillingTransporterSummaryDto
                    {
                        TransporterId = g.Key,
                        TransporterCode = code,
                        TransporterName = name,
                        BillCount = g.Count(),
                        TotalPayable = Math.Round(g.Sum(GetEffectiveBillPayable), 2),
                        PaidAmount = Math.Round(g.Sum(b => b.PaidAmount), 2),
                        OutstandingAmount = Math.Round(g.Sum(b => Math.Max(0m, GetEffectiveBillPayable(b) - b.PaidAmount)), 2),
                        OverdueAmount = Math.Round(g.Where(b => (b.DueDate ?? b.SettlementDate).Date < today).Sum(b => Math.Max(0m, GetEffectiveBillPayable(b) - b.PaidAmount)), 2)
                    };
                })
                .ToList();
        }

        private static BillingAgeingSummaryDto BuildReceivablesAgeingSummary(List<FinalizedInvoiceSnapshot> outstandingInvoices)
        {
            var summary = new BillingAgeingSummaryDto();
            foreach (var inv in outstandingInvoices)
            {
                AddToAgeingSummary(summary, inv.OverdueDays, inv.OutstandingAmount);
            }
            summary.TotalOutstanding = Math.Round(
                summary.NotDue + summary.Bucket0To30Days + summary.Bucket31To60Days + summary.Bucket61To90Days + summary.BucketAbove90Days, 2);
            return summary;
        }

        private static void AddToAgeingSummary(BillingAgeingSummaryDto summary, int overdueDays, decimal amount)
        {
            if (overdueDays <= 0)
            {
                summary.NotDue = Math.Round(summary.NotDue + amount, 2);
                summary.NotDueCount++;
            }
            else if (overdueDays <= 30)
            {
                summary.Bucket0To30Days = Math.Round(summary.Bucket0To30Days + amount, 2);
                summary.Bucket0To30Count++;
            }
            else if (overdueDays <= 60)
            {
                summary.Bucket31To60Days = Math.Round(summary.Bucket31To60Days + amount, 2);
                summary.Bucket31To60Count++;
            }
            else if (overdueDays <= 90)
            {
                summary.Bucket61To90Days = Math.Round(summary.Bucket61To90Days + amount, 2);
                summary.Bucket61To90Count++;
            }
            else
            {
                summary.BucketAbove90Days = Math.Round(summary.BucketAbove90Days + amount, 2);
                summary.BucketAbove90Count++;
            }
        }

        private static string GetAgeingBucketLabel(int overdueDays) => overdueDays switch
        {
            <= 0 => "Not Due",
            <= 30 => "0-30 Days",
            <= 60 => "31-60 Days",
            <= 90 => "61-90 Days",
            _ => "Above 90 Days"
        };

        private static ReceivableInvoiceDto MapReceivableDto(FinalizedInvoiceSnapshot s) => new()
        {
            InvoiceId = s.Invoice.Id,
            InvoiceNumber = s.Invoice.InvoiceNumber,
            CustomerId = s.Invoice.CustomerId,
            CustomerName = s.CustomerName,
            BranchId = s.Invoice.BranchId,
            BranchName = s.BranchName,
            InvoiceDate = s.Invoice.InvoiceDate,
            DueDate = s.Invoice.DueDate,
            NetAmount = s.NetAmount,
            PaidAmount = s.PaidAmount,
            OutstandingAmount = s.OutstandingAmount,
            OverdueDays = s.OverdueDays,
            AgeingBucket = s.AgeingBucket,
            PaymentStatus = s.EffectivePaymentStatus
        };

        private static PayableBillDto MapPayableDto(
            TransporterSettlement b,
            Dictionary<int, (string Code, string Name)> transMap,
            Dictionary<int, string> branchMap,
            Dictionary<int, string> tripMap)
        {
            decimal totalPayable = GetEffectiveBillPayable(b);
            decimal outstanding = Math.Round(Math.Max(0m, totalPayable - b.PaidAmount), 2);
            var today = DateTime.UtcNow.Date;
            int overdue = outstanding > 0m ? Math.Max(0, (today - (b.DueDate ?? b.SettlementDate).Date).Days) : 0;

            return new PayableBillDto
            {
                BillId = b.Id,
                BillNumber = b.SettlementNumber,
                TransporterId = b.TransporterId,
                TransporterName = transMap.TryGetValue(b.TransporterId, out var tInfo) ? tInfo.Name : string.Empty,
                TripId = b.TripId,
                TripNumber = b.TripId.HasValue && tripMap.TryGetValue(b.TripId.Value, out var tn) ? tn : null,
                BranchId = b.BranchId,
                BranchName = b.BranchId.HasValue && branchMap.TryGetValue(b.BranchId.Value, out var bn) ? bn : null,
                BillDate = b.SettlementDate,
                DueDate = b.DueDate,
                TotalPayable = totalPayable,
                PaidAmount = b.PaidAmount,
                OutstandingAmount = outstanding,
                OverdueDays = overdue,
                AgeingBucket = GetAgeingBucketLabel(overdue),
                Status = b.Status
            };
        }

        private static IEnumerable<ReceivableInvoiceDto> ApplyReceivableSorting(IEnumerable<ReceivableInvoiceDto> items, string? sortBy, bool desc)
        {
            return (sortBy ?? "invoicedate").Trim().ToLowerInvariant() switch
            {
                "invoicenumber" => desc ? items.OrderByDescending(x => x.InvoiceNumber) : items.OrderBy(x => x.InvoiceNumber),
                "outstandingamount" => desc ? items.OrderByDescending(x => x.OutstandingAmount) : items.OrderBy(x => x.OutstandingAmount),
                "overduedays" => desc ? items.OrderByDescending(x => x.OverdueDays) : items.OrderBy(x => x.OverdueDays),
                _ => desc ? items.OrderByDescending(x => x.InvoiceDate) : items.OrderBy(x => x.InvoiceDate)
            };
        }

        private static LogisticsBillingPagedResponseDto<T> PaginateSequence<T>(
            IEnumerable<T> source,
            LogisticsBillingQueryDto query,
            string message)
        {
            var materialized = source.ToList();
            int total = materialized.Count;
            var pageItems = materialized
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .ToList();
            return BuildPagedResponse(pageItems, query.Page, query.PageSize, total, message);
        }

        private static decimal GetEffectiveTaxable(LogisticsInvoice inv) =>
            inv.TaxableAmount > 0m || inv.SubTotal == 0m
                ? inv.TaxableAmount
                : Math.Max(0m, inv.SubTotal - inv.DiscountAmount);

        private async Task<Dictionary<int, (string Code, string Name)>> GetTransporterMapAsync(int organizationId, CancellationToken ct)
        {
            return await _context.LogisticsTransporters.AsNoTracking()
                .Where(t => t.OrganizationId == organizationId && !t.IsDeleted)
                .ToDictionaryAsync(t => t.Id, t => (t.TransporterCode, t.TransporterName), ct);
        }

        private async Task<Dictionary<int, string>> GetTripNumberMapAsync(int organizationId, CancellationToken ct)
        {
            return await _context.LogisticsTrips.AsNoTracking()
                .Where(t => t.OrganizationId == organizationId && !t.IsDeleted)
                .ToDictionaryAsync(t => t.Id, t => t.TripNumber, ct);
        }
    }

    internal static class BillingPaymentDedupeExtensions
    {
        public static List<(DateTime PaymentDate, decimal Amount)> DeduplicatePaymentsByRef<T>(
            this IEnumerable<T> rows,
            Func<T, int> idSelector,
            Func<T, DateTime> dateSelector,
            Func<T, decimal> amountSelector,
            Func<T, string?> refSelector)
        {
            var list = new List<(DateTime PaymentDate, decimal Amount)>();
            var seenRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var row in rows.OrderBy(idSelector))
            {
                var txRef = refSelector(row);
                if (!string.IsNullOrWhiteSpace(txRef) && !seenRefs.Add(txRef.Trim()))
                {
                    continue;
                }
                list.Add((dateSelector(row), amountSelector(row)));
            }
            return list;
        }
    }
}
