using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Repositories.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public partial class LogisticsBillingService
    {
        // ================= D. CUSTOMER PAYMENTS & RECEIPTS =================

        public async Task<LogisticsBillingPagedResponseDto<CustomerPaymentDto>> GetCustomerPaymentsAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var payQuery = _context.LogisticsCustomerPayments
                .AsNoTracking()
                .Where(p => p.OrganizationId == access.OrganizationId && !p.IsDeleted);

            if (effectiveBranchId.HasValue)
                payQuery = payQuery.Where(p => p.BranchId == effectiveBranchId.Value);

            if (query.EffectiveFromUtc.HasValue)
                payQuery = payQuery.Where(p => p.PaymentDate >= query.EffectiveFromUtc.Value);

            if (query.EffectiveToExclusiveUtc.HasValue)
                payQuery = payQuery.Where(p => p.PaymentDate < query.EffectiveToExclusiveUtc.Value);

            if (query.CustomerId.HasValue)
                payQuery = payQuery.Where(p => p.CustomerId == query.CustomerId.Value);

            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                var st = query.Status.Trim().ToUpperInvariant();
                payQuery = payQuery.Where(p => p.Status == st);
            }

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                payQuery = payQuery.Where(p =>
                    p.ReceiptNumber.ToLower().Contains(term) ||
                    (p.TransactionReference != null && p.TransactionReference.ToLower().Contains(term)) ||
                    (p.BankName != null && p.BankName.ToLower().Contains(term)) ||
                    (p.Customer != null && p.Customer.CustomerName.ToLower().Contains(term)));
            }

            payQuery = (query.SortBy ?? "paymentdate").Trim().ToLowerInvariant() switch
            {
                "receiptnumber" => query.IsDescending ? payQuery.OrderByDescending(p => p.ReceiptNumber).ThenByDescending(p => p.Id) : payQuery.OrderBy(p => p.ReceiptNumber).ThenBy(p => p.Id),
                "amountreceived" => query.IsDescending ? payQuery.OrderByDescending(p => p.AmountReceived).ThenByDescending(p => p.Id) : payQuery.OrderBy(p => p.AmountReceived).ThenBy(p => p.Id),
                "status" => query.IsDescending ? payQuery.OrderByDescending(p => p.Status).ThenByDescending(p => p.Id) : payQuery.OrderBy(p => p.Status).ThenBy(p => p.Id),
                _ => query.IsDescending ? payQuery.OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Id) : payQuery.OrderBy(p => p.PaymentDate).ThenBy(p => p.Id)
            };

            int total = await payQuery.CountAsync(ct);
            var rows = await payQuery
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(p => new
                {
                    Payment = p,
                    CustomerName = p.Customer != null ? p.Customer.CustomerName : string.Empty
                })
                .ToListAsync(ct);

            var branchMap = await GetBranchNameMapAsync(access.OrganizationId, ct);
            var paymentIds = rows.Select(r => r.Payment.Id).ToList();

            var allocations = paymentIds.Count == 0
                ? new List<CustomerPaymentAllocationDto>()
                : await _context.LogisticsCustomerPaymentAllocations
                    .AsNoTracking()
                    .Where(a => a.OrganizationId == access.OrganizationId && paymentIds.Contains(a.CustomerPaymentId))
                    .Select(a => new CustomerPaymentAllocationDto
                    {
                        Id = a.Id,
                        CustomerPaymentId = a.CustomerPaymentId,
                        InvoiceId = a.InvoiceId,
                        InvoiceNumber = a.Invoice != null ? a.Invoice.InvoiceNumber : string.Empty,
                        InvoiceDate = a.Invoice != null ? a.Invoice.InvoiceDate : DateTime.MinValue,
                        InvoiceGrandTotal = a.Invoice != null ? a.Invoice.TotalAmount : 0m,
                        AllocatedAmount = a.AllocatedAmount,
                        AllocationDate = a.AllocationDate,
                        IsReversed = a.IsReversed,
                        Notes = a.Notes
                    })
                    .ToListAsync(ct);

            var data = rows.Select(r => MapCustomerPaymentDto(
                r.Payment,
                r.CustomerName,
                r.Payment.BranchId.HasValue && branchMap.TryGetValue(r.Payment.BranchId.Value, out var bn) ? bn : null,
                allocations.Where(a => a.CustomerPaymentId == r.Payment.Id).ToList())).ToList();

            return BuildPagedResponse(data, query.Page, query.PageSize, total, "Customer payments retrieved successfully");
        }

        public async Task<CustomerPaymentDto> GetCustomerPaymentByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var payment = await _context.LogisticsCustomerPayments
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.OrganizationId == access.OrganizationId && p.Id == id && !p.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Customer payment not found.");

            _accessResolver.EnsureBranchAccess(access, payment.BranchId, "customer payment");

            var customer = await _helper.GetCustomerSnapshotAsync(access.OrganizationId, payment.CustomerId, ct);
            var branchName = payment.BranchId.HasValue
                ? await _context.Branches.AsNoTracking()
                    .Where(b => b.OrganizationId == access.OrganizationId && b.Id == payment.BranchId.Value)
                    .Select(b => b.BranchName)
                    .FirstOrDefaultAsync(ct)
                : null;

            var allocations = await _context.LogisticsCustomerPaymentAllocations
                .AsNoTracking()
                .Where(a => a.OrganizationId == access.OrganizationId && a.CustomerPaymentId == payment.Id)
                .OrderBy(a => a.Id)
                .Select(a => new CustomerPaymentAllocationDto
                {
                    Id = a.Id,
                    CustomerPaymentId = a.CustomerPaymentId,
                    InvoiceId = a.InvoiceId,
                    InvoiceNumber = a.Invoice != null ? a.Invoice.InvoiceNumber : string.Empty,
                    InvoiceDate = a.Invoice != null ? a.Invoice.InvoiceDate : DateTime.MinValue,
                    InvoiceGrandTotal = a.Invoice != null ? a.Invoice.TotalAmount : 0m,
                    AllocatedAmount = a.AllocatedAmount,
                    AllocationDate = a.AllocationDate,
                    IsReversed = a.IsReversed,
                    Notes = a.Notes
                })
                .ToListAsync(ct);

            return MapCustomerPaymentDto(payment, customer?.CustomerName ?? string.Empty, branchName, allocations);
        }

        public async Task<CustomerPaymentDto> CreateCustomerPaymentAsync(
            ClaimsPrincipal user,
            CreateCustomerPaymentDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, dto.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, dto.BranchId);

            var customer = await _helper.GetCustomerSnapshotAsync(access.OrganizationId, dto.CustomerId, ct)
                ?? throw new InvalidOperationException("Customer not found in this organization.");

            if (effectiveBranchId.HasValue)
            {
                bool branchExists = await _context.Branches.AsNoTracking()
                    .AnyAsync(b => b.OrganizationId == access.OrganizationId && b.Id == effectiveBranchId.Value, ct);
                if (!branchExists) throw new InvalidOperationException("Branch not found in this organization.");
            }

            if (dto.SaveAsDraft && dto.Allocations.Count > 0)
            {
                throw new InvalidOperationException("Draft customer payments cannot be allocated until posted.");
            }

            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            if (!string.IsNullOrWhiteSpace(dto.TransactionReference))
            {
                var txRef = dto.TransactionReference.Trim();
                bool duplicateRef = await _context.LogisticsCustomerPayments.AsNoTracking()
                    .AnyAsync(p => p.OrganizationId == access.OrganizationId &&
                                   !p.IsDeleted &&
                                   p.Status != "REVERSED" &&
                                   p.TransactionReference == txRef, ct);
                if (duplicateRef)
                {
                    throw new InvalidOperationException($"Duplicate transaction reference '{txRef}' has already been recorded.");
                }
            }

            var now = DateTime.UtcNow;
            var receiptNo = await GenerateUniqueNumberAsync(
                access.OrganizationId,
                "RCPT",
                "RCPT-",
                cand => _context.LogisticsCustomerPayments.AsNoTracking().AnyAsync(p => p.OrganizationId == access.OrganizationId && p.ReceiptNumber == cand, ct),
                ct);

            var payment = new LogisticsCustomerPayment
            {
                OrganizationId = access.OrganizationId,
                ReceiptNumber = receiptNo,
                CustomerId = customer.Id,
                BranchId = effectiveBranchId,
                PaymentDate = (dto.PaymentDate ?? now).Date,
                PaymentMethod = dto.PaymentMethod.Trim().ToUpperInvariant(),
                TransactionReference = dto.TransactionReference?.Trim(),
                BankName = dto.BankName?.Trim(),
                AmountReceived = Math.Round(dto.AmountReceived, 2, MidpointRounding.AwayFromZero),
                AllocatedAmount = 0m,
                UnallocatedAmount = Math.Round(dto.AmountReceived, 2, MidpointRounding.AwayFromZero),
                Status = dto.SaveAsDraft ? "DRAFT" : "POSTED",
                Remarks = dto.Remarks?.Trim(),
                CreatedBy = access.Actor,
                UpdatedBy = access.Actor,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.LogisticsCustomerPayments.Add(payment);
            await _context.SaveChangesAsync(ct);

            if (!dto.SaveAsDraft && dto.Allocations.Count > 0)
            {
                await ApplyCustomerPaymentAllocationsInternalAsync(access, payment, dto.Allocations, user, ct);
            }

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "CUSTOMER_PAYMENT", payment.Id, payment.ReceiptNumber,
                dto.SaveAsDraft ? "CREATED_DRAFT" : "CREATED", null, payment.Status, access.Actor,
                dto.Remarks, new { payment.AmountReceived, payment.AllocatedAmount, payment.UnallocatedAmount }, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetCustomerPaymentByIdAsync(user, payment.Id, ct);
        }

        public async Task<CustomerPaymentDto> UpdateCustomerPaymentAsync(
            ClaimsPrincipal user,
            int id,
            UpdateCustomerPaymentDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, dto.BranchId, ct);

            var payment = await _context.LogisticsCustomerPayments
                .FirstOrDefaultAsync(p => p.OrganizationId == access.OrganizationId && p.Id == id && !p.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Customer payment not found.");

            _accessResolver.EnsureBranchAccess(access, payment.BranchId, "customer payment");
            if (payment.Status != "DRAFT")
            {
                throw new InvalidOperationException("Only DRAFT customer payments can be edited.");
            }

            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, dto.BranchId ?? payment.BranchId);

            if (!string.IsNullOrWhiteSpace(dto.TransactionReference))
            {
                var txRef = dto.TransactionReference.Trim();
                bool dup = await _context.LogisticsCustomerPayments.AsNoTracking()
                    .AnyAsync(p => p.OrganizationId == access.OrganizationId && p.Id != id && !p.IsDeleted && p.Status != "REVERSED" && p.TransactionReference == txRef, ct);
                if (dup) throw new InvalidOperationException($"Duplicate transaction reference '{txRef}' has already been recorded.");
            }

            var prev = payment.Status;
            payment.BranchId = effectiveBranchId;
            payment.PaymentDate = dto.PaymentDate.Date;
            payment.PaymentMethod = dto.PaymentMethod.Trim().ToUpperInvariant();
            payment.TransactionReference = dto.TransactionReference?.Trim();
            payment.BankName = dto.BankName?.Trim();
            payment.AmountReceived = Math.Round(dto.AmountReceived, 2, MidpointRounding.AwayFromZero);
            payment.UnallocatedAmount = payment.AmountReceived;
            payment.Remarks = dto.Remarks?.Trim();
            if (dto.PostImmediately) payment.Status = "POSTED";
            payment.UpdatedBy = access.Actor;
            payment.UpdatedAt = DateTime.UtcNow;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "CUSTOMER_PAYMENT", payment.Id, payment.ReceiptNumber,
                dto.PostImmediately ? "UPDATED_AND_POSTED" : "UPDATED", prev, payment.Status, access.Actor, dto.Remarks, null, user, ct);

            await _context.SaveChangesAsync(ct);
            return await GetCustomerPaymentByIdAsync(user, payment.Id, ct);
        }

        public async Task<CustomerPaymentDto> AllocateCustomerPaymentAsync(
            ClaimsPrincipal user,
            int id,
            AllocateCustomerPaymentDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var payment = await _context.LogisticsCustomerPayments
                .FirstOrDefaultAsync(p => p.OrganizationId == access.OrganizationId && p.Id == id && !p.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Customer payment not found.");

            _accessResolver.EnsureBranchAccess(access, payment.BranchId, "customer payment");

            if (payment.Status == "REVERSED")
                throw new InvalidOperationException("Reversed payments cannot be allocated.");

            if (payment.Status == "DRAFT")
                throw new InvalidOperationException("Draft payments must be posted before allocation.");

            var prevStatus = payment.Status;
            await ApplyCustomerPaymentAllocationsInternalAsync(access, payment, dto.Allocations, user, ct);

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "CUSTOMER_PAYMENT", payment.Id, payment.ReceiptNumber,
                "ALLOCATED", prevStatus, payment.Status, access.Actor, null,
                new { dto.Allocations.Count, payment.AllocatedAmount, payment.UnallocatedAmount }, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetCustomerPaymentByIdAsync(user, payment.Id, ct);
        }

        public async Task<List<CustomerPaymentAllocationDto>> GetCustomerPaymentAllocationsAsync(
            ClaimsPrincipal user,
            int id,
            CancellationToken ct = default)
        {
            var detail = await GetCustomerPaymentByIdAsync(user, id, ct);
            return detail.Allocations;
        }

        public async Task<CustomerPaymentDto> ReverseCustomerPaymentAsync(
            ClaimsPrincipal user,
            int id,
            BillingWorkflowActionDto action,
            CancellationToken ct = default)
        {
            var reason = action?.Reason ?? action?.Remarks;
            if (string.IsNullOrWhiteSpace(reason))
                throw new InvalidOperationException("Reversal reason is required.");

            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var payment = await _context.LogisticsCustomerPayments
                .FirstOrDefaultAsync(p => p.OrganizationId == access.OrganizationId && p.Id == id && !p.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Customer payment not found.");

            _accessResolver.EnsureBranchAccess(access, payment.BranchId, "customer payment");

            if (payment.Status == "REVERSED")
                throw new InvalidOperationException("Customer payment is already reversed.");

            var now = DateTime.UtcNow;
            var activeAllocations = await _context.LogisticsCustomerPaymentAllocations
                .Where(a => a.OrganizationId == access.OrganizationId && a.CustomerPaymentId == payment.Id && !a.IsReversed)
                .ToListAsync(ct);

            var affectedInvoiceIds = activeAllocations.Select(a => a.InvoiceId).Distinct().ToList();
            var linkedPaymentIds = activeAllocations
                .Where(a => a.LinkedInvoicePaymentId.HasValue)
                .Select(a => a.LinkedInvoicePaymentId!.Value)
                .ToList();

            foreach (var alloc in activeAllocations)
            {
                alloc.IsReversed = true;
                alloc.ReversedAt = now;
                alloc.ReversedBy = access.Actor;
                alloc.UpdatedBy = access.Actor;
                alloc.UpdatedAt = now;
            }

            if (linkedPaymentIds.Count > 0)
            {
                var linkedInvoicePayments = await _context.LogisticsInvoicePayments
                    .Where(ip => ip.OrganizationId == access.OrganizationId && linkedPaymentIds.Contains(ip.Id))
                    .ToListAsync(ct);

                foreach (var ip in linkedInvoicePayments)
                {
                    ip.PaymentStatus = "CANCELLED";
                    ip.UpdatedBy = access.Actor;
                    ip.UpdatedAt = now;
                }
            }

            await _context.SaveChangesAsync(ct);

            if (affectedInvoiceIds.Count > 0)
            {
                var affectedInvoices = await _context.LogisticsInvoices
                    .Where(i => i.OrganizationId == access.OrganizationId && affectedInvoiceIds.Contains(i.Id))
                    .ToListAsync(ct);

                foreach (var inv in affectedInvoices)
                {
                    await _helper.RecalculateAndPersistInvoiceFinancialsAsync(access.OrganizationId, inv, ct);
                }
            }

            var prev = payment.Status;
            payment.AllocatedAmount = 0m;
            payment.UnallocatedAmount = 0m;
            payment.Status = "REVERSED";
            payment.ReversalReason = reason.Trim();
            payment.ReversedAt = now;
            payment.ReversedBy = access.Actor;
            payment.UpdatedBy = access.Actor;
            payment.UpdatedAt = now;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "CUSTOMER_PAYMENT", payment.Id, payment.ReceiptNumber,
                "REVERSED", prev, "REVERSED", access.Actor, payment.ReversalReason,
                new { ReversedAllocations = activeAllocations.Count }, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetCustomerPaymentByIdAsync(user, payment.Id, ct);
        }

        private async Task ApplyCustomerPaymentAllocationsInternalAsync(
            Authorization.Logistics.LogisticsBillingAccessContext access,
            LogisticsCustomerPayment payment,
            List<CustomerPaymentAllocationLineDto> allocationLines,
            ClaimsPrincipal user,
            CancellationToken ct)
        {
            if (allocationLines == null || allocationLines.Count == 0)
                throw new InvalidOperationException("At least one invoice allocation is required.");

            decimal totalRequested = Math.Round(allocationLines.Sum(l => l.AllocatedAmount), 2, MidpointRounding.AwayFromZero);
            if (totalRequested <= 0m)
                throw new InvalidOperationException("Allocation amount must be positive.");

            if (totalRequested > payment.UnallocatedAmount)
                throw new InvalidOperationException($"Total allocation ({totalRequested:F2}) exceeds unallocated payment balance ({payment.UnallocatedAmount:F2}).");

            var requestedInvoiceIds = allocationLines.Select(l => l.InvoiceId).Distinct().ToList();
            if (requestedInvoiceIds.Count != allocationLines.Count)
                throw new InvalidOperationException("Duplicate InvoiceId found in allocation request. Combine amounts per invoice.");

            var invoices = await _context.LogisticsInvoices
                .Where(i => i.OrganizationId == access.OrganizationId && !i.IsDeleted && requestedInvoiceIds.Contains(i.Id))
                .ToListAsync(ct);

            if (invoices.Count != requestedInvoiceIds.Count)
                throw new InvalidOperationException("One or more target invoices were not found in this organization.");

            var now = DateTime.UtcNow;

            foreach (var line in allocationLines)
            {
                var inv = invoices.First(i => i.Id == line.InvoiceId);
                _accessResolver.EnsureBranchAccess(access, inv.BranchId, $"invoice {inv.InvoiceNumber}");

                if (inv.CustomerId != payment.CustomerId)
                    throw new InvalidOperationException($"Invoice {inv.InvoiceNumber} does not belong to the same customer.");

                if (!LogisticsBillingHelper.FinalizedInvoiceStatuses.Contains(inv.InvoiceStatus))
                    throw new InvalidOperationException($"Invoice {inv.InvoiceNumber} must be posted before allocating payments (current status: {inv.InvoiceStatus}).");

                await _helper.RecalculateAndPersistInvoiceFinancialsAsync(access.OrganizationId, inv, ct);

                decimal allocAmt = Math.Round(line.AllocatedAmount, 2, MidpointRounding.AwayFromZero);
                if (allocAmt > inv.OutstandingAmount)
                {
                    throw new InvalidOperationException(
                        $"Allocation ({allocAmt:F2}) for invoice {inv.InvoiceNumber} exceeds its outstanding balance ({inv.OutstandingAmount:F2}).");
                }

                // Sync to logistics_invoice_payments so Logistics Reports (#1013) reflects every allocation & reversal identically
                string? extRef = string.IsNullOrWhiteSpace(payment.TransactionReference)
                    ? null
                    : $"{payment.TransactionReference.Trim()}#INV{inv.Id}#ALLOC{now:yyyyMMddHHmmssfff}";

                var invPayment = new LogisticsInvoicePayment
                {
                    OrganizationId = access.OrganizationId,
                    PaymentReference = $"{payment.ReceiptNumber}-I{inv.Id}",
                    InvoiceId = inv.Id,
                    CustomerId = payment.CustomerId,
                    PaymentDate = payment.PaymentDate,
                    Amount = allocAmt,
                    PaymentMethod = payment.PaymentMethod,
                    PaymentStatus = "SETTLED",
                    ExternalTransactionRef = extRef,
                    Notes = line.Notes ?? payment.Remarks,
                    CreatedBy = access.Actor,
                    UpdatedBy = access.Actor,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                _context.LogisticsInvoicePayments.Add(invPayment);
                await _context.SaveChangesAsync(ct);

                var allocEntity = new LogisticsCustomerPaymentAllocation
                {
                    OrganizationId = access.OrganizationId,
                    CustomerPaymentId = payment.Id,
                    InvoiceId = inv.Id,
                    AllocatedAmount = allocAmt,
                    AllocationDate = now,
                    LinkedInvoicePaymentId = invPayment.Id,
                    Notes = line.Notes?.Trim(),
                    CreatedBy = access.Actor,
                    UpdatedBy = access.Actor,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                _context.LogisticsCustomerPaymentAllocations.Add(allocEntity);
                await _context.SaveChangesAsync(ct);
                await _helper.RecalculateAndPersistInvoiceFinancialsAsync(access.OrganizationId, inv, ct);

                await _helper.LogBillingAuditAsync(
                    access.OrganizationId, "INVOICE", inv.Id, inv.InvoiceNumber,
                    "PAYMENT_ALLOCATED", inv.InvoiceStatus, inv.PaymentStatus, access.Actor,
                    $"Allocated {allocAmt:F2} from receipt {payment.ReceiptNumber}",
                    new { payment.ReceiptNumber, AllocatedAmount = allocAmt, inv.OutstandingAmount }, user, ct);
            }

            payment.AllocatedAmount = Math.Round(payment.AllocatedAmount + totalRequested, 2, MidpointRounding.AwayFromZero);
            payment.UnallocatedAmount = Math.Round(Math.Max(0m, payment.AmountReceived - payment.AllocatedAmount), 2, MidpointRounding.AwayFromZero);
            payment.Status = payment.UnallocatedAmount <= 0m ? "ALLOCATED" : "PARTIALLY_ALLOCATED";
            payment.UpdatedBy = access.Actor;
            payment.UpdatedAt = now;
        }

        // ================= E. TRANSPORTER BILLS =================

        public async Task<LogisticsBillingPagedResponseDto<TransporterBillDto>> GetTransporterBillsAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var billQuery = _context.LogisticsTransporterSettlements
                .AsNoTracking()
                .Where(s => s.OrganizationId == access.OrganizationId && !s.IsDeleted);

            if (effectiveBranchId.HasValue)
                billQuery = billQuery.Where(s => s.BranchId == effectiveBranchId.Value);

            if (query.EffectiveFromUtc.HasValue)
                billQuery = billQuery.Where(s => s.SettlementDate >= query.EffectiveFromUtc.Value);

            if (query.EffectiveToExclusiveUtc.HasValue)
                billQuery = billQuery.Where(s => s.SettlementDate < query.EffectiveToExclusiveUtc.Value);

            if (query.TransporterId.HasValue)
                billQuery = billQuery.Where(s => s.TransporterId == query.TransporterId.Value);

            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                var st = query.Status.Trim().ToUpperInvariant();
                billQuery = billQuery.Where(s => s.Status == st || s.ApprovalStatus == st);
            }

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                billQuery = billQuery.Where(s =>
                    s.SettlementNumber.ToLower().Contains(term) ||
                    (s.LRNumber != null && s.LRNumber.ToLower().Contains(term)) ||
                    (s.Transporter != null && s.Transporter.TransporterName.ToLower().Contains(term)) ||
                    (s.Trip != null && s.Trip.TripNumber.ToLower().Contains(term)));
            }

            billQuery = (query.SortBy ?? "billdate").Trim().ToLowerInvariant() switch
            {
                "billnumber" or "settlementnumber" => query.IsDescending ? billQuery.OrderByDescending(s => s.SettlementNumber).ThenByDescending(s => s.Id) : billQuery.OrderBy(s => s.SettlementNumber).ThenBy(s => s.Id),
                "totalpayable" => query.IsDescending ? billQuery.OrderByDescending(s => s.TotalPayable).ThenByDescending(s => s.Id) : billQuery.OrderBy(s => s.TotalPayable).ThenBy(s => s.Id),
                "status" => query.IsDescending ? billQuery.OrderByDescending(s => s.Status).ThenByDescending(s => s.Id) : billQuery.OrderBy(s => s.Status).ThenBy(s => s.Id),
                _ => query.IsDescending ? billQuery.OrderByDescending(s => s.SettlementDate).ThenByDescending(s => s.Id) : billQuery.OrderBy(s => s.SettlementDate).ThenBy(s => s.Id)
            };

            int total = await billQuery.CountAsync(ct);
            var rows = await billQuery
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(s => new
                {
                    Bill = s,
                    TransporterName = s.Transporter != null ? s.Transporter.TransporterName : string.Empty,
                    VehicleNumber = s.Vehicle != null ? s.Vehicle.RegistrationNumber : null,
                    DriverCode = s.DriverProfile != null ? s.DriverProfile.DriverCode : null,
                    DriverEmployeeId = s.DriverProfile != null ? s.DriverProfile.EmployeeId : null,
                    TripNumber = s.Trip != null ? s.Trip.TripNumber : null
                })
                .ToListAsync(ct);

            var branchMap = await GetBranchNameMapAsync(access.OrganizationId, ct);
            var empIds = rows.Where(r => r.DriverEmployeeId != null).Select(r => r.DriverEmployeeId!).Distinct().ToList();
            var empMap = empIds.Count == 0
                ? new Dictionary<string, string>()
                : await _context.Employees.AsNoTracking()
                    .Where(e => e.OrganizationId == access.OrganizationId && empIds.Contains(e.Employee_Id))
                    .ToDictionaryAsync(e => e.Employee_Id, e => e.Name, ct);

            var data = rows.Select(r => MapTransporterBillDto(
                r.Bill,
                r.TransporterName,
                r.VehicleNumber,
                r.DriverEmployeeId != null && empMap.TryGetValue(r.DriverEmployeeId, out var dn) ? dn : r.DriverCode,
                r.TripNumber,
                r.Bill.BranchId.HasValue && branchMap.TryGetValue(r.Bill.BranchId.Value, out var bn) ? bn : null)).ToList();

            return BuildPagedResponse(data, query.Page, query.PageSize, total, "Transporter bills retrieved successfully");
        }

        public async Task<TransporterBillDto> GetTransporterBillByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var row = await _context.LogisticsTransporterSettlements
                .AsNoTracking()
                .Where(s => s.OrganizationId == access.OrganizationId && s.Id == id && !s.IsDeleted)
                .Select(s => new
                {
                    Bill = s,
                    TransporterName = s.Transporter != null ? s.Transporter.TransporterName : string.Empty,
                    VehicleNumber = s.Vehicle != null ? s.Vehicle.RegistrationNumber : null,
                    DriverCode = s.DriverProfile != null ? s.DriverProfile.DriverCode : null,
                    DriverEmployeeId = s.DriverProfile != null ? s.DriverProfile.EmployeeId : null,
                    TripNumber = s.Trip != null ? s.Trip.TripNumber : null
                })
                .FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Transporter bill not found.");

            _accessResolver.EnsureBranchAccess(access, row.Bill.BranchId, "transporter bill");

            string? driverName = row.DriverEmployeeId != null
                ? await _context.Employees.AsNoTracking()
                    .Where(e => e.OrganizationId == access.OrganizationId && e.Employee_Id == row.DriverEmployeeId)
                    .Select(e => e.Name)
                    .FirstOrDefaultAsync(ct) ?? row.DriverCode
                : null;

            string? branchName = row.Bill.BranchId.HasValue
                ? await _context.Branches.AsNoTracking()
                    .Where(b => b.OrganizationId == access.OrganizationId && b.Id == row.Bill.BranchId.Value)
                    .Select(b => b.BranchName)
                    .FirstOrDefaultAsync(ct)
                : null;

            return MapTransporterBillDto(row.Bill, row.TransporterName, row.VehicleNumber, driverName, row.TripNumber, branchName);
        }

        public async Task<TransporterBillDto> CreateTransporterBillAsync(
            ClaimsPrincipal user,
            CreateTransporterBillDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, dto.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, dto.BranchId);

            var transporter = await _context.LogisticsTransporters.AsNoTracking()
                .Where(t => t.OrganizationId == access.OrganizationId && t.Id == dto.TransporterId && !t.IsDeleted)
                .Select(t => new { t.Id, t.PaymentTermsDays })
                .FirstOrDefaultAsync(ct)
                ?? throw new InvalidOperationException("Transporter not found in this organization.");

            await ValidateTransporterBillReferencesAsync(access.OrganizationId, effectiveBranchId, dto.TripId, dto.ShipmentId, dto.VehicleId, dto.DriverId, excludeBillId: null, ct);

            var billDate = (dto.BillDate ?? DateTime.UtcNow).Date;
            if (dto.DueDate.HasValue && dto.DueDate.Value.Date < billDate)
                throw new InvalidOperationException("DueDate cannot be earlier than BillDate.");

            var dueDate = dto.DueDate?.Date ?? billDate.AddDays(Math.Max(0, transporter.PaymentTermsDays));

            decimal taxAmount = await ComputeTransporterBillTaxAsync(access.OrganizationId, billDate, dto.FreightAmount + dto.AdditionalCharges - dto.Deductions, dto.TaxRate, dto.TaxAmount, ct);
            decimal netFreight = Math.Round(dto.FreightAmount, 2, MidpointRounding.AwayFromZero);
            decimal addCharges = Math.Round(dto.AdditionalCharges, 2, MidpointRounding.AwayFromZero);
            decimal deductions = Math.Round(dto.Deductions, 2, MidpointRounding.AwayFromZero);
            decimal totalPayable = Math.Round(Math.Max(0m, netFreight + addCharges - deductions + taxAmount), 2, MidpointRounding.AwayFromZero);

            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var now = DateTime.UtcNow;
            var billNumber = await GenerateUniqueNumberAsync(
                access.OrganizationId,
                "TBILL",
                "TBILL-",
                cand => _context.LogisticsTransporterSettlements.AsNoTracking().AnyAsync(s => s.OrganizationId == access.OrganizationId && s.SettlementNumber == cand, ct),
                ct);

            var status = dto.SubmitImmediately ? "SUBMITTED" : "DRAFT";

            var bill = new TransporterSettlement
            {
                OrganizationId = access.OrganizationId,
                SettlementNumber = billNumber,
                TransporterId = dto.TransporterId,
                TripId = dto.TripId,
                ShipmentId = dto.ShipmentId,
                VehicleId = dto.VehicleId,
                DriverProfileId = dto.DriverId,
                BranchId = effectiveBranchId,
                LRNumber = dto.LRNumber?.Trim(),
                SettlementDate = billDate,
                DueDate = dueDate,
                FreightAmount = netFreight,
                AdditionalCharges = addCharges,
                DeductionAmount = deductions,
                TaxAmount = taxAmount,
                TotalPayable = totalPayable,
                PaidAmount = 0m,
                OutstandingAmount = 0m,
                Status = status,
                ApprovalStatus = status,
                Notes = dto.Notes?.Trim(),
                SubmittedAt = dto.SubmitImmediately ? now : null,
                SubmittedBy = dto.SubmitImmediately ? access.Actor : null,
                CreatedBy = access.Actor,
                UpdatedBy = access.Actor,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.LogisticsTransporterSettlements.Add(bill);
            await _context.SaveChangesAsync(ct);

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "TRANSPORTER_BILL", bill.Id, bill.SettlementNumber,
                dto.SubmitImmediately ? "CREATED_AND_SUBMITTED" : "CREATED", null, bill.Status, access.Actor,
                dto.Notes, new { bill.TotalPayable, bill.TripId }, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetTransporterBillByIdAsync(user, bill.Id, ct);
        }

        public async Task<TransporterBillDto> UpdateTransporterBillAsync(
            ClaimsPrincipal user,
            int id,
            UpdateTransporterBillDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, dto.BranchId, ct);

            var bill = await _context.LogisticsTransporterSettlements
                .FirstOrDefaultAsync(s => s.OrganizationId == access.OrganizationId && s.Id == id && !s.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Transporter bill not found.");

            _accessResolver.EnsureBranchAccess(access, bill.BranchId, "transporter bill");
            if (bill.Status != "DRAFT")
                throw new InvalidOperationException("Only DRAFT transporter bills can be edited.");

            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, dto.BranchId);

            var transporter = await _context.LogisticsTransporters.AsNoTracking()
                .Where(t => t.OrganizationId == access.OrganizationId && t.Id == dto.TransporterId && !t.IsDeleted)
                .Select(t => new { t.Id, t.PaymentTermsDays })
                .FirstOrDefaultAsync(ct)
                ?? throw new InvalidOperationException("Transporter not found in this organization.");

            await ValidateTransporterBillReferencesAsync(access.OrganizationId, effectiveBranchId, dto.TripId, dto.ShipmentId, dto.VehicleId, dto.DriverId, excludeBillId: id, ct);

            var billDate = (dto.BillDate ?? bill.SettlementDate).Date;
            if (dto.DueDate.HasValue && dto.DueDate.Value.Date < billDate)
                throw new InvalidOperationException("DueDate cannot be earlier than BillDate.");

            decimal taxAmount = await ComputeTransporterBillTaxAsync(access.OrganizationId, billDate, dto.FreightAmount + dto.AdditionalCharges - dto.Deductions, dto.TaxRate, dto.TaxAmount, ct);
            decimal totalPayable = Math.Round(Math.Max(0m, dto.FreightAmount + dto.AdditionalCharges - dto.Deductions + taxAmount), 2, MidpointRounding.AwayFromZero);

            bill.TransporterId = dto.TransporterId;
            bill.TripId = dto.TripId;
            bill.ShipmentId = dto.ShipmentId;
            bill.VehicleId = dto.VehicleId;
            bill.DriverProfileId = dto.DriverId;
            bill.BranchId = effectiveBranchId;
            bill.LRNumber = dto.LRNumber?.Trim();
            bill.SettlementDate = billDate;
            bill.DueDate = dto.DueDate?.Date ?? billDate.AddDays(Math.Max(0, transporter.PaymentTermsDays));
            bill.FreightAmount = Math.Round(dto.FreightAmount, 2, MidpointRounding.AwayFromZero);
            bill.AdditionalCharges = Math.Round(dto.AdditionalCharges, 2, MidpointRounding.AwayFromZero);
            bill.DeductionAmount = Math.Round(dto.Deductions, 2, MidpointRounding.AwayFromZero);
            bill.TaxAmount = taxAmount;
            bill.TotalPayable = totalPayable;
            bill.Notes = dto.Notes?.Trim();
            bill.UpdatedBy = access.Actor;
            bill.UpdatedAt = DateTime.UtcNow;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "TRANSPORTER_BILL", bill.Id, bill.SettlementNumber,
                "UPDATED", bill.Status, bill.Status, access.Actor, dto.Notes, new { bill.TotalPayable }, user, ct);

            await _context.SaveChangesAsync(ct);
            return await GetTransporterBillByIdAsync(user, bill.Id, ct);
        }

        public async Task DeleteTransporterBillAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var bill = await _context.LogisticsTransporterSettlements
                .FirstOrDefaultAsync(s => s.OrganizationId == access.OrganizationId && s.Id == id && !s.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Transporter bill not found.");

            _accessResolver.EnsureBranchAccess(access, bill.BranchId, "transporter bill");
            if (bill.Status != "DRAFT")
                throw new InvalidOperationException("Only DRAFT transporter bills can be deleted.");

            bill.IsDeleted = true;
            bill.IsActive = false;
            bill.UpdatedBy = access.Actor;
            bill.UpdatedAt = DateTime.UtcNow;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "TRANSPORTER_BILL", bill.Id, bill.SettlementNumber,
                "DELETED", "DRAFT", "DELETED", access.Actor, "Draft transporter bill deleted", null, user, ct);

            await _context.SaveChangesAsync(ct);
        }

        public async Task<TransporterBillDto> SubmitTransporterBillAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto? action, CancellationToken ct = default)
            => await TransitionTransporterBillAsync(user, id, new[] { "DRAFT", "REJECTED" }, "SUBMITTED", "SUBMITTED", action?.Remarks, ct);

        public async Task<TransporterBillDto> ApproveTransporterBillAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto? action, CancellationToken ct = default)
            => await TransitionTransporterBillAsync(user, id, new[] { "SUBMITTED" }, "APPROVED", "APPROVED", action?.Remarks, ct);

        public async Task<TransporterBillDto> RejectTransporterBillAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto action, CancellationToken ct = default)
        {
            var reason = action?.Reason ?? action?.Remarks;
            if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Rejection reason is required.");
            return await TransitionTransporterBillAsync(user, id, new[] { "SUBMITTED", "APPROVED" }, "REJECTED", "REJECTED", reason.Trim(), ct);
        }

        public async Task<TransporterBillDto> PostTransporterBillAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto? action, CancellationToken ct = default)
            => await TransitionTransporterBillAsync(user, id, new[] { "APPROVED", "DRAFT" }, "POSTED", "POSTED", action?.Remarks, ct);

        public async Task<TransporterBillDto> CancelTransporterBillAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto action, CancellationToken ct = default)
        {
            var reason = action?.Reason ?? action?.Remarks;
            if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Cancellation reason is required.");

            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var bill = await _context.LogisticsTransporterSettlements
                .FirstOrDefaultAsync(s => s.OrganizationId == access.OrganizationId && s.Id == id && !s.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Transporter bill not found.");

            _accessResolver.EnsureBranchAccess(access, bill.BranchId, "transporter bill");
            if (bill.Status == "CANCELLED" || bill.Status == "VOID")
                throw new InvalidOperationException("Transporter bill is already cancelled or void.");

            if (bill.PaidAmount > 0m)
                throw new InvalidOperationException("Cannot cancel a transporter bill with active payments. Reverse allocated payments first.");

            var prev = bill.Status;
            bill.Status = "CANCELLED";
            bill.ApprovalStatus = "CANCELLED";
            bill.OutstandingAmount = 0m;
            bill.CancellationReason = reason.Trim();
            bill.CancelledAt = DateTime.UtcNow;
            bill.CancelledBy = access.Actor;
            bill.UpdatedBy = access.Actor;
            bill.UpdatedAt = DateTime.UtcNow;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "TRANSPORTER_BILL", bill.Id, bill.SettlementNumber,
                "CANCELLED", prev, "CANCELLED", access.Actor, bill.CancellationReason, null, user, ct);

            await _context.SaveChangesAsync(ct);
            return await GetTransporterBillByIdAsync(user, bill.Id, ct);
        }

        public async Task<List<LogisticsBillingAuditHistoryDto>> GetTransporterBillHistoryAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var bill = await _context.LogisticsTransporterSettlements.AsNoTracking()
                .Where(s => s.OrganizationId == access.OrganizationId && s.Id == id && !s.IsDeleted)
                .Select(s => new { s.Id, s.BranchId })
                .FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Transporter bill not found.");

            _accessResolver.EnsureBranchAccess(access, bill.BranchId, "transporter bill");

            return await _context.LogisticsBillingAuditLogs.AsNoTracking()
                .Where(l => l.OrganizationId == access.OrganizationId && l.EntityType == "TRANSPORTER_BILL" && l.EntityId == id)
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

        private async Task<TransporterBillDto> TransitionTransporterBillAsync(
            ClaimsPrincipal user,
            int id,
            string[] allowedFrom,
            string targetStatus,
            string actionName,
            string? remarks,
            CancellationToken ct)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var bill = await _context.LogisticsTransporterSettlements
                .FirstOrDefaultAsync(s => s.OrganizationId == access.OrganizationId && s.Id == id && !s.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Transporter bill not found.");

            _accessResolver.EnsureBranchAccess(access, bill.BranchId, "transporter bill");

            if (!allowedFrom.Contains(bill.Status))
                throw new InvalidOperationException($"Transporter bill cannot transition from {bill.Status} to {targetStatus}.");

            var prev = bill.Status;
            var now = DateTime.UtcNow;
            bill.Status = targetStatus;
            bill.ApprovalStatus = targetStatus;

            if (targetStatus == "SUBMITTED")
            {
                bill.SubmittedAt = now;
                bill.SubmittedBy = access.Actor;
                bill.RejectionReason = null;
            }
            else if (targetStatus == "APPROVED")
            {
                bill.ApprovedAt = now;
                bill.ApprovedBy = access.Actor;
            }
            else if (targetStatus == "REJECTED")
            {
                bill.RejectionReason = remarks;
            }
            else if (targetStatus == "POSTED")
            {
                if (!bill.ApprovedAt.HasValue)
                {
                    bill.ApprovedAt = now;
                    bill.ApprovedBy = access.Actor;
                }
                bill.PostedAt = now;
                bill.PostedBy = access.Actor;
                decimal effectiveTotal = bill.TotalPayable > 0m ? bill.TotalPayable : Math.Max(0m, bill.FreightAmount + bill.AdditionalCharges - bill.DeductionAmount + bill.TaxAmount);
                bill.TotalPayable = effectiveTotal;
                bill.OutstandingAmount = Math.Round(Math.Max(0m, effectiveTotal - bill.PaidAmount), 2, MidpointRounding.AwayFromZero);
            }

            bill.UpdatedBy = access.Actor;
            bill.UpdatedAt = now;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "TRANSPORTER_BILL", bill.Id, bill.SettlementNumber,
                actionName, prev, targetStatus, access.Actor, remarks, new { bill.TotalPayable, bill.OutstandingAmount }, user, ct);

            await _context.SaveChangesAsync(ct);
            return await GetTransporterBillByIdAsync(user, bill.Id, ct);
        }

        private async Task ValidateTransporterBillReferencesAsync(
            int organizationId,
            int? branchId,
            int? tripId,
            int? shipmentId,
            int? vehicleId,
            int? driverId,
            int? excludeBillId,
            CancellationToken ct)
        {
            if (branchId.HasValue)
            {
                bool exists = await _context.Branches.AsNoTracking().AnyAsync(b => b.OrganizationId == organizationId && b.Id == branchId.Value, ct);
                if (!exists) throw new InvalidOperationException("Branch not found in this organization.");
            }

            if (tripId.HasValue)
            {
                bool tripExists = await _context.LogisticsTrips.AsNoTracking().AnyAsync(t => t.OrganizationId == organizationId && t.Id == tripId.Value && !t.IsDeleted, ct);
                if (!tripExists) throw new InvalidOperationException("Trip not found in this organization.");

                bool duplicateBill = await _context.LogisticsTransporterSettlements.AsNoTracking()
                    .AnyAsync(s => s.OrganizationId == organizationId &&
                                   !s.IsDeleted &&
                                   s.TripId == tripId.Value &&
                                   (excludeBillId == null || s.Id != excludeBillId.Value) &&
                                   s.Status != "CANCELLED" &&
                                   s.Status != "VOID" &&
                                   s.Status != "REJECTED", ct);

                if (duplicateBill)
                {
                    throw new InvalidOperationException($"A transporter bill already exists for Trip #{tripId.Value}. Duplicate trip billing is not permitted.");
                }
            }

            if (shipmentId.HasValue)
            {
                bool exists = await _context.LogisticsShipments.AsNoTracking().AnyAsync(s => s.OrganizationId == organizationId && s.Id == shipmentId.Value && !s.IsDeleted, ct);
                if (!exists) throw new InvalidOperationException("Shipment not found in this organization.");
            }

            if (vehicleId.HasValue)
            {
                bool exists = await _context.LogisticsVehicles.AsNoTracking().AnyAsync(v => v.OrganizationId == organizationId && v.Id == vehicleId.Value && !v.IsDeleted, ct);
                if (!exists) throw new InvalidOperationException("Vehicle not found in this organization.");
            }

            if (driverId.HasValue)
            {
                bool exists = await _context.LogisticsDriverProfiles.AsNoTracking().AnyAsync(d => d.OrganizationId == organizationId && d.Id == driverId.Value && !d.IsDeleted, ct);
                if (!exists) throw new InvalidOperationException("Driver not found in this organization.");
            }
        }

        private async Task<decimal> ComputeTransporterBillTaxAsync(
            int organizationId,
            DateTime billDate,
            decimal taxableBase,
            decimal? explicitRate,
            decimal? explicitAmount,
            CancellationToken ct)
        {
            if (explicitAmount.HasValue) return Math.Round(explicitAmount.Value, 2, MidpointRounding.AwayFromZero);
            if (taxableBase <= 0m) return 0m;
            decimal rate = explicitRate ?? 0m;
            if (!explicitRate.HasValue)
            {
                var configs = await _helper.GetActiveTaxConfigsAsync(organizationId, billDate, ct);
                var cfg = configs.FirstOrDefault(c => c.CalculationMode == "PERCENTAGE" && (c.ChargeType == "TAX" || c.ChargeType == "GST"));
                if (cfg != null) rate = cfg.RateValue;
            }
            return Math.Round(taxableBase * rate / 100m, 2, MidpointRounding.AwayFromZero);
        }

        // ================= F. TRANSPORTER PAYMENTS =================

        public async Task<LogisticsBillingPagedResponseDto<TransporterPaymentDto>> GetTransporterPaymentsAsync(
            ClaimsPrincipal user,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var payQuery = _context.LogisticsTransporterPayments
                .AsNoTracking()
                .Where(p => p.OrganizationId == access.OrganizationId && !p.IsDeleted);

            if (effectiveBranchId.HasValue)
                payQuery = payQuery.Where(p => p.BranchId == effectiveBranchId.Value);

            if (query.EffectiveFromUtc.HasValue)
                payQuery = payQuery.Where(p => p.PaymentDate >= query.EffectiveFromUtc.Value);

            if (query.EffectiveToExclusiveUtc.HasValue)
                payQuery = payQuery.Where(p => p.PaymentDate < query.EffectiveToExclusiveUtc.Value);

            if (query.TransporterId.HasValue)
                payQuery = payQuery.Where(p => p.TransporterId == query.TransporterId.Value);

            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                var st = query.Status.Trim().ToUpperInvariant();
                payQuery = payQuery.Where(p => p.Status == st);
            }

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                payQuery = payQuery.Where(p =>
                    p.VoucherNumber.ToLower().Contains(term) ||
                    (p.TransactionReference != null && p.TransactionReference.ToLower().Contains(term)) ||
                    (p.Transporter != null && p.Transporter.TransporterName.ToLower().Contains(term)));
            }

            payQuery = (query.SortBy ?? "paymentdate").Trim().ToLowerInvariant() switch
            {
                "vouchernumber" => query.IsDescending ? payQuery.OrderByDescending(p => p.VoucherNumber).ThenByDescending(p => p.Id) : payQuery.OrderBy(p => p.VoucherNumber).ThenBy(p => p.Id),
                "amountpaid" => query.IsDescending ? payQuery.OrderByDescending(p => p.AmountPaid).ThenByDescending(p => p.Id) : payQuery.OrderBy(p => p.AmountPaid).ThenBy(p => p.Id),
                _ => query.IsDescending ? payQuery.OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Id) : payQuery.OrderBy(p => p.PaymentDate).ThenBy(p => p.Id)
            };

            int total = await payQuery.CountAsync(ct);
            var rows = await payQuery
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(p => new
                {
                    Payment = p,
                    TransporterName = p.Transporter != null ? p.Transporter.TransporterName : string.Empty
                })
                .ToListAsync(ct);

            var branchMap = await GetBranchNameMapAsync(access.OrganizationId, ct);
            var paymentIds = rows.Select(r => r.Payment.Id).ToList();

            var allocations = paymentIds.Count == 0
                ? new List<TransporterPaymentAllocationDto>()
                : await _context.LogisticsTransporterPaymentAllocations
                    .AsNoTracking()
                    .Where(a => a.OrganizationId == access.OrganizationId && paymentIds.Contains(a.TransporterPaymentId))
                    .Select(a => new TransporterPaymentAllocationDto
                    {
                        Id = a.Id,
                        TransporterPaymentId = a.TransporterPaymentId,
                        TransporterBillId = a.TransporterBillId,
                        BillNumber = a.TransporterBill != null ? a.TransporterBill.SettlementNumber : string.Empty,
                        BillDate = a.TransporterBill != null ? a.TransporterBill.SettlementDate : DateTime.MinValue,
                        BillTotalPayable = a.TransporterBill != null ? a.TransporterBill.TotalPayable : 0m,
                        AllocatedAmount = a.AllocatedAmount,
                        AllocationDate = a.AllocationDate,
                        IsReversed = a.IsReversed,
                        Notes = a.Notes
                    })
                    .ToListAsync(ct);

            var data = rows.Select(r => MapTransporterPaymentDto(
                r.Payment,
                r.TransporterName,
                r.Payment.BranchId.HasValue && branchMap.TryGetValue(r.Payment.BranchId.Value, out var bn) ? bn : null,
                allocations.Where(a => a.TransporterPaymentId == r.Payment.Id).ToList())).ToList();

            return BuildPagedResponse(data, query.Page, query.PageSize, total, "Transporter payments retrieved successfully");
        }

        public async Task<TransporterPaymentDto> GetTransporterPaymentByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var payment = await _context.LogisticsTransporterPayments
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.OrganizationId == access.OrganizationId && p.Id == id && !p.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Transporter payment not found.");

            _accessResolver.EnsureBranchAccess(access, payment.BranchId, "transporter payment");

            var transporterName = await _context.LogisticsTransporters.AsNoTracking()
                .Where(t => t.OrganizationId == access.OrganizationId && t.Id == payment.TransporterId)
                .Select(t => t.TransporterName)
                .FirstOrDefaultAsync(ct) ?? string.Empty;

            var branchName = payment.BranchId.HasValue
                ? await _context.Branches.AsNoTracking()
                    .Where(b => b.OrganizationId == access.OrganizationId && b.Id == payment.BranchId.Value)
                    .Select(b => b.BranchName)
                    .FirstOrDefaultAsync(ct)
                : null;

            var allocations = await _context.LogisticsTransporterPaymentAllocations
                .AsNoTracking()
                .Where(a => a.OrganizationId == access.OrganizationId && a.TransporterPaymentId == payment.Id)
                .OrderBy(a => a.Id)
                .Select(a => new TransporterPaymentAllocationDto
                {
                    Id = a.Id,
                    TransporterPaymentId = a.TransporterPaymentId,
                    TransporterBillId = a.TransporterBillId,
                    BillNumber = a.TransporterBill != null ? a.TransporterBill.SettlementNumber : string.Empty,
                    BillDate = a.TransporterBill != null ? a.TransporterBill.SettlementDate : DateTime.MinValue,
                    BillTotalPayable = a.TransporterBill != null ? a.TransporterBill.TotalPayable : 0m,
                    AllocatedAmount = a.AllocatedAmount,
                    AllocationDate = a.AllocationDate,
                    IsReversed = a.IsReversed,
                    Notes = a.Notes
                })
                .ToListAsync(ct);

            return MapTransporterPaymentDto(payment, transporterName, branchName, allocations);
        }

        public async Task<TransporterPaymentDto> CreateTransporterPaymentAsync(
            ClaimsPrincipal user,
            CreateTransporterPaymentDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, dto.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, dto.BranchId);

            bool transporterExists = await _context.LogisticsTransporters.AsNoTracking()
                .AnyAsync(t => t.OrganizationId == access.OrganizationId && t.Id == dto.TransporterId && !t.IsDeleted, ct);
            if (!transporterExists) throw new InvalidOperationException("Transporter not found in this organization.");

            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            if (!string.IsNullOrWhiteSpace(dto.TransactionReference))
            {
                var txRef = dto.TransactionReference.Trim();
                bool dup = await _context.LogisticsTransporterPayments.AsNoTracking()
                    .AnyAsync(p => p.OrganizationId == access.OrganizationId && !p.IsDeleted && p.Status != "REVERSED" && p.TransactionReference == txRef, ct);
                if (dup) throw new InvalidOperationException($"Duplicate transaction reference '{txRef}' has already been recorded.");
            }

            var now = DateTime.UtcNow;
            var voucherNumber = await GenerateUniqueNumberAsync(
                access.OrganizationId,
                "TPAY",
                "TPAY-",
                cand => _context.LogisticsTransporterPayments.AsNoTracking().AnyAsync(p => p.OrganizationId == access.OrganizationId && p.VoucherNumber == cand, ct),
                ct);

            var payment = new LogisticsTransporterPayment
            {
                OrganizationId = access.OrganizationId,
                VoucherNumber = voucherNumber,
                TransporterId = dto.TransporterId,
                BranchId = effectiveBranchId,
                PaymentDate = (dto.PaymentDate ?? now).Date,
                PaymentMethod = dto.PaymentMethod.Trim().ToUpperInvariant(),
                TransactionReference = dto.TransactionReference?.Trim(),
                BankName = dto.BankName?.Trim(),
                AmountPaid = Math.Round(dto.AmountPaid, 2, MidpointRounding.AwayFromZero),
                AllocatedAmount = 0m,
                UnallocatedAmount = Math.Round(dto.AmountPaid, 2, MidpointRounding.AwayFromZero),
                Status = "POSTED",
                Remarks = dto.Remarks?.Trim(),
                CreatedBy = access.Actor,
                UpdatedBy = access.Actor,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.LogisticsTransporterPayments.Add(payment);
            await _context.SaveChangesAsync(ct);

            if (dto.Allocations.Count > 0)
            {
                await ApplyTransporterPaymentAllocationsInternalAsync(access, payment, dto.Allocations, user, ct);
            }

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "TRANSPORTER_PAYMENT", payment.Id, payment.VoucherNumber,
                "CREATED", null, payment.Status, access.Actor, dto.Remarks,
                new { payment.AmountPaid, payment.AllocatedAmount }, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetTransporterPaymentByIdAsync(user, payment.Id, ct);
        }

        public async Task<TransporterPaymentDto> AllocateTransporterPaymentAsync(
            ClaimsPrincipal user,
            int id,
            AllocateTransporterPaymentDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var payment = await _context.LogisticsTransporterPayments
                .FirstOrDefaultAsync(p => p.OrganizationId == access.OrganizationId && p.Id == id && !p.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Transporter payment not found.");

            _accessResolver.EnsureBranchAccess(access, payment.BranchId, "transporter payment");
            if (payment.Status == "REVERSED")
                throw new InvalidOperationException("Reversed transporter payments cannot be allocated.");

            var prev = payment.Status;
            await ApplyTransporterPaymentAllocationsInternalAsync(access, payment, dto.Allocations, user, ct);

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "TRANSPORTER_PAYMENT", payment.Id, payment.VoucherNumber,
                "ALLOCATED", prev, payment.Status, access.Actor, null,
                new { payment.AllocatedAmount, payment.UnallocatedAmount }, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetTransporterPaymentByIdAsync(user, payment.Id, ct);
        }

        public async Task<TransporterPaymentDto> ReverseTransporterPaymentAsync(
            ClaimsPrincipal user,
            int id,
            BillingWorkflowActionDto action,
            CancellationToken ct = default)
        {
            var reason = action?.Reason ?? action?.Remarks;
            if (string.IsNullOrWhiteSpace(reason))
                throw new InvalidOperationException("Reversal reason is required.");

            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var payment = await _context.LogisticsTransporterPayments
                .FirstOrDefaultAsync(p => p.OrganizationId == access.OrganizationId && p.Id == id && !p.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Transporter payment not found.");

            _accessResolver.EnsureBranchAccess(access, payment.BranchId, "transporter payment");
            if (payment.Status == "REVERSED")
                throw new InvalidOperationException("Transporter payment is already reversed.");

            var now = DateTime.UtcNow;
            var activeAllocs = await _context.LogisticsTransporterPaymentAllocations
                .Where(a => a.OrganizationId == access.OrganizationId && a.TransporterPaymentId == payment.Id && !a.IsReversed)
                .ToListAsync(ct);

            var billIds = activeAllocs.Select(a => a.TransporterBillId).Distinct().ToList();
            foreach (var alloc in activeAllocs)
            {
                alloc.IsReversed = true;
                alloc.ReversedAt = now;
                alloc.ReversedBy = access.Actor;
                alloc.UpdatedBy = access.Actor;
                alloc.UpdatedAt = now;
            }

            if (billIds.Count > 0)
            {
                var bills = await _context.LogisticsTransporterSettlements
                    .Where(b => b.OrganizationId == access.OrganizationId && billIds.Contains(b.Id))
                    .ToListAsync(ct);

                foreach (var bill in bills)
                {
                    var revAmt = activeAllocs.Where(a => a.TransporterBillId == bill.Id).Sum(a => a.AllocatedAmount);
                    decimal effectiveTotal = GetEffectiveBillPayable(bill);
                    bill.PaidAmount = Math.Round(Math.Max(0m, bill.PaidAmount - revAmt), 2, MidpointRounding.AwayFromZero);
                    bill.OutstandingAmount = Math.Round(Math.Max(0m, effectiveTotal - bill.PaidAmount), 2, MidpointRounding.AwayFromZero);
                    if (bill.Status != "CANCELLED" && bill.Status != "VOID")
                    {
                        bill.Status = bill.PaidAmount > 0m ? "PARTIAL" : "POSTED";
                    }
                    bill.UpdatedBy = access.Actor;
                    bill.UpdatedAt = now;
                }
            }

            var prev = payment.Status;
            payment.AllocatedAmount = 0m;
            payment.UnallocatedAmount = 0m;
            payment.Status = "REVERSED";
            payment.ReversalReason = reason.Trim();
            payment.ReversedAt = now;
            payment.ReversedBy = access.Actor;
            payment.UpdatedBy = access.Actor;
            payment.UpdatedAt = now;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, "TRANSPORTER_PAYMENT", payment.Id, payment.VoucherNumber,
                "REVERSED", prev, "REVERSED", access.Actor, payment.ReversalReason, null, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetTransporterPaymentByIdAsync(user, payment.Id, ct);
        }

        private async Task ApplyTransporterPaymentAllocationsInternalAsync(
            Authorization.Logistics.LogisticsBillingAccessContext access,
            LogisticsTransporterPayment payment,
            List<TransporterPaymentAllocationLineDto> lines,
            ClaimsPrincipal user,
            CancellationToken ct)
        {
            if (lines == null || lines.Count == 0)
                throw new InvalidOperationException("At least one transporter bill allocation is required.");

            decimal totalReq = Math.Round(lines.Sum(l => l.AllocatedAmount), 2, MidpointRounding.AwayFromZero);
            if (totalReq <= 0m) throw new InvalidOperationException("Allocation amount must be positive.");
            if (totalReq > payment.UnallocatedAmount)
                throw new InvalidOperationException($"Allocation total ({totalReq:F2}) exceeds unallocated payment ({payment.UnallocatedAmount:F2}).");

            var billIds = lines.Select(l => l.TransporterBillId).Distinct().ToList();
            if (billIds.Count != lines.Count)
                throw new InvalidOperationException("Duplicate TransporterBillId found in allocation request.");

            var bills = await _context.LogisticsTransporterSettlements
                .Where(b => b.OrganizationId == access.OrganizationId && !b.IsDeleted && billIds.Contains(b.Id))
                .ToListAsync(ct);

            if (bills.Count != billIds.Count)
                throw new InvalidOperationException("One or more transporter bills were not found in this organization.");

            var now = DateTime.UtcNow;

            foreach (var line in lines)
            {
                var bill = bills.First(b => b.Id == line.TransporterBillId);
                _accessResolver.EnsureBranchAccess(access, bill.BranchId, $"transporter bill {bill.SettlementNumber}");

                if (bill.TransporterId != payment.TransporterId)
                    throw new InvalidOperationException($"Bill {bill.SettlementNumber} belongs to a different transporter.");

                if (!LogisticsBillingHelper.FinalizedBillStatuses.Contains(bill.Status))
                    throw new InvalidOperationException($"Transporter bill {bill.SettlementNumber} must be posted before payment allocation (status: {bill.Status}).");

                decimal effectiveTotal = GetEffectiveBillPayable(bill);
                decimal currentOutstanding = Math.Round(Math.Max(0m, effectiveTotal - bill.PaidAmount), 2, MidpointRounding.AwayFromZero);
                decimal allocAmt = Math.Round(line.AllocatedAmount, 2, MidpointRounding.AwayFromZero);

                if (allocAmt > currentOutstanding)
                    throw new InvalidOperationException($"Allocation ({allocAmt:F2}) exceeds bill {bill.SettlementNumber} outstanding ({currentOutstanding:F2}).");

                bill.TotalPayable = effectiveTotal;
                bill.PaidAmount = Math.Round(bill.PaidAmount + allocAmt, 2, MidpointRounding.AwayFromZero);
                bill.OutstandingAmount = Math.Round(Math.Max(0m, effectiveTotal - bill.PaidAmount), 2, MidpointRounding.AwayFromZero);
                bill.Status = bill.OutstandingAmount <= 0m ? "SETTLED" : "PARTIAL";
                bill.UpdatedBy = access.Actor;
                bill.UpdatedAt = now;

                _context.LogisticsTransporterPaymentAllocations.Add(new LogisticsTransporterPaymentAllocation
                {
                    OrganizationId = access.OrganizationId,
                    TransporterPaymentId = payment.Id,
                    TransporterBillId = bill.Id,
                    AllocatedAmount = allocAmt,
                    AllocationDate = now,
                    Notes = line.Notes?.Trim(),
                    CreatedBy = access.Actor,
                    UpdatedBy = access.Actor,
                    CreatedAt = now,
                    UpdatedAt = now
                });

                await _helper.LogBillingAuditAsync(
                    access.OrganizationId, "TRANSPORTER_BILL", bill.Id, bill.SettlementNumber,
                    "PAYMENT_ALLOCATED", null, bill.Status, access.Actor,
                    $"Paid {allocAmt:F2} via voucher {payment.VoucherNumber}",
                    new { payment.VoucherNumber, AllocatedAmount = allocAmt, bill.OutstandingAmount }, user, ct);
            }

            payment.AllocatedAmount = Math.Round(payment.AllocatedAmount + totalReq, 2, MidpointRounding.AwayFromZero);
            payment.UnallocatedAmount = Math.Round(Math.Max(0m, payment.AmountPaid - payment.AllocatedAmount), 2, MidpointRounding.AwayFromZero);
            payment.Status = payment.UnallocatedAmount <= 0m ? "ALLOCATED" : "PARTIALLY_ALLOCATED";
            payment.UpdatedBy = access.Actor;
            payment.UpdatedAt = now;
        }

        // ================= G. CREDIT & DEBIT NOTES =================

        public async Task<LogisticsBillingPagedResponseDto<BillingNoteDto>> GetNotesAsync(
            ClaimsPrincipal user,
            string noteType,
            LogisticsBillingQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var nType = NormalizeNoteType(noteType);

            var noteQuery = _context.LogisticsInvoiceAdjustments
                .AsNoTracking()
                .Where(a => a.OrganizationId == access.OrganizationId && !a.IsDeleted && a.AdjustmentType == nType);

            if (effectiveBranchId.HasValue)
            {
                var br = effectiveBranchId.Value;
                noteQuery = noteQuery.Where(a => a.BranchId == br || (a.BranchId == null && a.Invoice != null && a.Invoice.BranchId == br));
            }

            if (query.EffectiveFromUtc.HasValue)
                noteQuery = noteQuery.Where(a => a.AdjustmentDate >= query.EffectiveFromUtc.Value);

            if (query.EffectiveToExclusiveUtc.HasValue)
                noteQuery = noteQuery.Where(a => a.AdjustmentDate < query.EffectiveToExclusiveUtc.Value);

            if (query.CustomerId.HasValue)
            {
                var cid = query.CustomerId.Value;
                noteQuery = noteQuery.Where(a => a.CustomerId == cid || (a.Invoice != null && a.Invoice.CustomerId == cid));
            }

            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                var st = query.Status.Trim().ToUpperInvariant();
                noteQuery = noteQuery.Where(a => a.WorkflowStatus == st || a.ApprovalStatus == st);
            }

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                noteQuery = noteQuery.Where(a =>
                    a.AdjustmentNumber.ToLower().Contains(term) ||
                    (a.Reason != null && a.Reason.ToLower().Contains(term)) ||
                    (a.Invoice != null && a.Invoice.InvoiceNumber.ToLower().Contains(term)));
            }

            noteQuery = (query.SortBy ?? "notedate").Trim().ToLowerInvariant() switch
            {
                "notenumber" => query.IsDescending ? noteQuery.OrderByDescending(a => a.AdjustmentNumber).ThenByDescending(a => a.Id) : noteQuery.OrderBy(a => a.AdjustmentNumber).ThenBy(a => a.Id),
                "amount" or "totalamount" => query.IsDescending ? noteQuery.OrderByDescending(a => a.Amount).ThenByDescending(a => a.Id) : noteQuery.OrderBy(a => a.Amount).ThenBy(a => a.Id),
                _ => query.IsDescending ? noteQuery.OrderByDescending(a => a.AdjustmentDate).ThenByDescending(a => a.Id) : noteQuery.OrderBy(a => a.AdjustmentDate).ThenBy(a => a.Id)
            };

            int total = await noteQuery.CountAsync(ct);
            var rows = await noteQuery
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
            return BuildPagedResponse(data, query.Page, query.PageSize, total, $"{nType} notes retrieved successfully");
        }

        public async Task<BillingNoteDto> GetNoteByIdAsync(ClaimsPrincipal user, string noteType, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var nType = NormalizeNoteType(noteType);

            var row = await _context.LogisticsInvoiceAdjustments
                .AsNoTracking()
                .Where(a => a.OrganizationId == access.OrganizationId && a.Id == id && a.AdjustmentType == nType && !a.IsDeleted)
                .Select(a => new
                {
                    Note = a,
                    InvoiceNumber = a.Invoice != null ? a.Invoice.InvoiceNumber : string.Empty,
                    InvoiceBranchId = a.Invoice != null ? a.Invoice.BranchId : null,
                    CustomerName = a.Invoice != null && a.Invoice.Customer != null ? a.Invoice.Customer.CustomerName : string.Empty
                })
                .FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException($"{nType} not found.");

            _accessResolver.EnsureBranchAccess(access, row.Note.BranchId ?? row.InvoiceBranchId, nType.ToLowerInvariant());
            return MapNoteDto(row.Note, row.InvoiceNumber, row.CustomerName);
        }

        public async Task<BillingNoteDto> CreateNoteAsync(
            ClaimsPrincipal user,
            string noteType,
            CreateBillingNoteDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var nType = NormalizeNoteType(noteType);

            var invoice = await _context.LogisticsInvoices
                .FirstOrDefaultAsync(i => i.OrganizationId == access.OrganizationId && i.Id == dto.InvoiceId && !i.IsDeleted, ct)
                ?? throw new InvalidOperationException("Target invoice not found in this organization.");

            _accessResolver.EnsureBranchAccess(access, invoice.BranchId, "invoice");
            if (!LogisticsBillingHelper.FinalizedInvoiceStatuses.Contains(invoice.InvoiceStatus))
                throw new InvalidOperationException($"Credit/Debit notes can only be issued against posted invoices (status: {invoice.InvoiceStatus}).");

            var noteDate = (dto.NoteDate ?? DateTime.UtcNow).Date;
            var (taxRate, cgst, sgst, igst, taxAmt, totalAmt) = ComputeNoteGst(invoice, dto.SubTotal, dto.TaxRate);

            if (nType == "CREDIT_NOTE")
            {
                await ValidateCreditNoteAllowableAmountAsync(access.OrganizationId, invoice, totalAmt, excludeNoteId: null, ct);
            }

            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            string seqKey = nType == "CREDIT_NOTE" ? "CN" : "DN";
            string prefix = nType == "CREDIT_NOTE" ? "CN-" : "DN-";
            string noteNumber = await GenerateUniqueNumberAsync(
                access.OrganizationId,
                seqKey,
                prefix,
                cand => _context.LogisticsInvoiceAdjustments.AsNoTracking().AnyAsync(a => a.OrganizationId == access.OrganizationId && a.AdjustmentNumber == cand, ct),
                ct);

            var now = DateTime.UtcNow;
            var wfStatus = dto.SubmitImmediately ? "SUBMITTED" : "DRAFT";

            var note = new LogisticsInvoiceAdjustment
            {
                OrganizationId = access.OrganizationId,
                AdjustmentNumber = noteNumber,
                InvoiceId = invoice.Id,
                CustomerId = invoice.CustomerId,
                BranchId = invoice.BranchId,
                AdjustmentType = nType,
                AdjustmentDate = noteDate,
                SubTotal = Math.Round(dto.SubTotal, 2, MidpointRounding.AwayFromZero),
                TaxRate = taxRate,
                CgstAmount = cgst,
                SgstAmount = sgst,
                IgstAmount = igst,
                TaxAmount = taxAmt,
                Amount = totalAmt,
                ApprovalStatus = "PENDING", // Flips to APPROVED only when Posted so #1013 counts only posted notes
                WorkflowStatus = wfStatus,
                Reason = dto.Reason.Trim(),
                SubmittedAt = dto.SubmitImmediately ? now : null,
                SubmittedBy = dto.SubmitImmediately ? access.Actor : null,
                CreatedBy = access.Actor,
                UpdatedBy = access.Actor,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.LogisticsInvoiceAdjustments.Add(note);
            await _context.SaveChangesAsync(ct);

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, nType, note.Id, note.AdjustmentNumber,
                dto.SubmitImmediately ? "CREATED_AND_SUBMITTED" : "CREATED", null, wfStatus, access.Actor,
                dto.Reason, new { note.InvoiceId, note.Amount }, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetNoteByIdAsync(user, nType, note.Id, ct);
        }

        public async Task<BillingNoteDto> SubmitNoteAsync(ClaimsPrincipal user, string noteType, int id, BillingWorkflowActionDto? action, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var nType = NormalizeNoteType(noteType);

            var note = await _context.LogisticsInvoiceAdjustments
                .FirstOrDefaultAsync(a => a.OrganizationId == access.OrganizationId && a.Id == id && a.AdjustmentType == nType && !a.IsDeleted, ct)
                ?? throw new KeyNotFoundException($"{nType} not found.");

            _accessResolver.EnsureBranchAccess(access, note.BranchId, nType.ToLowerInvariant());
            if (note.WorkflowStatus != "DRAFT")
                throw new InvalidOperationException($"Only DRAFT {nType} notes can be submitted (status: {note.WorkflowStatus}).");

            note.WorkflowStatus = "SUBMITTED";
            note.ApprovalStatus = "PENDING";
            note.SubmittedAt = DateTime.UtcNow;
            note.SubmittedBy = access.Actor;
            note.UpdatedBy = access.Actor;
            note.UpdatedAt = DateTime.UtcNow;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, nType, note.Id, note.AdjustmentNumber,
                "SUBMITTED", "DRAFT", "SUBMITTED", access.Actor, action?.Remarks, null, user, ct);

            await _context.SaveChangesAsync(ct);
            return await GetNoteByIdAsync(user, nType, note.Id, ct);
        }

        public async Task<BillingNoteDto> ApproveNoteAsync(ClaimsPrincipal user, string noteType, int id, BillingWorkflowActionDto? action, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var nType = NormalizeNoteType(noteType);

            var note = await _context.LogisticsInvoiceAdjustments
                .FirstOrDefaultAsync(a => a.OrganizationId == access.OrganizationId && a.Id == id && a.AdjustmentType == nType && !a.IsDeleted, ct)
                ?? throw new KeyNotFoundException($"{nType} not found.");

            _accessResolver.EnsureBranchAccess(access, note.BranchId, nType.ToLowerInvariant());
            if (note.WorkflowStatus != "SUBMITTED")
                throw new InvalidOperationException($"Only SUBMITTED {nType} notes can be approved (status: {note.WorkflowStatus}).");

            note.WorkflowStatus = "APPROVED";
            note.ApprovalStatus = "APPROVED_UNPOSTED";
            note.ApprovedAt = DateTime.UtcNow;
            note.ApprovedBy = access.Actor;
            note.UpdatedBy = access.Actor;
            note.UpdatedAt = DateTime.UtcNow;

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, nType, note.Id, note.AdjustmentNumber,
                "APPROVED", "SUBMITTED", "APPROVED", access.Actor, action?.Remarks, null, user, ct);

            await _context.SaveChangesAsync(ct);
            return await GetNoteByIdAsync(user, nType, note.Id, ct);
        }

        public async Task<BillingNoteDto> PostNoteAsync(ClaimsPrincipal user, string noteType, int id, BillingWorkflowActionDto? action, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var nType = NormalizeNoteType(noteType);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var note = await _context.LogisticsInvoiceAdjustments
                .FirstOrDefaultAsync(a => a.OrganizationId == access.OrganizationId && a.Id == id && a.AdjustmentType == nType && !a.IsDeleted, ct)
                ?? throw new KeyNotFoundException($"{nType} not found.");

            _accessResolver.EnsureBranchAccess(access, note.BranchId, nType.ToLowerInvariant());
            if (note.WorkflowStatus != "APPROVED" && note.WorkflowStatus != "DRAFT")
                throw new InvalidOperationException($"Only APPROVED (or DRAFT) {nType} notes can be posted (status: {note.WorkflowStatus}).");

            var invoice = await _context.LogisticsInvoices
                .FirstOrDefaultAsync(i => i.OrganizationId == access.OrganizationId && i.Id == note.InvoiceId && !i.IsDeleted, ct)
                ?? throw new InvalidOperationException("Target invoice not found.");

            if (nType == "CREDIT_NOTE")
            {
                await ValidateCreditNoteAllowableAmountAsync(access.OrganizationId, invoice, note.Amount, excludeNoteId: note.Id, ct);
            }

            var prev = note.WorkflowStatus;
            var now = DateTime.UtcNow;
            note.WorkflowStatus = "POSTED";
            note.ApprovalStatus = "APPROVED"; // Activates adjustment in both #1011 & #1013
            if (!note.ApprovedAt.HasValue)
            {
                note.ApprovedAt = now;
                note.ApprovedBy = access.Actor;
            }
            note.PostedAt = now;
            note.PostedBy = access.Actor;
            note.UpdatedBy = access.Actor;
            note.UpdatedAt = now;

            await _context.SaveChangesAsync(ct);
            await _helper.RecalculateAndPersistInvoiceFinancialsAsync(access.OrganizationId, invoice, ct);

            await _helper.LogBillingAuditAsync(
                access.OrganizationId, nType, note.Id, note.AdjustmentNumber,
                "POSTED", prev, "POSTED", access.Actor, action?.Remarks, new { invoice.InvoiceNumber, note.Amount, invoice.OutstandingAmount }, user, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetNoteByIdAsync(user, nType, note.Id, ct);
        }

        // ================= PRIVATE PAYMENT / BILL / NOTE HELPERS =================

        private async Task ValidateCreditNoteAllowableAmountAsync(
            int organizationId,
            LogisticsInvoice invoice,
            decimal newCreditTotal,
            int? excludeNoteId,
            CancellationToken ct)
        {
            var existingAdjs = await _context.LogisticsInvoiceAdjustments.AsNoTracking()
                .Where(a => a.OrganizationId == organizationId &&
                            !a.IsDeleted &&
                            a.InvoiceId == invoice.Id &&
                            (excludeNoteId == null || a.Id != excludeNoteId.Value) &&
                            a.ApprovalStatus == "APPROVED")
                .ToListAsync(ct);

            decimal existingCredits = existingAdjs
                .Where(a => a.AdjustmentType == "CREDIT_NOTE" || a.AdjustmentType == "DISCOUNT" || a.AdjustmentType == "WRITE_OFF")
                .Sum(a => a.Amount);
            decimal existingDebits = existingAdjs
                .Where(a => a.AdjustmentType == "DEBIT_NOTE")
                .Sum(a => a.Amount);

            decimal maxAllowableCredit = Math.Round(Math.Max(0m, invoice.TotalAmount + existingDebits - existingCredits), 2, MidpointRounding.AwayFromZero);
            if (newCreditTotal > maxAllowableCredit)
            {
                throw new InvalidOperationException(
                    $"Credit note amount ({newCreditTotal:F2}) exceeds allowable invoice net balance ({maxAllowableCredit:F2}).");
            }
        }

        private static (decimal taxRate, decimal cgst, decimal sgst, decimal igst, decimal taxAmt, decimal totalAmt) ComputeNoteGst(
            LogisticsInvoice invoice,
            decimal subTotal,
            decimal? explicitRate)
        {
            decimal rate;
            if (explicitRate.HasValue)
            {
                rate = Math.Round(Math.Max(0m, explicitRate.Value), 4, MidpointRounding.AwayFromZero);
            }
            else if (invoice.TaxableAmount > 0m && invoice.TaxAmount > 0m)
            {
                rate = Math.Round(invoice.TaxAmount / invoice.TaxableAmount * 100m, 4, MidpointRounding.AwayFromZero);
            }
            else
            {
                rate = 0m;
            }

            decimal cgst = 0m, sgst = 0m, igst = 0m;
            if (invoice.GstSupplyType == "INTER_STATE")
            {
                igst = Math.Round(subTotal * rate / 100m, 2, MidpointRounding.AwayFromZero);
            }
            else
            {
                decimal half = Math.Round(rate / 2m, 4, MidpointRounding.AwayFromZero);
                cgst = Math.Round(subTotal * half / 100m, 2, MidpointRounding.AwayFromZero);
                sgst = Math.Round(subTotal * (rate - half) / 100m, 2, MidpointRounding.AwayFromZero);
            }

            decimal taxAmt = Math.Round(cgst + sgst + igst, 2, MidpointRounding.AwayFromZero);
            decimal total = Math.Round(subTotal + taxAmt, 2, MidpointRounding.AwayFromZero);
            return (rate, cgst, sgst, igst, taxAmt, total);
        }

        private async Task<string> GenerateUniqueNumberAsync(
            int organizationId,
            string seqKey,
            string prefix,
            Func<string, Task<bool>> existsFunc,
            CancellationToken ct)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                var cand = await _helper.GenerateNextNumberAsync(organizationId, seqKey, prefix, "YYYYMM", "YEARLY", ct);
                if (!await existsFunc(cand)) return cand;
            }
            return $"{prefix}{DateTime.UtcNow:yyyyMMddHHmmssfff}";
        }

        private static string NormalizeNoteType(string noteType)
        {
            var upper = noteType.Trim().ToUpperInvariant().Replace("-", "_");
            return upper switch
            {
                "CREDIT" or "CREDIT_NOTE" => "CREDIT_NOTE",
                "DEBIT" or "DEBIT_NOTE" => "DEBIT_NOTE",
                _ => throw new InvalidOperationException($"Invalid note type '{noteType}'.")
            };
        }

        private static decimal GetEffectiveBillPayable(TransporterSettlement b) =>
            b.TotalPayable > 0m
                ? b.TotalPayable
                : Math.Round(Math.Max(0m, b.FreightAmount + b.AdditionalCharges - b.DeductionAmount + b.TaxAmount), 2, MidpointRounding.AwayFromZero);

        private static CustomerPaymentDto MapCustomerPaymentDto(
            LogisticsCustomerPayment p,
            string customerName,
            string? branchName,
            List<CustomerPaymentAllocationDto> allocations) => new()
        {
            Id = p.Id,
            ReceiptNumber = p.ReceiptNumber,
            CustomerId = p.CustomerId,
            CustomerName = customerName,
            BranchId = p.BranchId,
            BranchName = branchName,
            PaymentDate = p.PaymentDate,
            PaymentMethod = p.PaymentMethod,
            TransactionReference = p.TransactionReference,
            BankName = p.BankName,
            AmountReceived = p.AmountReceived,
            AllocatedAmount = p.AllocatedAmount,
            UnallocatedAmount = p.UnallocatedAmount,
            Status = p.Status,
            Remarks = p.Remarks,
            ReversalReason = p.ReversalReason,
            ReversedAt = p.ReversedAt,
            ReversedBy = p.ReversedBy,
            Allocations = allocations
        };

        private static TransporterBillDto MapTransporterBillDto(
            TransporterSettlement b,
            string transporterName,
            string? vehicleNumber,
            string? driverName,
            string? tripNumber,
            string? branchName)
        {
            decimal totalPayable = GetEffectiveBillPayable(b);
            decimal outstanding = LogisticsBillingHelper.FinalizedBillStatuses.Contains(b.Status)
                ? Math.Round(Math.Max(0m, totalPayable - b.PaidAmount), 2, MidpointRounding.AwayFromZero)
                : 0m;

            return new TransporterBillDto
            {
                Id = b.Id,
                TransporterId = b.TransporterId,
                TransporterName = transporterName,
                VehicleId = b.VehicleId,
                VehicleNumber = vehicleNumber,
                DriverId = b.DriverProfileId,
                DriverName = driverName,
                TripId = b.TripId,
                TripNumber = tripNumber,
                ShipmentId = b.ShipmentId,
                BranchId = b.BranchId,
                BranchName = branchName,
                LRNumber = b.LRNumber,
                BillNumber = b.SettlementNumber,
                BillDate = b.SettlementDate,
                DueDate = b.DueDate,
                FreightAmount = b.FreightAmount,
                AdditionalCharges = b.AdditionalCharges,
                Deductions = b.DeductionAmount,
                TaxAmount = b.TaxAmount,
                TotalPayable = totalPayable,
                PaidAmount = b.PaidAmount,
                OutstandingAmount = outstanding,
                Status = b.Status,
                ApprovalStatus = b.ApprovalStatus,
                Notes = b.Notes,
                RejectionReason = b.RejectionReason,
                CancellationReason = b.CancellationReason,
                SubmittedAt = b.SubmittedAt,
                SubmittedBy = b.SubmittedBy,
                ApprovedAt = b.ApprovedAt,
                ApprovedBy = b.ApprovedBy,
                PostedAt = b.PostedAt,
                PostedBy = b.PostedBy,
                CancelledAt = b.CancelledAt,
                CancelledBy = b.CancelledBy
            };
        }

        private static TransporterPaymentDto MapTransporterPaymentDto(
            LogisticsTransporterPayment p,
            string transporterName,
            string? branchName,
            List<TransporterPaymentAllocationDto> allocations) => new()
        {
            Id = p.Id,
            VoucherNumber = p.VoucherNumber,
            TransporterId = p.TransporterId,
            TransporterName = transporterName,
            BranchId = p.BranchId,
            BranchName = branchName,
            PaymentDate = p.PaymentDate,
            PaymentMethod = p.PaymentMethod,
            TransactionReference = p.TransactionReference,
            BankName = p.BankName,
            AmountPaid = p.AmountPaid,
            AllocatedAmount = p.AllocatedAmount,
            UnallocatedAmount = p.UnallocatedAmount,
            Status = p.Status,
            Remarks = p.Remarks,
            ReversalReason = p.ReversalReason,
            ReversedAt = p.ReversedAt,
            ReversedBy = p.ReversedBy,
            Allocations = allocations
        };

        private static BillingNoteDto MapNoteDto(LogisticsInvoiceAdjustment a, string invoiceNumber, string customerName) => new()
        {
            Id = a.Id,
            NoteNumber = a.AdjustmentNumber,
            NoteType = a.AdjustmentType,
            InvoiceId = a.InvoiceId,
            InvoiceNumber = invoiceNumber,
            CustomerId = a.CustomerId ?? 0,
            CustomerName = customerName,
            BranchId = a.BranchId,
            NoteDate = a.AdjustmentDate,
            SubTotal = a.SubTotal > 0m ? a.SubTotal : a.Amount,
            TaxRate = a.TaxRate,
            CgstAmount = a.CgstAmount,
            SgstAmount = a.SgstAmount,
            IgstAmount = a.IgstAmount,
            TaxAmount = a.TaxAmount,
            TotalAmount = a.Amount,
            WorkflowStatus = a.WorkflowStatus,
            ApprovalStatus = a.ApprovalStatus,
            Reason = a.Reason,
            SubmittedAt = a.SubmittedAt,
            SubmittedBy = a.SubmittedBy,
            ApprovedAt = a.ApprovedAt,
            ApprovedBy = a.ApprovedBy,
            PostedAt = a.PostedAt,
            PostedBy = a.PostedBy
        };
    }
}
