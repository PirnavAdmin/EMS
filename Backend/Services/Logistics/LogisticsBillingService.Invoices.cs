using System.Security.Claims;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Repositories.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public partial class LogisticsBillingService : ILogisticsBillingService
    {
        private static readonly string[] AllowedChargeTypes =
        {
            "FREIGHT", "LOADING", "UNLOADING", "DETENTION", "HANDLING", "PACKAGING", "OTHER"
        };

        private static readonly string[] InvoiceNonZeroEditBlockedStatuses =
        {
            "SUBMITTED", "APPROVED", "POSTED", "ISSUED", "PARTIALLY_PAID", "PAID", "OVERDUE", "CANCELLED", "VOID"
        };

        private readonly AppDbContext _context;
        private readonly ILogisticsBillingAccessResolver _accessResolver;
        private readonly IAuditLogService _auditLogService;
        private readonly LogisticsBillingHelper _helper;

        public LogisticsBillingService(
            AppDbContext context,
            ILogisticsBillingAccessResolver accessResolver,
            IAuditLogService auditLogService)
        {
            _context = context;
            _accessResolver = accessResolver;
            _auditLogService = auditLogService;
            _helper = new LogisticsBillingHelper(context, auditLogService);
        }

        // ================= B. CUSTOMER INVOICES =================

        public async Task<LogisticsBillingPagedResponseDto<LogisticsInvoiceListDto>> GetInvoicesAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var invQuery = BuildFilteredInvoicesQuery(access.OrganizationId, effectiveBranchId, query);

            if (!string.IsNullOrWhiteSpace(query.PaymentStatus))
            {
                var ps = query.PaymentStatus.Trim().ToUpperInvariant();
                invQuery = invQuery.Where(i => i.PaymentStatus == ps);
            }

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                invQuery = invQuery.Where(i =>
                    i.InvoiceNumber.ToLower().Contains(term) ||
                    (i.LRNumber != null && i.LRNumber.ToLower().Contains(term)) ||
                    (i.PurchaseOrderNumber != null && i.PurchaseOrderNumber.ToLower().Contains(term)) ||
                    (i.Customer != null && i.Customer.CustomerName.ToLower().Contains(term)));
            }

            invQuery = ApplyInvoiceSorting(invQuery, query.SortBy, query.IsDescending);

            int total = await invQuery.CountAsync(ct);
            int skip = (query.Page - 1) * query.PageSize;

            var rows = await invQuery
                .Skip(skip)
                .Take(query.PageSize)
                .Select(i => new
                {
                    Invoice = i,
                    CustomerName = i.Customer != null ? i.Customer.CustomerName : string.Empty,
                    ShipmentNumber = i.Shipment != null ? i.Shipment.ShipmentNumber : null,
                    TripNumber = i.Trip != null ? i.Trip.TripNumber : null
                })
                .ToListAsync(ct);

            var branchMap = await GetBranchNameMapAsync(access.OrganizationId, ct);
            var invIds = rows.Select(r => r.Invoice.Id).ToList();

            var adjustments = invIds.Count == 0
                ? new List<LogisticsInvoiceAdjustment>()
                : await _context.LogisticsInvoiceAdjustments.AsNoTracking()
                    .Where(a => a.OrganizationId == access.OrganizationId && !a.IsDeleted && invIds.Contains(a.InvoiceId))
                    .ToListAsync(ct);

            var payments = invIds.Count == 0
                ? new List<LogisticsInvoicePayment>()
                : await _context.LogisticsInvoicePayments.AsNoTracking()
                    .Where(p => p.OrganizationId == access.OrganizationId && !p.IsDeleted && invIds.Contains(p.InvoiceId))
                    .ToListAsync(ct);

            var data = rows.Select(r =>
            {
                var i = r.Invoice;
                var invAdj = adjustments.Where(a => a.InvoiceId == i.Id);
                var invPay = payments.Where(p => p.InvoiceId == i.Id);
                var (netAmount, paidAmount, outstanding, _, _, payStatus) =
                    LogisticsBillingHelper.ComputeInvoiceBalances(i, invAdj, invPay);

                return new LogisticsInvoiceListDto
                {
                    Id = i.Id,
                    InvoiceNumber = i.InvoiceNumber,
                    CustomerId = i.CustomerId,
                    CustomerName = r.CustomerName,
                    BranchId = i.BranchId,
                    BranchName = i.BranchId.HasValue && branchMap.TryGetValue(i.BranchId.Value, out var bn) ? bn : null,
                    InvoiceDate = i.InvoiceDate,
                    DueDate = i.DueDate,
                    BillingAddress = i.BillingAddress,
                    GSTIN = i.CustomerGstin,
                    ShipmentId = i.ShipmentId,
                    ShipmentNumber = r.ShipmentNumber,
                    TripId = i.TripId,
                    TripNumber = r.TripNumber,
                    LRNumber = i.LRNumber,
                    PurchaseOrderNumber = i.PurchaseOrderNumber,
                    PaymentTerms = i.PaymentTerms,
                    SubTotal = i.SubTotal,
                    DiscountAmount = i.DiscountAmount,
                    TaxableAmount = i.TaxableAmount > 0m || i.SubTotal == 0m ? i.TaxableAmount : Math.Max(0m, i.SubTotal - i.DiscountAmount),
                    CGST = i.CgstAmount,
                    SGST = i.SgstAmount,
                    IGST = i.IgstAmount,
                    TotalTax = i.TaxAmount,
                    GrandTotal = i.TotalAmount,
                    NetAmount = netAmount,
                    PaidAmount = paidAmount,
                    OutstandingAmount = LogisticsBillingHelper.FinalizedInvoiceStatuses.Contains(i.InvoiceStatus) ? outstanding : 0m,
                    Currency = i.Currency,
                    InvoiceStatus = i.InvoiceStatus,
                    PaymentStatus = payStatus,
                    Remarks = i.Notes
                };
            }).ToList();

            return BuildPagedResponse(data, query.Page, query.PageSize, total, "Invoices retrieved successfully");
        }

        public async Task<LogisticsInvoiceDetailDto> GetInvoiceByIdAsync(
            ClaimsPrincipal user,
            int id,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var invoice = await _context.LogisticsInvoices
                .AsNoTracking()
                .Include(i => i.Items.Where(it => !it.IsDeleted))
                .FirstOrDefaultAsync(i => i.OrganizationId == access.OrganizationId && i.Id == id && !i.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Invoice not found.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");
            return await MapInvoiceDetailAsync(access.OrganizationId, invoice, ct);
        }

        public async Task<LogisticsInvoiceDetailDto> CreateInvoiceAsync(
            ClaimsPrincipal user,
            CreateLogisticsInvoiceDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, dto.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, dto.BranchId);

            var customer = await _helper.GetCustomerSnapshotAsync(access.OrganizationId, dto.CustomerId, ct)
                ?? throw new InvalidOperationException("Customer not found in this organization.");

            await ValidateInvoiceLinksAsync(access.OrganizationId, effectiveBranchId, dto.ShipmentId, dto.TripId, dto.BookingId, ct);

            var invoiceDate = (dto.InvoiceDate ?? DateTime.UtcNow).Date;
            if (dto.DueDate.HasValue && dto.DueDate.Value.Date < invoiceDate)
            {
                throw new InvalidOperationException("DueDate cannot be earlier than InvoiceDate.");
            }

            var dueDate = dto.DueDate?.Date ?? invoiceDate.AddDays(Math.Max(0, customer.PaymentTermsDays));
            var supplyType = NormalizeGstSupplyType(dto.GstSupplyType);
            var defaultCurrency = await _helper.GetDefaultCurrencyAsync(access.OrganizationId, ct);
            var currency = string.IsNullOrWhiteSpace(dto.Currency) ? defaultCurrency : dto.Currency.Trim().ToUpperInvariant();

            var taxConfigs = await _helper.GetActiveTaxConfigsAsync(access.OrganizationId, invoiceDate, ct);

            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            string invoiceNumber = await GenerateUniqueInvoiceNumberAsync(access.OrganizationId, ct);
            var now = DateTime.UtcNow;
            var status = dto.SubmitImmediately ? "SUBMITTED" : "DRAFT";

            var invoice = new LogisticsInvoice
            {
                OrganizationId = access.OrganizationId,
                InvoiceNumber = invoiceNumber,
                InvoiceDate = invoiceDate,
                DueDate = dueDate,
                CustomerId = dto.CustomerId,
                ShipmentId = dto.ShipmentId,
                TripId = dto.TripId,
                BookingId = dto.BookingId,
                BranchId = effectiveBranchId,
                BillingAddress = string.IsNullOrWhiteSpace(dto.BillingAddress) ? customer.BillingAddress : dto.BillingAddress.Trim(),
                CustomerGstin = string.IsNullOrWhiteSpace(dto.GSTIN) ? customer.TaxNumber : dto.GSTIN.Trim().ToUpperInvariant(),
                CompanyGstin = dto.CompanyGstin?.Trim().ToUpperInvariant(),
                LRNumber = dto.LRNumber?.Trim(),
                PurchaseOrderNumber = dto.PurchaseOrderNumber?.Trim(),
                PaymentTerms = string.IsNullOrWhiteSpace(dto.PaymentTerms) ? $"{customer.PaymentTermsDays} Days" : dto.PaymentTerms.Trim(),
                GstSupplyType = supplyType,
                DiscountAmount = Math.Round(dto.DiscountAmount, 2, MidpointRounding.AwayFromZero),
                Currency = currency,
                InvoiceStatus = status,
                PaymentStatus = "UNPAID",
                Notes = dto.Remarks?.Trim(),
                SubmittedAt = dto.SubmitImmediately ? now : null,
                SubmittedBy = dto.SubmitImmediately ? access.Actor : null,
                CreatedBy = access.Actor,
                UpdatedBy = access.Actor,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.LogisticsInvoices.Add(invoice);
            await _context.SaveChangesAsync(ct);

            var builtItems = new List<LogisticsInvoiceItem>();
            foreach (var itemDto in dto.Items)
            {
                var line = await BuildInvoiceItemEntityAsync(access.OrganizationId, invoice.Id, supplyType, itemDto, taxConfigs, access.Actor, now, ct);
                builtItems.Add(line);
            }

            if (builtItems.Count > 0)
            {
                _context.LogisticsInvoiceItems.AddRange(builtItems);
                await _context.SaveChangesAsync(ct);
            }

            RecalculateInvoiceTotalsFromItems(invoice, builtItems, taxConfigs);
            await _context.SaveChangesAsync(ct);

            await _helper.LogBillingAuditAsync(
                access.OrganizationId,
                "INVOICE",
                invoice.Id,
                invoice.InvoiceNumber,
                dto.SubmitImmediately ? "CREATED_AND_SUBMITTED" : "CREATED",
                null,
                invoice.InvoiceStatus,
                access.Actor,
                dto.Remarks,
                new { invoice.InvoiceNumber, invoice.CustomerId, invoice.TotalAmount, ItemCount = builtItems.Count },
                user,
                ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetInvoiceByIdAsync(user, invoice.Id, ct);
        }

        public async Task<LogisticsInvoiceDetailDto> UpdateInvoiceAsync(
            ClaimsPrincipal user,
            int id,
            UpdateLogisticsInvoiceDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, dto.BranchId, ct);

            var invoice = await _context.LogisticsInvoices
                .Include(i => i.Items.Where(it => !it.IsDeleted))
                .FirstOrDefaultAsync(i => i.OrganizationId == access.OrganizationId && i.Id == id && !i.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Invoice not found.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");
            EnsureInvoiceDraft(invoice, "Only DRAFT invoices can be edited.");

            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, dto.BranchId);

            var customer = await _helper.GetCustomerSnapshotAsync(access.OrganizationId, dto.CustomerId, ct)
                ?? throw new InvalidOperationException("Customer not found in this organization.");

            await ValidateInvoiceLinksAsync(access.OrganizationId, effectiveBranchId, dto.ShipmentId, dto.TripId, dto.BookingId, ct);

            if (dto.DueDate.HasValue && dto.DueDate.Value.Date < dto.InvoiceDate.Date)
            {
                throw new InvalidOperationException("DueDate cannot be earlier than InvoiceDate.");
            }

            var now = DateTime.UtcNow;
            var supplyType = NormalizeGstSupplyType(dto.GstSupplyType);
            var taxConfigs = await _helper.GetActiveTaxConfigsAsync(access.OrganizationId, dto.InvoiceDate.Date, ct);

            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            invoice.CustomerId = dto.CustomerId;
            invoice.BranchId = effectiveBranchId;
            invoice.InvoiceDate = dto.InvoiceDate.Date;
            invoice.DueDate = dto.DueDate?.Date ?? dto.InvoiceDate.Date.AddDays(Math.Max(0, customer.PaymentTermsDays));
            invoice.BillingAddress = string.IsNullOrWhiteSpace(dto.BillingAddress) ? customer.BillingAddress : dto.BillingAddress.Trim();
            invoice.CustomerGstin = string.IsNullOrWhiteSpace(dto.GSTIN) ? customer.TaxNumber : dto.GSTIN.Trim().ToUpperInvariant();
            invoice.CompanyGstin = dto.CompanyGstin?.Trim().ToUpperInvariant();
            invoice.LRNumber = dto.LRNumber?.Trim();
            invoice.PurchaseOrderNumber = dto.PurchaseOrderNumber?.Trim();
            invoice.PaymentTerms = dto.PaymentTerms?.Trim();
            invoice.GstSupplyType = supplyType;
            invoice.ShipmentId = dto.ShipmentId;
            invoice.TripId = dto.TripId;
            invoice.BookingId = dto.BookingId;
            invoice.DiscountAmount = Math.Round(dto.DiscountAmount, 2, MidpointRounding.AwayFromZero);
            if (!string.IsNullOrWhiteSpace(dto.Currency))
            {
                invoice.Currency = dto.Currency.Trim().ToUpperInvariant();
            }
            invoice.Notes = dto.Remarks?.Trim();
            invoice.UpdatedBy = access.Actor;
            invoice.UpdatedAt = now;

            List<LogisticsInvoiceItem> activeItems;
            if (dto.Items != null)
            {
                foreach (var existing in invoice.Items)
                {
                    existing.IsDeleted = true;
                    existing.IsActive = false;
                    existing.UpdatedBy = access.Actor;
                    existing.UpdatedAt = now;
                }

                activeItems = new List<LogisticsInvoiceItem>();
                foreach (var itemDto in dto.Items)
                {
                    var line = await BuildInvoiceItemEntityAsync(access.OrganizationId, invoice.Id, supplyType, itemDto, taxConfigs, access.Actor, now, ct);
                    activeItems.Add(line);
                }

                if (activeItems.Count > 0)
                {
                    _context.LogisticsInvoiceItems.AddRange(activeItems);
                }
            }
            else
            {
                activeItems = invoice.Items.Where(it => !it.IsDeleted).ToList();
            }

            RecalculateInvoiceTotalsFromItems(invoice, activeItems, taxConfigs);

            await _helper.LogBillingAuditAsync(
                access.OrganizationId,
                "INVOICE",
                invoice.Id,
                invoice.InvoiceNumber,
                "UPDATED",
                invoice.InvoiceStatus,
                invoice.InvoiceStatus,
                access.Actor,
                dto.Remarks,
                new { invoice.SubTotal, invoice.DiscountAmount, invoice.TaxAmount, invoice.TotalAmount },
                user,
                ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetInvoiceByIdAsync(user, invoice.Id, ct);
        }

        public async Task DeleteInvoiceAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var invoice = await _context.LogisticsInvoices
                .Include(i => i.Items.Where(it => !it.IsDeleted))
                .FirstOrDefaultAsync(i => i.OrganizationId == access.OrganizationId && i.Id == id && !i.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Invoice not found.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");
            EnsureInvoiceDraft(invoice, "Only DRAFT invoices can be deleted.");

            var hasAllocationsOrNotes =
                await _context.LogisticsCustomerPaymentAllocations.AnyAsync(a => a.OrganizationId == access.OrganizationId && a.InvoiceId == id && !a.IsReversed, ct) ||
                await _context.LogisticsInvoiceAdjustments.AnyAsync(a => a.OrganizationId == access.OrganizationId && a.InvoiceId == id && !a.IsDeleted, ct);

            if (hasAllocationsOrNotes)
            {
                throw new InvalidOperationException("Cannot delete an invoice that has payments or adjustments.");
            }

            var now = DateTime.UtcNow;
            var prev = invoice.InvoiceStatus;
            invoice.IsDeleted = true;
            invoice.IsActive = false;
            invoice.UpdatedBy = access.Actor;
            invoice.UpdatedAt = now;

            foreach (var item in invoice.Items)
            {
                item.IsDeleted = true;
                item.IsActive = false;
                item.UpdatedBy = access.Actor;
                item.UpdatedAt = now;
            }

            await _helper.LogBillingAuditAsync(
                access.OrganizationId,
                "INVOICE",
                invoice.Id,
                invoice.InvoiceNumber,
                "DELETED",
                prev,
                "DELETED",
                access.Actor,
                "Draft invoice deleted",
                null,
                user,
                ct);

            await _context.SaveChangesAsync(ct);
        }

        public async Task<LogisticsInvoiceDetailDto> SubmitInvoiceAsync(
            ClaimsPrincipal user,
            int id,
            BillingWorkflowActionDto? action,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var invoice = await _context.LogisticsInvoices
                .Include(i => i.Items.Where(it => !it.IsDeleted))
                .FirstOrDefaultAsync(i => i.OrganizationId == access.OrganizationId && i.Id == id && !i.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Invoice not found.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");
            if (invoice.InvoiceStatus != "DRAFT" && invoice.InvoiceStatus != "REJECTED")
            {
                throw new InvalidOperationException($"Only DRAFT or REJECTED invoices can be submitted (current status: {invoice.InvoiceStatus}).");
            }

            if (!invoice.Items.Any(it => !it.IsDeleted) || invoice.TotalAmount <= 0m)
            {
                throw new InvalidOperationException("Cannot submit an invoice without valid line items and a positive total.");
            }

            var prev = invoice.InvoiceStatus;
            invoice.InvoiceStatus = "SUBMITTED";
            invoice.SubmittedAt = DateTime.UtcNow;
            invoice.SubmittedBy = access.Actor;
            invoice.RejectionReason = null;
            invoice.UpdatedBy = access.Actor;
            invoice.UpdatedAt = DateTime.UtcNow;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "INVOICE", invoice.Id, invoice.InvoiceNumber,
                "SUBMITTED", prev, "SUBMITTED", access.Actor, action?.Remarks, null, user, ct);

            await _context.SaveChangesAsync(ct);
            return await GetInvoiceByIdAsync(user, invoice.Id, ct);
        }

        public async Task<LogisticsInvoiceDetailDto> ApproveInvoiceAsync(
            ClaimsPrincipal user,
            int id,
            BillingWorkflowActionDto? action,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var invoice = await _context.LogisticsInvoices
                .FirstOrDefaultAsync(i => i.OrganizationId == access.OrganizationId && i.Id == id && !i.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Invoice not found.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");
            if (invoice.InvoiceStatus != "SUBMITTED")
            {
                throw new InvalidOperationException($"Only SUBMITTED invoices can be approved (current status: {invoice.InvoiceStatus}).");
            }

            var prev = invoice.InvoiceStatus;
            invoice.InvoiceStatus = "APPROVED";
            invoice.ApprovedAt = DateTime.UtcNow;
            invoice.ApprovedBy = access.Actor;
            invoice.UpdatedBy = access.Actor;
            invoice.UpdatedAt = DateTime.UtcNow;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "INVOICE", invoice.Id, invoice.InvoiceNumber,
                "APPROVED", prev, "APPROVED", access.Actor, action?.Remarks, null, user, ct);

            await _context.SaveChangesAsync(ct);
            return await GetInvoiceByIdAsync(user, invoice.Id, ct);
        }

        public async Task<LogisticsInvoiceDetailDto> RejectInvoiceAsync(
            ClaimsPrincipal user,
            int id,
            BillingWorkflowActionDto action,
            CancellationToken ct = default)
        {
            var reason = action?.Reason ?? action?.Remarks;
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new InvalidOperationException("Rejection reason is required.");
            }

            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var invoice = await _context.LogisticsInvoices
                .FirstOrDefaultAsync(i => i.OrganizationId == access.OrganizationId && i.Id == id && !i.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Invoice not found.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");
            if (invoice.InvoiceStatus != "SUBMITTED" && invoice.InvoiceStatus != "APPROVED")
            {
                throw new InvalidOperationException($"Only SUBMITTED or APPROVED invoices can be rejected (current status: {invoice.InvoiceStatus}).");
            }

            var prev = invoice.InvoiceStatus;
            invoice.InvoiceStatus = "REJECTED";
            invoice.RejectionReason = reason.Trim();
            invoice.UpdatedBy = access.Actor;
            invoice.UpdatedAt = DateTime.UtcNow;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "INVOICE", invoice.Id, invoice.InvoiceNumber,
                "REJECTED", prev, "REJECTED", access.Actor, invoice.RejectionReason, null, user, ct);

            await _context.SaveChangesAsync(ct);
            return await GetInvoiceByIdAsync(user, invoice.Id, ct);
        }

        public async Task<LogisticsInvoiceDetailDto> PostInvoiceAsync(
            ClaimsPrincipal user,
            int id,
            BillingWorkflowActionDto? action,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var invoice = await _context.LogisticsInvoices
                .Include(i => i.Items.Where(it => !it.IsDeleted))
                .FirstOrDefaultAsync(i => i.OrganizationId == access.OrganizationId && i.Id == id && !i.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Invoice not found.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");
            if (invoice.InvoiceStatus != "APPROVED" && invoice.InvoiceStatus != "DRAFT")
            {
                throw new InvalidOperationException($"Only APPROVED (or DRAFT when posting directly) invoices can be posted (current status: {invoice.InvoiceStatus}).");
            }

            if (!invoice.Items.Any(it => !it.IsDeleted) || invoice.TotalAmount <= 0m)
            {
                throw new InvalidOperationException("Cannot post an invoice without line items and a positive total.");
            }

            var taxConfigs = await _helper.GetActiveTaxConfigsAsync(access.OrganizationId, invoice.InvoiceDate, ct);
            RecalculateInvoiceTotalsFromItems(invoice, invoice.Items.Where(it => !it.IsDeleted).ToList(), taxConfigs);

            var prev = invoice.InvoiceStatus;
            var now = DateTime.UtcNow;
            invoice.InvoiceStatus = "POSTED";
            invoice.PostedAt = now;
            invoice.PostedBy = access.Actor;
            if (!invoice.ApprovedAt.HasValue)
            {
                invoice.ApprovedAt = now;
                invoice.ApprovedBy = access.Actor;
            }
            invoice.UpdatedBy = access.Actor;
            invoice.UpdatedAt = now;

            await _helper.RecalculateAndPersistInvoiceFinancialsAsync(access.OrganizationId, invoice, ct);

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "INVOICE", invoice.Id, invoice.InvoiceNumber,
                "POSTED", prev, "POSTED", access.Actor, action?.Remarks,
                new { invoice.TotalAmount, invoice.TaxAmount, invoice.OutstandingAmount }, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetInvoiceByIdAsync(user, invoice.Id, ct);
        }

        public async Task<LogisticsInvoiceDetailDto> CancelInvoiceAsync(
            ClaimsPrincipal user,
            int id,
            BillingWorkflowActionDto action,
            CancellationToken ct = default)
        {
            var reason = action?.Reason ?? action?.Remarks;
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new InvalidOperationException("Cancellation reason is required.");
            }

            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var invoice = await _context.LogisticsInvoices
                .FirstOrDefaultAsync(i => i.OrganizationId == access.OrganizationId && i.Id == id && !i.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Invoice not found.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");
            if (invoice.InvoiceStatus == "CANCELLED" || invoice.InvoiceStatus == "VOID")
            {
                throw new InvalidOperationException("Invoice is already cancelled or void.");
            }

            bool hasActivePayments = await _context.LogisticsInvoicePayments
                .AnyAsync(p => p.OrganizationId == access.OrganizationId &&
                               p.InvoiceId == invoice.Id &&
                               !p.IsDeleted &&
                               LogisticsBillingHelper.ValidInvoicePaymentStatuses.Contains(p.PaymentStatus), ct);

            if (hasActivePayments || invoice.PaidAmount > 0m)
            {
                throw new InvalidOperationException("Cannot cancel an invoice with active payments. Reverse allocated payments first.");
            }

            bool hasPostedNotes = await _context.LogisticsInvoiceAdjustments
                .AnyAsync(a => a.OrganizationId == access.OrganizationId &&
                               a.InvoiceId == invoice.Id &&
                               !a.IsDeleted &&
                               a.ApprovalStatus == "APPROVED", ct);

            if (hasPostedNotes)
            {
                throw new InvalidOperationException("Cannot cancel an invoice that already has posted credit/debit adjustments.");
            }

            var prev = invoice.InvoiceStatus;
            invoice.InvoiceStatus = "CANCELLED";
            invoice.PaymentStatus = "CANCELLED";
            invoice.OutstandingAmount = 0m;
            invoice.CancellationReason = reason.Trim();
            invoice.CancelledAt = DateTime.UtcNow;
            invoice.CancelledBy = access.Actor;
            invoice.UpdatedBy = access.Actor;
            invoice.UpdatedAt = DateTime.UtcNow;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "INVOICE", invoice.Id, invoice.InvoiceNumber,
                "CANCELLED", prev, "CANCELLED", access.Actor, invoice.CancellationReason, null, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetInvoiceByIdAsync(user, invoice.Id, ct);
        }

        public async Task<List<LogisticsBillingAuditHistoryDto>> GetInvoiceHistoryAsync(
            ClaimsPrincipal user,
            int id,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var invoice = await _context.LogisticsInvoices
                .AsNoTracking()
                .Where(i => i.OrganizationId == access.OrganizationId && i.Id == id && !i.IsDeleted)
                .Select(i => new { i.Id, i.BranchId })
                .FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Invoice not found.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");

            return await _context.LogisticsBillingAuditLogs
                .AsNoTracking()
                .Where(l => l.OrganizationId == access.OrganizationId && l.EntityType == "INVOICE" && l.EntityId == id)
                .OrderByDescending(l => l.OccurredAt)
                .Select(l => new LogisticsBillingAuditHistoryDto
                {
                    Id = l.Id,
                    EntityType = l.EntityType,
                    EntityId = l.EntityId,
                    EntityNumber = l.EntityNumber,
                    Action = l.Action,
                    PreviousStatus = l.PreviousStatus,
                    NewStatus = l.NewStatus,
                    Actor = l.Actor,
                    OccurredAt = l.OccurredAt,
                    Remarks = l.Remarks,
                    PayloadJson = l.PayloadJson
                })
                .ToListAsync(ct);
        }

        // ================= C. INVOICE LINE ITEMS =================

        public async Task<List<LogisticsInvoiceItemDto>> GetInvoiceItemsAsync(
            ClaimsPrincipal user,
            int invoiceId,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var invoice = await _context.LogisticsInvoices
                .AsNoTracking()
                .Where(i => i.OrganizationId == access.OrganizationId && i.Id == invoiceId && !i.IsDeleted)
                .Select(i => new { i.Id, i.BranchId })
                .FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Invoice not found.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");

            return await _context.LogisticsInvoiceItems
                .AsNoTracking()
                .Where(it => it.OrganizationId == access.OrganizationId && it.InvoiceId == invoiceId && !it.IsDeleted)
                .OrderBy(it => it.Id)
                .Select(it => new LogisticsInvoiceItemDto
                {
                    Id = it.Id,
                    InvoiceId = it.InvoiceId,
                    Description = it.Description,
                    ChargeType = it.ChargeType,
                    ShipmentId = it.ShipmentId,
                    ShipmentNumber = it.Shipment != null ? it.Shipment.ShipmentNumber : null,
                    TripId = it.TripId,
                    TripNumber = it.Trip != null ? it.Trip.TripNumber : null,
                    Quantity = it.Quantity,
                    Unit = it.Unit,
                    Rate = it.Rate,
                    TaxConfigId = it.TaxConfigId,
                    TaxRate = it.TaxRate,
                    CgstRate = it.CgstRate,
                    SgstRate = it.SgstRate,
                    IgstRate = it.IgstRate,
                    TaxableAmount = it.TaxableAmount,
                    CgstAmount = it.CgstAmount,
                    SgstAmount = it.SgstAmount,
                    IgstAmount = it.IgstAmount,
                    TaxAmount = it.TaxAmount,
                    TotalAmount = it.TotalAmount
                })
                .ToListAsync(ct);
        }

        public async Task<LogisticsInvoiceItemDto> AddInvoiceItemAsync(
            ClaimsPrincipal user,
            int invoiceId,
            SaveInvoiceItemDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var invoice = await _context.LogisticsInvoices
                .Include(i => i.Items.Where(it => !it.IsDeleted))
                .FirstOrDefaultAsync(i => i.OrganizationId == access.OrganizationId && i.Id == invoiceId && !i.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Invoice not found.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");
            EnsureInvoiceDraft(invoice, "Line items can only be added to DRAFT invoices.");

            var taxConfigs = await _helper.GetActiveTaxConfigsAsync(access.OrganizationId, invoice.InvoiceDate, ct);
            var now = DateTime.UtcNow;
            var newItem = await BuildInvoiceItemEntityAsync(access.OrganizationId, invoice.Id, invoice.GstSupplyType, dto, taxConfigs, access.Actor, now, ct);

            _context.LogisticsInvoiceItems.Add(newItem);
            await _context.SaveChangesAsync(ct);

            var allItems = invoice.Items.Where(x => !x.IsDeleted).ToList();
            if (!allItems.Contains(newItem)) allItems.Add(newItem);

            RecalculateInvoiceTotalsFromItems(invoice, allItems, taxConfigs);
            invoice.UpdatedBy = access.Actor;
            invoice.UpdatedAt = now;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "INVOICE", invoice.Id, invoice.InvoiceNumber,
                "ITEM_ADDED", invoice.InvoiceStatus, invoice.InvoiceStatus, access.Actor,
                $"Added line item: {newItem.Description}", new { newItem.Id, newItem.TotalAmount }, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return MapInvoiceItemDto(newItem, null, null);
        }

        public async Task<LogisticsInvoiceItemDto> UpdateInvoiceItemAsync(
            ClaimsPrincipal user,
            int invoiceId,
            int itemId,
            SaveInvoiceItemDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var invoice = await _context.LogisticsInvoices
                .Include(i => i.Items.Where(it => !it.IsDeleted))
                .FirstOrDefaultAsync(i => i.OrganizationId == access.OrganizationId && i.Id == invoiceId && !i.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Invoice not found.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");
            EnsureInvoiceDraft(invoice, "Line items can only be modified on DRAFT invoices.");

            var item = invoice.Items.FirstOrDefault(it => it.Id == itemId && !it.IsDeleted)
                ?? throw new KeyNotFoundException("Invoice item not found.");

            var taxConfigs = await _helper.GetActiveTaxConfigsAsync(access.OrganizationId, invoice.InvoiceDate, ct);
            var now = DateTime.UtcNow;
            var computed = await BuildInvoiceItemEntityAsync(access.OrganizationId, invoice.Id, invoice.GstSupplyType, dto, taxConfigs, access.Actor, now, ct);

            item.Description = computed.Description;
            item.ChargeType = computed.ChargeType;
            item.ShipmentId = computed.ShipmentId;
            item.TripId = computed.TripId;
            item.Quantity = computed.Quantity;
            item.Unit = computed.Unit;
            item.Rate = computed.Rate;
            item.TaxConfigId = computed.TaxConfigId;
            item.TaxRate = computed.TaxRate;
            item.CgstRate = computed.CgstRate;
            item.SgstRate = computed.SgstRate;
            item.IgstRate = computed.IgstRate;
            item.TaxableAmount = computed.TaxableAmount;
            item.CgstAmount = computed.CgstAmount;
            item.SgstAmount = computed.SgstAmount;
            item.IgstAmount = computed.IgstAmount;
            item.TaxAmount = computed.TaxAmount;
            item.TotalAmount = computed.TotalAmount;
            item.UpdatedBy = access.Actor;
            item.UpdatedAt = now;

            RecalculateInvoiceTotalsFromItems(invoice, invoice.Items.Where(x => !x.IsDeleted).ToList(), taxConfigs);
            invoice.UpdatedBy = access.Actor;
            invoice.UpdatedAt = now;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "INVOICE", invoice.Id, invoice.InvoiceNumber,
                "ITEM_UPDATED", invoice.InvoiceStatus, invoice.InvoiceStatus, access.Actor,
                $"Updated line item #{itemId}", new { item.Id, item.TotalAmount }, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return MapInvoiceItemDto(item, null, null);
        }

        public async Task DeleteInvoiceItemAsync(
            ClaimsPrincipal user,
            int invoiceId,
            int itemId,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var invoice = await _context.LogisticsInvoices
                .Include(i => i.Items.Where(it => !it.IsDeleted))
                .FirstOrDefaultAsync(i => i.OrganizationId == access.OrganizationId && i.Id == invoiceId && !i.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Invoice not found.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");
            EnsureInvoiceDraft(invoice, "Line items can only be deleted from DRAFT invoices.");

            var item = invoice.Items.FirstOrDefault(it => it.Id == itemId && !it.IsDeleted)
                ?? throw new KeyNotFoundException("Invoice item not found.");

            var now = DateTime.UtcNow;
            item.IsDeleted = true;
            item.IsActive = false;
            item.UpdatedBy = access.Actor;
            item.UpdatedAt = now;

            var taxConfigs = await _helper.GetActiveTaxConfigsAsync(access.OrganizationId, invoice.InvoiceDate, ct);
            var remaining = invoice.Items.Where(x => !x.IsDeleted && x.Id != itemId).ToList();
            RecalculateInvoiceTotalsFromItems(invoice, remaining, taxConfigs);
            invoice.UpdatedBy = access.Actor;
            invoice.UpdatedAt = now;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "INVOICE", invoice.Id, invoice.InvoiceNumber,
                "ITEM_DELETED", invoice.InvoiceStatus, invoice.InvoiceStatus, access.Actor,
                $"Removed line item #{itemId}", null, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);
        }

        // ================= PRIVATE INVOICE HELPERS =================

        private IQueryable<LogisticsInvoice> BuildFilteredInvoicesQuery(
            int organizationId,
            int? effectiveBranchId,
            LogisticsBillingQueryDto query)
        {
            var invQuery = _context.LogisticsInvoices
                .AsNoTracking()
                .Where(i => i.OrganizationId == organizationId && !i.IsDeleted);

            if (effectiveBranchId.HasValue)
            {
                var br = effectiveBranchId.Value;
                invQuery = invQuery.Where(i => i.BranchId == br);
            }

            if (query.EffectiveFromUtc.HasValue)
            {
                var from = query.EffectiveFromUtc.Value;
                invQuery = invQuery.Where(i => i.InvoiceDate >= from);
            }

            if (query.EffectiveToExclusiveUtc.HasValue)
            {
                var toExcl = query.EffectiveToExclusiveUtc.Value;
                invQuery = invQuery.Where(i => i.InvoiceDate < toExcl);
            }

            if (query.CustomerId.HasValue)
            {
                invQuery = invQuery.Where(i => i.CustomerId == query.CustomerId.Value);
            }

            if (query.TransporterId.HasValue)
            {
                var tr = query.TransporterId.Value;
                invQuery = invQuery.Where(i =>
                    (i.Trip != null && i.Trip.TransporterId == tr) ||
                    (i.Shipment != null && i.Shipment.TransporterId == tr));
            }

            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                var st = query.Status.Trim().ToUpperInvariant();
                invQuery = invQuery.Where(i => i.InvoiceStatus == st);
            }

            return invQuery;
        }

        private static IQueryable<LogisticsInvoice> ApplyInvoiceSorting(IQueryable<LogisticsInvoice> query, string? sortBy, bool desc)
        {
            return (sortBy ?? "invoicedate").Trim().ToLowerInvariant() switch
            {
                "invoicenumber" => desc ? query.OrderByDescending(i => i.InvoiceNumber).ThenByDescending(i => i.Id) : query.OrderBy(i => i.InvoiceNumber).ThenBy(i => i.Id),
                "duedate" => desc ? query.OrderByDescending(i => i.DueDate).ThenByDescending(i => i.Id) : query.OrderBy(i => i.DueDate).ThenBy(i => i.Id),
                "totalamount" or "grandtotal" => desc ? query.OrderByDescending(i => i.TotalAmount).ThenByDescending(i => i.Id) : query.OrderBy(i => i.TotalAmount).ThenBy(i => i.Id),
                "status" or "invoicestatus" => desc ? query.OrderByDescending(i => i.InvoiceStatus).ThenByDescending(i => i.Id) : query.OrderBy(i => i.InvoiceStatus).ThenBy(i => i.Id),
                _ => desc ? query.OrderByDescending(i => i.InvoiceDate).ThenByDescending(i => i.Id) : query.OrderBy(i => i.InvoiceDate).ThenBy(i => i.Id)
            };
        }

        private static void EnsureInvoiceDraft(LogisticsInvoice invoice, string message)
        {
            if (!string.Equals(invoice.InvoiceStatus, "DRAFT", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(message);
            }
        }

        private static string NormalizeGstSupplyType(string? supplyType)
        {
            var normalized = string.IsNullOrWhiteSpace(supplyType) ? "INTRA_STATE" : supplyType.Trim().ToUpperInvariant();
            if (normalized != "INTRA_STATE" && normalized != "INTER_STATE")
            {
                throw new InvalidOperationException("GstSupplyType must be INTRA_STATE or INTER_STATE.");
            }
            return normalized;
        }

        private async Task ValidateInvoiceLinksAsync(
            int organizationId,
            int? branchId,
            int? shipmentId,
            int? tripId,
            int? bookingId,
            CancellationToken ct)
        {
            if (branchId.HasValue)
            {
                var branchExists = await _context.Branches.AsNoTracking()
                    .AnyAsync(b => b.OrganizationId == organizationId && b.Id == branchId.Value, ct);
                if (!branchExists) throw new InvalidOperationException("Branch not found in this organization.");
            }

            if (shipmentId.HasValue)
            {
                var shipmentExists = await _context.LogisticsShipments.AsNoTracking()
                    .AnyAsync(s => s.OrganizationId == organizationId && s.Id == shipmentId.Value && !s.IsDeleted, ct);
                if (!shipmentExists) throw new InvalidOperationException("Shipment not found in this organization.");
            }

            if (tripId.HasValue)
            {
                var tripExists = await _context.LogisticsTrips.AsNoTracking()
                    .AnyAsync(t => t.OrganizationId == organizationId && t.Id == tripId.Value && !t.IsDeleted, ct);
                if (!tripExists) throw new InvalidOperationException("Trip not found in this organization.");
            }

            if (bookingId.HasValue)
            {
                var bookingExists = await _context.LogisticsBookings.AsNoTracking()
                    .AnyAsync(b => b.OrganizationId == organizationId && b.Id == bookingId.Value && !b.IsDeleted, ct);
                if (!bookingExists) throw new InvalidOperationException("Booking not found in this organization.");
            }
        }

        private async Task<LogisticsInvoiceItem> BuildInvoiceItemEntityAsync(
            int organizationId,
            int invoiceId,
            string gstSupplyType,
            SaveInvoiceItemDto dto,
            List<BillingTaxConfigSnapshot> taxConfigs,
            string actor,
            DateTime now,
            CancellationToken ct)
        {
            var chargeType = dto.ChargeType.Trim().ToUpperInvariant();
            if (!AllowedChargeTypes.Contains(chargeType))
            {
                throw new InvalidOperationException($"Unsupported ChargeType '{dto.ChargeType}'. Allowed: {string.Join(", ", AllowedChargeTypes)}.");
            }

            if (dto.ShipmentId.HasValue)
            {
                var exists = await _context.LogisticsShipments.AsNoTracking()
                    .AnyAsync(s => s.OrganizationId == organizationId && s.Id == dto.ShipmentId.Value && !s.IsDeleted, ct);
                if (!exists) throw new InvalidOperationException($"Shipment #{dto.ShipmentId.Value} not found.");
            }

            if (dto.TripId.HasValue)
            {
                var exists = await _context.LogisticsTrips.AsNoTracking()
                    .AnyAsync(t => t.OrganizationId == organizationId && t.Id == dto.TripId.Value && !t.IsDeleted, ct);
                if (!exists) throw new InvalidOperationException($"Trip #{dto.TripId.Value} not found.");
            }

            var (taxRate, cgstRate, sgstRate, igstRate) = ResolveGstRates(gstSupplyType, dto.TaxConfigId, dto.TaxRate, taxConfigs);
            var lineBase = Math.Round(dto.Quantity * dto.Rate, 2, MidpointRounding.AwayFromZero);
            var cgstAmt = Math.Round(lineBase * cgstRate / 100m, 2, MidpointRounding.AwayFromZero);
            var sgstAmt = Math.Round(lineBase * sgstRate / 100m, 2, MidpointRounding.AwayFromZero);
            var igstAmt = Math.Round(lineBase * igstRate / 100m, 2, MidpointRounding.AwayFromZero);
            var taxAmt = Math.Round(cgstAmt + sgstAmt + igstAmt, 2, MidpointRounding.AwayFromZero);

            return new LogisticsInvoiceItem
            {
                OrganizationId = organizationId,
                InvoiceId = invoiceId,
                Description = dto.Description.Trim(),
                ChargeType = chargeType,
                ShipmentId = dto.ShipmentId,
                TripId = dto.TripId,
                Quantity = dto.Quantity,
                Unit = string.IsNullOrWhiteSpace(dto.Unit) ? "TRIP" : dto.Unit.Trim().ToUpperInvariant(),
                Rate = Math.Round(dto.Rate, 2, MidpointRounding.AwayFromZero),
                TaxConfigId = dto.TaxConfigId,
                TaxRate = taxRate,
                CgstRate = cgstRate,
                SgstRate = sgstRate,
                IgstRate = igstRate,
                TaxableAmount = lineBase,
                CgstAmount = cgstAmt,
                SgstAmount = sgstAmt,
                IgstAmount = igstAmt,
                TaxAmount = taxAmt,
                TotalAmount = Math.Round(lineBase + taxAmt, 2, MidpointRounding.AwayFromZero),
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = now,
                UpdatedAt = now
            };
        }

        private static (decimal taxRate, decimal cgstRate, decimal sgstRate, decimal igstRate) ResolveGstRates(
            string gstSupplyType,
            int? taxConfigId,
            decimal? explicitTaxRate,
            List<BillingTaxConfigSnapshot> taxConfigs)
        {
            decimal resolvedRate = 0m;

            if (taxConfigId.HasValue)
            {
                var cfg = taxConfigs.FirstOrDefault(t => t.Id == taxConfigId.Value)
                    ?? throw new InvalidOperationException($"Active tax configuration #{taxConfigId.Value} was not found.");
                resolvedRate = string.Equals(cfg.CalculationMode, "PERCENTAGE", StringComparison.OrdinalIgnoreCase)
                    ? cfg.RateValue
                    : 0m;
            }
            else if (explicitTaxRate.HasValue)
            {
                resolvedRate = Math.Max(0m, explicitTaxRate.Value);
            }
            else
            {
                // Resolve dynamically from organization tax configs without hardcoding tax rates
                var taxOnly = taxConfigs
                    .Where(t => string.Equals(t.CalculationMode, "PERCENTAGE", StringComparison.OrdinalIgnoreCase) &&
                                (t.ChargeType.Equals("TAX", StringComparison.OrdinalIgnoreCase) ||
                                 t.ChargeType.Equals("GST", StringComparison.OrdinalIgnoreCase)))
                    .ToList();

                if (gstSupplyType == "INTER_STATE")
                {
                    var igstCfg = taxOnly.FirstOrDefault(t =>
                        t.Code.Contains("IGST", StringComparison.OrdinalIgnoreCase) ||
                        t.Name.Contains("IGST", StringComparison.OrdinalIgnoreCase));
                    if (igstCfg != null)
                    {
                        resolvedRate = igstCfg.RateValue;
                    }
                    else
                    {
                        var gstCfg = taxOnly.FirstOrDefault(t =>
                            !t.Code.Contains("CGST", StringComparison.OrdinalIgnoreCase) &&
                            !t.Code.Contains("SGST", StringComparison.OrdinalIgnoreCase));
                        if (gstCfg != null) resolvedRate = gstCfg.RateValue;
                    }
                }
                else
                {
                    var cgstCfg = taxOnly.FirstOrDefault(t =>
                        t.Code.Contains("CGST", StringComparison.OrdinalIgnoreCase) ||
                        t.Name.Contains("CGST", StringComparison.OrdinalIgnoreCase));
                    var sgstCfg = taxOnly.FirstOrDefault(t =>
                        t.Code.Contains("SGST", StringComparison.OrdinalIgnoreCase) ||
                        t.Name.Contains("SGST", StringComparison.OrdinalIgnoreCase));

                    if (cgstCfg != null || sgstCfg != null)
                    {
                        decimal cRate = cgstCfg?.RateValue ?? 0m;
                        decimal sRate = sgstCfg?.RateValue ?? 0m;
                        return (cRate + sRate, cRate, sRate, 0m);
                    }

                    var gstCfg = taxOnly.FirstOrDefault(t =>
                        !t.Code.Contains("IGST", StringComparison.OrdinalIgnoreCase));
                    if (gstCfg != null) resolvedRate = gstCfg.RateValue;
                }
            }

            resolvedRate = Math.Round(resolvedRate, 4, MidpointRounding.AwayFromZero);
            if (gstSupplyType == "INTER_STATE")
            {
                return (resolvedRate, 0m, 0m, resolvedRate);
            }

            decimal half = Math.Round(resolvedRate / 2m, 4, MidpointRounding.AwayFromZero);
            return (resolvedRate, half, resolvedRate - half, 0m);
        }

        private static void RecalculateInvoiceTotalsFromItems(
            LogisticsInvoice invoice,
            List<LogisticsInvoiceItem> activeItems,
            List<BillingTaxConfigSnapshot> taxConfigs)
        {
            decimal subTotal = Math.Round(activeItems.Sum(it => Math.Round(it.Quantity * it.Rate, 2, MidpointRounding.AwayFromZero)), 2, MidpointRounding.AwayFromZero);
            if (invoice.DiscountAmount > subTotal)
            {
                invoice.DiscountAmount = subTotal;
            }

            decimal discountRatio = subTotal > 0m ? Math.Max(0m, (subTotal - invoice.DiscountAmount) / subTotal) : 0m;

            decimal totalTaxable = 0m;
            decimal totalCgst = 0m;
            decimal totalSgst = 0m;
            decimal totalIgst = 0m;

            foreach (var it in activeItems)
            {
                var (taxRate, cgstRate, sgstRate, igstRate) = ResolveGstRates(invoice.GstSupplyType, it.TaxConfigId, it.TaxRate, taxConfigs);
                decimal grossLine = Math.Round(it.Quantity * it.Rate, 2, MidpointRounding.AwayFromZero);
                decimal netLineTaxable = Math.Round(grossLine * discountRatio, 2, MidpointRounding.AwayFromZero);

                it.TaxRate = taxRate;
                it.CgstRate = cgstRate;
                it.SgstRate = sgstRate;
                it.IgstRate = igstRate;
                it.TaxableAmount = netLineTaxable;
                it.CgstAmount = Math.Round(netLineTaxable * cgstRate / 100m, 2, MidpointRounding.AwayFromZero);
                it.SgstAmount = Math.Round(netLineTaxable * sgstRate / 100m, 2, MidpointRounding.AwayFromZero);
                it.IgstAmount = Math.Round(netLineTaxable * igstRate / 100m, 2, MidpointRounding.AwayFromZero);
                it.TaxAmount = Math.Round(it.CgstAmount + it.SgstAmount + it.IgstAmount, 2, MidpointRounding.AwayFromZero);
                it.TotalAmount = Math.Round(netLineTaxable + it.TaxAmount, 2, MidpointRounding.AwayFromZero);

                totalTaxable += netLineTaxable;
                totalCgst += it.CgstAmount;
                totalSgst += it.SgstAmount;
                totalIgst += it.IgstAmount;
            }

            invoice.SubTotal = subTotal;
            invoice.TaxableAmount = Math.Round(Math.Max(0m, subTotal - invoice.DiscountAmount), 2, MidpointRounding.AwayFromZero);
            invoice.CgstAmount = Math.Round(totalCgst, 2, MidpointRounding.AwayFromZero);
            invoice.SgstAmount = Math.Round(totalSgst, 2, MidpointRounding.AwayFromZero);
            invoice.IgstAmount = Math.Round(totalIgst, 2, MidpointRounding.AwayFromZero);
            invoice.TaxAmount = Math.Round(invoice.CgstAmount + invoice.SgstAmount + invoice.IgstAmount, 2, MidpointRounding.AwayFromZero);
            invoice.TotalAmount = Math.Round(invoice.TaxableAmount + invoice.TaxAmount, 2, MidpointRounding.AwayFromZero);

            if (LogisticsBillingHelper.FinalizedInvoiceStatuses.Contains(invoice.InvoiceStatus))
            {
                invoice.OutstandingAmount = Math.Round(Math.Max(0m, invoice.TotalAmount - invoice.PaidAmount), 2, MidpointRounding.AwayFromZero);
            }
            else
            {
                invoice.OutstandingAmount = 0m;
            }
        }

        private async Task<LogisticsInvoiceDetailDto> MapInvoiceDetailAsync(
            int organizationId,
            LogisticsInvoice invoice,
            CancellationToken ct)
        {
            var customer = await _helper.GetCustomerSnapshotAsync(organizationId, invoice.CustomerId, ct);
            var branchName = invoice.BranchId.HasValue
                ? await _context.Branches.AsNoTracking()
                    .Where(b => b.OrganizationId == organizationId && b.Id == invoice.BranchId.Value)
                    .Select(b => b.BranchName)
                    .FirstOrDefaultAsync(ct)
                : null;

            string? shipmentNumber = invoice.ShipmentId.HasValue
                ? await _context.LogisticsShipments.AsNoTracking()
                    .Where(s => s.OrganizationId == organizationId && s.Id == invoice.ShipmentId.Value)
                    .Select(s => s.ShipmentNumber)
                    .FirstOrDefaultAsync(ct)
                : null;

            string? tripNumber = invoice.TripId.HasValue
                ? await _context.LogisticsTrips.AsNoTracking()
                    .Where(t => t.OrganizationId == organizationId && t.Id == invoice.TripId.Value)
                    .Select(t => t.TripNumber)
                    .FirstOrDefaultAsync(ct)
                : null;

            var adjustments = await _context.LogisticsInvoiceAdjustments.AsNoTracking()
                .Where(a => a.OrganizationId == organizationId && a.InvoiceId == invoice.Id && !a.IsDeleted)
                .OrderByDescending(a => a.AdjustmentDate)
                .ToListAsync(ct);

            var payments = await _context.LogisticsInvoicePayments.AsNoTracking()
                .Where(p => p.OrganizationId == organizationId && p.InvoiceId == invoice.Id && !p.IsDeleted)
                .ToListAsync(ct);

            var (netAmount, paidAmount, outstanding, creditAmt, debitAmt, payStatus) =
                LogisticsBillingHelper.ComputeInvoiceBalances(invoice, adjustments, payments);

            var itemShipIds = invoice.Items.Where(x => x.ShipmentId.HasValue).Select(x => x.ShipmentId!.Value).Distinct().ToList();
            var shipMap = itemShipIds.Count == 0
                ? new Dictionary<int, string>()
                : await _context.LogisticsShipments.AsNoTracking()
                    .Where(s => s.OrganizationId == organizationId && itemShipIds.Contains(s.Id))
                    .ToDictionaryAsync(s => s.Id, s => s.ShipmentNumber, ct);

            var itemTripIds = invoice.Items.Where(x => x.TripId.HasValue).Select(x => x.TripId!.Value).Distinct().ToList();
            var tripMap = itemTripIds.Count == 0
                ? new Dictionary<int, string>()
                : await _context.LogisticsTrips.AsNoTracking()
                    .Where(t => t.OrganizationId == organizationId && itemTripIds.Contains(t.Id))
                    .ToDictionaryAsync(t => t.Id, t => t.TripNumber, ct);

            return new LogisticsInvoiceDetailDto
            {
                Id = invoice.Id,
                InvoiceNumber = invoice.InvoiceNumber,
                CustomerId = invoice.CustomerId,
                CustomerName = customer?.CustomerName ?? string.Empty,
                BranchId = invoice.BranchId,
                BranchName = branchName,
                InvoiceDate = invoice.InvoiceDate,
                DueDate = invoice.DueDate,
                BillingAddress = invoice.BillingAddress,
                GSTIN = invoice.CustomerGstin,
                CompanyGstin = invoice.CompanyGstin,
                GstSupplyType = invoice.GstSupplyType,
                ShipmentId = invoice.ShipmentId,
                ShipmentNumber = shipmentNumber,
                TripId = invoice.TripId,
                TripNumber = tripNumber,
                BookingId = invoice.BookingId,
                LRNumber = invoice.LRNumber,
                PurchaseOrderNumber = invoice.PurchaseOrderNumber,
                PaymentTerms = invoice.PaymentTerms,
                SubTotal = invoice.SubTotal,
                DiscountAmount = invoice.DiscountAmount,
                TaxableAmount = invoice.TaxableAmount > 0m || invoice.SubTotal == 0m ? invoice.TaxableAmount : Math.Max(0m, invoice.SubTotal - invoice.DiscountAmount),
                CGST = invoice.CgstAmount,
                SGST = invoice.SgstAmount,
                IGST = invoice.IgstAmount,
                TotalTax = invoice.TaxAmount,
                GrandTotal = invoice.TotalAmount,
                CreditAdjustmentAmount = creditAmt,
                DebitAdjustmentAmount = debitAmt,
                NetAmount = netAmount,
                PaidAmount = paidAmount,
                OutstandingAmount = LogisticsBillingHelper.FinalizedInvoiceStatuses.Contains(invoice.InvoiceStatus) ? outstanding : 0m,
                Currency = invoice.Currency,
                InvoiceStatus = invoice.InvoiceStatus,
                PaymentStatus = payStatus,
                Remarks = invoice.Notes,
                RejectionReason = invoice.RejectionReason,
                CancellationReason = invoice.CancellationReason,
                CreatedBy = invoice.CreatedBy,
                CreatedAt = invoice.CreatedAt,
                SubmittedAt = invoice.SubmittedAt,
                SubmittedBy = invoice.SubmittedBy,
                ApprovedAt = invoice.ApprovedAt,
                ApprovedBy = invoice.ApprovedBy,
                PostedAt = invoice.PostedAt,
                PostedBy = invoice.PostedBy,
                CancelledAt = invoice.CancelledAt,
                CancelledBy = invoice.CancelledBy,
                Items = invoice.Items
                    .Where(it => !it.IsDeleted)
                    .OrderBy(it => it.Id)
                    .Select(it => MapInvoiceItemDto(
                        it,
                        it.ShipmentId.HasValue && shipMap.TryGetValue(it.ShipmentId.Value, out var sn) ? sn : null,
                        it.TripId.HasValue && tripMap.TryGetValue(it.TripId.Value, out var tn) ? tn : null))
                    .ToList(),
                Adjustments = adjustments.Select(a => MapNoteDto(a, invoice.InvoiceNumber, customer?.CustomerName ?? string.Empty)).ToList()
            };
        }

        private static LogisticsInvoiceItemDto MapInvoiceItemDto(LogisticsInvoiceItem it, string? shipmentNumber, string? tripNumber) => new()
        {
            Id = it.Id,
            InvoiceId = it.InvoiceId,
            Description = it.Description,
            ChargeType = it.ChargeType,
            ShipmentId = it.ShipmentId,
            ShipmentNumber = shipmentNumber,
            TripId = it.TripId,
            TripNumber = tripNumber,
            Quantity = it.Quantity,
            Unit = it.Unit,
            Rate = it.Rate,
            TaxConfigId = it.TaxConfigId,
            TaxRate = it.TaxRate,
            CgstRate = it.CgstRate,
            SgstRate = it.SgstRate,
            IgstRate = it.IgstRate,
            TaxableAmount = it.TaxableAmount,
            CgstAmount = it.CgstAmount,
            SgstAmount = it.SgstAmount,
            IgstAmount = it.IgstAmount,
            TaxAmount = it.TaxAmount,
            TotalAmount = it.TotalAmount
        };

        private async Task<string> GenerateUniqueInvoiceNumberAsync(int organizationId, CancellationToken ct)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                var candidate = await _helper.GenerateNextNumberAsync(organizationId, "INV", "LINV-", "YYYYMM", "YEARLY", ct);
                bool exists = await _context.LogisticsInvoices.AsNoTracking()
                    .AnyAsync(i => i.OrganizationId == organizationId && i.InvoiceNumber == candidate, ct);
                if (!exists) return candidate;
            }
            return $"LINV-{DateTime.UtcNow:yyyyMMddHHmmssfff}";
        }

        private async Task<Dictionary<int, string>> GetBranchNameMapAsync(int organizationId, CancellationToken ct)
        {
            return await _context.Branches.AsNoTracking()
                .Where(b => b.OrganizationId == organizationId)
                .ToDictionaryAsync(b => b.Id, b => b.BranchName ?? $"Branch #{b.Id}", ct);
        }

        private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginTransactionIfSupportedAsync(CancellationToken ct)
        {
            if (_context.Database.IsRelational() && _context.Database.CurrentTransaction == null)
            {
                return await _context.Database.BeginTransactionAsync(ct);
            }
            return null;
        }

        private static LogisticsBillingPagedResponseDto<T> BuildPagedResponse<T>(List<T> data, int page, int pageSize, int total, string message)
        {
            return new LogisticsBillingPagedResponseDto<T>
            {
                Success = true,
                Message = message,
                Data = data,
                Pagination = new BillingPaginationDto
                {
                    Page = page,
                    PageSize = pageSize,
                    TotalRecords = total,
                    TotalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize)
                }
            };
        }
    }
}
