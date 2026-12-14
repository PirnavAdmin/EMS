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
    public partial class DriverSettlementService : ILogisticsExpensesSettlementsService
    {
        private static readonly string[] AllowedExpenseTypes =
        {
            "FUEL", "TOLL", "PARKING", "LOADING", "FOOD", "ACCOMMODATION", "MAINTENANCE", "DRIVER", "OTHER"
        };

        private static readonly string[] AllowedPaymentModes =
        {
            "CASH", "UPI", "CARD", "BANK_TRANSFER", "PETRO_CARD", "CHEQUE", "NEFT", "RTGS", "ADVANCE"
        };

        private static readonly string[] AllowedPaidBy = { "DRIVER", "COMPANY" };

        private readonly AppDbContext _context;
        private readonly ILogisticsBillingAccessResolver _accessResolver;
        private readonly IDriverSettlementRepository _repository;
        private readonly IAuditLogService _auditLogService;

        public DriverSettlementService(
            AppDbContext context,
            ILogisticsBillingAccessResolver accessResolver,
            IDriverSettlementRepository repository,
            IAuditLogService auditLogService)
        {
            _context = context;
            _accessResolver = accessResolver;
            _repository = repository;
            _auditLogService = auditLogService;
        }

        // ================= B. EXPENSE CATEGORIES =================

        public async Task<ExpensePagedResponseDto<ExpenseCategoryDto>> GetExpenseCategoriesAsync(
            ClaimsPrincipal user,
            LogisticsExpenseQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);

            var catQuery = _context.LogisticsExpenseCategories
                .AsNoTracking()
                .Where(c => c.OrganizationId == access.OrganizationId && !c.IsDeleted);

            if (!string.IsNullOrWhiteSpace(query.Category))
            {
                var et = query.Category.Trim().ToUpperInvariant();
                catQuery = catQuery.Where(c => c.ExpenseType == et);
            }

            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                if (string.Equals(query.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
                    catQuery = catQuery.Where(c => c.IsActive);
                else if (string.Equals(query.Status, "INACTIVE", StringComparison.OrdinalIgnoreCase))
                    catQuery = catQuery.Where(c => !c.IsActive);
            }

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                catQuery = catQuery.Where(c =>
                    c.CategoryCode.ToLower().Contains(term) ||
                    c.CategoryName.ToLower().Contains(term) ||
                    c.ExpenseType.ToLower().Contains(term));
            }

            catQuery = (query.SortBy ?? "categoryname").Trim().ToLowerInvariant() switch
            {
                "categorycode" => query.IsDescending ? catQuery.OrderByDescending(c => c.CategoryCode) : catQuery.OrderBy(c => c.CategoryCode),
                "expensetype" => query.IsDescending ? catQuery.OrderByDescending(c => c.ExpenseType) : catQuery.OrderBy(c => c.ExpenseType),
                _ => query.IsDescending ? catQuery.OrderByDescending(c => c.CategoryName) : catQuery.OrderBy(c => c.CategoryName)
            };

            int total = await catQuery.CountAsync(ct);
            var list = await catQuery
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(c => new ExpenseCategoryDto
                {
                    Id = c.Id,
                    CategoryCode = c.CategoryCode,
                    CategoryName = c.CategoryName,
                    Description = c.Description,
                    ExpenseType = c.ExpenseType,
                    IsSystemDefined = c.IsSystemDefined,
                    IsActive = c.IsActive,
                    RequiresReceipt = c.RequiresReceipt,
                    RequiresApproval = c.RequiresApproval,
                    DefaultApprovalLimit = c.DefaultApprovalLimit,
                    CreatedBy = c.CreatedBy,
                    CreatedAt = c.CreatedAt
                })
                .ToListAsync(ct);

            return BuildPagedResponse(list, query.Page, query.PageSize, total, "Expense categories retrieved successfully");
        }

        public async Task<ExpenseCategoryDto> GetExpenseCategoryByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var cat = await _context.LogisticsExpenseCategories.AsNoTracking()
                .Where(c => c.OrganizationId == access.OrganizationId && c.Id == id && !c.IsDeleted)
                .Select(c => new ExpenseCategoryDto
                {
                    Id = c.Id,
                    CategoryCode = c.CategoryCode,
                    CategoryName = c.CategoryName,
                    Description = c.Description,
                    ExpenseType = c.ExpenseType,
                    IsSystemDefined = c.IsSystemDefined,
                    IsActive = c.IsActive,
                    RequiresReceipt = c.RequiresReceipt,
                    RequiresApproval = c.RequiresApproval,
                    DefaultApprovalLimit = c.DefaultApprovalLimit,
                    CreatedBy = c.CreatedBy,
                    CreatedAt = c.CreatedAt
                })
                .FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Expense category not found.");

            return cat;
        }

        public async Task<ExpenseCategoryDto> CreateExpenseCategoryAsync(
            ClaimsPrincipal user,
            SaveExpenseCategoryDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var code = dto.CategoryCode.Trim().ToUpperInvariant();
            var expType = NormalizeExpenseType(dto.ExpenseType);

            bool duplicate = await _context.LogisticsExpenseCategories.AsNoTracking()
                .AnyAsync(c => c.OrganizationId == access.OrganizationId && !c.IsDeleted && c.CategoryCode == code, ct);
            if (duplicate)
                throw new LogisticsExpenseConflictException($"Expense category code '{code}' already exists in this organization.");

            var now = DateTime.UtcNow;
            var entity = new LogisticsExpenseCategory
            {
                OrganizationId = access.OrganizationId,
                CategoryCode = code,
                CategoryName = dto.CategoryName.Trim(),
                Description = dto.Description?.Trim(),
                ExpenseType = expType,
                IsSystemDefined = false,
                IsActive = dto.IsActive,
                RequiresReceipt = dto.RequiresReceipt,
                RequiresApproval = dto.RequiresApproval,
                DefaultApprovalLimit = dto.DefaultApprovalLimit.HasValue
                    ? Math.Round(dto.DefaultApprovalLimit.Value, 2, MidpointRounding.AwayFromZero)
                    : null,
                CreatedBy = access.Actor,
                UpdatedBy = access.Actor,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.LogisticsExpenseCategories.Add(entity);
            await _context.SaveChangesAsync(ct);

            await _auditLogService.LogCreateAsync("LogisticsExpenses", nameof(LogisticsExpenseCategory), entity.Id.ToString(),
                $"Created expense category {entity.CategoryCode}", new { entity.CategoryCode, entity.ExpenseType }, user: user);

            return await GetExpenseCategoryByIdAsync(user, entity.Id, ct);
        }

        public async Task<ExpenseCategoryDto> UpdateExpenseCategoryAsync(
            ClaimsPrincipal user,
            int id,
            SaveExpenseCategoryDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var entity = await _context.LogisticsExpenseCategories
                .FirstOrDefaultAsync(c => c.OrganizationId == access.OrganizationId && c.Id == id && !c.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Expense category not found.");

            var code = dto.CategoryCode.Trim().ToUpperInvariant();
            var expType = NormalizeExpenseType(dto.ExpenseType);

            bool duplicate = await _context.LogisticsExpenseCategories.AsNoTracking()
                .AnyAsync(c => c.OrganizationId == access.OrganizationId && c.Id != id && !c.IsDeleted && c.CategoryCode == code, ct);
            if (duplicate)
                throw new LogisticsExpenseConflictException($"Expense category code '{code}' already exists in this organization.");

            entity.CategoryCode = code;
            entity.CategoryName = dto.CategoryName.Trim();
            entity.Description = dto.Description?.Trim();
            entity.ExpenseType = expType;
            entity.IsActive = dto.IsActive;
            entity.RequiresReceipt = dto.RequiresReceipt;
            entity.RequiresApproval = dto.RequiresApproval;
            entity.DefaultApprovalLimit = dto.DefaultApprovalLimit.HasValue
                ? Math.Round(dto.DefaultApprovalLimit.Value, 2, MidpointRounding.AwayFromZero)
                : null;
            entity.UpdatedBy = access.Actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync(ct);

            await _auditLogService.LogUpdateAsync("LogisticsExpenses", nameof(LogisticsExpenseCategory), entity.Id.ToString(),
                $"Updated expense category {entity.CategoryCode}", null, new { entity.CategoryCode, entity.CategoryName, entity.IsActive }, user: user);

            return await GetExpenseCategoryByIdAsync(user, entity.Id, ct);
        }

        public async Task<ExpenseCategoryDto> ToggleExpenseCategoryStatusAsync(
            ClaimsPrincipal user,
            int id,
            bool isActive,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var entity = await _context.LogisticsExpenseCategories
                .FirstOrDefaultAsync(c => c.OrganizationId == access.OrganizationId && c.Id == id && !c.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Expense category not found.");

            entity.IsActive = isActive;
            entity.UpdatedBy = access.Actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);

            await _auditLogService.LogActionAsync(isActive ? "ACTIVATE" : "DEACTIVATE", "LogisticsExpenses", nameof(LogisticsExpenseCategory),
                entity.Id.ToString(), $"Set category {entity.CategoryCode} IsActive={isActive}", user: user);

            return await GetExpenseCategoryByIdAsync(user, entity.Id, ct);
        }

        public async Task DeleteExpenseCategoryAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var entity = await _context.LogisticsExpenseCategories
                .FirstOrDefaultAsync(c => c.OrganizationId == access.OrganizationId && c.Id == id && !c.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Expense category not found.");

            if (entity.IsSystemDefined)
                throw new LogisticsExpenseConflictException("System-defined expense categories cannot be deleted.");

            bool inUse = await _context.LogisticsTripExpenses.AsNoTracking()
                .AnyAsync(e => e.OrganizationId == access.OrganizationId && !e.IsDeleted && e.ExpenseCategoryId == id, ct);
            if (inUse)
                throw new LogisticsExpenseConflictException("Cannot delete expense category because it is referenced by trip expenses.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedBy = access.Actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);
        }

        // ================= C. TRIP EXPENSES =================

        public async Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetExpensesAsync(
            ClaimsPrincipal user,
            LogisticsExpenseQueryDto query,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, query.BranchId, ct);
            var effectiveBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, query.BranchId);

            var expQuery = BuildFilteredExpensesQuery(access.OrganizationId, effectiveBranchId, query);
            expQuery = ApplyExpenseSorting(expQuery, query.SortBy, query.IsDescending);

            int total = await expQuery.CountAsync(ct);
            var items = await expQuery
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .ToListAsync(ct);

            var dtos = await MapExpenseDtosAsync(access.OrganizationId, items, ct);
            return BuildPagedResponse(dtos, query.Page, query.PageSize, total, "Trip expenses retrieved successfully");
        }

        public async Task<TripExpenseDetailDto> GetExpenseByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var expense = await _context.LogisticsTripExpenses.AsNoTracking()
                .FirstOrDefaultAsync(e => e.OrganizationId == access.OrganizationId && e.Id == id && !e.IsDeleted && !e.IsVoid, ct)
                ?? throw new KeyNotFoundException("Trip expense not found.");

            _accessResolver.EnsureBranchAccess(access, expense.BranchId, "trip expense");
            var list = await MapExpenseDtosAsync(access.OrganizationId, new List<TripExpense> { expense }, ct);
            return list[0];
        }

        public Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetExpensesByTripAsync(
            ClaimsPrincipal user, int tripId, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            query.TripId = tripId;
            return GetExpensesAsync(user, query, ct);
        }

        public Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetExpensesByDriverAsync(
            ClaimsPrincipal user, int driverId, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            query.DriverId = driverId;
            return GetExpensesAsync(user, query, ct);
        }

        public Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetExpensesByVehicleAsync(
            ClaimsPrincipal user, int vehicleId, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            query.VehicleId = vehicleId;
            return GetExpensesAsync(user, query, ct);
        }

        public Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetExpensesByBranchAsync(
            ClaimsPrincipal user, int branchId, LogisticsExpenseQueryDto query, CancellationToken ct = default)
        {
            query.BranchId = branchId;
            return GetExpensesAsync(user, query, ct);
        }

        public async Task<TripExpenseDetailDto> CreateExpenseAsync(
            ClaimsPrincipal user,
            CreateTripExpenseDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, dto.BranchId, ct);
            var trip = await _repository.GetTripAsync(access.OrganizationId, dto.TripId, ct)
                ?? throw new InvalidOperationException("Trip not found in this organization.");

            if (string.Equals(trip.TripStatus, "CANCELLED", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Cannot record expenses against a cancelled trip.");

            int? targetBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, dto.BranchId ?? trip.BranchId);
            int? targetDriverId = dto.DriverId ?? trip.DriverProfileId;
            int? targetVehicleId = dto.VehicleId ?? trip.VehicleId;

            await _repository.ValidateTripDriverVehicleBranchAsync(
                access, dto.TripId, tripRequired: true, targetDriverId, driverRequired: false, targetVehicleId, targetBranchId, ct);

            var (catId, catType, reqReceipt) = await ResolveExpenseCategoryAsync(access.OrganizationId, dto.ExpenseCategoryId, dto.ExpenseCategory, ct);
            var paymentMode = NormalizePaymentMode(dto.PaymentMode);
            var paidBy = NormalizePaidBy(dto.PaidBy);

            await EnsureNoDuplicateExpenseReferencesAsync(access.OrganizationId, null, dto.ReferenceNumber, dto.ReceiptNumber, ct);

            if (dto.ReceiptDocumentId.HasValue)
            {
                bool fileExists = await _context.FileStorage.AsNoTracking()
                    .AnyAsync(f => f.FileId == dto.ReceiptDocumentId.Value && f.Company_Id == access.OrganizationId && f.IsActive, ct);
                if (!fileExists) throw new InvalidOperationException("Referenced receipt document not found in this organization.");
            }

            if (dto.SubmitImmediately && reqReceipt && !dto.ReceiptDocumentId.HasValue && string.IsNullOrWhiteSpace(dto.ReceiptNumber))
            {
                throw new InvalidOperationException("A receipt document or receipt number is required to submit this expense category.");
            }

            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var now = DateTime.UtcNow;
            var expenseNumber = await _repository.GenerateUniqueNumberAsync(
                access.OrganizationId,
                "EXP",
                "EXP-",
                cand => _context.LogisticsTripExpenses.AsNoTracking().AnyAsync(e => e.OrganizationId == access.OrganizationId && e.ExpenseCode == cand, ct),
                ct);

            decimal baseAmt = Math.Round(dto.Amount, 2, MidpointRounding.AwayFromZero);
            decimal taxAmt = Math.Round(dto.TaxAmount, 2, MidpointRounding.AwayFromZero);
            decimal totalAmt = Math.Round(baseAmt + taxAmt, 2, MidpointRounding.AwayFromZero);
            string currency = string.IsNullOrWhiteSpace(dto.CurrencyCode)
                ? await _repository.GetDefaultCurrencyAsync(access.OrganizationId, ct)
                : dto.CurrencyCode.Trim().ToUpperInvariant();

            string status = dto.SubmitImmediately ? "SUBMITTED" : "DRAFT";

            var entity = new TripExpense
            {
                OrganizationId = access.OrganizationId,
                ExpenseCode = expenseNumber,
                TripId = trip.Id,
                DriverProfileId = targetDriverId,
                VehicleId = targetVehicleId,
                BranchId = targetBranchId,
                ExpenseCategoryId = catId,
                ExpenseCategory = catType,
                ExpenseDate = (dto.ExpenseDate ?? now).Date,
                Description = dto.Description?.Trim(),
                BaseAmount = baseAmt,
                TaxAmount = taxAmt,
                Amount = totalAmt, // Preserves #1013 TotalAmount alignment
                CurrencyCode = currency,
                PaymentMode = paymentMode,
                PaidBy = paidBy,
                ApprovalStatus = status,
                SettlementStatus = "UNSETTLED",
                VendorName = dto.VendorName?.Trim(),
                ReferenceNumber = dto.ReferenceNumber?.Trim(),
                ReceiptNumber = dto.ReceiptNumber?.Trim(),
                ReceiptDocumentId = dto.ReceiptDocumentId,
                Notes = dto.Remarks?.Trim(),
                SubmittedBy = dto.SubmitImmediately ? access.Actor : null,
                SubmittedAt = dto.SubmitImmediately ? now : null,
                CreatedBy = access.Actor,
                UpdatedBy = access.Actor,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.LogisticsTripExpenses.Add(entity);
            await _context.SaveChangesAsync(ct);

            await _repository.RecordExpenseHistoryAsync(
                access.OrganizationId, entity.Id, dto.SubmitImmediately ? "CREATED_AND_SUBMITTED" : "CREATED",
                null, status, access.Actor, dto.Description, dto.Remarks, ct);

            await _auditLogService.LogCreateAsync("LogisticsExpenses", nameof(TripExpense), entity.Id.ToString(),
                $"Created expense {entity.ExpenseCode} ({entity.Amount:F2} {entity.CurrencyCode})", new { entity.ExpenseCode, entity.Amount }, user: user);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            return await GetExpenseByIdAsync(user, entity.Id, ct);
        }

        public async Task<TripExpenseDetailDto> UpdateExpenseAsync(
            ClaimsPrincipal user,
            int id,
            UpdateTripExpenseDto dto,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, dto.BranchId, ct);

            var entity = await _context.LogisticsTripExpenses
                .FirstOrDefaultAsync(e => e.OrganizationId == access.OrganizationId && e.Id == id && !e.IsDeleted && !e.IsVoid, ct)
                ?? throw new KeyNotFoundException("Trip expense not found.");

            _accessResolver.EnsureBranchAccess(access, entity.BranchId, "trip expense");

            if (entity.ActiveSettlementId.HasValue || entity.SettlementStatus != "UNSETTLED")
                throw new LogisticsExpenseConflictException("Cannot update an expense already included in a settlement.");

            if (entity.ApprovalStatus != "DRAFT" && entity.ApprovalStatus != "REJECTED")
                throw new LogisticsExpenseConflictException($"Only DRAFT or REJECTED expenses can be edited (current status: {entity.ApprovalStatus}).");

            var trip = await _repository.GetTripAsync(access.OrganizationId, dto.TripId, ct)
                ?? throw new InvalidOperationException("Trip not found in this organization.");
            if (string.Equals(trip.TripStatus, "CANCELLED", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Cannot attach expense to a cancelled trip.");

            int? targetBranchId = _accessResolver.ValidateAndGetEffectiveBranchId(access, dto.BranchId ?? trip.BranchId);
            int? targetDriverId = dto.DriverId ?? trip.DriverProfileId;
            int? targetVehicleId = dto.VehicleId ?? trip.VehicleId;

            await _repository.ValidateTripDriverVehicleBranchAsync(
                access, dto.TripId, tripRequired: true, targetDriverId, driverRequired: false, targetVehicleId, targetBranchId, ct);

            var (catId, catType, _) = await ResolveExpenseCategoryAsync(access.OrganizationId, dto.ExpenseCategoryId, dto.ExpenseCategory, ct);
            await EnsureNoDuplicateExpenseReferencesAsync(access.OrganizationId, id, dto.ReferenceNumber, dto.ReceiptNumber, ct);

            var prevStatus = entity.ApprovalStatus;
            decimal baseAmt = Math.Round(dto.Amount, 2, MidpointRounding.AwayFromZero);
            decimal taxAmt = Math.Round(dto.TaxAmount, 2, MidpointRounding.AwayFromZero);

            entity.TripId = trip.Id;
            entity.DriverProfileId = targetDriverId;
            entity.VehicleId = targetVehicleId;
            entity.BranchId = targetBranchId;
            entity.ExpenseCategoryId = catId;
            entity.ExpenseCategory = catType;
            entity.ExpenseDate = (dto.ExpenseDate ?? entity.ExpenseDate).Date;
            entity.Description = dto.Description?.Trim();
            entity.BaseAmount = baseAmt;
            entity.TaxAmount = taxAmt;
            entity.Amount = Math.Round(baseAmt + taxAmt, 2, MidpointRounding.AwayFromZero);
            if (!string.IsNullOrWhiteSpace(dto.CurrencyCode))
                entity.CurrencyCode = dto.CurrencyCode.Trim().ToUpperInvariant();
            entity.PaymentMode = NormalizePaymentMode(dto.PaymentMode);
            entity.PaidBy = NormalizePaidBy(dto.PaidBy);
            entity.VendorName = dto.VendorName?.Trim();
            entity.ReferenceNumber = dto.ReferenceNumber?.Trim();
            entity.ReceiptNumber = dto.ReceiptNumber?.Trim();
            entity.ReceiptDocumentId = dto.ReceiptDocumentId ?? entity.ReceiptDocumentId;
            entity.Notes = dto.Remarks?.Trim();
            entity.ApprovalStatus = "DRAFT";
            entity.RejectionReason = null;
            entity.UpdatedBy = access.Actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _repository.RecordExpenseHistoryAsync(
                access.OrganizationId, entity.Id, "UPDATED", prevStatus, entity.ApprovalStatus,
                access.Actor, dto.Description, dto.Remarks, ct);

            await _context.SaveChangesAsync(ct);
            return await GetExpenseByIdAsync(user, entity.Id, ct);
        }

        public async Task DeleteExpenseAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);

            var entity = await _context.LogisticsTripExpenses
                .FirstOrDefaultAsync(e => e.OrganizationId == access.OrganizationId && e.Id == id && !e.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Trip expense not found.");

            _accessResolver.EnsureBranchAccess(access, entity.BranchId, "trip expense");

            if (entity.ApprovalStatus != "DRAFT")
                throw new LogisticsExpenseConflictException($"Only DRAFT expenses can be deleted (current status: {entity.ApprovalStatus}).");

            if (entity.ActiveSettlementId.HasValue)
                throw new LogisticsExpenseConflictException("Cannot delete an expense linked to a settlement.");

            bool hasActiveAdjustment = await _context.LogisticsAdvanceAdjustments.AsNoTracking()
                .AnyAsync(a => a.OrganizationId == access.OrganizationId && a.TripExpenseId == id && !a.IsReversed, ct);
            if (hasActiveAdjustment)
                throw new LogisticsExpenseConflictException("Cannot delete an expense with active advance adjustments.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedBy = access.Actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _repository.RecordExpenseHistoryAsync(
                access.OrganizationId, entity.Id, "DELETED", "DRAFT", "DELETED", access.Actor, "Draft expense deleted", null, ct);

            await _context.SaveChangesAsync(ct);
        }

        public async Task<TripExpenseDetailDto> SubmitExpenseAsync(
            ClaimsPrincipal user, int id, ExpenseWorkflowActionDto? action, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var entity = await _context.LogisticsTripExpenses
                .Include(e => e.Category)
                .FirstOrDefaultAsync(e => e.OrganizationId == access.OrganizationId && e.Id == id && !e.IsDeleted && !e.IsVoid, ct)
                ?? throw new KeyNotFoundException("Trip expense not found.");

            _accessResolver.EnsureBranchAccess(access, entity.BranchId, "trip expense");

            if (entity.ApprovalStatus != "DRAFT" && entity.ApprovalStatus != "REJECTED")
                throw new LogisticsExpenseConflictException($"Only DRAFT or REJECTED expenses can be submitted (current status: {entity.ApprovalStatus}).");

            if (entity.Category?.RequiresReceipt == true &&
                !entity.ReceiptDocumentId.HasValue &&
                string.IsNullOrWhiteSpace(entity.ReceiptNumber))
            {
                throw new InvalidOperationException("A receipt document or receipt number is mandatory for this expense category.");
            }

            var prev = entity.ApprovalStatus;
            entity.ApprovalStatus = "SUBMITTED";
            entity.SubmittedBy = access.Actor;
            entity.SubmittedAt = DateTime.UtcNow;
            entity.RejectionReason = null;
            entity.UpdatedBy = access.Actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _repository.RecordExpenseHistoryAsync(
                access.OrganizationId, entity.Id, "SUBMITTED", prev, "SUBMITTED", access.Actor, action?.Comments, action?.Remarks, ct);

            await _context.SaveChangesAsync(ct);
            return await GetExpenseByIdAsync(user, entity.Id, ct);
        }

        public async Task<TripExpenseDetailDto> ApproveExpenseAsync(
            ClaimsPrincipal user, int id, ExpenseWorkflowActionDto? action, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var entity = await _context.LogisticsTripExpenses
                .FirstOrDefaultAsync(e => e.OrganizationId == access.OrganizationId && e.Id == id && !e.IsDeleted && !e.IsVoid, ct)
                ?? throw new KeyNotFoundException("Trip expense not found.");

            _accessResolver.EnsureBranchAccess(access, entity.BranchId, "trip expense");

            if (entity.ApprovalStatus != "SUBMITTED")
                throw new LogisticsExpenseConflictException($"Only SUBMITTED expenses can be approved (current status: {entity.ApprovalStatus}).");

            var prev = entity.ApprovalStatus;
            entity.ApprovalStatus = "APPROVED";
            entity.ApprovedBy = access.Actor;
            entity.ApprovedAt = DateTime.UtcNow;
            entity.UpdatedBy = access.Actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _repository.RecordExpenseHistoryAsync(
                access.OrganizationId, entity.Id, "APPROVED", prev, "APPROVED", access.Actor, action?.Comments, action?.Remarks, ct);

            await _auditLogService.LogActionAsync("APPROVE", "LogisticsExpenses", nameof(TripExpense), entity.Id.ToString(),
                $"Approved expense {entity.ExpenseCode}", user: user);

            await _context.SaveChangesAsync(ct);
            return await GetExpenseByIdAsync(user, entity.Id, ct);
        }

        public async Task<TripExpenseDetailDto> RejectExpenseAsync(
            ClaimsPrincipal user, int id, ExpenseWorkflowActionDto action, CancellationToken ct = default)
        {
            var reason = action?.Reason ?? action?.Comments ?? action?.Remarks;
            if (string.IsNullOrWhiteSpace(reason))
                throw new InvalidOperationException("Rejection reason is required.");

            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var entity = await _context.LogisticsTripExpenses
                .FirstOrDefaultAsync(e => e.OrganizationId == access.OrganizationId && e.Id == id && !e.IsDeleted && !e.IsVoid, ct)
                ?? throw new KeyNotFoundException("Trip expense not found.");

            _accessResolver.EnsureBranchAccess(access, entity.BranchId, "trip expense");

            if (entity.ApprovalStatus != "SUBMITTED")
                throw new LogisticsExpenseConflictException($"Only SUBMITTED expenses can be rejected (current status: {entity.ApprovalStatus}).");

            var prev = entity.ApprovalStatus;
            entity.ApprovalStatus = "REJECTED";
            entity.RejectedBy = access.Actor;
            entity.RejectedAt = DateTime.UtcNow;
            entity.RejectionReason = reason.Trim();
            entity.UpdatedBy = access.Actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _repository.RecordExpenseHistoryAsync(
                access.OrganizationId, entity.Id, "REJECTED", prev, "REJECTED", access.Actor, entity.RejectionReason, action?.Remarks, ct);

            await _context.SaveChangesAsync(ct);
            return await GetExpenseByIdAsync(user, entity.Id, ct);
        }

        public async Task<List<ExpenseApprovalHistoryDto>> GetExpenseHistoryAsync(ClaimsPrincipal user, int id, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var exp = await _context.LogisticsTripExpenses.AsNoTracking()
                .Where(e => e.OrganizationId == access.OrganizationId && e.Id == id && !e.IsDeleted)
                .Select(e => new { e.Id, e.BranchId })
                .FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Trip expense not found.");

            _accessResolver.EnsureBranchAccess(access, exp.BranchId, "trip expense");

            return await _context.LogisticsExpenseApprovalHistories.AsNoTracking()
                .Where(h => h.OrganizationId == access.OrganizationId && h.ExpenseId == id)
                .OrderByDescending(h => h.ActionAt)
                .Select(h => new ExpenseApprovalHistoryDto
                {
                    Id = h.Id,
                    ExpenseId = h.ExpenseId,
                    Action = h.Action,
                    PreviousStatus = h.PreviousStatus,
                    NewStatus = h.NewStatus,
                    ActionBy = h.ActionBy,
                    ActionAt = h.ActionAt,
                    Comments = h.Comments,
                    Remarks = h.Remarks
                })
                .ToListAsync(ct);
        }

        public Task<ExpenseStatisticsDto> GetExpenseStatisticsAsync(
            ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default)
            => GetExpenseSummaryAsync(user, query, ct);

        public async Task<List<ExpenseAttachmentDto>> GetExpenseAttachmentsAsync(
            ClaimsPrincipal user, int expenseId, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var exp = await _context.LogisticsTripExpenses.AsNoTracking()
                .Where(e => e.OrganizationId == access.OrganizationId && e.Id == expenseId && !e.IsDeleted)
                .Select(e => new { e.Id, e.BranchId, e.ReceiptDocumentId })
                .FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Trip expense not found.");

            _accessResolver.EnsureBranchAccess(access, exp.BranchId, "trip expense");

            var catTag = $"EXPENSE_{expenseId}";
            return await _context.FileStorage.AsNoTracking()
                .Where(f => f.Company_Id == access.OrganizationId && f.IsActive &&
                            (f.ModuleName == "LogisticsExpenses" && f.FileCategory == catTag ||
                             exp.ReceiptDocumentId.HasValue && f.FileId == exp.ReceiptDocumentId.Value))
                .OrderByDescending(f => f.UploadedDate)
                .Select(f => new ExpenseAttachmentDto
                {
                    FileId = f.FileId,
                    FileName = f.OriginalFileName,
                    MimeType = f.MimeType,
                    FileSize = f.FileSize,
                    FileCategory = f.FileCategory,
                    UploadedBy = f.UploadedBy,
                    UploadedDate = f.UploadedDate
                })
                .ToListAsync(ct);
        }

        public async Task<ExpenseAttachmentDto> UploadExpenseReceiptAsync(
            ClaimsPrincipal user,
            int expenseId,
            IFormFile file,
            string? category,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var exp = await _context.LogisticsTripExpenses
                .FirstOrDefaultAsync(e => e.OrganizationId == access.OrganizationId && e.Id == expenseId && !e.IsDeleted && !e.IsVoid, ct)
                ?? throw new KeyNotFoundException("Trip expense not found.");

            _accessResolver.EnsureBranchAccess(access, exp.BranchId, "trip expense");
            if (exp.SettlementStatus == "SETTLED")
                throw new LogisticsExpenseConflictException("Cannot attach receipts to a settled expense.");

            var stored = await _repository.StoreDocumentAsync(file, access.OrganizationId, $"EXPENSE_{expenseId}", access.Actor, ct);
            if (!exp.ReceiptDocumentId.HasValue)
            {
                exp.ReceiptDocumentId = stored.FileId;
                exp.UpdatedBy = access.Actor;
                exp.UpdatedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync(ct);
            }

            await _repository.RecordExpenseHistoryAsync(
                access.OrganizationId, exp.Id, "RECEIPT_UPLOADED", exp.ApprovalStatus, exp.ApprovalStatus,
                access.Actor, $"Uploaded receipt {stored.OriginalFileName}", category, ct);
            await _context.SaveChangesAsync(ct);

            return new ExpenseAttachmentDto
            {
                FileId = stored.FileId,
                FileName = stored.OriginalFileName,
                MimeType = stored.MimeType,
                FileSize = stored.FileSize,
                FileCategory = stored.FileCategory,
                UploadedBy = stored.UploadedBy,
                UploadedDate = stored.UploadedDate
            };
        }

        public async Task<(string FileName, string ContentType, byte[] Bytes)> DownloadExpenseReceiptAsync(
            ClaimsPrincipal user,
            int expenseId,
            int? fileId = null,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var exp = await _context.LogisticsTripExpenses.AsNoTracking()
                .Where(e => e.OrganizationId == access.OrganizationId && e.Id == expenseId && !e.IsDeleted)
                .Select(e => new { e.Id, e.BranchId, e.ReceiptDocumentId })
                .FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Trip expense not found.");

            _accessResolver.EnsureBranchAccess(access, exp.BranchId, "trip expense");

            int targetFileId = fileId ?? exp.ReceiptDocumentId
                ?? throw new KeyNotFoundException("No receipt document attached to this expense.");

            // Verify document belongs to this expense or this tenant's LogisticsExpenses store
            var (meta, bytes) = await _repository.LoadDocumentAsync(access.OrganizationId, targetFileId, ct);
            if (meta.ModuleName == "LogisticsExpenses" && meta.FileCategory.StartsWith("EXPENSE_", StringComparison.Ordinal) &&
                meta.FileCategory != $"EXPENSE_{expenseId}" && exp.ReceiptDocumentId != targetFileId)
            {
                throw new LogisticsReportForbiddenException("Document does not belong to the requested expense.");
            }

            return (meta.OriginalFileName, meta.MimeType, bytes);
        }

        // ================= PRIVATE HELPERS =================

        private IQueryable<TripExpense> BuildFilteredExpensesQuery(
            int organizationId,
            int? effectiveBranchId,
            LogisticsExpenseQueryDto query)
        {
            var q = _context.LogisticsTripExpenses.AsNoTracking()
                .Where(e => e.OrganizationId == organizationId && !e.IsDeleted && !e.IsVoid);

            if (effectiveBranchId.HasValue) q = q.Where(e => e.BranchId == effectiveBranchId.Value);
            if (query.TripId.HasValue) q = q.Where(e => e.TripId == query.TripId.Value);
            if (query.DriverId.HasValue) q = q.Where(e => e.DriverProfileId == query.DriverId.Value);
            if (query.VehicleId.HasValue) q = q.Where(e => e.VehicleId == query.VehicleId.Value);
            if (query.EffectiveFromUtc.HasValue) q = q.Where(e => e.ExpenseDate >= query.EffectiveFromUtc.Value);
            if (query.EffectiveToExclusiveUtc.HasValue) q = q.Where(e => e.ExpenseDate < query.EffectiveToExclusiveUtc.Value);

            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                var st = query.Status.Trim().ToUpperInvariant();
                q = q.Where(e => e.ApprovalStatus == st || e.SettlementStatus == st);
            }

            if (!string.IsNullOrWhiteSpace(query.Category))
            {
                var cat = query.Category.Trim().ToUpperInvariant();
                q = q.Where(e => e.ExpenseCategory == cat);
            }

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                q = q.Where(e =>
                    e.ExpenseCode.ToLower().Contains(term) ||
                    (e.Description != null && e.Description.ToLower().Contains(term)) ||
                    (e.VendorName != null && e.VendorName.ToLower().Contains(term)) ||
                    (e.ReceiptNumber != null && e.ReceiptNumber.ToLower().Contains(term)) ||
                    e.ExpenseCategory.ToLower().Contains(term));
            }

            return q;
        }

        private static IQueryable<TripExpense> ApplyExpenseSorting(IQueryable<TripExpense> q, string? sortBy, bool desc)
        {
            return (sortBy ?? "expensedate").Trim().ToLowerInvariant() switch
            {
                "expensenumber" or "expensecode" => desc ? q.OrderByDescending(e => e.ExpenseCode).ThenByDescending(e => e.Id) : q.OrderBy(e => e.ExpenseCode).ThenBy(e => e.Id),
                "amount" or "totalamount" => desc ? q.OrderByDescending(e => e.Amount).ThenByDescending(e => e.Id) : q.OrderBy(e => e.Amount).ThenBy(e => e.Id),
                "status" or "approvalstatus" => desc ? q.OrderByDescending(e => e.ApprovalStatus).ThenByDescending(e => e.Id) : q.OrderBy(e => e.ApprovalStatus).ThenBy(e => e.Id),
                _ => desc ? q.OrderByDescending(e => e.ExpenseDate).ThenByDescending(e => e.Id) : q.OrderBy(e => e.ExpenseDate).ThenBy(e => e.Id)
            };
        }

        private async Task<List<TripExpenseDetailDto>> MapExpenseDtosAsync(
            int organizationId,
            List<TripExpense> expenses,
            CancellationToken ct)
        {
            if (expenses.Count == 0) return new List<TripExpenseDetailDto>();

            var driverMap = await _repository.GetDriverNameMapAsync(organizationId, ct);
            var vehicleMap = await _repository.GetVehicleNumberMapAsync(organizationId, ct);
            var tripMap = await _repository.GetTripNumberMapAsync(organizationId, ct);
            var branchMap = await _repository.GetBranchNameMapAsync(organizationId, ct);
            var catIds = expenses.Where(e => e.ExpenseCategoryId.HasValue).Select(e => e.ExpenseCategoryId!.Value).Distinct().ToList();
            var catMap = catIds.Count == 0
                ? new Dictionary<int, string>()
                : await _context.LogisticsExpenseCategories.AsNoTracking()
                    .Where(c => c.OrganizationId == organizationId && catIds.Contains(c.Id))
                    .ToDictionaryAsync(c => c.Id, c => c.CategoryName, ct);

            return expenses.Select(e =>
            {
                decimal baseAmt = e.BaseAmount > 0m || e.TaxAmount > 0m ? e.BaseAmount : Math.Max(0m, e.Amount - e.TaxAmount);
                return new TripExpenseDetailDto
                {
                    Id = e.Id,
                    ExpenseNumber = e.ExpenseCode,
                    TripId = e.TripId,
                    TripNumber = tripMap.TryGetValue(e.TripId, out var tn) ? tn : string.Empty,
                    DriverId = e.DriverProfileId,
                    DriverName = e.DriverProfileId.HasValue && driverMap.TryGetValue(e.DriverProfileId.Value, out var drv) ? drv.Name : null,
                    VehicleId = e.VehicleId,
                    VehicleNumber = e.VehicleId.HasValue && vehicleMap.TryGetValue(e.VehicleId.Value, out var vn) ? vn : null,
                    BranchId = e.BranchId,
                    BranchName = e.BranchId.HasValue && branchMap.TryGetValue(e.BranchId.Value, out var bn) ? bn : null,
                    ExpenseCategoryId = e.ExpenseCategoryId,
                    CategoryName = e.ExpenseCategoryId.HasValue && catMap.TryGetValue(e.ExpenseCategoryId.Value, out var cn) ? cn : e.ExpenseCategory,
                    ExpenseCategory = e.ExpenseCategory,
                    ExpenseDate = e.ExpenseDate,
                    Description = e.Description ?? e.Notes,
                    Amount = baseAmt,
                    TaxAmount = e.TaxAmount,
                    TotalAmount = e.Amount,
                    CurrencyCode = e.CurrencyCode,
                    PaymentMode = e.PaymentMode,
                    PaidBy = e.PaidBy,
                    VendorName = e.VendorName,
                    ReferenceNumber = e.ReferenceNumber,
                    ReceiptNumber = e.ReceiptNumber,
                    ReceiptDocumentId = e.ReceiptDocumentId,
                    ApprovalStatus = e.ApprovalStatus,
                    SettlementStatus = e.SettlementStatus,
                    ActiveSettlementId = e.ActiveSettlementId,
                    SubmittedBy = e.SubmittedBy,
                    SubmittedAt = e.SubmittedAt,
                    ApprovedBy = e.ApprovedBy,
                    ApprovedAt = e.ApprovedAt,
                    RejectedBy = e.RejectedBy,
                    RejectedAt = e.RejectedAt,
                    RejectionReason = e.RejectionReason,
                    Remarks = e.Notes,
                    CreatedBy = e.CreatedBy,
                    CreatedAt = e.CreatedAt
                };
            }).ToList();
        }

        private async Task<(int? catId, string catType, bool requiresReceipt)> ResolveExpenseCategoryAsync(
            int organizationId,
            int? categoryId,
            string? fallbackType,
            CancellationToken ct)
        {
            if (categoryId.HasValue)
            {
                var cat = await _context.LogisticsExpenseCategories.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.OrganizationId == organizationId && c.Id == categoryId.Value && !c.IsDeleted, ct)
                    ?? throw new InvalidOperationException("Expense category not found in this organization.");

                if (!cat.IsActive)
                    throw new InvalidOperationException($"Expense category '{cat.CategoryName}' is inactive.");

                return (cat.Id, cat.ExpenseType, cat.RequiresReceipt);
            }

            var expType = NormalizeExpenseType(fallbackType ?? "OTHER");
            return (null, expType, false);
        }

        private async Task EnsureNoDuplicateExpenseReferencesAsync(
            int organizationId,
            int? excludeExpenseId,
            string? refNumber,
            string? receiptNumber,
            CancellationToken ct)
        {
            if (!string.IsNullOrWhiteSpace(refNumber))
            {
                var r = refNumber.Trim();
                bool dupRef = await _context.LogisticsTripExpenses.AsNoTracking()
                    .AnyAsync(e => e.OrganizationId == organizationId &&
                                   !e.IsDeleted && !e.IsVoid &&
                                   e.ApprovalStatus != "REJECTED" &&
                                   e.ApprovalStatus != "CANCELLED" &&
                                   (excludeExpenseId == null || e.Id != excludeExpenseId.Value) &&
                                   e.ReferenceNumber == r, ct);
                if (dupRef)
                    throw new LogisticsExpenseConflictException($"Duplicate expense reference number '{r}'.");
            }

            if (!string.IsNullOrWhiteSpace(receiptNumber))
            {
                var rc = receiptNumber.Trim();
                bool dupRcpt = await _context.LogisticsTripExpenses.AsNoTracking()
                    .AnyAsync(e => e.OrganizationId == organizationId &&
                                   !e.IsDeleted && !e.IsVoid &&
                                   e.ApprovalStatus != "REJECTED" &&
                                   e.ApprovalStatus != "CANCELLED" &&
                                   (excludeExpenseId == null || e.Id != excludeExpenseId.Value) &&
                                   e.ReceiptNumber == rc, ct);
                if (dupRcpt)
                    throw new LogisticsExpenseConflictException($"Duplicate receipt number '{rc}'.");
            }
        }

        private static string NormalizeExpenseType(string expenseType)
        {
            var upper = expenseType.Trim().ToUpperInvariant();
            if (!AllowedExpenseTypes.Contains(upper))
                throw new InvalidOperationException($"Unsupported expense type '{expenseType}'. Allowed: {string.Join(", ", AllowedExpenseTypes)}.");
            return upper;
        }

        private static string NormalizePaymentMode(string mode)
        {
            var upper = mode.Trim().ToUpperInvariant();
            if (!AllowedPaymentModes.Contains(upper))
                throw new InvalidOperationException($"Unsupported payment mode '{mode}'.");
            return upper;
        }

        private static string NormalizePaidBy(string paidBy)
        {
            var upper = paidBy.Trim().ToUpperInvariant();
            if (!AllowedPaidBy.Contains(upper))
                throw new InvalidOperationException("PaidBy must be 'DRIVER' or 'COMPANY'.");
            return upper;
        }

        private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginTransactionIfSupportedAsync(CancellationToken ct)
        {
            if (_context.Database.IsRelational() && _context.Database.CurrentTransaction == null)
                return await _context.Database.BeginTransactionAsync(ct);
            return null;
        }

        private static ExpensePagedResponseDto<T> BuildPagedResponse<T>(List<T> data, int page, int pageSize, int total, string message) => new()
        {
            Success = true,
            Message = message,
            Data = data,
            Pagination = new ExpensePaginationMetaDto
            {
                Page = page,
                PageSize = pageSize,
                TotalRecords = total,
                TotalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize)
            }
        };
    }
}
