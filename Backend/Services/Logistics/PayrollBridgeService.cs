using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class PayrollBridgeService : IPayrollBridgeService
    {
        private readonly AppDbContext _context;
        private readonly ILogisticsBillingAccessResolver _accessResolver;
        private readonly IAuditLogService _auditLogService;

        public PayrollBridgeService(
            AppDbContext context,
            ILogisticsBillingAccessResolver accessResolver,
            IAuditLogService auditLogService)
        {
            _context = context;
            _accessResolver = accessResolver;
            _auditLogService = auditLogService;
        }

        public async Task<PayrollTransferPreviewDto> PreviewTransferAsync(
            ClaimsPrincipal user,
            PayrollTransferPreviewRequestDto request,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var (periodKey, monthName, year) = ParseAndValidatePeriod(request.PayrollPeriod);
            var sourceType = NormalizeSourceType(request.SourceType);
            var transferType = NormalizeTransferType(request.TransferType);

            var (settlement, driver, employee, amount, eligibilityMsg) =
                await ResolveAndValidateSourceAsync(access, sourceType, request.SourceId, transferType, monthName, year, ct);

            var existing = await _context.LogisticsPayrollTransferLogs
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.OrganizationId == access.OrganizationId &&
                    x.EmployeeId == employee.Employee_Id &&
                    x.SourceType == sourceType &&
                    x.SourceId == request.SourceId &&
                    x.TransferType == transferType &&
                    x.PayrollPeriod == periodKey, ct);

            bool alreadyTransferred = existing != null && existing.Status == "TRANSFERRED";
            bool eligible = eligibilityMsg == null && !alreadyTransferred && amount > 0m;
            if (alreadyTransferred)
                eligibilityMsg = $"Already transferred under reference {existing!.ReferenceNumber}.";

            return new PayrollTransferPreviewDto
            {
                OrganizationId = access.OrganizationId,
                DriverProfileId = driver.Id,
                EmployeeId = employee.Employee_Id,
                EmployeeName = employee.Name ?? employee.Employee_Id,
                SourceType = sourceType,
                SourceId = request.SourceId,
                SourceReference = settlement.SettlementNumber,
                TransferType = transferType,
                Amount = amount,
                PayrollMonth = monthName,
                PayrollYear = year,
                PayrollPeriod = periodKey,
                AlreadyTransferred = alreadyTransferred,
                IsEligible = eligible,
                EligibilityMessage = eligibilityMsg
            };
        }

        public async Task<PayrollTransferLogDto> TransferAsync(
            ClaimsPrincipal user,
            PayrollTransferRequestDto request,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var (periodKey, monthName, year) = ParseAndValidatePeriod(request.PayrollPeriod);
            var sourceType = NormalizeSourceType(request.SourceType);
            var transferType = NormalizeTransferType(request.TransferType);

            var (settlement, driver, employee, amount, eligibilityMsg) =
                await ResolveAndValidateSourceAsync(access, sourceType, request.SourceId, transferType, monthName, year, ct);

            if (eligibilityMsg != null)
                throw new InvalidOperationException(eligibilityMsg);

            if (amount <= 0m)
                throw new InvalidOperationException($"Transfer amount for {transferType} must be greater than zero.");

            await using var tx = await BeginTransactionIfSupportedAsync(ct);
            try
            {
                var existing = await _context.LogisticsPayrollTransferLogs
                    .FirstOrDefaultAsync(x =>
                        x.OrganizationId == access.OrganizationId &&
                        x.EmployeeId == employee.Employee_Id &&
                        x.SourceType == sourceType &&
                        x.SourceId == request.SourceId &&
                        x.TransferType == transferType &&
                        x.PayrollPeriod == periodKey, ct);

                if (existing != null)
                {
                    if (existing.Status == "TRANSFERRED")
                    {
                        if (tx != null) await tx.CommitAsync(ct);
                        return MapDto(existing, wasDuplicate: true);
                    }

                    // Existing FAILED/PENDING row -> retry inside transaction
                    return await ExecuteTransferCoreAsync(access, existing, employee, amount, monthName, year, request.Notes, tx, ct);
                }

                var refNo = $"PTR-{access.OrganizationId}-{year}{GetMonthNumber(monthName):00}-{request.SourceId}-{transferType[..3]}";
                var log = new PayrollTransferLog
                {
                    OrganizationId = access.OrganizationId,
                    DriverProfileId = driver.Id,
                    EmployeeId = employee.Employee_Id,
                    SourceType = sourceType,
                    SourceId = request.SourceId,
                    TransferType = transferType,
                    Amount = amount,
                    PayrollMonth = monthName,
                    PayrollYear = year,
                    PayrollPeriod = periodKey,
                    Status = "PENDING",
                    ReferenceNumber = refNo,
                    AttemptCount = 0,
                    Notes = request.Notes?.Trim(),
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                _context.LogisticsPayrollTransferLogs.Add(log);
                await _context.SaveChangesAsync(ct);

                return await ExecuteTransferCoreAsync(access, log, employee, amount, monthName, year, request.Notes, tx, ct);
            }
            catch (DbUpdateException)
            {
                if (tx != null) await tx.RollbackAsync(ct);

                var concurrent = await _context.LogisticsPayrollTransferLogs
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x =>
                        x.OrganizationId == access.OrganizationId &&
                        x.EmployeeId == employee.Employee_Id &&
                        x.SourceType == sourceType &&
                        x.SourceId == request.SourceId &&
                        x.TransferType == transferType &&
                        x.PayrollPeriod == periodKey, ct);

                if (concurrent != null && concurrent.Status == "TRANSFERRED")
                    return MapDto(concurrent, wasDuplicate: true);

                throw new InvalidOperationException("Concurrent payroll transfer detected for this settlement and period.");
            }
        }

        public async Task<PayrollTransferLogDto> RetryFailedTransferAsync(
            ClaimsPrincipal user,
            int transferLogId,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            await using var tx = await BeginTransactionIfSupportedAsync(ct);

            var log = await _context.LogisticsPayrollTransferLogs
                .FirstOrDefaultAsync(x => x.Id == transferLogId && x.OrganizationId == access.OrganizationId, ct)
                ?? throw new KeyNotFoundException("Payroll transfer log not found.");

            if (log.Status == "TRANSFERRED")
            {
                if (tx != null) await tx.CommitAsync(ct);
                return MapDto(log, wasDuplicate: true);
            }

            if (log.Status != "FAILED" && log.Status != "PENDING")
                throw new InvalidOperationException($"Transfer log in status '{log.Status}' cannot be retried.");

            var (_, _, employee, amount, eligibilityMsg) =
                await ResolveAndValidateSourceAsync(access, log.SourceType, log.SourceId, log.TransferType, log.PayrollMonth, log.PayrollYear, ct);

            if (eligibilityMsg != null)
            {
                log.AttemptCount += 1;
                log.LastAttemptAt = DateTime.UtcNow;
                log.Status = "FAILED";
                log.FailureReason = eligibilityMsg;
                log.UpdatedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync(ct);
                if (tx != null) await tx.CommitAsync(ct);
                throw new InvalidOperationException(eligibilityMsg);
            }

            return await ExecuteTransferCoreAsync(access, log, employee, amount, log.PayrollMonth, log.PayrollYear, log.Notes, tx, ct);
        }

        public async Task<List<PayrollTransferLogDto>> GetTransferHistoryAsync(
            ClaimsPrincipal user,
            string? payrollPeriod = null,
            string? employeeId = null,
            CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var query = _context.LogisticsPayrollTransferLogs
                .AsNoTracking()
                .Where(x => x.OrganizationId == access.OrganizationId);

            if (!string.IsNullOrWhiteSpace(payrollPeriod))
            {
                var p = payrollPeriod.Trim();
                query = query.Where(x => x.PayrollPeriod == p);
            }

            if (!string.IsNullOrWhiteSpace(employeeId))
            {
                var emp = employeeId.Trim();
                query = query.Where(x => x.EmployeeId == emp);
            }

            var items = await query.OrderByDescending(x => x.Id).Take(200).ToListAsync(ct);
            return items.Select(x => MapDto(x, wasDuplicate: false)).ToList();
        }

        private async Task<PayrollTransferLogDto> ExecuteTransferCoreAsync(
            LogisticsBillingAccessContext access,
            PayrollTransferLog log,
            Employee employee,
            decimal amount,
            string monthName,
            int year,
            string? notes,
            IDbContextTransaction? tx,
            CancellationToken ct)
        {
            var now = DateTime.UtcNow;
            log.AttemptCount += 1;
            log.LastAttemptAt = now;
            log.UpdatedAt = now;
            if (!string.IsNullOrWhiteSpace(notes))
                log.Notes = notes.Trim();

            try
            {
                // Verify EmployeeSalaryStructure exists for this employee before applying adjustment
                var salaryStructure = await _context.EmployeeSalaryStructures
                    .Where(s => s.Employee_Id == employee.Employee_Id && s.IsActive)
                    .OrderByDescending(s => s.EffectiveFrom)
                    .FirstOrDefaultAsync(ct);

                if (salaryStructure == null)
                {
                    log.Status = "FAILED";
                    log.FailureReason = $"No active EmployeeSalaryStructure found for employee '{employee.Employee_Id}'.";
                    await _context.SaveChangesAsync(ct);
                    if (tx != null) await tx.CommitAsync(ct);
                    throw new InvalidOperationException(log.FailureReason);
                }

                // Apply earning/deduction safely to active salary structure without directly fabricating PaySlip PDFs
                if (log.TransferType == "EARNING")
                {
                    salaryStructure.SpecialAllowance = Math.Round(salaryStructure.SpecialAllowance + amount, 2, MidpointRounding.AwayFromZero);
                }
                else
                {
                    salaryStructure.OtherDeduction = Math.Round(salaryStructure.OtherDeduction + amount, 2, MidpointRounding.AwayFromZero);
                }
                salaryStructure.UpdatedAt = now;

                log.Amount = amount;
                log.Status = "TRANSFERRED";
                log.TransferredAt = now;
                log.FailureReason = null;

                await _context.SaveChangesAsync(ct);

                await _auditLogService.LogActionAsync(
                    action: "LOGISTICS_PAYROLL_TRANSFER",
                    module: "ExpensesAndSettlements",
                    entityName: "PayrollTransferLog",
                    entityId: log.Id.ToString(),
                    description: $"Transferred {log.TransferType} {log.Amount:0.00} for Employee {employee.Employee_Id} ({monthName} {year}), Ref={log.ReferenceNumber}");

                if (tx != null) await tx.CommitAsync(ct);
                return MapDto(log, wasDuplicate: false);
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (tx != null) await tx.RollbackAsync(ct);
                throw new InvalidOperationException($"Payroll transfer failed: {ex.Message}", ex);
            }
        }

        private async Task<(DriverSettlement Settlement, DriverProfile Driver, Employee Employee, decimal Amount, string? Error)>
            ResolveAndValidateSourceAsync(
                LogisticsBillingAccessContext access,
                string sourceType,
                int sourceId,
                string transferType,
                string monthName,
                int year,
                CancellationToken ct)
        {
            if (sourceType != "DRIVER_SETTLEMENT")
                throw new InvalidOperationException($"Unsupported SourceType '{sourceType}'. Only DRIVER_SETTLEMENT is supported.");

            var settlement = await _context.LogisticsDriverSettlements
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == sourceId && s.OrganizationId == access.OrganizationId && !s.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Driver settlement not found in your organization.");

            _accessResolver.EnsureBranchAccess(access, settlement.BranchId, "DriverSettlement");

            var driver = await _context.LogisticsDriverProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == settlement.DriverProfileId && d.OrganizationId == access.OrganizationId && !d.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Driver profile not found in your organization.");

            var employee = await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Employee_Id == driver.EmployeeId && e.OrganizationId == access.OrganizationId, ct)
                ?? throw new KeyNotFoundException($"Employee '{driver.EmployeeId}' not found in your organization.");

            decimal amount = transferType == "EARNING" ? settlement.NetPayable : settlement.NetRecoverable;

            string? error = null;
            if (settlement.SettlementStatus != "APPROVED" && settlement.SettlementStatus != "CLOSED")
            {
                error = $"Settlement '{settlement.SettlementNumber}' must be APPROVED or CLOSED before payroll transfer (current: {settlement.SettlementStatus}).";
            }
            else if (!string.Equals(employee.Status?.Trim(), "Active", StringComparison.OrdinalIgnoreCase))
            {
                error = $"Employee '{employee.Employee_Id}' is not Active.";
            }
            else
            {
                var monthNum = GetMonthNumber(monthName);
                var periodStart = new DateTime(year, monthNum, 1);
                if (employee.JoiningDate != default)
                {
                    var joinStart = new DateTime(employee.JoiningDate.Year, employee.JoiningDate.Month, 1);
                    if (periodStart < joinStart)
                        error = $"Payroll period {monthName} {year} precedes employee joining date.";
                }

                if (error == null)
                {
                    bool payslipAlreadyGenerated = await _context.PaySlips
                        .AsNoTracking()
                        .AnyAsync(p =>
                            p.OrganizationId == access.OrganizationId &&
                            p.EmployeeId == employee.Employee_Id &&
                            p.Month == monthName &&
                            p.Year == year, ct);

                    if (payslipAlreadyGenerated)
                        error = $"Payroll for {monthName} {year} is already finalized/generated for employee '{employee.Employee_Id}'.";
                }
            }

            return (settlement, driver, employee, amount, error);
        }

        private static (string PeriodKey, string MonthName, int Year) ParseAndValidatePeriod(string payrollPeriod)
        {
            if (string.IsNullOrWhiteSpace(payrollPeriod))
                throw new ArgumentException("PayrollPeriod is required (format: yyyy-MM).");

            var trimmed = payrollPeriod.Trim();
            if (!DateTime.TryParseExact(trimmed, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                throw new ArgumentException("PayrollPeriod must be in yyyy-MM format (e.g. 2026-12).");

            var monthName = dt.ToString("MMMM", CultureInfo.InvariantCulture);
            return (dt.ToString("yyyy-MM", CultureInfo.InvariantCulture), monthName, dt.Year);
        }

        private static int GetMonthNumber(string monthName)
        {
            return DateTime.ParseExact(monthName, "MMMM", CultureInfo.InvariantCulture).Month;
        }

        private static string NormalizeSourceType(string sourceType)
        {
            return string.IsNullOrWhiteSpace(sourceType) ? "DRIVER_SETTLEMENT" : sourceType.Trim().ToUpperInvariant();
        }

        private static string NormalizeTransferType(string transferType)
        {
            var val = (transferType ?? string.Empty).Trim().ToUpperInvariant();
            if (val != "EARNING" && val != "DEDUCTION")
                throw new ArgumentException("TransferType must be EARNING or DEDUCTION.");
            return val;
        }

        private async Task<IDbContextTransaction?> BeginTransactionIfSupportedAsync(CancellationToken ct)
        {
            if (!_context.Database.IsRelational() || _context.Database.CurrentTransaction != null)
                return null;
            return await _context.Database.BeginTransactionAsync(ct);
        }

        private static PayrollTransferLogDto MapDto(PayrollTransferLog log, bool wasDuplicate) => new()
        {
            Id = log.Id,
            OrganizationId = log.OrganizationId,
            DriverProfileId = log.DriverProfileId,
            EmployeeId = log.EmployeeId,
            SourceType = log.SourceType,
            SourceId = log.SourceId,
            TransferType = log.TransferType,
            Amount = log.Amount,
            PayrollMonth = log.PayrollMonth,
            PayrollYear = log.PayrollYear,
            PayrollPeriod = log.PayrollPeriod,
            Status = log.Status,
            ReferenceNumber = log.ReferenceNumber,
            PaySlipId = log.PaySlipId,
            AttemptCount = log.AttemptCount,
            LastAttemptAt = log.LastAttemptAt,
            TransferredAt = log.TransferredAt,
            FailureReason = log.FailureReason,
            Notes = log.Notes,
            WasDuplicate = wasDuplicate
        };
    }
}
