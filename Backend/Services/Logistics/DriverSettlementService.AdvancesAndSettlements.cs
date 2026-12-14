using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Repositories.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public partial class DriverSettlementService
    {
        // ================= D. DRIVER ADVANCES & ADJUSTMENTS =================

        public async Task<ExpensePagedResponseDto<DriverAdvanceDto>> GetAdvancesAsync(
            ClaimsPrincipal user,
            LogisticsExpenseQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var q = _context.LogisticsDriverAdvances.AsNoTracking()
                .Where(a => a.OrganizationId == access.OrganizationId && !a.IsDeleted);

            if (effectiveBranchId.HasValue) q = q.Where(a => a.BranchId == effectiveBranchId.Value);
            if (query.TripId.HasValue) q = q.Where(a => a.TripId == query.TripId.Value);
            if (query.DriverId.HasValue) q = q.Where(a => a.DriverProfileId == query.DriverId.Value);
            if (query.VehicleId.HasValue) q = q.Where(a => a.VehicleId == query.VehicleId.Value);
            if (query.EffectiveFromUtc.HasValue) q = q.Where(a => a.AdvanceDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue) q = q.Where(a => a.AdvanceDate < query.EffectiveToExclusiveUtc.Value);

            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                var st = query.Status.Trim().ToUpperInvariant();
                q = q.Where(a => a.Status == st);
            }

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                q = q.Where(a =>
                    a.AdvanceNumber.ToLower().Contains(term) ||
                    (a.Purpose != null && a.Purpose.ToLower().Contains(term)) ||
                    (a.PaymentReference != null && a.PaymentReference.ToLower().Contains(term)));
            }

            q = (query.SortBy ?? "advancedate").Trim().ToLowerInvariant() switch
            {
                "advancenumber" => query.IsDescending ? q.OrderByDescending(a => a.AdvanceNumber) : q.OrderBy(a => a.AdvanceNumber),
                "requestedamount" => query.IsDescending ? q.OrderByDescending(a => a.RequestedAmount) : q.OrderBy(a => a.RequestedAmount),
                "issuedamount" => query.IsDescending ? q.OrderByDescending(a => a.IssuedAmount) : q.OrderBy(a => a.IssuedAmount),
                _ => query.IsDescending ? q.OrderByDescending(a => a.AdvanceDate).ThenByDescending(a => a.Id) : q.OrderBy(a => a.AdvanceDate).ThenBy(a => a.Id)
            };

            int total = await q.CountAsync(ct);
            var list = await q.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(ct);
            var dtos = await MapAdvanceDtosAsync(access.OrganizationId, list, ct);
            return BuildPagedResponse(dtos, query.Page, query.PageSize, total, "Driver advances retrieved successfully");
        }

        public async Task<DriverAdvanceDto> GetAdvanceByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var adv = await _context.LogisticsDriverAdvances.AsNoTracking()
                .FirstOrDefaultAsync(a => a.OrganizationId == access.OrganizationId && a.Id == id && !a.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Driver advance not found.");

            _accessResolver.EnsureBranchAccess(access, adv.BranchId, "driver advance");
            var mapped = await MapAdvanceDtosAsync(access.OrganizationId, new List<DriverAdvance> { adv }, ct);
            return mapped[0];
        }

        public Task<ExpensePagedResponseDto<DriverAdvanceDto>> GetAdvancesByDriverAsync(
            ClaimsPrincipal user, int driverId, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            query.DriverId = driverId;
            return GetAdvancesAsync(user, query, ct);
        }

        public Task<ExpensePagedResponseDto<DriverAdvanceDto>> GetAdvancesByTripAsync(
            ClaimsPrincipal user, int tripId, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            query.TripId = tripId;
            return GetAdvancesAsync(user, query, ct);
        }

        public async Task<DriverAdvanceDto> RequestAdvanceAsync(
            ClaimsPrincipal user, RequestDriverAdvanceDto dto, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, dto.BranchId, ct);

            int? targetBranchId = dto.BranchId;
            int? targetVehicleId = dto.VehicleId;
            if (dto.TripId.HasValue)
            {
                var trip = await _repository.GetTripAsync(access.OrganizationId, dto.TripId.Value, ct)
                    ?? throw new InvalidOperationException("Trip not found in this organization.");
                if (trip.TripStatus == "CANCELLED")
                    throw new InvalidOperationException("Cannot request advance for a cancelled trip.");
                targetBranchId ??= trip.BranchId;
                targetVehicleId ??= trip.VehicleId;
            }

            targetBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, targetBranchId);
            await _repository.ValidateTripDriverVehicleBranchAsync(
                access, dto.TripId, tripRequired: false, dto.DriverId, driverRequired: true, targetVehicleId, targetBranchId, ct);

            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var now = DateTime.UtcNow;
            var advNo = await _repository.GenerateUniqueNumberAsync(
                access.OrganizationId, "ADV", "ADV-",
                cand => _context.LogisticsDriverAdvances.AsNoTracking().AnyAsync(a => a.OrganizationId == access.OrganizationId && a.AdvanceNumber == cand, ct), ct);

            var currency = string.IsNullOrWhiteSpace(dto.CurrencyCode)
                ? await _repository.GetDefaultCurrencyAsync(access.OrganizationId, ct)
                : dto.CurrencyCode.Trim().ToUpperInvariant();

            var entity = new DriverAdvance
            {
                OrganizationId = access.OrganizationId,
                AdvanceNumber = advNo,
                BranchId = targetBranchId,
                TripId = dto.TripId,
                DriverProfileId = dto.DriverId,
                VehicleId = targetVehicleId,
                AdvanceDate = (dto.AdvanceDate ?? now).Date,
                RequestedAmount = Math.Round(dto.RequestedAmount, 2, MidpointRounding.AwayFromZero),
                ApprovedAmount = 0m,
                IssuedAmount = 0m,
                AdjustedAmount = 0m,
                CurrencyCode = currency,
                PaymentMode = NormalizePaymentMode(dto.PaymentMode ?? "CASH"),
                Purpose = dto.Purpose?.Trim(),
                Remarks = dto.Remarks?.Trim(),
                Status = "REQUESTED",
                RequestedBy = access.Actor,
                CreatedBy = access.Actor,
                UpdatedBy = access.Actor,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.LogisticsDriverAdvances.Add(entity);
            await _context.SaveChangesAsync(ct);

            await _auditLogService.LogCreateAsync("LogisticsExpenses", nameof(DriverAdvance), entity.Id.ToString(),
                $"Requested driver advance {entity.AdvanceNumber} ({entity.RequestedAmount:F2})", new { entity.AdvanceNumber, entity.RequestedAmount }, user: user);

            if (tx != null) await tx.CommitAsync(ct);
            return await GetAdvanceByIdAsync(user, entity.Id, ct);
        }

        public async Task<DriverAdvanceDto> UpdateAdvanceAsync(
            ClaimsPrincipal user, int id, UpdateDriverAdvanceDto dto, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, dto.BranchId, ct);

            var adv = await _context.LogisticsDriverAdvances
                .FirstOrDefaultAsync(a => a.OrganizationId == access.OrganizationId && a.Id == id && !a.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Driver advance not found.");

            _accessResolver.EnsureBranchAccess(access, adv.BranchId, "driver advance");
            if (adv.Status != "REQUESTED")
                throw new LogisticsExpenseConflictException($"Only REQUESTED advances can be modified (current status: {adv.Status}).");

            int? targetBranch = _accessResolver.ValidateAndGetEffectiveBranchId(access, dto.BranchId ?? adv.BranchId);
            await _repository.ValidateTripDriverVehicleBranchAsync(
                access, dto.TripId, tripRequired: false, dto.DriverId, driverRequired: true, dto.VehicleId, targetBranch, ct);

            adv.TripId = dto.TripId;
            adv.DriverProfileId = dto.DriverId;
            adv.VehicleId = dto.VehicleId;
            adv.BranchId = targetBranch;
            adv.AdvanceDate = (dto.AdvanceDate ?? adv.AdvanceDate).Date;
            adv.RequestedAmount = Math.Round(dto.RequestedAmount, 2, MidpointRounding.AwayFromZero);
            if (!string.IsNullOrWhiteSpace(dto.PaymentMode)) adv.PaymentMode = NormalizePaymentMode(dto.PaymentMode);
            if (!string.IsNullOrWhiteSpace(dto.CurrencyCode)) adv.CurrencyCode = dto.CurrencyCode.Trim().ToUpperInvariant();
            adv.Purpose = dto.Purpose?.Trim();
            adv.Remarks = dto.Remarks?.Trim();
            adv.UpdatedBy = access.Actor;
            adv.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync(ct);
            return await GetAdvanceByIdAsync(user, adv.Id, ct);
        }

        public async Task<DriverAdvanceDto> ApproveAdvanceAsync(
            ClaimsPrincipal user, int id, ApproveDriverAdvanceDto? dto, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var adv = await _context.LogisticsDriverAdvances
                .FirstOrDefaultAsync(a => a.OrganizationId == access.OrganizationId && a.Id == id && !a.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Driver advance not found.");

            _accessResolver.EnsureBranchAccess(access, adv.BranchId, "driver advance");
            if (adv.Status != "REQUESTED")
                throw new LogisticsExpenseConflictException($"Only REQUESTED advances can be approved (current status: {adv.Status}).");

            decimal approvedAmt = Math.Round(dto?.ApprovedAmount ?? adv.RequestedAmount, 2, MidpointRounding.AwayFromZero);
            if (approvedAmt <= 0m || approvedAmt > adv.RequestedAmount)
                throw new InvalidOperationException("ApprovedAmount must be positive and cannot exceed RequestedAmount.");

            // Approval and issuance are strictly separate operations
            adv.ApprovedAmount = approvedAmt;
            adv.IssuedAmount = 0m;
            adv.Status = "APPROVED";
            adv.ApprovedBy = access.Actor;
            adv.ApprovedAt = DateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(dto?.Remarks)) adv.Remarks = dto.Remarks.Trim();
            adv.UpdatedBy = access.Actor;
            adv.UpdatedAt = DateTime.UtcNow;

            await _auditLogService.LogActionAsync("APPROVE", "LogisticsExpenses", nameof(DriverAdvance), adv.Id.ToString(),
                $"Approved advance {adv.AdvanceNumber} for {approvedAmt:F2} (awaiting disbursement)", user: user);

            await _context.SaveChangesAsync(ct);
            return await GetAdvanceByIdAsync(user, adv.Id, ct);
        }

        public async Task<DriverAdvanceDto> RejectAdvanceAsync(
            ClaimsPrincipal user, int id, ExpenseWorkflowActionDto action, CancellationToken ct = default)
        {
            var reason = action?.Reason ?? action?.Comments ?? action?.Remarks;
            if (string.IsNullOrWhiteSpace(reason))
                throw new InvalidOperationException("Rejection reason is required.");

            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var adv = await _context.LogisticsDriverAdvances
                .FirstOrDefaultAsync(a => a.OrganizationId == access.OrganizationId && a.Id == id && !a.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Driver advance not found.");

            _accessResolver.EnsureBranchAccess(access, adv.BranchId, "driver advance");
            if (adv.Status != "REQUESTED" && adv.Status != "APPROVED")
                throw new LogisticsExpenseConflictException($"Only REQUESTED or unissued APPROVED advances can be rejected (status: {adv.Status}).");

            adv.Status = "REJECTED";
            adv.ApprovedAmount = 0m;
            adv.RejectedBy = access.Actor;
            adv.RejectedAt = DateTime.UtcNow;
            adv.RejectionReason = reason.Trim();
            adv.UpdatedBy = access.Actor;
            adv.UpdatedAt = DateTime.UtcNow;

            await _auditLogService.LogActionAsync("REJECT", "LogisticsExpenses", nameof(DriverAdvance), adv.Id.ToString(),
                $"Rejected advance {adv.AdvanceNumber}: {adv.RejectionReason}", user: user);

            await _context.SaveChangesAsync(ct);
            return await GetAdvanceByIdAsync(user, adv.Id, ct);
        }

        public async Task<DriverAdvanceDto> IssueAdvanceAsync(
            ClaimsPrincipal user, int id, IssueDriverAdvanceDto dto, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var adv = await _context.LogisticsDriverAdvances
                .FirstOrDefaultAsync(a => a.OrganizationId == access.OrganizationId && a.Id == id && !a.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Driver advance not found.");

            _accessResolver.EnsureBranchAccess(access, adv.BranchId, "driver advance");
            if (adv.Status != "APPROVED")
                throw new LogisticsExpenseConflictException($"Only APPROVED advances can be issued (current status: {adv.Status}).");

            decimal issueAmt = Math.Round(dto.IssuedAmount ?? adv.ApprovedAmount, 2, MidpointRounding.AwayFromZero);
            if (issueAmt <= 0m || issueAmt > adv.ApprovedAmount)
                throw new InvalidOperationException($"IssuedAmount must be positive and cannot exceed ApprovedAmount ({adv.ApprovedAmount:F2}).");

            if (!string.IsNullOrWhiteSpace(dto.PaymentReference))
            {
                var pRef = dto.PaymentReference.Trim();
                bool dupRef = await _context.LogisticsDriverAdvances.AsNoTracking()
                    .AnyAsync(a => a.OrganizationId == access.OrganizationId && a.Id != id && !a.IsDeleted && a.Status != "CANCELLED" && a.PaymentReference == pRef, ct);
                if (dupRef) throw new LogisticsExpenseConflictException($"Duplicate advance payment reference '{pRef}'.");
            }

            adv.IssuedAmount = issueAmt;
            adv.PaymentMode = NormalizePaymentMode(dto.PaymentMode);
            adv.PaymentReference = dto.PaymentReference?.Trim();
            adv.SupportingDocumentId = dto.SupportingDocumentId ?? adv.SupportingDocumentId;
            if (!string.IsNullOrWhiteSpace(dto.Remarks)) adv.Remarks = dto.Remarks.Trim();
            adv.Status = "ISSUED";
            adv.IssuedBy = access.Actor;
            adv.IssuedAt = DateTime.UtcNow;
            adv.UpdatedBy = access.Actor;
            adv.UpdatedAt = DateTime.UtcNow;

            await _auditLogService.LogActionAsync("ISSUE", "LogisticsExpenses", nameof(DriverAdvance), adv.Id.ToString(),
                $"Issued advance {adv.AdvanceNumber} ({adv.IssuedAmount:F2})", user: user);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetAdvanceByIdAsync(user, adv.Id, ct);
        }

        public async Task<DriverAdvanceBalanceDto> GetDriverAdvanceBalanceAsync(ClaimsPrincipal user, int driverId, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            bool driverExists = await _context.LogisticsDriverProfiles.AsNoTracking()
                .AnyAsync(d => d.OrganizationId == access.OrganizationId && d.Id == driverId && !d.IsDeleted, ct);
            if (!driverExists) throw new KeyNotFoundException("Driver not found in this organization.");

            var driverMap = await _repository.GetDriverNameMapAsync(access.OrganizationId, ct);
            var q = _context.LogisticsDriverAdvances.AsNoTracking()
                .Where(a => a.OrganizationId == access.OrganizationId && !a.IsDeleted && a.DriverProfileId == driverId && a.Status != "REJECTED" && a.Status != "CANCELLED");

            if (access.RestrictedBranchId.HasValue)
                q = q.Where(a => a.BranchId == access.RestrictedBranchId.Value);

            var advances = await q.ToListAsync(ct);

            decimal totalReq = Math.Round(advances.Sum(a => a.RequestedAmount), 2);
            decimal totalApp = Math.Round(advances.Sum(a => a.ApprovedAmount), 2);
            decimal totalIss = Math.Round(advances.Sum(a => a.IssuedAmount), 2);
            decimal totalAdj = Math.Round(advances.Sum(a => a.AdjustedAmount), 2);

            return new DriverAdvanceBalanceDto
            {
                DriverId = driverId,
                DriverName = driverMap.TryGetValue(driverId, out var drv) ? drv.Name : $"Driver #{driverId}",
                TotalRequested = totalReq,
                TotalApproved = totalApp,
                TotalIssuedAdvances = totalIss,
                TotalAdvanceAdjustments = totalAdj,
                AvailableAdvanceBalance = Math.Round(Math.Max(0m, totalIss - totalAdj), 2),
                ActiveAdvancesCount = advances.Count(a => a.IssuedAmount > a.AdjustedAmount)
            };
        }

        public async Task<List<DriverAdvanceDto>> GetAdvanceHistoryByDriverAsync(ClaimsPrincipal user, int driverId, CancellationToken ct = default)
        {
            var paged = await GetAdvancesByDriverAsync(user, driverId, new LogisticsExpenseQueryDto { Page = 1, PageSize = LogisticsExpenseQueryDto.MaxPageSize }, ct);
            return paged.Data;
        }

        public async Task<ExpensePagedResponseDto<AdvanceAdjustmentDto>> GetAdvanceAdjustmentsAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, int? advanceId = null, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var q = _context.LogisticsAdvanceAdjustments.AsNoTracking()
                .Where(a => a.OrganizationId == access.OrganizationId);

            if (advanceId.HasValue) q = q.Where(a => a.DriverAdvanceId == advanceId.Value);
            if (effectiveBranchId.HasValue)
            {
                var br = effectiveBranchId.Value;
                q = q.Where(a => a.DriverAdvance != null && a.DriverAdvance.BranchId == br);
            }
            if (query.DriverId.HasValue)
            {
                var drv = query.DriverId.Value;
                q = q.Where(a => a.DriverAdvance != null && a.DriverAdvance.DriverProfileId == drv);
            }
            if (query.EffectiveFromUtc.HasValue) q = q.Where(a => a.AdjustmentDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue) q = q.Where(a => a.AdjustmentDate < query.EffectiveToExclusiveUtc.Value);

            int total = await q.CountAsync(ct);
            var list = await q
                .OrderByDescending(a => a.AdjustmentDate).ThenByDescending(a => a.Id)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(a => new AdvanceAdjustmentDto
                {
                    Id = a.Id,
                    DriverAdvanceId = a.DriverAdvanceId,
                    AdvanceNumber = a.DriverAdvance != null ? a.DriverAdvance.AdvanceNumber : string.Empty,
                    TripExpenseId = a.TripExpenseId,
                    ExpenseNumber = a.TripExpense != null ? a.TripExpense.ExpenseCode : null,
                    SettlementId = a.SettlementId,
                    AdjustmentType = a.AdjustmentType,
                    AdjustmentAmount = a.AdjustmentAmount,
                    AdjustmentDate = a.AdjustmentDate,
                    IsReversed = a.IsReversed,
                    ReversedAt = a.ReversedAt,
                    ReversedBy = a.ReversedBy,
                    ReversalReason = a.ReversalReason,
                    Remarks = a.Remarks,
                    CreatedBy = a.CreatedBy
                })
                .ToListAsync(ct);

            return BuildPagedResponse(list, query.Page, query.PageSize, total, "Advance adjustments retrieved successfully");
        }

        public async Task<AdvanceAdjustmentDto> CreateAdvanceAdjustmentAsync(
            ClaimsPrincipal user, CreateAdvanceAdjustmentDto dto, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var adv = await _context.LogisticsDriverAdvances
                .FirstOrDefaultAsync(a => a.OrganizationId == access.OrganizationId && a.Id == dto.DriverAdvanceId && !a.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Driver advance not found.");

            _accessResolver.EnsureBranchAccess(access, adv.BranchId, "driver advance");

            if (adv.Status != "ISSUED" && adv.Status != "PARTIALLY_ADJUSTED")
                throw new LogisticsExpenseConflictException($"Advance {adv.AdvanceNumber} is not available for adjustment (status: {adv.Status}).");

            var exp = await _context.LogisticsTripExpenses
                .FirstOrDefaultAsync(e => e.OrganizationId == access.OrganizationId && e.Id == dto.TripExpenseId && !e.IsDeleted && !e.IsVoid, ct)
                ?? throw new KeyNotFoundException("Trip expense not found.");

            _accessResolver.EnsureBranchAccess(access, exp.BranchId, "trip expense");

            if (exp.ApprovalStatus != "APPROVED")
                throw new LogisticsExpenseConflictException("Only APPROVED trip expenses can be adjusted against driver advances.");

            if (exp.PaidBy != "DRIVER")
                throw new InvalidOperationException("Only DRIVER-paid expenses can be adjusted against driver advances.");

            if (exp.DriverProfileId != adv.DriverProfileId)
                throw new InvalidOperationException("Trip expense and driver advance must belong to the same driver.");

            if (exp.ActiveSettlementId.HasValue || adv.ActiveSettlementId.HasValue)
                throw new LogisticsExpenseConflictException("Cannot adjust an expense or advance already locked in an active settlement.");

            bool alreadyAdjusted = await _context.LogisticsAdvanceAdjustments.AsNoTracking()
                .AnyAsync(a => a.OrganizationId == access.OrganizationId && a.TripExpenseId == exp.Id && !a.IsReversed, ct);
            if (alreadyAdjusted)
                throw new LogisticsExpenseConflictException($"Expense {exp.ExpenseCode} has already been adjusted against an advance.");

            decimal available = Math.Round(Math.Max(0m, adv.IssuedAmount - adv.AdjustedAmount), 2);
            decimal adjAmount = Math.Round(dto.AdjustmentAmount ?? Math.Min(available, exp.Amount), 2, MidpointRounding.AwayFromZero);

            if (adjAmount <= 0m)
                throw new InvalidOperationException("Adjustment amount must be greater than zero.");

            if (adjAmount > available)
                throw new InvalidOperationException($"Adjustment ({adjAmount:F2}) exceeds available advance balance ({available:F2}).");

            if (adjAmount > exp.Amount)
                throw new InvalidOperationException($"Adjustment ({adjAmount:F2}) exceeds expense total ({exp.Amount:F2}).");

            var now = DateTime.UtcNow;
            var adj = new AdvanceAdjustment
            {
                OrganizationId = access.OrganizationId,
                DriverAdvanceId = adv.Id,
                TripExpenseId = exp.Id,
                AdjustmentType = "EXPENSE_ADJUSTMENT",
                AdjustmentAmount = adjAmount,
                AdjustmentDate = now,
                Remarks = dto.Remarks?.Trim(),
                CreatedBy = access.Actor,
                UpdatedBy = access.Actor,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.LogisticsAdvanceAdjustments.Add(adj);

            adv.AdjustedAmount = Math.Round(adv.AdjustedAmount + adjAmount, 2, MidpointRounding.AwayFromZero);
            adv.Status = adv.AdjustedAmount >= adv.IssuedAmount ? "FULLY_ADJUSTED" : "PARTIALLY_ADJUSTED";
            adv.UpdatedBy = access.Actor;
            adv.UpdatedAt = now;

            await _auditLogService.LogActionAsync("ADVANCE_ADJUSTED", "LogisticsExpenses", nameof(DriverAdvance), adv.Id.ToString(),
                $"Adjusted {adjAmount:F2} from {adv.AdvanceNumber} against {exp.ExpenseCode}", user: user);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return new AdvanceAdjustmentDto
            {
                Id = adj.Id,
                DriverAdvanceId = adv.Id,
                AdvanceNumber = adv.AdvanceNumber,
                TripExpenseId = exp.Id,
                ExpenseNumber = exp.ExpenseCode,
                AdjustmentType = adj.AdjustmentType,
                AdjustmentAmount = adj.AdjustmentAmount,
                AdjustmentDate = adj.AdjustmentDate,
                IsReversed = false,
                Remarks = adj.Remarks,
                CreatedBy = adj.CreatedBy
            };
        }

        public async Task<AdvanceAdjustmentDto> ReverseAdvanceAdjustmentAsync(
            ClaimsPrincipal user, int adjustmentId, ExpenseWorkflowActionDto action, CancellationToken ct = default)
        {
            var reason = action?.Reason ?? action?.Comments ?? action?.Remarks;
            if (string.IsNullOrWhiteSpace(reason))
                throw new InvalidOperationException("Reversal reason is required.");

            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var adj = await _context.LogisticsAdvanceAdjustments
                .Include(a => a.DriverAdvance)
                .FirstOrDefaultAsync(a => a.OrganizationId == access.OrganizationId && a.Id == adjustmentId, ct)
                ?? throw new KeyNotFoundException("Advance adjustment not found.");

            var adv = adj.DriverAdvance ?? throw new KeyNotFoundException("Linked driver advance not found.");
            _accessResolver.EnsureBranchAccess(access, adv.BranchId, "driver advance adjustment");

            if (adj.IsReversed)
                throw new LogisticsExpenseConflictException("Advance adjustment is already reversed.");

            if (adv.ActiveSettlementId.HasValue || adj.SettlementId.HasValue)
                throw new LogisticsExpenseConflictException("Cannot reverse an adjustment already included in a settlement.");

            var now = DateTime.UtcNow;
            adj.IsReversed = true;
            adj.ReversedAt = now;
            adj.ReversedBy = access.Actor;
            adj.ReversalReason = reason.Trim();
            adj.UpdatedBy = access.Actor;
            adj.UpdatedAt = now;

            adv.AdjustedAmount = Math.Round(Math.Max(0m, adv.AdjustedAmount - adj.AdjustmentAmount), 2, MidpointRounding.AwayFromZero);
            adv.Status = adv.AdjustedAmount <= 0m ? "ISSUED" : (adv.AdjustedAmount >= adv.IssuedAmount ? "FULLY_ADJUSTED" : "PARTIALLY_ADJUSTED");
            adv.UpdatedBy = access.Actor;
            adv.UpdatedAt = now;

            await _auditLogService.LogActionAsync("REVERSE_ADJUSTMENT", "LogisticsExpenses", nameof(AdvanceAdjustment), adj.Id.ToString(),
                $"Reversed adjustment #{adj.Id} on {adv.AdvanceNumber}: {adj.ReversalReason}", user: user);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return new AdvanceAdjustmentDto
            {
                Id = adj.Id,
                DriverAdvanceId = adv.Id,
                AdvanceNumber = adv.AdvanceNumber,
                TripExpenseId = adj.TripExpenseId,
                AdjustmentType = adj.AdjustmentType,
                AdjustmentAmount = adj.AdjustmentAmount,
                AdjustmentDate = adj.AdjustmentDate,
                IsReversed = adj.IsReversed,
                ReversedAt = adj.ReversedAt,
                ReversedBy = adj.ReversedBy,
                ReversalReason = adj.ReversalReason,
                Remarks = adj.Remarks,
                CreatedBy = adj.CreatedBy
            };
        }

        // ================= E. DRIVER SETTLEMENTS =================

        public async Task<ExpensePagedResponseDto<DriverSettlementDto>> GetSettlementsAsync(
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
            if (query.EffectiveFromUtc.HasValue) q = q.Where(s => s.SettlementDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue) q = q.Where(s => s.SettlementDate < query.EffectiveToExclusiveUtc.Value);

            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                var st = query.Status.Trim().ToUpperInvariant();
                q = q.Where(s => s.SettlementStatus == st || s.PaymentStatus == st);
            }

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                q = q.Where(s => s.SettlementNumber.ToLower().Contains(term) || (s.Remarks != null && s.Remarks.ToLower().Contains(term)));
            }

            q = (query.SortBy ?? "settlementdate").Trim().ToLowerInvariant() switch
            {
                "settlementnumber" => query.IsDescending ? q.OrderByDescending(s => s.SettlementNumber) : q.OrderBy(s => s.SettlementNumber),
                "netpayable" => query.IsDescending ? q.OrderByDescending(s => s.NetPayable) : q.OrderBy(s => s.NetPayable),
                "netrecoverable" => query.IsDescending ? q.OrderByDescending(s => s.NetRecoverable) : q.OrderBy(s => s.NetRecoverable),
                _ => query.IsDescending ? q.OrderByDescending(s => s.SettlementDate).ThenByDescending(s => s.Id) : q.OrderBy(s => s.SettlementDate).ThenBy(s => s.Id)
            };

            int total = await q.CountAsync(ct);
            var list = await q
                .Include(s => s.Details)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .ToListAsync(ct);

            var dtos = await MapSettlementDtosAsync(access.OrganizationId, list, ct);
            return BuildPagedResponse(dtos, query.Page, query.PageSize, total, "Driver settlements retrieved successfully");
        }

        public async Task<DriverSettlementDto> GetSettlementByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var set = await _context.LogisticsDriverSettlements.AsNoTracking()
                .Include(s => s.Details)
                .FirstOrDefaultAsync(s => s.OrganizationId == access.OrganizationId && s.Id == id && !s.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Driver settlement not found.");

            _accessResolver.EnsureBranchAccess(access, set.BranchId, "driver settlement");
            var mapped = await MapSettlementDtosAsync(access.OrganizationId, new List<DriverSettlement> { set }, ct);
            return mapped[0];
        }

        public Task<ExpensePagedResponseDto<DriverSettlementDto>> GetSettlementsByDriverAsync(
            ClaimsPrincipal user, int driverId, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            query.DriverId = driverId;
            return GetSettlementsAsync(user, query, ct);
        }

        public Task<ExpensePagedResponseDto<DriverSettlementDto>> GetSettlementsByTripAsync(
            ClaimsPrincipal user, int tripId, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            query.TripId = tripId;
            return GetSettlementsAsync(user, query, ct);
        }

        public async Task<SettlementBreakdownDto> PreviewSettlementAsync(
            ClaimsPrincipal user, GenerateSettlementRequestDto dto, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, dto.BranchId, ct);
            var effectiveBranchId = await ResolveAndValidateSettlementInputsAsync(access, dto, ct);

            var calc = await ComputeSettlementComponentsAsync(access.OrganizationId, effectiveBranchId, dto, ct);
            var currency = await _repository.GetDefaultCurrencyAsync(access.OrganizationId, ct);

            var previewEntity = new DriverSettlement
            {
                Id = 0,
                OrganizationId = access.OrganizationId,
                SettlementNumber = "PREVIEW",
                BranchId = effectiveBranchId,
                TripId = dto.TripId,
                DriverProfileId = dto.DriverId,
                VehicleId = dto.VehicleId,
                SettlementDate = (dto.SettlementDate ?? DateTime.UtcNow).Date,
                PeriodFrom = dto.PeriodFrom?.Date,
                PeriodTo = dto.PeriodTo?.Date,
                TotalApprovedExpenses = calc.DriverPaidTotal,
                CompanyPaidExpenses = calc.CompanyPaidTotal,
                TotalAdvancesIssued = calc.AdvancesIssuedTotal,
                TotalAdvanceAdjustments = calc.AdjustmentsTotal,
                OtherRecoveries = Math.Round(dto.OtherRecoveries, 2, MidpointRounding.AwayFromZero),
                AdditionalPayables = Math.Round(dto.AdditionalPayables, 2, MidpointRounding.AwayFromZero),
                NetPayable = calc.NetPayable,
                NetRecoverable = calc.NetRecoverable,
                OutstandingPayable = calc.NetPayable,
                OutstandingRecoverable = calc.NetRecoverable,
                CurrencyCode = currency,
                SettlementStatus = "PREVIEW",
                PaymentStatus = ResolveSettlementPaymentStatus(calc.NetPayable, calc.NetRecoverable, 0m, 0m),
                Remarks = dto.Remarks?.Trim()
            };

            var details = BuildSettlementDetailsList(access.OrganizationId, 0, currency, access.Actor, DateTime.UtcNow, calc, dto.OtherRecoveries, dto.AdditionalPayables);
            previewEntity.Details = details;

            var summaryDto = (await MapSettlementDtosAsync(access.OrganizationId, new List<DriverSettlement> { previewEntity }, ct))[0];

            return new SettlementBreakdownDto
            {
                Summary = summaryDto,
                DriverPaidExpenses = await MapExpenseDtosAsync(access.OrganizationId, calc.DriverPaidExpenses, ct),
                CompanyPaidExpenses = await MapExpenseDtosAsync(access.OrganizationId, calc.CompanyPaidExpenses, ct),
                AdvancesIncluded = await MapAdvanceDtosAsync(access.OrganizationId, calc.Advances, ct),
                AdvanceAdjustmentsIncluded = await MapAdjustmentDtosAsync(access.OrganizationId, calc.Adjustments, ct),
                Payments = new List<SettlementPaymentDto>()
            };
        }

        public async Task<DriverSettlementDto> GenerateSettlementAsync(
            ClaimsPrincipal user, GenerateSettlementRequestDto dto, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, dto.BranchId, ct);
            var effectiveBranchId = await ResolveAndValidateSettlementInputsAsync(access, dto, ct);

            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            // Prevent duplicate active settlement on same Trip inside transaction
            if (dto.TripId.HasValue)
            {
                bool duplicateTripSettlement = await _context.LogisticsDriverSettlements.AsNoTracking()
                    .AnyAsync(s => s.OrganizationId == access.OrganizationId &&
                                   !s.IsDeleted &&
                                   s.DriverProfileId == dto.DriverId &&
                                   s.TripId == dto.TripId.Value &&
                                   s.SettlementStatus != "REJECTED" &&
                                   s.SettlementStatus != "CANCELLED", ct);
                if (duplicateTripSettlement)
                    throw new LogisticsExpenseConflictException($"An active settlement already exists for Driver #{dto.DriverId} on Trip #{dto.TripId.Value}.");
            }

            var calc = await ComputeSettlementComponentsAsync(access.OrganizationId, effectiveBranchId, dto, ct);

            if (calc.DriverPaidExpenses.Count == 0 && calc.CompanyPaidExpenses.Count == 0 && calc.Advances.Count == 0 &&
                dto.AdditionalPayables <= 0m && dto.OtherRecoveries <= 0m)
            {
                throw new InvalidOperationException("No eligible unsettled approved expenses or issued advances found for settlement generation.");
            }

            var now = DateTime.UtcNow;
            var settlementNo = await _repository.GenerateUniqueNumberAsync(
                access.OrganizationId, "DRVSET", "DSET-",
                cand => _context.LogisticsDriverSettlements.AsNoTracking().AnyAsync(s => s.OrganizationId == access.OrganizationId && s.SettlementNumber == cand, ct), ct);

            var currency = await _repository.GetDefaultCurrencyAsync(access.OrganizationId, ct);
            var initialStatus = dto.SubmitImmediately ? "SUBMITTED" : "DRAFT";

            var settlement = new DriverSettlement
            {
                OrganizationId = access.OrganizationId,
                SettlementNumber = settlementNo,
                BranchId = effectiveBranchId,
                TripId = dto.TripId,
                DriverProfileId = dto.DriverId,
                VehicleId = dto.VehicleId,
                SettlementDate = (dto.SettlementDate ?? now).Date,
                PeriodFrom = dto.PeriodFrom?.Date,
                PeriodTo = dto.PeriodTo?.Date,
                TotalApprovedExpenses = calc.DriverPaidTotal,
                CompanyPaidExpenses = calc.CompanyPaidTotal,
                TotalAdvancesIssued = calc.AdvancesIssuedTotal,
                TotalAdvanceAdjustments = calc.AdjustmentsTotal,
                OtherRecoveries = Math.Round(dto.OtherRecoveries, 2, MidpointRounding.AwayFromZero),
                AdditionalPayables = Math.Round(dto.AdditionalPayables, 2, MidpointRounding.AwayFromZero),
                NetPayable = calc.NetPayable,
                NetRecoverable = calc.NetRecoverable,
                PaidAmount = 0m,
                RecoveredAmount = 0m,
                OutstandingPayable = calc.NetPayable,
                OutstandingRecoverable = calc.NetRecoverable,
                CurrencyCode = currency,
                SettlementStatus = initialStatus,
                PaymentStatus = ResolveSettlementPaymentStatus(calc.NetPayable, calc.NetRecoverable, 0m, 0m),
                SubmittedBy = dto.SubmitImmediately ? access.Actor : null,
                SubmittedAt = dto.SubmitImmediately ? now : null,
                Remarks = dto.Remarks?.Trim(),
                CreatedBy = access.Actor,
                UpdatedBy = access.Actor,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.LogisticsDriverSettlements.Add(settlement);
            await _context.SaveChangesAsync(ct);

            var details = BuildSettlementDetailsList(access.OrganizationId, settlement.Id, currency, access.Actor, now, calc, dto.OtherRecoveries, dto.AdditionalPayables);
            _context.LogisticsDriverSettlementDetails.AddRange(details);

            // Lock included expenses & advances atomically so no second settlement can claim them
            foreach (var exp in calc.DriverPaidExpenses.Concat(calc.CompanyPaidExpenses))
            {
                exp.ActiveSettlementId = settlement.Id;
                exp.SettlementStatus = "INCLUDED_IN_SETTLEMENT";
                exp.UpdatedBy = access.Actor;
                exp.UpdatedAt = now;
            }

            foreach (var adv in calc.Advances)
            {
                adv.ActiveSettlementId = settlement.Id;
                adv.UpdatedBy = access.Actor;
                adv.UpdatedAt = now;
            }

            foreach (var adj in calc.Adjustments.Where(a => !a.SettlementId.HasValue))
            {
                adj.SettlementId = settlement.Id;
                adj.UpdatedBy = access.Actor;
                adj.UpdatedAt = now;
            }

            await _repository.RecordSettlementHistoryAsync(
                access.OrganizationId, settlement.Id,
                dto.SubmitImmediately ? "GENERATED_AND_SUBMITTED" : "GENERATED",
                null, initialStatus, access.Actor,
                $"Payable={settlement.NetPayable:F2}, Recoverable={settlement.NetRecoverable:F2}", ct);

            await _auditLogService.LogCreateAsync("LogisticsExpenses", nameof(DriverSettlement), settlement.Id.ToString(),
                $"Generated settlement {settlement.SettlementNumber}", new { settlement.NetPayable, settlement.NetRecoverable }, user: user);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetSettlementByIdAsync(user, settlement.Id, ct);
        }

        public async Task<SettlementBreakdownDto> GetSettlementBreakdownAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var set = await _context.LogisticsDriverSettlements.AsNoTracking()
                .Include(s => s.Details)
                .FirstOrDefaultAsync(s => s.OrganizationId == access.OrganizationId && s.Id == id && !s.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Driver settlement not found.");

            _accessResolver.EnsureBranchAccess(access, set.BranchId, "driver settlement");

            var linkedExpenses = await _context.LogisticsTripExpenses.AsNoTracking()
                .Where(e => e.OrganizationId == access.OrganizationId && e.ActiveSettlementId == set.Id && !e.IsDeleted)
                .ToListAsync(ct);

            var linkedAdvances = await _context.LogisticsDriverAdvances.AsNoTracking()
                .Where(a => a.OrganizationId == access.OrganizationId && a.ActiveSettlementId == set.Id && !a.IsDeleted)
                .ToListAsync(ct);

            var linkedAdjustments = await _context.LogisticsAdvanceAdjustments.AsNoTracking()
                .Where(a => a.OrganizationId == access.OrganizationId && a.SettlementId == set.Id && !a.IsReversed)
                .ToListAsync(ct);

            var payments = await GetPaymentHistoryAsync(user, set.Id, null, ct);
            var summary = (await MapSettlementDtosAsync(access.OrganizationId, new List<DriverSettlement> { set }, ct))[0];

            return new SettlementBreakdownDto
            {
                Summary = summary,
                DriverPaidExpenses = await MapExpenseDtosAsync(access.OrganizationId, linkedExpenses.Where(e => e.PaidBy == "DRIVER").ToList(), ct),
                CompanyPaidExpenses = await MapExpenseDtosAsync(access.OrganizationId, linkedExpenses.Where(e => e.PaidBy == "COMPANY").ToList(), ct),
                AdvancesIncluded = await MapAdvanceDtosAsync(access.OrganizationId, linkedAdvances, ct),
                AdvanceAdjustmentsIncluded = await MapAdjustmentDtosAsync(access.OrganizationId, linkedAdjustments, ct),
                Payments = payments
            };
        }

        public async Task<DriverSettlementDto> UpdateDraftSettlementAsync(
            ClaimsPrincipal user, int id, UpdateDraftSettlementDto dto, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var set = await _context.LogisticsDriverSettlements
                .Include(s => s.Details)
                .FirstOrDefaultAsync(s => s.OrganizationId == access.OrganizationId && s.Id == id && !s.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Driver settlement not found.");

            _accessResolver.EnsureBranchAccess(access, set.BranchId, "driver settlement");
            if (set.SettlementStatus != "DRAFT")
                throw new LogisticsExpenseConflictException($"Only DRAFT settlements can be modified (current status: {set.SettlementStatus}).");

            var now = DateTime.UtcNow;
            decimal otherRec = Math.Round(dto.OtherRecoveries, 2, MidpointRounding.AwayFromZero);
            decimal addPay = Math.Round(dto.AdditionalPayables, 2, MidpointRounding.AwayFromZero);

            decimal netBalance = Math.Round(
                set.TotalApprovedExpenses + addPay - set.TotalAdvancesIssued - otherRec, 2, MidpointRounding.AwayFromZero);

            set.OtherRecoveries = otherRec;
            set.AdditionalPayables = addPay;
            set.NetPayable = netBalance > 0m ? netBalance : 0m;
            set.NetRecoverable = netBalance < 0m ? Math.Abs(netBalance) : 0m;
            set.OutstandingPayable = set.NetPayable;
            set.OutstandingRecoverable = set.NetRecoverable;
            set.PaymentStatus = ResolveSettlementPaymentStatus(set.NetPayable, set.NetRecoverable, set.PaidAmount, set.RecoveredAmount);
            set.Remarks = dto.Remarks?.Trim();
            set.UpdatedBy = access.Actor;
            set.UpdatedAt = now;

            // Replace OTHER_RECOVERY, ADDITIONAL_PAYABLE, and NET_BALANCE detail lines cleanly
            var toReplace = set.Details.Where(d => d.DetailType is "OTHER_RECOVERY" or "ADDITIONAL_PAYABLE" or "NET_BALANCE").ToList();
            _context.LogisticsDriverSettlementDetails.RemoveRange(toReplace);

            if (otherRec > 0m)
            {
                _context.LogisticsDriverSettlementDetails.Add(new DriverSettlementDetail
                {
                    OrganizationId = access.OrganizationId, SettlementId = set.Id, DetailType = "OTHER_RECOVERY",
                    Description = "Other Recoveries", DebitAmount = otherRec, CreditAmount = 0m,
                    CurrencyCode = set.CurrencyCode, CreatedBy = access.Actor, UpdatedBy = access.Actor, CreatedAt = now, UpdatedAt = now
                });
            }
            if (addPay > 0m)
            {
                _context.LogisticsDriverSettlementDetails.Add(new DriverSettlementDetail
                {
                    OrganizationId = access.OrganizationId, SettlementId = set.Id, DetailType = "ADDITIONAL_PAYABLE",
                    Description = "Additional Payables", DebitAmount = 0m, CreditAmount = addPay,
                    CurrencyCode = set.CurrencyCode, CreatedBy = access.Actor, UpdatedBy = access.Actor, CreatedAt = now, UpdatedAt = now
                });
            }
            _context.LogisticsDriverSettlementDetails.Add(new DriverSettlementDetail
            {
                OrganizationId = access.OrganizationId, SettlementId = set.Id, DetailType = "NET_BALANCE",
                Description = netBalance >= 0m ? "Net Payable to Driver" : "Net Recoverable from Driver",
                DebitAmount = set.NetRecoverable, CreditAmount = set.NetPayable,
                CurrencyCode = set.CurrencyCode, CreatedBy = access.Actor, UpdatedBy = access.Actor, CreatedAt = now, UpdatedAt = now
            });

            await _repository.RecordSettlementHistoryAsync(
                access.OrganizationId, set.Id, "UPDATED_DRAFT", "DRAFT", "DRAFT", access.Actor, dto.Remarks, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetSettlementByIdAsync(user, set.Id, ct);
        }

        public async Task<DriverSettlementDto> SubmitSettlementAsync(ClaimsPrincipal user, int id, ExpenseWorkflowActionDto? action, CancellationToken ct = default)
            => await TransitionSettlementAsync(user, id, new[] { "DRAFT" }, "SUBMITTED", "SUBMITTED", action?.Comments ?? action?.Remarks, ct);

        public async Task<DriverSettlementDto> ApproveSettlementAsync(ClaimsPrincipal user, int id, ExpenseWorkflowActionDto? action, CancellationToken ct = default)
            => await TransitionSettlementAsync(user, id, new[] { "SUBMITTED" }, "APPROVED", "APPROVED", action?.Comments ?? action?.Remarks, ct);

        public async Task<DriverSettlementDto> RejectSettlementAsync(ClaimsPrincipal user, int id, ExpenseWorkflowActionDto action, CancellationToken ct = default)
        {
            var reason = action?.Reason ?? action?.Comments ?? action?.Remarks;
            if (string.IsNullOrWhiteSpace(reason))
                throw new InvalidOperationException("Rejection reason is required.");
            return await TransitionSettlementAsync(user, id, new[] { "SUBMITTED", "APPROVED" }, "REJECTED", "REJECTED", reason.Trim(), ct);
        }

        public async Task<DriverSettlementDto> CloseSettlementAsync(ClaimsPrincipal user, int id, ExpenseWorkflowActionDto? action, CancellationToken ct = default)
            => await TransitionSettlementAsync(user, id, new[] { "APPROVED" }, "CLOSED", "CLOSED", action?.Comments ?? action?.Remarks, ct);

        public async Task<List<SettlementApprovalHistoryDto>> GetSettlementHistoryAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var set = await _context.LogisticsDriverSettlements.AsNoTracking()
                .Where(s => s.OrganizationId == access.OrganizationId && s.Id == id && !s.IsDeleted)
                .Select(s => new { s.Id, s.BranchId })
                .FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Driver settlement not found.");

            _accessResolver.EnsureBranchAccess(access, set.BranchId, "driver settlement");

            return await _context.LogisticsSettlementApprovalHistories.AsNoTracking()
                .Where(h => h.OrganizationId == access.OrganizationId && h.SettlementId == id)
                .OrderByDescending(h => h.ActionAt)
                .Select(h => new SettlementApprovalHistoryDto
                {
                    Id = h.Id,
                    SettlementId = h.SettlementId,
                    Action = h.Action,
                    PreviousStatus = h.PreviousStatus,
                    NewStatus = h.NewStatus,
                    ActionBy = h.ActionBy,
                    ActionAt = h.ActionAt,
                    Comments = h.Comments
                })
                .ToListAsync(ct);
        }

        public async Task<List<DriverSettlementDetailDto>> GetSettlementDetailsAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var dto = await GetSettlementByIdAsync(user, id, ct);
            return dto.Details;
        }

        public Task<SettlementBreakdownDto> GetSettlementStatementAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
            => GetSettlementBreakdownAsync(user, id, ct);

        // ================= F. SETTLEMENT PAYMENTS & RECOVERIES =================

        public async Task<ExpensePagedResponseDto<SettlementPaymentDto>> GetSettlementPaymentsAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var q = _context.LogisticsSettlementPayments.AsNoTracking()
                .Where(p => p.OrganizationId == access.OrganizationId && !p.IsDeleted);

            if (effectiveBranchId.HasValue)
            {
                var br = effectiveBranchId.Value;
                q = q.Where(p => p.Settlement != null && p.Settlement.BranchId == br);
            }
            if (query.DriverId.HasValue) q = q.Where(p => p.DriverProfileId == query.DriverId.Value);
            if (query.EffectiveFromUtc.HasValue) q = q.Where(p => p.PaymentDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue) q = q.Where(p => p.PaymentDate < query.EffectiveToExclusiveUtc.Value);
            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                var st = query.Status.Trim().ToUpperInvariant();
                q = q.Where(p => p.Status == st || p.PaymentType == st);
            }
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                q = q.Where(p => p.PaymentNumber.ToLower().Contains(term) ||
                                 (p.TransactionReference != null && p.TransactionReference.ToLower().Contains(term)) ||
                                 (p.Settlement != null && p.Settlement.SettlementNumber.ToLower().Contains(term)));
            }

            q = (query.SortBy ?? "paymentdate").Trim().ToLowerInvariant() switch
            {
                "paymentnumber" => query.IsDescending ? q.OrderByDescending(p => p.PaymentNumber) : q.OrderBy(p => p.PaymentNumber),
                "amount" => query.IsDescending ? q.OrderByDescending(p => p.Amount) : q.OrderBy(p => p.Amount),
                _ => query.IsDescending ? q.OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Id) : q.OrderBy(p => p.PaymentDate).ThenBy(p => p.Id)
            };

            int total = await q.CountAsync(ct);
            var raw = await q
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(p => new
                {
                    Payment = p,
                    SettlementNumber = p.Settlement != null ? p.Settlement.SettlementNumber : string.Empty
                })
                .ToListAsync(ct);

            var driverMap = await _repository.GetDriverNameMapAsync(access.OrganizationId, ct);
            var data = raw.Select(r => MapSettlementPaymentDto(r.Payment, r.SettlementNumber, driverMap)).ToList();
            return BuildPagedResponse(data, query.Page, query.PageSize, total, "Settlement payments retrieved successfully");
        }

        public async Task<SettlementPaymentDto> GetSettlementPaymentByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var row = await _context.LogisticsSettlementPayments.AsNoTracking()
                .Where(p => p.OrganizationId == access.OrganizationId && p.Id == id && !p.IsDeleted)
                .Select(p => new
                {
                    Payment = p,
                    SettlementNumber = p.Settlement != null ? p.Settlement.SettlementNumber : string.Empty,
                    BranchId = p.Settlement != null ? p.Settlement.BranchId : null
                })
                .FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Settlement payment not found.");

            _accessResolver.EnsureBranchAccess(access, row.BranchId, "settlement payment");
            var driverMap = await _repository.GetDriverNameMapAsync(access.OrganizationId, ct);
            return MapSettlementPaymentDto(row.Payment, row.SettlementNumber, driverMap);
        }

        public async Task<ExpensePagedResponseDto<SettlementPaymentDto>> GetPaymentsBySettlementAsync(
            ClaimsPrincipal user, int settlementId, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var list = await GetPaymentHistoryAsync(user, settlementId, null, ct);
            var paged = list.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
            return BuildPagedResponse(paged, query.Page, query.PageSize, list.Count, "Settlement payments retrieved successfully");
        }

        public Task<ExpensePagedResponseDto<SettlementPaymentDto>> GetPaymentsByDriverAsync(
            ClaimsPrincipal user, int driverId, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            query.DriverId = driverId;
            return GetSettlementPaymentsAsync(user, query, ct);
        }

        public Task<SettlementPaymentDto> RecordDriverPayoutAsync(
            ClaimsPrincipal user, RecordSettlementPaymentDto dto, CancellationToken ct = default)
            => RecordSettlementTransactionInternalAsync(user, dto, "PAYOUT_TO_DRIVER", ct);

        public Task<SettlementPaymentDto> RecordDriverRecoveryAsync(
            ClaimsPrincipal user, RecordSettlementPaymentDto dto, CancellationToken ct = default)
            => RecordSettlementTransactionInternalAsync(user, dto, "RECOVERY_FROM_DRIVER", ct);

        public async Task<SettlementPaymentDto> ReverseSettlementPaymentAsync(
            ClaimsPrincipal user, int paymentId, ExpenseWorkflowActionDto action, CancellationToken ct = default)
        {
            var reason = action?.Reason ?? action?.Comments ?? action?.Remarks;
            if (string.IsNullOrWhiteSpace(reason))
                throw new InvalidOperationException("Reversal reason is required.");

            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var pay = await _context.LogisticsSettlementPayments
                .Include(p => p.Settlement)
                .FirstOrDefaultAsync(p => p.OrganizationId == access.OrganizationId && p.Id == paymentId && !p.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Settlement payment not found.");

            var set = pay.Settlement ?? throw new KeyNotFoundException("Linked driver settlement not found.");
            _accessResolver.EnsureBranchAccess(access, set.BranchId, "settlement payment");

            if (pay.Status == "REVERSED")
                throw new LogisticsExpenseConflictException("Settlement payment is already reversed.");

            var now = DateTime.UtcNow;
            pay.Status = "REVERSED";
            pay.ReversedBy = access.Actor;
            pay.ReversedAt = now;
            pay.ReversalReason = reason.Trim();
            pay.UpdatedBy = access.Actor;
            pay.UpdatedAt = now;

            if (pay.PaymentType == "PAYOUT_TO_DRIVER")
            {
                set.PaidAmount = Math.Round(Math.Max(0m, set.PaidAmount - pay.Amount), 2, MidpointRounding.AwayFromZero);
                set.OutstandingPayable = Math.Round(Math.Max(0m, set.NetPayable - set.PaidAmount), 2, MidpointRounding.AwayFromZero);
            }
            else
            {
                set.RecoveredAmount = Math.Round(Math.Max(0m, set.RecoveredAmount - pay.Amount), 2, MidpointRounding.AwayFromZero);
                set.OutstandingRecoverable = Math.Round(Math.Max(0m, set.NetRecoverable - set.RecoveredAmount), 2, MidpointRounding.AwayFromZero);
            }

            set.PaymentStatus = ResolveSettlementPaymentStatus(set.NetPayable, set.NetRecoverable, set.PaidAmount, set.RecoveredAmount);
            set.UpdatedBy = access.Actor;
            set.UpdatedAt = now;

            await _repository.RecordSettlementHistoryAsync(
                access.OrganizationId, set.Id, "PAYMENT_REVERSED", null, set.PaymentStatus, access.Actor,
                $"Reversed {pay.PaymentNumber} ({pay.Amount:F2}): {pay.ReversalReason}", ct);

            await _auditLogService.LogActionAsync("REVERSE_PAYMENT", "LogisticsExpenses", nameof(SettlementPayment), pay.Id.ToString(),
                $"Reversed settlement payment {pay.PaymentNumber}", user: user);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetSettlementPaymentByIdAsync(user, pay.Id, ct);
        }

        public async Task<List<SettlementPaymentDto>> GetPaymentHistoryAsync(
            ClaimsPrincipal user, int? settlementId, int? driverId, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var q = _context.LogisticsSettlementPayments.AsNoTracking()
                .Where(p => p.OrganizationId == access.OrganizationId && !p.IsDeleted);

            if (settlementId.HasValue) q = q.Where(p => p.SettlementId == settlementId.Value);
            if (driverId.HasValue) q = q.Where(p => p.DriverProfileId == driverId.Value);
            if (access.RestrictedBranchId.HasValue)
            {
                var br = access.RestrictedBranchId.Value;
                q = q.Where(p => p.Settlement != null && p.Settlement.BranchId == br);
            }

            var raw = await q
                .OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Id)
                .Select(p => new
                {
                    Payment = p,
                    SettlementNumber = p.Settlement != null ? p.Settlement.SettlementNumber : string.Empty
                })
                .ToListAsync(ct);

            var driverMap = await _repository.GetDriverNameMapAsync(access.OrganizationId, ct);
            return raw.Select(r => MapSettlementPaymentDto(r.Payment, r.SettlementNumber, driverMap)).ToList();
        }

        public async Task<ExpensePagedResponseDto<OutstandingDriverBalanceDto>> GetOutstandingDriverBalancesAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var list = await ComputeOutstandingDriverBalancesInternalAsync(access.OrganizationId, effectiveBranchId, query, ct);
            var filtered = list.Where(b => b.OutstandingPayable > 0m || b.OutstandingRecoverable > 0m || b.AvailableAdvanceBalance > 0m).ToList();
            var paged = filtered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
            return BuildPagedResponse(paged, query.Page, query.PageSize, filtered.Count, "Outstanding driver balances retrieved successfully");
        }

        // ================= PRIVATE SETTLEMENT & PAYMENT HELPERS =================

        private async Task<SettlementPaymentDto> RecordSettlementTransactionInternalAsync(
            ClaimsPrincipal user,
            RecordSettlementPaymentDto dto,
            string paymentType,
            CancellationToken ct)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var set = await _context.LogisticsDriverSettlements
                .FirstOrDefaultAsync(s => s.OrganizationId == access.OrganizationId && s.Id == dto.SettlementId && !s.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Driver settlement not found.");

            _accessResolver.EnsureBranchAccess(access, set.BranchId, "driver settlement");

            if (set.SettlementStatus != "APPROVED" && set.SettlementStatus != "CLOSED")
                throw new LogisticsExpenseConflictException($"Settlement must be APPROVED or CLOSED before recording payments/recoveries (status: {set.SettlementStatus}).");

            decimal amt = Math.Round(dto.Amount, 2, MidpointRounding.AwayFromZero);
            if (paymentType == "PAYOUT_TO_DRIVER")
            {
                if (set.NetPayable <= 0m || set.OutstandingPayable <= 0m)
                    throw new InvalidOperationException("Settlement has no outstanding payable balance due to the driver.");
                if (amt > set.OutstandingPayable)
                    throw new InvalidOperationException($"Payout amount ({amt:F2}) exceeds outstanding payable balance ({set.OutstandingPayable:F2}).");
            }
            else
            {
                if (set.NetRecoverable <= 0m || set.OutstandingRecoverable <= 0m)
                    throw new InvalidOperationException("Settlement has no outstanding recoverable balance from the driver.");
                if (amt > set.OutstandingRecoverable)
                    throw new InvalidOperationException($"Recovery amount ({amt:F2}) exceeds outstanding recoverable balance ({set.OutstandingRecoverable:F2}).");
            }

            if (!string.IsNullOrWhiteSpace(dto.TransactionReference))
            {
                var txRef = dto.TransactionReference.Trim();
                bool dupRef = await _context.LogisticsSettlementPayments.AsNoTracking()
                    .AnyAsync(p => p.OrganizationId == access.OrganizationId && !p.IsDeleted && p.Status != "REVERSED" && p.TransactionReference == txRef, ct);
                if (dupRef)
                    throw new LogisticsExpenseConflictException($"Duplicate transaction reference '{txRef}' has already been recorded.");
            }

            var now = DateTime.UtcNow;
            var payNo = await _repository.GenerateUniqueNumberAsync(
                access.OrganizationId, "SETPAY", "SPAY-",
                cand => _context.LogisticsSettlementPayments.AsNoTracking().AnyAsync(p => p.OrganizationId == access.OrganizationId && p.PaymentNumber == cand, ct), ct);

            var pay = new SettlementPayment
            {
                OrganizationId = access.OrganizationId,
                SettlementId = set.Id,
                DriverProfileId = set.DriverProfileId,
                PaymentNumber = payNo,
                PaymentDate = (dto.PaymentDate ?? now).Date,
                PaymentType = paymentType,
                Amount = amt,
                PaymentMode = NormalizePaymentMode(dto.PaymentMode),
                TransactionReference = dto.TransactionReference?.Trim(),
                BankReference = dto.BankReference?.Trim(),
                ProofDocumentId = dto.ProofDocumentId,
                Status = "COMPLETED",
                PaidBy = access.Actor,
                Remarks = dto.Remarks?.Trim(),
                CreatedBy = access.Actor,
                UpdatedBy = access.Actor,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.LogisticsSettlementPayments.Add(pay);

            if (paymentType == "PAYOUT_TO_DRIVER")
            {
                set.PaidAmount = Math.Round(set.PaidAmount + amt, 2, MidpointRounding.AwayFromZero);
                set.OutstandingPayable = Math.Round(Math.Max(0m, set.NetPayable - set.PaidAmount), 2, MidpointRounding.AwayFromZero);
            }
            else
            {
                set.RecoveredAmount = Math.Round(set.RecoveredAmount + amt, 2, MidpointRounding.AwayFromZero);
                set.OutstandingRecoverable = Math.Round(Math.Max(0m, set.NetRecoverable - set.RecoveredAmount), 2, MidpointRounding.AwayFromZero);
            }

            set.PaymentStatus = ResolveSettlementPaymentStatus(set.NetPayable, set.NetRecoverable, set.PaidAmount, set.RecoveredAmount);
            set.UpdatedBy = access.Actor;
            set.UpdatedAt = now;

            await _repository.RecordSettlementHistoryAsync(
                access.OrganizationId, set.Id, paymentType, null, set.PaymentStatus, access.Actor,
                $"Recorded {paymentType} {payNo} ({amt:F2})", ct);

            await _auditLogService.LogCreateAsync("LogisticsExpenses", nameof(SettlementPayment), payNo,
                $"Recorded {paymentType} {payNo} ({amt:F2}) on {set.SettlementNumber}", new { pay.PaymentNumber, pay.Amount, set.PaymentStatus }, user: user);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetSettlementPaymentByIdAsync(user, pay.Id, ct);
        }

        private async Task<DriverSettlementDto> TransitionSettlementAsync(
            ClaimsPrincipal user,
            int id,
            string[] allowedFrom,
            string targetStatus,
            string actionName,
            string? comments,
            CancellationToken ct)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var set = await _context.LogisticsDriverSettlements
                .FirstOrDefaultAsync(s => s.OrganizationId == access.OrganizationId && s.Id == id && !s.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Driver settlement not found.");

            _accessResolver.EnsureBranchAccess(access, set.BranchId, "driver settlement");

            if (!allowedFrom.Contains(set.SettlementStatus))
                throw new LogisticsExpenseConflictException($"Settlement cannot transition from {set.SettlementStatus} to {targetStatus}.");

            var prev = set.SettlementStatus;
            var now = DateTime.UtcNow;
            set.SettlementStatus = targetStatus;

            if (targetStatus == "SUBMITTED")
            {
                set.SubmittedBy = access.Actor;
                set.SubmittedAt = now;
                set.RejectionReason = null;
            }
            else if (targetStatus == "APPROVED")
            {
                set.ApprovedBy = access.Actor;
                set.ApprovedAt = now;
            }
            else if (targetStatus == "REJECTED")
            {
                set.RejectedBy = access.Actor;
                set.RejectedAt = now;
                set.RejectionReason = comments;

                // Release locked expenses & advances so driver can correct and regenerate later
                var lockedExpenses = await _context.LogisticsTripExpenses
                    .Where(e => e.OrganizationId == access.OrganizationId && e.ActiveSettlementId == set.Id)
                    .ToListAsync(ct);
                foreach (var exp in lockedExpenses)
                {
                    exp.ActiveSettlementId = null;
                    exp.SettlementStatus = "UNSETTLED";
                    exp.UpdatedBy = access.Actor;
                    exp.UpdatedAt = now;
                }

                var lockedAdvances = await _context.LogisticsDriverAdvances
                    .Where(a => a.OrganizationId == access.OrganizationId && a.ActiveSettlementId == set.Id)
                    .ToListAsync(ct);
                foreach (var adv in lockedAdvances)
                {
                    adv.ActiveSettlementId = null;
                    adv.UpdatedBy = access.Actor;
                    adv.UpdatedAt = now;
                }
            }
            else if (targetStatus == "CLOSED")
            {
                set.ClosedBy = access.Actor;
                set.ClosedAt = now;

                var lockedExpenses = await _context.LogisticsTripExpenses
                    .Where(e => e.OrganizationId == access.OrganizationId && e.ActiveSettlementId == set.Id)
                    .ToListAsync(ct);
                foreach (var exp in lockedExpenses)
                {
                    exp.SettlementStatus = "SETTLED";
                    exp.UpdatedBy = access.Actor;
                    exp.UpdatedAt = now;
                }
            }

            set.UpdatedBy = access.Actor;
            set.UpdatedAt = now;

            await _repository.RecordSettlementHistoryAsync(
                access.OrganizationId, set.Id, actionName, prev, targetStatus, access.Actor, comments, ct);

            await _auditLogService.LogActionAsync(actionName, "LogisticsExpenses", nameof(DriverSettlement), set.Id.ToString(),
                $"Settlement {set.SettlementNumber}: {prev} -> {targetStatus}", user: user);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetSettlementByIdAsync(user, set.Id, ct);
        }

        private async Task<int?> ResolveAndValidateSettlementInputsAsync(
            Authorization.Logistics.LogisticsBillingAccessContext access,
            GenerateSettlementRequestDto dto,
            CancellationToken ct)
        {
            if (dto.PeriodFrom.HasValue && dto.PeriodTo.HasValue && dto.PeriodFrom.Value.Date > dto.PeriodTo.Value.Date)
                throw new InvalidOperationException("PeriodFrom cannot be greater than PeriodTo.");

            int? targetBranchId = dto.BranchId;
            if (dto.TripId.HasValue)
            {
                var trip = await _repository.GetTripAsync(access.OrganizationId, dto.TripId.Value, ct)
                    ?? throw new InvalidOperationException("Trip not found in this organization.");
                targetBranchId ??= trip.BranchId;
                dto.VehicleId ??= trip.VehicleId;
            }

            int? effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, targetBranchId);
            await _repository.ValidateTripDriverVehicleBranchAsync(
                access, dto.TripId, tripRequired: false, dto.DriverId, driverRequired: true, dto.VehicleId, effectiveBranchId, ct);
            return effectiveBranchId;
        }

        private sealed class SettlementComputationResult
        {
            public List<TripExpense> DriverPaidExpenses { get; init; } = new();
            public List<TripExpense> CompanyPaidExpenses { get; init; } = new();
            public List<DriverAdvance> Advances { get; init; } = new();
            public List<AdvanceAdjustment> Adjustments { get; init; } = new();
            public decimal DriverPaidTotal { get; init; }
            public decimal CompanyPaidTotal { get; init; }
            public decimal AdvancesIssuedTotal { get; init; }
            public decimal AdjustmentsTotal { get; init; }
            public decimal NetPayable { get; init; }
            public decimal NetRecoverable { get; init; }
        }

        private async Task<SettlementComputationResult> ComputeSettlementComponentsAsync(
            int organizationId,
            int? effectiveBranchId,
            GenerateSettlementRequestDto dto,
            CancellationToken ct)
        {
            var expQuery = _context.LogisticsTripExpenses
                .Where(e => e.OrganizationId == organizationId &&
                            !e.IsDeleted && !e.IsVoid &&
                            e.ApprovalStatus == "APPROVED" &&
                            e.ActiveSettlementId == null &&
                            e.SettlementStatus == "UNSETTLED" &&
                            e.DriverProfileId == dto.DriverId);

            if (effectiveBranchId.HasValue) expQuery = expQuery.Where(e => e.BranchId == effectiveBranchId.Value);
            if (dto.TripId.HasValue) expQuery = expQuery.Where(e => e.TripId == dto.TripId.Value);
            if (dto.PeriodFrom.HasValue) expQuery = expQuery.Where(e => e.ExpenseDate >= dto.PeriodFrom.Value.Date);
            if (dto.PeriodTo.HasValue)
            {
                var excl = dto.PeriodTo.Value.Date.AddDays(1);
                expQuery = expQuery.Where(e => e.ExpenseDate < excl);
            }

            var eligibleExpenses = await expQuery.OrderBy(e => e.ExpenseDate).ToListAsync(ct);

            var driverPaid = eligibleExpenses.Where(e => e.PaidBy == "DRIVER").ToList();
            var companyPaid = eligibleExpenses.Where(e => e.PaidBy == "COMPANY").ToList();

            var advQuery = _context.LogisticsDriverAdvances
                .Where(a => a.OrganizationId == organizationId &&
                            !a.IsDeleted &&
                            a.DriverProfileId == dto.DriverId &&
                            a.ActiveSettlementId == null &&
                            (a.Status == "ISSUED" || a.Status == "PARTIALLY_ADJUSTED" || a.Status == "FULLY_ADJUSTED"));

            if (effectiveBranchId.HasValue) advQuery = advQuery.Where(a => a.BranchId == effectiveBranchId.Value);
            if (dto.TripId.HasValue) advQuery = advQuery.Where(a => a.TripId == dto.TripId.Value);
            if (dto.PeriodFrom.HasValue) advQuery = advQuery.Where(a => a.AdvanceDate >= dto.PeriodFrom.Value.Date);
            if (dto.PeriodTo.HasValue)
            {
                var excl = dto.PeriodTo.Value.Date.AddDays(1);
                advQuery = advQuery.Where(a => a.AdvanceDate < excl);
            }

            var eligibleAdvances = await advQuery.OrderBy(a => a.AdvanceDate).ToListAsync(ct);
            var advIds = eligibleAdvances.Select(a => a.Id).ToList();
            var expIds = driverPaid.Select(e => e.Id).ToList();

            var adjustments = (advIds.Count == 0 && expIds.Count == 0)
                ? new List<AdvanceAdjustment>()
                : await _context.LogisticsAdvanceAdjustments
                    .Where(a => a.OrganizationId == organizationId &&
                                !a.IsReversed &&
                                ((advIds.Contains(a.DriverAdvanceId)) ||
                                 (a.TripExpenseId.HasValue && expIds.Contains(a.TripExpenseId.Value))))
                    .ToListAsync(ct);

            decimal driverPaidTotal = Math.Round(driverPaid.Sum(e => e.Amount), 2, MidpointRounding.AwayFromZero);
            decimal companyPaidTotal = Math.Round(companyPaid.Sum(e => e.Amount), 2, MidpointRounding.AwayFromZero);
            decimal advancesTotal = Math.Round(eligibleAdvances.Sum(a => a.IssuedAmount), 2, MidpointRounding.AwayFromZero);
            decimal adjTotal = Math.Round(adjustments.Sum(a => a.AdjustmentAmount), 2, MidpointRounding.AwayFromZero);

            // Accounting formula without double counting advance adjustments:
            // NetDriverBalance = TotalApprovedExpenses (Driver-Paid) + AdditionalPayables - TotalAdvancesIssued - OtherRecoveries
            decimal netBalance = Math.Round(
                driverPaidTotal + dto.AdditionalPayables - advancesTotal - dto.OtherRecoveries,
                2, MidpointRounding.AwayFromZero);

            return new SettlementComputationResult
            {
                DriverPaidExpenses = driverPaid,
                CompanyPaidExpenses = companyPaid,
                Advances = eligibleAdvances,
                Adjustments = adjustments,
                DriverPaidTotal = driverPaidTotal,
                CompanyPaidTotal = companyPaidTotal,
                AdvancesIssuedTotal = advancesTotal,
                AdjustmentsTotal = adjTotal,
                NetPayable = netBalance > 0m ? netBalance : 0m,
                NetRecoverable = netBalance < 0m ? Math.Abs(netBalance) : 0m
            };
        }

        private static List<DriverSettlementDetail> BuildSettlementDetailsList(
            int organizationId,
            int settlementId,
            string currency,
            string actor,
            DateTime now,
            SettlementComputationResult calc,
            decimal otherRecoveries,
            decimal additionalPayables)
        {
            var list = new List<DriverSettlementDetail>();

            foreach (var exp in calc.DriverPaidExpenses)
            {
                list.Add(new DriverSettlementDetail
                {
                    OrganizationId = organizationId, SettlementId = settlementId, DetailType = "APPROVED_EXPENSE",
                    ReferenceId = exp.Id,
                    Description = $"{exp.ExpenseCode} ({exp.ExpenseCategory}): {exp.Description ?? exp.Notes ?? "Trip Expense"}",
                    DebitAmount = 0m, CreditAmount = exp.Amount, CurrencyCode = currency,
                    CreatedBy = actor, UpdatedBy = actor, CreatedAt = now, UpdatedAt = now
                });
            }

            foreach (var exp in calc.CompanyPaidExpenses)
            {
                list.Add(new DriverSettlementDetail
                {
                    OrganizationId = organizationId, SettlementId = settlementId, DetailType = "COMPANY_EXPENSE",
                    ReferenceId = exp.Id,
                    Description = $"{exp.ExpenseCode} [Company-Paid]: {exp.Description ?? exp.Notes ?? exp.ExpenseCategory} (Info: {exp.Amount:F2})",
                    DebitAmount = 0m, CreditAmount = 0m, CurrencyCode = currency,
                    CreatedBy = actor, UpdatedBy = actor, CreatedAt = now, UpdatedAt = now
                });
            }

            foreach (var adv in calc.Advances)
            {
                list.Add(new DriverSettlementDetail
                {
                    OrganizationId = organizationId, SettlementId = settlementId, DetailType = "ADVANCE_ISSUED",
                    ReferenceId = adv.Id,
                    Description = $"Advance Issued {adv.AdvanceNumber} ({adv.AdvanceDate:yyyy-MM-dd})",
                    DebitAmount = adv.IssuedAmount, CreditAmount = 0m, CurrencyCode = currency,
                    CreatedBy = actor, UpdatedBy = actor, CreatedAt = now, UpdatedAt = now
                });
            }

            foreach (var adj in calc.Adjustments)
            {
                list.Add(new DriverSettlementDetail
                {
                    OrganizationId = organizationId, SettlementId = settlementId, DetailType = "ADVANCE_ADJUSTMENT",
                    ReferenceId = adj.Id,
                    Description = $"Memo: Advance Adj #{adj.Id} vs Expense #{adj.TripExpenseId} ({adj.AdjustmentAmount:F2})",
                    DebitAmount = 0m, CreditAmount = 0m, CurrencyCode = currency,
                    CreatedBy = actor, UpdatedBy = actor, CreatedAt = now, UpdatedAt = now
                });
            }

            if (otherRecoveries > 0m)
            {
                list.Add(new DriverSettlementDetail
                {
                    OrganizationId = organizationId, SettlementId = settlementId, DetailType = "OTHER_RECOVERY",
                    Description = "Other Recoveries", DebitAmount = Math.Round(otherRecoveries, 2), CreditAmount = 0m,
                    CurrencyCode = currency, CreatedBy = actor, UpdatedBy = actor, CreatedAt = now, UpdatedAt = now
                });
            }

            if (additionalPayables > 0m)
            {
                list.Add(new DriverSettlementDetail
                {
                    OrganizationId = organizationId, SettlementId = settlementId, DetailType = "ADDITIONAL_PAYABLE",
                    Description = "Additional Payables", DebitAmount = 0m, CreditAmount = Math.Round(additionalPayables, 2),
                    CurrencyCode = currency, CreatedBy = actor, UpdatedBy = actor, CreatedAt = now, UpdatedAt = now
                });
            }

            list.Add(new DriverSettlementDetail
            {
                OrganizationId = organizationId, SettlementId = settlementId, DetailType = "NET_BALANCE",
                Description = calc.NetPayable > 0m ? "Net Payable to Driver" : (calc.NetRecoverable > 0m ? "Net Recoverable from Driver" : "Settled / Zero Balance"),
                DebitAmount = calc.NetRecoverable, CreditAmount = calc.NetPayable,
                CurrencyCode = currency, CreatedBy = actor, UpdatedBy = actor, CreatedAt = now, UpdatedAt = now
            });

            return list;
        }

        private static string ResolveSettlementPaymentStatus(decimal netPayable, decimal netRecoverable, decimal paid, decimal recovered)
        {
            if (netPayable <= 0m && netRecoverable <= 0m) return "NO_BALANCE";
            if (netPayable > 0m)
            {
                if (paid >= netPayable) return "PAID";
                return paid > 0m ? "PARTIAL" : "UNPAID";
            }
            if (recovered >= netRecoverable) return "SETTLED";
            return recovered > 0m ? "PARTIALLY_RECOVERED" : "RECOVERY_PENDING";
        }

        private async Task<List<DriverAdvanceDto>> MapAdvanceDtosAsync(int organizationId, List<DriverAdvance> advances, CancellationToken ct)
        {
            if (advances.Count == 0) return new List<DriverAdvanceDto>();
            var driverMap = await _repository.GetDriverNameMapAsync(organizationId, ct);
            var vehicleMap = await _repository.GetVehicleNumberMapAsync(organizationId, ct);
            var tripMap = await _repository.GetTripNumberMapAsync(organizationId, ct);
            var branchMap = await _repository.GetBranchNameMapAsync(organizationId, ct);

            return advances.Select(a => new DriverAdvanceDto
            {
                Id = a.Id,
                AdvanceNumber = a.AdvanceNumber,
                BranchId = a.BranchId,
                BranchName = a.BranchId.HasValue && branchMap.TryGetValue(a.BranchId.Value, out var bn) ? bn : null,
                TripId = a.TripId,
                TripNumber = a.TripId.HasValue && tripMap.TryGetValue(a.TripId.Value, out var tn) ? tn : null,
                DriverId = a.DriverProfileId,
                DriverName = driverMap.TryGetValue(a.DriverProfileId, out var drv) ? drv.Name : $"Driver #{a.DriverProfileId}",
                VehicleId = a.VehicleId,
                VehicleNumber = a.VehicleId.HasValue && vehicleMap.TryGetValue(a.VehicleId.Value, out var vn) ? vn : null,
                AdvanceDate = a.AdvanceDate,
                RequestedAmount = a.RequestedAmount,
                ApprovedAmount = a.ApprovedAmount,
                IssuedAmount = a.IssuedAmount,
                AdjustedAmount = a.AdjustedAmount,
                AvailableBalance = Math.Round(Math.Max(0m, a.IssuedAmount - a.AdjustedAmount), 2),
                CurrencyCode = a.CurrencyCode,
                PaymentMode = a.PaymentMode,
                PaymentReference = a.PaymentReference,
                SupportingDocumentId = a.SupportingDocumentId,
                ActiveSettlementId = a.ActiveSettlementId,
                Purpose = a.Purpose,
                Status = a.Status,
                RequestedBy = a.RequestedBy,
                ApprovedBy = a.ApprovedBy,
                ApprovedAt = a.ApprovedAt,
                IssuedBy = a.IssuedBy,
                IssuedAt = a.IssuedAt,
                RejectionReason = a.RejectionReason,
                Remarks = a.Remarks
            }).ToList();
        }

        private async Task<List<AdvanceAdjustmentDto>> MapAdjustmentDtosAsync(int organizationId, List<AdvanceAdjustment> adjustments, CancellationToken ct)
        {
            if (adjustments.Count == 0) return new List<AdvanceAdjustmentDto>();
            var advIds = adjustments.Select(a => a.DriverAdvanceId).Distinct().ToList();
            var expIds = adjustments.Where(a => a.TripExpenseId.HasValue).Select(a => a.TripExpenseId!.Value).Distinct().ToList();

            var advMap = await _context.LogisticsDriverAdvances.AsNoTracking()
                .Where(a => a.OrganizationId == organizationId && advIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.AdvanceNumber, ct);

            var expMap = expIds.Count == 0
                ? new Dictionary<int, string>()
                : await _context.LogisticsTripExpenses.AsNoTracking()
                    .Where(e => e.OrganizationId == organizationId && expIds.Contains(e.Id))
                    .ToDictionaryAsync(e => e.Id, e => e.ExpenseCode, ct);

            return adjustments.Select(a => new AdvanceAdjustmentDto
            {
                Id = a.Id,
                DriverAdvanceId = a.DriverAdvanceId,
                AdvanceNumber = advMap.TryGetValue(a.DriverAdvanceId, out var an) ? an : string.Empty,
                TripExpenseId = a.TripExpenseId,
                ExpenseNumber = a.TripExpenseId.HasValue && expMap.TryGetValue(a.TripExpenseId.Value, out var en) ? en : null,
                SettlementId = a.SettlementId,
                AdjustmentType = a.AdjustmentType,
                AdjustmentAmount = a.AdjustmentAmount,
                AdjustmentDate = a.AdjustmentDate,
                IsReversed = a.IsReversed,
                ReversedAt = a.ReversedAt,
                ReversedBy = a.ReversedBy,
                ReversalReason = a.ReversalReason,
                Remarks = a.Remarks,
                CreatedBy = a.CreatedBy
            }).ToList();
        }

        private async Task<List<DriverSettlementDto>> MapSettlementDtosAsync(int organizationId, List<DriverSettlement> settlements, CancellationToken ct)
        {
            if (settlements.Count == 0) return new List<DriverSettlementDto>();
            var driverMap = await _repository.GetDriverNameMapAsync(organizationId, ct);
            var vehicleMap = await _repository.GetVehicleNumberMapAsync(organizationId, ct);
            var tripMap = await _repository.GetTripNumberMapAsync(organizationId, ct);
            var branchMap = await _repository.GetBranchNameMapAsync(organizationId, ct);

            return settlements.Select(s => new DriverSettlementDto
            {
                Id = s.Id,
                SettlementNumber = s.SettlementNumber,
                BranchId = s.BranchId,
                BranchName = s.BranchId.HasValue && branchMap.TryGetValue(s.BranchId.Value, out var bn) ? bn : null,
                TripId = s.TripId,
                TripNumber = s.TripId.HasValue && tripMap.TryGetValue(s.TripId.Value, out var tn) ? tn : null,
                DriverId = s.DriverProfileId,
                DriverName = driverMap.TryGetValue(s.DriverProfileId, out var drv) ? drv.Name : $"Driver #{s.DriverProfileId}",
                VehicleId = s.VehicleId,
                VehicleNumber = s.VehicleId.HasValue && vehicleMap.TryGetValue(s.VehicleId.Value, out var vn) ? vn : null,
                SettlementDate = s.SettlementDate,
                PeriodFrom = s.PeriodFrom,
                PeriodTo = s.PeriodTo,
                TotalApprovedExpenses = s.TotalApprovedExpenses,
                CompanyPaidExpenses = s.CompanyPaidExpenses,
                TotalAdvancesIssued = s.TotalAdvancesIssued,
                TotalAdvanceAdjustments = s.TotalAdvanceAdjustments,
                OtherRecoveries = s.OtherRecoveries,
                AdditionalPayables = s.AdditionalPayables,
                NetPayable = s.NetPayable,
                NetRecoverable = s.NetRecoverable,
                PaidAmount = s.PaidAmount,
                RecoveredAmount = s.RecoveredAmount,
                OutstandingPayable = s.OutstandingPayable,
                OutstandingRecoverable = s.OutstandingRecoverable,
                CurrencyCode = s.CurrencyCode,
                SettlementStatus = s.SettlementStatus,
                PaymentStatus = s.PaymentStatus,
                SubmittedBy = s.SubmittedBy,
                SubmittedAt = s.SubmittedAt,
                ApprovedBy = s.ApprovedBy,
                ApprovedAt = s.ApprovedAt,
                RejectionReason = s.RejectionReason,
                ClosedBy = s.ClosedBy,
                ClosedAt = s.ClosedAt,
                Remarks = s.Remarks,
                Details = s.Details.OrderBy(d => d.Id).Select(d => new DriverSettlementDetailDto
                {
                    Id = d.Id,
                    SettlementId = d.SettlementId,
                    DetailType = d.DetailType,
                    ReferenceId = d.ReferenceId,
                    Description = d.Description,
                    DebitAmount = d.DebitAmount,
                    CreditAmount = d.CreditAmount,
                    CurrencyCode = d.CurrencyCode
                }).ToList()
            }).ToList();
        }

        private static SettlementPaymentDto MapSettlementPaymentDto(
            SettlementPayment p, string settlementNumber, Dictionary<int, (string Code, string Name)> driverMap) => new()
        {
            Id = p.Id,
            SettlementId = p.SettlementId,
            SettlementNumber = settlementNumber,
            DriverId = p.DriverProfileId,
            DriverName = driverMap.TryGetValue(p.DriverProfileId, out var drv) ? drv.Name : $"Driver #{p.DriverProfileId}",
            PaymentNumber = p.PaymentNumber,
            PaymentDate = p.PaymentDate,
            PaymentType = p.PaymentType,
            Amount = p.Amount,
            PaymentMode = p.PaymentMode,
            TransactionReference = p.TransactionReference,
            BankReference = p.BankReference,
            ProofDocumentId = p.ProofDocumentId,
            Status = p.Status,
            PaidBy = p.PaidBy,
            ReversedBy = p.ReversedBy,
            ReversedAt = p.ReversedAt,
            ReversalReason = p.ReversalReason,
            Remarks = p.Remarks
        };
    }
}
