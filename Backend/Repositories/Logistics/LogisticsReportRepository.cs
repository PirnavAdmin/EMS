using System.Globalization;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Repositories.Logistics
{
    public partial class LogisticsReportRepository : ILogisticsReportRepository
    {
        private static readonly string[] CompletedShipmentStatuses = { "COMPLETED", "DELIVERED" };
        private static readonly string[] InTransitShipmentStatuses = { "IN_TRANSIT", "DISPATCHED", "OUT_FOR_DELIVERY" };
        private static readonly string[] PendingShipmentStatuses = { "PENDING", "BOOKED", "ASSIGNED" };
        private static readonly string[] CancelledShipmentStatuses = { "CANCELLED" };
        private static readonly string[] ExcludedInvoiceStatuses = { "DRAFT", "SUBMITTED", "APPROVED", "REJECTED", "CANCELLED", "VOID" };
        private static readonly string[] ValidPaymentStatuses = { "SETTLED", "COMPLETED", "RECEIVED" };
        private static readonly string[] ExcludedSettlementStatuses = { "DRAFT", "SUBMITTED", "APPROVED", "REJECTED", "CANCELLED", "VOID" };

        private readonly AppDbContext _context;

        public LogisticsReportRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<string> GetDefaultCurrencyAsync(
            int organizationId,
            CancellationToken cancellationToken = default)
        {
            var currency = await _context.LogisticsSettings
                .AsNoTracking()
                .Where(s => s.OrganizationId == organizationId)
                .Select(s => s.DefaultCurrency)
                .FirstOrDefaultAsync(cancellationToken);

            return string.IsNullOrWhiteSpace(currency) ? "INR" : currency;
        }

        public async Task<bool> HasHistoricalShipmentOrInvoiceDataAsync(
            int organizationId,
            int? effectiveBranchId,
            DateTime fromUtc,
            DateTime toExclusiveUtc,
            CancellationToken cancellationToken = default)
        {
            var shipmentExists = await BuildFilteredShipmentsQuery(
                    organizationId,
                    effectiveBranchId,
                    new LogisticsReportFilterDto { FromDate = fromUtc, ToDate = toExclusiveUtc.AddDays(-1) })
                .AnyAsync(cancellationToken);

            if (shipmentExists) return true;

            var invoiceExists = await BuildValidInvoicesQuery(
                    organizationId,
                    effectiveBranchId,
                    new LogisticsReportFilterDto { FromDate = fromUtc, ToDate = toExclusiveUtc.AddDays(-1) },
                    applyPaymentStatusFilter: false)
                .AnyAsync(cancellationToken);

            return invoiceExists;
        }

        public async Task<LogisticsReportKpiDto> GetKpiSummaryAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool includeFinancials,
            CancellationToken cancellationToken = default)
        {
            var shipmentsQuery = BuildFilteredShipmentsQuery(organizationId, effectiveBranchId, filter);

            var shipmentAgg = await shipmentsQuery
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    Total = g.Count(),
                    Completed = g.Count(s => CompletedShipmentStatuses.Contains(s.ShipmentStatus)),
                    InTransit = g.Count(s => InTransitShipmentStatuses.Contains(s.ShipmentStatus)),
                    Pending = g.Count(s => PendingShipmentStatuses.Contains(s.ShipmentStatus)),
                    Cancelled = g.Count(s => CancelledShipmentStatuses.Contains(s.ShipmentStatus)),
                    EligibleDelivery = g.Count(s =>
                        CompletedShipmentStatuses.Contains(s.ShipmentStatus) &&
                        s.ExpectedDeliveryDate != null &&
                        s.ActualDeliveryDate != null),
                    OnTimeDelivery = g.Count(s =>
                        CompletedShipmentStatuses.Contains(s.ShipmentStatus) &&
                        s.ExpectedDeliveryDate != null &&
                        s.ActualDeliveryDate != null &&
                        s.ActualDeliveryDate <= s.ExpectedDeliveryDate)
                })
                .FirstOrDefaultAsync(cancellationToken);

            var kpi = new LogisticsReportKpiDto
            {
                TotalShipments = shipmentAgg?.Total ?? 0,
                CompletedShipments = shipmentAgg?.Completed ?? 0,
                InTransitShipments = shipmentAgg?.InTransit ?? 0,
                PendingShipments = shipmentAgg?.Pending ?? 0,
                CancelledShipments = shipmentAgg?.Cancelled ?? 0,
                OnTimeDeliveryPercentage = shipmentAgg != null && shipmentAgg.EligibleDelivery > 0
                    ? Math.Round((decimal)shipmentAgg.OnTimeDelivery / shipmentAgg.EligibleDelivery * 100m, 2)
                    : 0m
            };

            if (!includeFinancials)
            {
                return kpi;
            }

            var invoiceRows = await BuildInvoiceFinancialProjection(organizationId, effectiveBranchId, filter, applyPaymentStatusFilter: true)
                .ToListAsync(cancellationToken);

            decimal totalRevenue = invoiceRows.Sum(r => r.NetAmount);
            decimal outstandingPayments = invoiceRows.Sum(r => Math.Max(0m, r.NetAmount - r.PaidAmount));
            decimal totalExpenses = await CalculateTotalEligibleExpensesAsync(organizationId, effectiveBranchId, filter, cancellationToken);

            kpi.TotalRevenue = Math.Round(totalRevenue, 2);
            kpi.TotalExpenses = Math.Round(totalExpenses, 2);
            kpi.GrossProfit = Math.Round(totalRevenue - totalExpenses, 2);
            kpi.OutstandingPayments = Math.Round(outstandingPayments, 2);

            return kpi;
        }

        public async Task<List<ShipmentTrendDto>> GetShipmentTrendsAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            var rows = await BuildFilteredShipmentsQuery(organizationId, effectiveBranchId, filter)
                .GroupBy(s => new { s.BookingDate.Year, s.BookingDate.Month })
                .Select(g => new
                {
                    g.Key.Year,
                    g.Key.Month,
                    TotalShipments = g.Count(),
                    CompletedShipments = g.Count(s => CompletedShipmentStatuses.Contains(s.ShipmentStatus)),
                    PendingShipments = g.Count(s => PendingShipmentStatuses.Contains(s.ShipmentStatus)),
                    InTransitShipments = g.Count(s => InTransitShipmentStatuses.Contains(s.ShipmentStatus)),
                    CancelledShipments = g.Count(s => CancelledShipmentStatuses.Contains(s.ShipmentStatus))
                })
                .OrderBy(r => r.Year)
                .ThenBy(r => r.Month)
                .ToListAsync(cancellationToken);

            return rows.Select(r => new ShipmentTrendDto
            {
                Period = $"{r.Year:D4}-{r.Month:D2}",
                TotalShipments = r.TotalShipments,
                CompletedShipments = r.CompletedShipments,
                PendingShipments = r.PendingShipments,
                InTransitShipments = r.InTransitShipments,
                CancelledShipments = r.CancelledShipments
            }).ToList();
        }

        public async Task<List<RevenueExpenseDto>> GetRevenueExpensesAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            var monthlyFinancials = await BuildMonthlyProfitabilityInternalAsync(organizationId, effectiveBranchId, filter, cancellationToken);
            return monthlyFinancials.Select(m => new RevenueExpenseDto
            {
                Period = m.Period,
                Revenue = m.TotalRevenue,
                Expenses = m.TotalExpenses,
                GrossProfit = m.GrossProfit,
                ProfitMarginPercentage = m.ProfitMarginPercentage
            }).ToList();
        }

        public async Task<List<ShipmentStatusDto>> GetShipmentStatusDistributionAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            var grouped = await BuildFilteredShipmentsQuery(organizationId, effectiveBranchId, filter)
                .GroupBy(s => s.ShipmentStatus)
                .Select(g => new
                {
                    Status = g.Key,
                    Count = g.Count()
                })
                .OrderByDescending(x => x.Count)
                .ThenBy(x => x.Status)
                .ToListAsync(cancellationToken);

            var total = grouped.Sum(x => x.Count);
            return grouped.Select(x => new ShipmentStatusDto
            {
                Status = x.Status,
                ShipmentCount = x.Count,
                Percentage = total > 0 ? Math.Round((decimal)x.Count / total * 100m, 2) : 0m
            }).ToList();
        }

        public async Task<List<VehicleUtilizationDto>> GetVehicleUtilizationAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            var vehicleItems = await BuildVehicleUtilizationCoreAsync(organizationId, effectiveBranchId, filter, cancellationToken);
            return vehicleItems.Select(v => new VehicleUtilizationDto
            {
                VehicleId = v.VehicleId,
                VehicleNumber = v.VehicleNumber,
                VehicleType = v.VehicleType,
                TotalTrips = v.TotalTrips,
                TotalDistance = v.TotalDistance,
                ActiveDays = v.ActiveDays,
                IdleDays = v.IdleDays,
                UtilizationPercentage = v.UtilizationPercentage,
                UtilizationFormula = v.UtilizationFormula
            }).ToList();
        }

        public async Task<List<DriverPerformanceDto>> GetDriverPerformanceAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            return await BuildDriverPerformanceCoreAsync(organizationId, effectiveBranchId, filter, cancellationToken);
        }

        public async Task<List<DeliveryPerformanceDto>> GetDeliveryPerformanceAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            var rows = await BuildFilteredShipmentsQuery(organizationId, effectiveBranchId, filter)
                .Where(s => CompletedShipmentStatuses.Contains(s.ShipmentStatus) &&
                            s.ExpectedDeliveryDate != null &&
                            s.ActualDeliveryDate != null)
                .Select(s => new
                {
                    s.ActualDeliveryDate,
                    s.ExpectedDeliveryDate,
                    s.DispatchedAt,
                    s.BookingDate
                })
                .ToListAsync(cancellationToken);

            return rows
                .GroupBy(r => new { r.ActualDeliveryDate!.Value.Year, r.ActualDeliveryDate!.Value.Month })
                .OrderBy(g => g.Key.Year)
                .ThenBy(g => g.Key.Month)
                .Select(g =>
                {
                    var onTime = g.Count(x => x.ActualDeliveryDate!.Value <= x.ExpectedDeliveryDate!.Value);
                    var total = g.Count();
                    var delayed = total - onTime;
                    var durations = g.Select(x =>
                    {
                        var start = x.DispatchedAt ?? x.BookingDate;
                        var hours = (x.ActualDeliveryDate!.Value - start).TotalHours;
                        return hours >= 0 ? (double?)hours : null;
                    }).Where(h => h.HasValue).Select(h => h!.Value).ToList();

                    return new DeliveryPerformanceDto
                    {
                        Period = $"{g.Key.Year:D4}-{g.Key.Month:D2}",
                        OnTimeDeliveries = onTime,
                        DelayedDeliveries = delayed,
                        AverageDeliveryDuration = durations.Count > 0 ? Math.Round((decimal)durations.Average(), 2) : null,
                        TotalCompletedDeliveries = total
                    };
                })
                .ToList();
        }

        public async Task<List<CustomerPerformanceDto>> GetCustomerPerformanceAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            var report = await BuildCustomerReportCoreAsync(organizationId, effectiveBranchId, filter, cancellationToken);
            return report.Select(c => new CustomerPerformanceDto
            {
                CustomerId = c.CustomerId,
                CustomerName = c.CustomerName,
                TotalShipments = c.TotalShipments,
                CompletedShipments = c.CompletedShipments,
                PendingShipments = c.PendingShipments,
                TotalRevenue = c.TotalRevenue,
                OutstandingAmount = c.OutstandingAmount
            }).ToList();
        }

        public async Task<List<TransporterPerformanceDto>> GetTransporterPerformanceAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            return await BuildTransporterPerformanceCoreAsync(organizationId, effectiveBranchId, filter, cancellationToken);
        }

        // ================= CORE FILTERING & FINANCIAL HELPERS =================

        private IQueryable<LogisticsShipment> BuildFilteredShipmentsQuery(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter)
        {
            var query = _context.LogisticsShipments
                .AsNoTracking()
                .Where(s => s.OrganizationId == organizationId && !s.IsDeleted);

            if (effectiveBranchId.HasValue)
            {
                query = query.Where(s => s.BranchId == effectiveBranchId.Value);
            }

            if (filter.EffectiveFromUtc.HasValue)
            {
                var from = filter.EffectiveFromUtc.Value;
                query = query.Where(s => s.BookingDate >= from);
            }

            if (filter.EffectiveToExclusiveUtc.HasValue)
            {
                var toExcl = filter.EffectiveToExclusiveUtc.Value;
                query = query.Where(s => s.BookingDate < toExcl);
            }

            if (filter.LocationId.HasValue)
            {
                var locId = filter.LocationId.Value;
                query = query.Where(s => s.OriginLocationId == locId || s.DestinationLocationId == locId);
            }

            if (filter.TransporterId.HasValue)
            {
                query = query.Where(s => s.TransporterId == filter.TransporterId.Value);
            }

            if (filter.VehicleId.HasValue)
            {
                query = query.Where(s => s.VehicleId == filter.VehicleId.Value);
            }

            if (filter.DriverId.HasValue)
            {
                query = query.Where(s => s.DriverProfileId == filter.DriverId.Value);
            }

            if (filter.CustomerId.HasValue)
            {
                query = query.Where(s => s.CustomerId == filter.CustomerId.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter.ShipmentStatus))
            {
                var st = filter.ShipmentStatus.Trim().ToUpperInvariant();
                query = query.Where(s => s.ShipmentStatus == st);
            }

            if (!string.IsNullOrWhiteSpace(filter.DeliveryStatus))
            {
                var ds = filter.DeliveryStatus.Trim().ToUpperInvariant();
                query = query.Where(s => s.DeliveryStatus == ds);
            }

            if (!string.IsNullOrWhiteSpace(filter.PaymentStatus))
            {
                var ps = filter.PaymentStatus.Trim().ToUpperInvariant();
                query = query.Where(s => _context.LogisticsInvoices.Any(i =>
                    i.OrganizationId == organizationId &&
                    !i.IsDeleted &&
                    i.ShipmentId == s.Id &&
                    !ExcludedInvoiceStatuses.Contains(i.InvoiceStatus) &&
                    i.PaymentStatus == ps));
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                query = query.Where(s =>
                    s.ShipmentNumber.ToLower().Contains(term) ||
                    (s.OriginName != null && s.OriginName.ToLower().Contains(term)) ||
                    (s.DestinationName != null && s.DestinationName.ToLower().Contains(term)) ||
                    (s.Customer != null && s.Customer.CustomerName.ToLower().Contains(term)) ||
                    (s.Vehicle != null && s.Vehicle.RegistrationNumber.ToLower().Contains(term)) ||
                    (s.Transporter != null && s.Transporter.TransporterName.ToLower().Contains(term)));
            }

            return query;
        }

        private IQueryable<LogisticsTrip> BuildFilteredTripsQuery(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter)
        {
            var query = _context.LogisticsTrips
                .AsNoTracking()
                .Where(t => t.OrganizationId == organizationId && !t.IsDeleted);

            if (effectiveBranchId.HasValue)
            {
                query = query.Where(t => t.BranchId == effectiveBranchId.Value);
            }

            if (filter.EffectiveFromUtc.HasValue)
            {
                var from = filter.EffectiveFromUtc.Value;
                query = query.Where(t => t.TripDate >= from);
            }

            if (filter.EffectiveToExclusiveUtc.HasValue)
            {
                var toExcl = filter.EffectiveToExclusiveUtc.Value;
                query = query.Where(t => t.TripDate < toExcl);
            }

            if (filter.LocationId.HasValue)
            {
                var locId = filter.LocationId.Value;
                query = query.Where(t => t.OriginLocationId == locId || t.DestinationLocationId == locId);
            }

            if (filter.TransporterId.HasValue)
            {
                query = query.Where(t => t.TransporterId == filter.TransporterId.Value);
            }

            if (filter.VehicleId.HasValue)
            {
                query = query.Where(t => t.VehicleId == filter.VehicleId.Value);
            }

            if (filter.DriverId.HasValue)
            {
                query = query.Where(t => t.DriverProfileId == filter.DriverId.Value);
            }

            if (filter.CustomerId.HasValue)
            {
                var custId = filter.CustomerId.Value;
                query = query.Where(t =>
                    (t.Booking != null && t.Booking.CustomerId == custId) ||
                    _context.LogisticsShipments.Any(s => s.OrganizationId == organizationId && !s.IsDeleted && s.TripId == t.Id && s.CustomerId == custId));
            }

            if (!string.IsNullOrWhiteSpace(filter.ShipmentStatus))
            {
                var st = filter.ShipmentStatus.Trim().ToUpperInvariant();
                query = query.Where(t => _context.LogisticsShipments.Any(s =>
                    s.OrganizationId == organizationId && !s.IsDeleted && s.TripId == t.Id && s.ShipmentStatus == st));
            }

            if (!string.IsNullOrWhiteSpace(filter.DeliveryStatus))
            {
                var ds = filter.DeliveryStatus.Trim().ToUpperInvariant();
                query = query.Where(t => _context.LogisticsShipments.Any(s =>
                    s.OrganizationId == organizationId && !s.IsDeleted && s.TripId == t.Id && s.DeliveryStatus == ds));
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                query = query.Where(t =>
                    t.TripNumber.ToLower().Contains(term) ||
                    (t.Vehicle != null && t.Vehicle.RegistrationNumber.ToLower().Contains(term)) ||
                    (t.Transporter != null && t.Transporter.TransporterName.ToLower().Contains(term)) ||
                    (t.DriverProfile != null && (
                        t.DriverProfile.DriverCode.ToLower().Contains(term) ||
                        _context.Employees.Any(e => e.OrganizationId == organizationId &&
                                                    e.Employee_Id == t.DriverProfile.EmployeeId &&
                                                    e.Name.ToLower().Contains(term)))));
            }

            return query;
        }

        private IQueryable<LogisticsInvoice> BuildValidInvoicesQuery(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPaymentStatusFilter)
        {
            var query = _context.LogisticsInvoices
                .AsNoTracking()
                .Where(i => i.OrganizationId == organizationId &&
                            !i.IsDeleted &&
                            !ExcludedInvoiceStatuses.Contains(i.InvoiceStatus));

            if (effectiveBranchId.HasValue)
            {
                var branchId = effectiveBranchId.Value;
                query = query.Where(i =>
                    i.BranchId == branchId ||
                    (i.BranchId == null && i.Shipment != null && i.Shipment.BranchId == branchId));
            }

            if (filter.EffectiveFromUtc.HasValue)
            {
                var from = filter.EffectiveFromUtc.Value;
                query = query.Where(i => i.InvoiceDate >= from);
            }

            if (filter.EffectiveToExclusiveUtc.HasValue)
            {
                var toExcl = filter.EffectiveToExclusiveUtc.Value;
                query = query.Where(i => i.InvoiceDate < toExcl);
            }

            if (filter.CustomerId.HasValue)
            {
                query = query.Where(i => i.CustomerId == filter.CustomerId.Value);
            }

            if (filter.LocationId.HasValue)
            {
                var locId = filter.LocationId.Value;
                query = query.Where(i => i.Shipment != null &&
                                         (i.Shipment.OriginLocationId == locId || i.Shipment.DestinationLocationId == locId));
            }

            if (filter.TransporterId.HasValue)
            {
                var transId = filter.TransporterId.Value;
                query = query.Where(i =>
                    (i.Shipment != null && i.Shipment.TransporterId == transId) ||
                    (i.Trip != null && i.Trip.TransporterId == transId));
            }

            if (filter.VehicleId.HasValue)
            {
                var vehId = filter.VehicleId.Value;
                query = query.Where(i =>
                    (i.Shipment != null && i.Shipment.VehicleId == vehId) ||
                    (i.Trip != null && i.Trip.VehicleId == vehId));
            }

            if (filter.DriverId.HasValue)
            {
                var drvId = filter.DriverId.Value;
                query = query.Where(i =>
                    (i.Shipment != null && i.Shipment.DriverProfileId == drvId) ||
                    (i.Trip != null && i.Trip.DriverProfileId == drvId));
            }

            if (!string.IsNullOrWhiteSpace(filter.ShipmentStatus))
            {
                var st = filter.ShipmentStatus.Trim().ToUpperInvariant();
                query = query.Where(i => i.Shipment != null && i.Shipment.ShipmentStatus == st);
            }

            if (!string.IsNullOrWhiteSpace(filter.DeliveryStatus))
            {
                var ds = filter.DeliveryStatus.Trim().ToUpperInvariant();
                query = query.Where(i => i.Shipment != null && i.Shipment.DeliveryStatus == ds);
            }

            if (applyPaymentStatusFilter && !string.IsNullOrWhiteSpace(filter.PaymentStatus))
            {
                var ps = filter.PaymentStatus.Trim().ToUpperInvariant();
                query = query.Where(i => i.PaymentStatus == ps);
            }

            return query;
        }

        private sealed class InvoiceFinancialRow
        {
            public int InvoiceId { get; set; }
            public string InvoiceNumber { get; set; } = string.Empty;
            public DateTime InvoiceDate { get; set; }
            public DateTime? DueDate { get; set; }
            public int CustomerId { get; set; }
            public string CustomerName { get; set; } = string.Empty;
            public int? ShipmentId { get; set; }
            public string? ShipmentNumber { get; set; }
            public int? BranchId { get; set; }
            public string InvoiceStatus { get; set; } = string.Empty;
            public string StoredPaymentStatus { get; set; } = string.Empty;
            public decimal NetAmount { get; set; }
            public decimal PaidAmount { get; set; }
        }

        private IQueryable<InvoiceFinancialRow> BuildInvoiceFinancialProjection(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPaymentStatusFilter)
        {
            var invoices = BuildValidInvoicesQuery(organizationId, effectiveBranchId, filter, applyPaymentStatusFilter: false);

            var projected = invoices.Select(i => new InvoiceFinancialRow
            {
                InvoiceId = i.Id,
                InvoiceNumber = i.InvoiceNumber,
                InvoiceDate = i.InvoiceDate,
                DueDate = i.DueDate,
                CustomerId = i.CustomerId,
                CustomerName = i.Customer != null ? i.Customer.CustomerName : string.Empty,
                ShipmentId = i.ShipmentId,
                ShipmentNumber = i.Shipment != null ? i.Shipment.ShipmentNumber : null,
                BranchId = i.BranchId ?? (i.Shipment != null ? i.Shipment.BranchId : null),
                InvoiceStatus = i.InvoiceStatus,
                StoredPaymentStatus = i.PaymentStatus,
                NetAmount =
                    i.TotalAmount
                    - _context.LogisticsInvoiceAdjustments
                        .Where(a => a.OrganizationId == organizationId &&
                                    !a.IsDeleted &&
                                    a.InvoiceId == i.Id &&
                                    a.ApprovalStatus == "APPROVED" &&
                                    (a.AdjustmentType == "CREDIT_NOTE" || a.AdjustmentType == "DISCOUNT" || a.AdjustmentType == "WRITE_OFF"))
                        .Sum(a => a.Amount)
                    + _context.LogisticsInvoiceAdjustments
                        .Where(a => a.OrganizationId == organizationId &&
                                    !a.IsDeleted &&
                                    a.InvoiceId == i.Id &&
                                    a.ApprovalStatus == "APPROVED" &&
                                    a.AdjustmentType == "DEBIT_NOTE")
                        .Sum(a => a.Amount),
                PaidAmount = _context.LogisticsInvoicePayments
                    .Where(p => p.OrganizationId == organizationId &&
                                !p.IsDeleted &&
                                p.InvoiceId == i.Id &&
                                ValidPaymentStatuses.Contains(p.PaymentStatus) &&
                                !_context.LogisticsInvoicePayments.Any(dup =>
                                    dup.OrganizationId == organizationId &&
                                    !dup.IsDeleted &&
                                    dup.InvoiceId == p.InvoiceId &&
                                    ValidPaymentStatuses.Contains(dup.PaymentStatus) &&
                                    p.ExternalTransactionRef != null &&
                                    p.ExternalTransactionRef != "" &&
                                    dup.ExternalTransactionRef == p.ExternalTransactionRef &&
                                    dup.Id < p.Id))
                    .Sum(p => p.Amount)
            });

            if (applyPaymentStatusFilter && !string.IsNullOrWhiteSpace(filter.PaymentStatus))
            {
                var ps = filter.PaymentStatus.Trim().ToUpperInvariant();
                var today = DateTime.UtcNow.Date;
                projected = ps switch
                {
                    "PAID" => projected.Where(x => x.NetAmount - x.PaidAmount <= 0m),
                    "PARTIAL" => projected.Where(x => x.PaidAmount > 0m && x.NetAmount - x.PaidAmount > 0m),
                    "OVERDUE" => projected.Where(x => x.NetAmount - x.PaidAmount > 0m && x.DueDate != null && x.DueDate < today),
                    "UNPAID" => projected.Where(x => x.PaidAmount <= 0m && x.NetAmount - x.PaidAmount > 0m),
                    _ => projected.Where(x => x.StoredPaymentStatus == ps)
                };
            }

            return projected;
        }

        private IQueryable<TripExpense> BuildDeduplicatedEligibleTripExpensesQuery(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter)
        {
            var query = _context.LogisticsTripExpenses
                .AsNoTracking()
                .Where(e => e.OrganizationId == organizationId &&
                            !e.IsDeleted &&
                            !e.IsVoid &&
                            e.ApprovalStatus == "APPROVED" &&
                            !_context.LogisticsTripExpenses.Any(dup =>
                                dup.OrganizationId == organizationId &&
                                !dup.IsDeleted &&
                                !dup.IsVoid &&
                                dup.ApprovalStatus == "APPROVED" &&
                                dup.TripId == e.TripId &&
                                e.SourceReferenceKey != null &&
                                e.SourceReferenceKey != "" &&
                                dup.SourceReferenceKey == e.SourceReferenceKey &&
                                dup.Id < e.Id));

            if (effectiveBranchId.HasValue)
            {
                var branchId = effectiveBranchId.Value;
                query = query.Where(e =>
                    e.BranchId == branchId ||
                    (e.BranchId == null && e.Trip != null && e.Trip.BranchId == branchId));
            }

            if (filter.EffectiveFromUtc.HasValue)
            {
                var from = filter.EffectiveFromUtc.Value;
                query = query.Where(e => e.ExpenseDate >= from);
            }

            if (filter.EffectiveToExclusiveUtc.HasValue)
            {
                var toExcl = filter.EffectiveToExclusiveUtc.Value;
                query = query.Where(e => e.ExpenseDate < toExcl);
            }

            if (filter.VehicleId.HasValue)
            {
                var vehId = filter.VehicleId.Value;
                query = query.Where(e => e.VehicleId == vehId || (e.VehicleId == null && e.Trip != null && e.Trip.VehicleId == vehId));
            }

            if (filter.DriverId.HasValue)
            {
                var drvId = filter.DriverId.Value;
                query = query.Where(e => e.DriverProfileId == drvId || (e.DriverProfileId == null && e.Trip != null && e.Trip.DriverProfileId == drvId));
            }

            if (filter.TransporterId.HasValue)
            {
                var transId = filter.TransporterId.Value;
                query = query.Where(e => e.Trip != null && e.Trip.TransporterId == transId);
            }

            if (filter.LocationId.HasValue)
            {
                var locId = filter.LocationId.Value;
                query = query.Where(e => e.Trip != null && (e.Trip.OriginLocationId == locId || e.Trip.DestinationLocationId == locId));
            }

            if (filter.CustomerId.HasValue)
            {
                var custId = filter.CustomerId.Value;
                query = query.Where(e => e.Trip != null &&
                    ((e.Trip.Booking != null && e.Trip.Booking.CustomerId == custId) ||
                     _context.LogisticsShipments.Any(s => s.OrganizationId == organizationId && !s.IsDeleted && s.TripId == e.TripId && s.CustomerId == custId)));
            }

            return query;
        }

        private IQueryable<FuelLog> BuildStandaloneFuelLogsQuery(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter)
        {
            var query = _context.LogisticsFuelLogs
                .AsNoTracking()
                .Where(f => f.OrganizationId == organizationId &&
                            !f.IsDeleted &&
                            !_context.LogisticsTripExpenses.Any(e =>
                                e.OrganizationId == organizationId &&
                                !e.IsDeleted &&
                                !e.IsVoid &&
                                e.ApprovalStatus == "APPROVED" &&
                                e.FuelLogId == f.Id));

            if (effectiveBranchId.HasValue)
            {
                var branchId = effectiveBranchId.Value;
                query = query.Where(f => _context.LogisticsLocations.Any(l =>
                    l.OrganizationId == organizationId &&
                    !l.IsDeleted &&
                    l.BranchId == branchId &&
                    f.Vehicle != null &&
                    f.Vehicle.HomeLocationId == l.Id));
            }

            if (filter.EffectiveFromUtc.HasValue)
            {
                var from = filter.EffectiveFromUtc.Value;
                query = query.Where(f => f.FuelDate >= from);
            }

            if (filter.EffectiveToExclusiveUtc.HasValue)
            {
                var toExcl = filter.EffectiveToExclusiveUtc.Value;
                query = query.Where(f => f.FuelDate < toExcl);
            }

            if (filter.VehicleId.HasValue)
            {
                query = query.Where(f => f.VehicleId == filter.VehicleId.Value);
            }

            if (filter.LocationId.HasValue)
            {
                var locId = filter.LocationId.Value;
                query = query.Where(f => f.Vehicle != null && f.Vehicle.HomeLocationId == locId);
            }

            // FuelLog is vehicle-level; if user filtered specifically by Customer, Driver, or Transporter without Vehicle,
            // match only if vehicle was assigned to that driver/transporter or exclude unlinked logs when customer-scoped.
            if (filter.CustomerId.HasValue || filter.TransporterId.HasValue)
            {
                query = query.Where(_ => false);
            }

            if (filter.DriverId.HasValue)
            {
                var drvId = filter.DriverId.Value;
                query = query.Where(f => _context.LogisticsDriverVehicleAssignments.Any(a =>
                    a.OrganizationId == organizationId &&
                    a.DriverProfileId == drvId &&
                    a.VehicleId == f.VehicleId &&
                    a.AssignedFrom <= f.FuelDate &&
                    (a.AssignedTo == null || a.AssignedTo >= f.FuelDate)));
            }

            return query;
        }

        private IQueryable<VehicleMaintenance> BuildStandaloneMaintenanceQuery(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter)
        {
            var query = _context.LogisticsVehicleMaintenance
                .AsNoTracking()
                .Where(m => m.OrganizationId == organizationId &&
                            !m.IsDeleted &&
                            m.Status == "COMPLETED" &&
                            m.ActualCost != null &&
                            m.ActualCost > 0m &&
                            !_context.LogisticsTripExpenses.Any(e =>
                                e.OrganizationId == organizationId &&
                                !e.IsDeleted &&
                                !e.IsVoid &&
                                e.ApprovalStatus == "APPROVED" &&
                                e.MaintenanceId == m.Id));

            if (effectiveBranchId.HasValue)
            {
                var branchId = effectiveBranchId.Value;
                query = query.Where(m => _context.LogisticsLocations.Any(l =>
                    l.OrganizationId == organizationId &&
                    !l.IsDeleted &&
                    l.BranchId == branchId &&
                    m.Vehicle != null &&
                    m.Vehicle.HomeLocationId == l.Id));
            }

            if (filter.EffectiveFromUtc.HasValue)
            {
                var from = filter.EffectiveFromUtc.Value;
                query = query.Where(m => (m.CompletedDate ?? m.ScheduledDate) >= from);
            }

            if (filter.EffectiveToExclusiveUtc.HasValue)
            {
                var toExcl = filter.EffectiveToExclusiveUtc.Value;
                query = query.Where(m => (m.CompletedDate ?? m.ScheduledDate) < toExcl);
            }

            if (filter.VehicleId.HasValue)
            {
                query = query.Where(m => m.VehicleId == filter.VehicleId.Value);
            }

            if (filter.LocationId.HasValue)
            {
                var locId = filter.LocationId.Value;
                query = query.Where(m => m.Vehicle != null && m.Vehicle.HomeLocationId == locId);
            }

            if (filter.CustomerId.HasValue || filter.TransporterId.HasValue || filter.DriverId.HasValue)
            {
                query = query.Where(_ => false);
            }

            return query;
        }

        private async Task<decimal> CalculateTotalEligibleExpensesAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken)
        {
            var tripExpenseSum = await BuildDeduplicatedEligibleTripExpensesQuery(organizationId, effectiveBranchId, filter)
                .SumAsync(e => (decimal?)e.Amount, cancellationToken) ?? 0m;

            var standaloneFuelSum = await BuildStandaloneFuelLogsQuery(organizationId, effectiveBranchId, filter)
                .SumAsync(f => (decimal?)f.TotalCost, cancellationToken) ?? 0m;

            var standaloneMaintSum = await BuildStandaloneMaintenanceQuery(organizationId, effectiveBranchId, filter)
                .SumAsync(m => m.ActualCost, cancellationToken) ?? 0m;

            var transporterSettlementSum = await BuildEligibleSettlementsQuery(organizationId, effectiveBranchId, filter)
                .SumAsync(s => (decimal?)(s.TotalPayable > 0m ? s.TotalPayable : (s.FreightAmount + s.AdditionalCharges - s.DeductionAmount + s.TaxAmount)), cancellationToken) ?? 0m;

            var unlinkedTripFreightSum = await BuildFilteredTripsQuery(organizationId, effectiveBranchId, filter)
                .Where(t => t.TripStatus != "CANCELLED" &&
                            t.TransporterId != null &&
                            t.TransporterFreightAmount > 0m &&
                            !_context.LogisticsTransporterSettlements.Any(s =>
                                s.OrganizationId == organizationId &&
                                !s.IsDeleted &&
                                !ExcludedSettlementStatuses.Contains(s.Status) &&
                                s.TripId == t.Id))
                .SumAsync(t => (decimal?)t.TransporterFreightAmount, cancellationToken) ?? 0m;

            return tripExpenseSum + standaloneFuelSum + standaloneMaintSum + transporterSettlementSum + unlinkedTripFreightSum;
        }

        private IQueryable<TransporterSettlement> BuildEligibleSettlementsQuery(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter)
        {
            var query = _context.LogisticsTransporterSettlements
                .AsNoTracking()
                .Where(s => s.OrganizationId == organizationId &&
                            !s.IsDeleted &&
                            !ExcludedSettlementStatuses.Contains(s.Status));

            if (effectiveBranchId.HasValue)
            {
                var branchId = effectiveBranchId.Value;
                query = query.Where(s => s.BranchId == branchId || (s.BranchId == null && s.Trip != null && s.Trip.BranchId == branchId));
            }

            if (filter.EffectiveFromUtc.HasValue)
            {
                var from = filter.EffectiveFromUtc.Value;
                query = query.Where(s => s.SettlementDate >= from);
            }

            if (filter.EffectiveToExclusiveUtc.HasValue)
            {
                var toExcl = filter.EffectiveToExclusiveUtc.Value;
                query = query.Where(s => s.SettlementDate < toExcl);
            }

            if (filter.TransporterId.HasValue)
            {
                query = query.Where(s => s.TransporterId == filter.TransporterId.Value);
            }

            if (filter.VehicleId.HasValue)
            {
                var vehId = filter.VehicleId.Value;
                query = query.Where(s => s.Trip != null && s.Trip.VehicleId == vehId);
            }

            if (filter.DriverId.HasValue)
            {
                var drvId = filter.DriverId.Value;
                query = query.Where(s => s.Trip != null && s.Trip.DriverProfileId == drvId);
            }

            if (filter.LocationId.HasValue)
            {
                var locId = filter.LocationId.Value;
                query = query.Where(s => s.Trip != null && (s.Trip.OriginLocationId == locId || s.Trip.DestinationLocationId == locId));
            }

            if (filter.CustomerId.HasValue)
            {
                var custId = filter.CustomerId.Value;
                query = query.Where(s => s.Trip != null &&
                    ((s.Trip.Booking != null && s.Trip.Booking.CustomerId == custId) ||
                     _context.LogisticsShipments.Any(sh => sh.OrganizationId == organizationId && !sh.IsDeleted && sh.TripId == s.TripId && sh.CustomerId == custId)));
            }

            return query;
        }

        private async Task<List<ProfitabilityReportDto>> BuildMonthlyProfitabilityInternalAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken)
        {
            var shipmentCounts = await BuildFilteredShipmentsQuery(organizationId, effectiveBranchId, filter)
                .GroupBy(s => new { s.BookingDate.Year, s.BookingDate.Month })
                .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count() })
                .ToListAsync(cancellationToken);

            var invoiceRows = await BuildInvoiceFinancialProjection(organizationId, effectiveBranchId, filter, applyPaymentStatusFilter: true)
                .Select(i => new { i.InvoiceDate.Year, i.InvoiceDate.Month, i.NetAmount })
                .ToListAsync(cancellationToken);

            var tripExpenses = await BuildDeduplicatedEligibleTripExpensesQuery(organizationId, effectiveBranchId, filter)
                .GroupBy(e => new { e.ExpenseDate.Year, e.ExpenseDate.Month, e.ExpenseCategory })
                .Select(g => new { g.Key.Year, g.Key.Month, g.Key.ExpenseCategory, Amount = g.Sum(x => x.Amount) })
                .ToListAsync(cancellationToken);

            var standaloneFuel = await BuildStandaloneFuelLogsQuery(organizationId, effectiveBranchId, filter)
                .GroupBy(f => new { f.FuelDate.Year, f.FuelDate.Month })
                .Select(g => new { g.Key.Year, g.Key.Month, Amount = g.Sum(x => x.TotalCost) })
                .ToListAsync(cancellationToken);

            var standaloneMaint = await BuildStandaloneMaintenanceQuery(organizationId, effectiveBranchId, filter)
                .Select(m => new { Date = m.CompletedDate ?? m.ScheduledDate, Amount = m.ActualCost ?? 0m })
                .ToListAsync(cancellationToken);

            var settlements = await BuildEligibleSettlementsQuery(organizationId, effectiveBranchId, filter)
                .GroupBy(s => new { s.SettlementDate.Year, s.SettlementDate.Month })
                .Select(g => new { g.Key.Year, g.Key.Month, Amount = g.Sum(x => x.TotalPayable > 0m ? x.TotalPayable : (x.FreightAmount + x.AdditionalCharges - x.DeductionAmount + x.TaxAmount)) })
                .ToListAsync(cancellationToken);

            var unlinkedTripFreight = await BuildFilteredTripsQuery(organizationId, effectiveBranchId, filter)
                .Where(t => t.TripStatus != "CANCELLED" &&
                            t.TransporterId != null &&
                            t.TransporterFreightAmount > 0m &&
                            !_context.LogisticsTransporterSettlements.Any(s =>
                                s.OrganizationId == organizationId &&
                                !s.IsDeleted &&
                                !ExcludedSettlementStatuses.Contains(s.Status) &&
                                s.TripId == t.Id))
                .GroupBy(t => new { t.TripDate.Year, t.TripDate.Month })
                .Select(g => new { g.Key.Year, g.Key.Month, Amount = g.Sum(x => x.TransporterFreightAmount) })
                .ToListAsync(cancellationToken);

            var periods = new HashSet<(int Year, int Month)>();
            foreach (var r in shipmentCounts) periods.Add((r.Year, r.Month));
            foreach (var r in invoiceRows) periods.Add((r.Year, r.Month));
            foreach (var r in tripExpenses) periods.Add((r.Year, r.Month));
            foreach (var r in standaloneFuel) periods.Add((r.Year, r.Month));
            foreach (var r in standaloneMaint) periods.Add((r.Date.Year, r.Date.Month));
            foreach (var r in settlements) periods.Add((r.Year, r.Month));
            foreach (var r in unlinkedTripFreight) periods.Add((r.Year, r.Month));

            var results = new List<ProfitabilityReportDto>();
            foreach (var (year, month) in periods.OrderBy(p => p.Year).ThenBy(p => p.Month))
            {
                var periodKey = $"{year:D4}-{month:D2}";
                var totalShipments = shipmentCounts.Where(x => x.Year == year && x.Month == month).Sum(x => x.Count);
                var revenue = Math.Round(invoiceRows.Where(x => x.Year == year && x.Month == month).Sum(x => x.NetAmount), 2);

                var monthExpenses = tripExpenses.Where(x => x.Year == year && x.Month == month).ToList();
                var fuel = monthExpenses.Where(x => x.ExpenseCategory == "FUEL").Sum(x => x.Amount)
                         + standaloneFuel.Where(x => x.Year == year && x.Month == month).Sum(x => x.Amount);
                var toll = monthExpenses.Where(x => x.ExpenseCategory == "TOLL").Sum(x => x.Amount);
                var driver = monthExpenses.Where(x => x.ExpenseCategory == "DRIVER").Sum(x => x.Amount);
                var other = monthExpenses.Where(x => x.ExpenseCategory != "FUEL" && x.ExpenseCategory != "TOLL" && x.ExpenseCategory != "DRIVER").Sum(x => x.Amount)
                          + standaloneMaint.Where(x => x.Date.Year == year && x.Date.Month == month).Sum(x => x.Amount)
                          + settlements.Where(x => x.Year == year && x.Month == month).Sum(x => x.Amount)
                          + unlinkedTripFreight.Where(x => x.Year == year && x.Month == month).Sum(x => x.Amount);

                fuel = Math.Round(fuel, 2);
                toll = Math.Round(toll, 2);
                driver = Math.Round(driver, 2);
                other = Math.Round(other, 2);
                var totalExp = Math.Round(fuel + toll + driver + other, 2);
                var grossProfit = Math.Round(revenue - totalExp, 2);
                var margin = revenue == 0m ? 0m : Math.Round(grossProfit / revenue * 100m, 2);

                results.Add(new ProfitabilityReportDto
                {
                    Period = periodKey,
                    TotalShipments = totalShipments,
                    TotalRevenue = revenue,
                    FuelExpenses = fuel,
                    TollExpenses = toll,
                    DriverExpenses = driver,
                    OtherExpenses = other,
                    TotalExpenses = totalExp,
                    GrossProfit = grossProfit,
                    ProfitMarginPercentage = margin
                });
            }

            return results;
        }
    }
}
