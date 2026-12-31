using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace EmployeeManagementSystem.Services
{
    public class LeaveBalanceService : ILeaveBalanceService
    {
        private readonly AppDbContext _context;

        public LeaveBalanceService(AppDbContext context)
        {
            _context = context;
        }

        private async Task<EmployeeMonthlyLeaveBalance> GetOrCreateMonthlyBalance(
       string employeeId,
       int year,
       int month)
        {
            // =====================================================
            // 1. GET EMPLOYEE
            // =====================================================
            var employee = await _context.Employees
                .FirstOrDefaultAsync(x =>
                    x.Employee_Id == employeeId);

            if (employee == null)
                throw new Exception("Employee not found.");

            // =====================================================
            // 2. CHECK WHETHER REQUESTED MONTH ALREADY EXISTS
            // =====================================================
            var existingBalance = await _context.EmployeeMonthlyLeaveBalances
                .FirstOrDefaultAsync(x =>
                    x.Employee_Id == employeeId &&
                    (!employee.OrganizationId.HasValue || x.OrganizationId == employee.OrganizationId.Value) &&
                    x.LeaveYear == year &&
                    x.LeaveMonth == month);

            if (existingBalance != null)
                return existingBalance;


            // =====================================================
            // 3. PAID LEAVE STARTS AFTER 6 MONTHS PROBATION
            // =====================================================
            DateTime probationEndDate = employee.JoiningDate.Date.AddMonths(6);

            DateTime requestedMonth =
                new DateTime(year, month, 1);

            DateTime eligibilityMonth =
                new DateTime(
                    probationEndDate.Year,
                    probationEndDate.Month,
                    1);


            // =====================================================
            // 4. REQUESTED MONTH BEFORE LEAVE ELIGIBILITY
            // =====================================================
            if (requestedMonth < eligibilityMonth)
            {
                var zeroBalance = new EmployeeMonthlyLeaveBalance
                {
                    Employee_Id = employeeId,
                    OrganizationId = employee.OrganizationId,

                    LeaveYear = year,
                    LeaveMonth = month,

                    MonthlyCredit = 0,
                    CarryForward = 0,
                    AvailableLeaves = 0,
                    UsedLeaves = 0,
                    LopLeaves = 0,
                    RemainingLeaves = 0,

                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                _context.EmployeeMonthlyLeaveBalances.Add(zeroBalance);

                await _context.SaveChangesAsync();

                return zeroBalance;
            }


            // =====================================================
            // 5. FIND LATEST BALANCE BEFORE REQUESTED MONTH
            // =====================================================
            var previousBalance = await _context.EmployeeMonthlyLeaveBalances
                .Where(x =>
                    x.Employee_Id == employeeId &&
                    (
                        x.LeaveYear < year ||
                        (x.LeaveYear == year &&
                         x.LeaveMonth < month)
                    ))
                .OrderByDescending(x => x.LeaveYear)
                .ThenByDescending(x => x.LeaveMonth)
                .FirstOrDefaultAsync();


            // =====================================================
            // 6. DETERMINE FROM WHICH MONTH WE NEED TO CREATE
            //    MISSING MONTHLY BALANCES
            // =====================================================

            DateTime startMonth;

            decimal carryForward = 0m;

            if (previousBalance != null)
            {
                startMonth = new DateTime(
                    previousBalance.LeaveYear,
                    previousBalance.LeaveMonth,
                    1)
                    .AddMonths(1);

                carryForward = previousBalance.RemainingLeaves;

                // Never start before employee eligibility
                if (startMonth < eligibilityMonth)
                    startMonth = eligibilityMonth;
            }
            else
            {
                // No balance exists yet.
                // Start from employee's probation completion month.
                startMonth = eligibilityMonth;
            }


            // =====================================================
            // 7. CREATE ALL MISSING MONTHS UP TO REQUESTED MONTH
            //
            // Example:
            //
            // July      +1
            // August    +1
            // September +1
            //
            // If nothing used:
            // September Remaining = 3
            // =====================================================

            EmployeeMonthlyLeaveBalance? requestedBalance = null;

            for (DateTime currentMonth = startMonth;
                 currentMonth <= requestedMonth;
                 currentMonth = currentMonth.AddMonths(1))
            {
                // Check again in case this month already exists
                var monthBalance = await _context.EmployeeMonthlyLeaveBalances
                    .FirstOrDefaultAsync(x =>
                        x.Employee_Id == employeeId &&
                        (!employee.OrganizationId.HasValue || x.OrganizationId == employee.OrganizationId.Value) &&
                        x.LeaveYear == currentMonth.Year &&
                        x.LeaveMonth == currentMonth.Month);

                if (monthBalance != null)
                {
                    carryForward = monthBalance.RemainingLeaves;

                    if (currentMonth.Year == year &&
                        currentMonth.Month == month)
                    {
                        requestedBalance = monthBalance;
                    }

                    continue;
                }


                // Every eligible month gets 1 leave
                decimal monthlyCredit = 1m;

                decimal availableLeaves =
                    carryForward + monthlyCredit;


                monthBalance = new EmployeeMonthlyLeaveBalance
                {
                    Employee_Id = employeeId,
                    OrganizationId = employee.OrganizationId,

                    LeaveYear = currentMonth.Year,
                    LeaveMonth = currentMonth.Month,

                    MonthlyCredit = monthlyCredit,

                    // Previous month's unused balance
                    CarryForward = carryForward,

                    // Carry Forward + Current Month Credit
                    AvailableLeaves = availableLeaves,

                    UsedLeaves = 0,

                    LopLeaves = 0,

                    // Nothing used yet in newly created month
                    RemainingLeaves = availableLeaves,

                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };


                _context.EmployeeMonthlyLeaveBalances.Add(monthBalance);

                // Pass remaining leaves to next month
                carryForward = monthBalance.RemainingLeaves;


                if (currentMonth.Year == year &&
                    currentMonth.Month == month)
                {
                    requestedBalance = monthBalance;
                }
            }


            // =====================================================
            // 8. SAVE ALL CREATED MONTHS
            // =====================================================
            await _context.SaveChangesAsync();


            // =====================================================
            // 9. RETURN REQUESTED MONTH
            // =====================================================
            if (requestedBalance == null)
            {
                requestedBalance =
                    await _context.EmployeeMonthlyLeaveBalances
                        .FirstAsync(x =>
                            x.Employee_Id == employeeId &&
                            (!employee.OrganizationId.HasValue || x.OrganizationId == employee.OrganizationId.Value) &&
                            x.LeaveYear == year &&
                            x.LeaveMonth == month);
            }

            return requestedBalance;
        }
        private async Task<bool> IsHoliday(DateTime date)
        {
            return await _context.Holidays
                .AnyAsync(x => x.Holiday_Date.Date == date.Date);
        }
        private bool IsWeekend(DateTime date)
        {
            return date.DayOfWeek == DayOfWeek.Saturday
                || date.DayOfWeek == DayOfWeek.Sunday;
        }
        private async Task<List<DateTime>> GenerateChargeableLeaveDates(
    string employeeId,
    DateTime fromDate,
    DateTime toDate)
        {
            var dates = new List<DateTime>();

            // Selected leave dates
            for (var d = fromDate.Date; d <= toDate.Date; d = d.AddDays(1))
            {
                dates.Add(d);
            }

            // Previous approved leave
            var previousLeave = await _context.EmployeeLeaves
                .Where(x =>
                    x.EmployeeId == employeeId &&
                   x.Status != null &&
x.Status.StartsWith("Approved") &&
                    x.ToDate.Date < fromDate.Date)
                .OrderByDescending(x => x.ToDate)
                .FirstOrDefaultAsync();

            if (previousLeave != null)
            {
                var gapStart = previousLeave.ToDate.Date.AddDays(1);
                var gapEnd = fromDate.Date.AddDays(-1);

                bool sandwich = true;

                for (var d = gapStart; d <= gapEnd; d = d.AddDays(1))
                {
                    if (!IsWeekend(d) &&
                        !await IsHoliday(d))
                    {
                        sandwich = false;
                        break;
                    }
                }

                if (sandwich)
                {
                    for (var d = gapStart; d <= gapEnd; d = d.AddDays(1))
                    {
                        dates.Add(d);
                    }
                }
            }

            // Next approved leave
            var nextLeave = await _context.EmployeeLeaves
                .Where(x =>
                    x.EmployeeId == employeeId &&
                   x.Status != null &&
x.Status.StartsWith("Approved") &&
                    x.FromDate.Date > toDate.Date)
                .OrderBy(x => x.FromDate)
                .FirstOrDefaultAsync();

            if (nextLeave != null)
            {
                var gapStart = toDate.Date.AddDays(1);
                var gapEnd = nextLeave.FromDate.Date.AddDays(-1);

                bool sandwich = true;

                for (var d = gapStart; d <= gapEnd; d = d.AddDays(1))
                {
                    if (!IsWeekend(d) &&
                        !await IsHoliday(d))
                    {
                        sandwich = false;
                        break;
                    }
                }

                if (sandwich)
                {
                    for (var d = gapStart; d <= gapEnd; d = d.AddDays(1))
                    {
                        dates.Add(d);
                    }
                }
            }

            return dates
                .Distinct()
                .OrderBy(x => x)
                .ToList();
        }
        private Dictionary<(int Year, int Month), List<DateTime>> SplitByMonth(
    List<DateTime> dates)
        {
            return dates
                .GroupBy(x => (x.Year, x.Month))
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderBy(x => x).ToList());
        }
        public async Task<(int PaidLeaves, int LopDays)> ApproveLeaveAsync(EmployeeLeave leave)
        {
            if (leave == null)
                throw new ArgumentNullException(nameof(leave));

            int paidLeaves = 0;
            int lopDays = 0;

            // Get all chargeable dates (including sandwich days)
            var chargeableDates = await GenerateChargeableLeaveDates(
                leave.EmployeeId!,
                leave.FromDate,
                leave.ToDate);

            // Split by month
            var monthGroups = SplitByMonth(chargeableDates);

            foreach (var month in monthGroups)
            {
                int year = month.Key.Year;
                int monthNumber = month.Key.Month;

                var balance = await GetOrCreateMonthlyBalance(
                    leave.EmployeeId!,
                    year,
                    monthNumber);

                foreach (var day in month.Value)
                {
                    var attendance = await _context.Attendance
                        .FirstOrDefaultAsync(a =>
                            a.Employee_Id == leave.EmployeeId &&
                            a.Attendance_Date.Date == day.Date);

                    if (attendance == null)
                    {
                        attendance = new Attendance
                        {
                            Employee_Id = leave.EmployeeId!,
                            Attendance_Date = day.Date,
                            Check_In = null,
                            Check_Out = null,
                            WorkingMinutes = 0,
                            TotalBreakMinutes = 0
                        };

                        _context.Attendance.Add(attendance);
                    }

                    if (balance.RemainingLeaves > 0)
                    {
                        balance.UsedLeaves++;
                        balance.RemainingLeaves--;

                        attendance.Status = "OL";

                        paidLeaves++;
                    }
                    else
                    {
                        balance.LopLeaves++;
                        attendance.Status = "LOP";

                        lopDays++;
                    }
                }

                balance.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();

            return (paidLeaves, lopDays);
        }

        public async Task RestoreLeaveAsync(EmployeeLeave leave)
        {
            if (leave == null)
                throw new ArgumentNullException(nameof(leave));

            int paidLeavesToRestore = leave.PaidLeaveDays;

            if (paidLeavesToRestore <= 0)
                return;

            var chargeableDates = await GenerateChargeableLeaveDates(
                leave.EmployeeId!,
                leave.FromDate,
                leave.ToDate);

            var monthGroups = SplitByMonth(chargeableDates);

            foreach (var month in monthGroups)
            {
                if (paidLeavesToRestore <= 0)
                    break;

                var balance = await _context.EmployeeMonthlyLeaveBalances
                    .FirstOrDefaultAsync(x =>
                        x.Employee_Id == leave.EmployeeId &&
                        x.LeaveYear == month.Key.Year &&
                        x.LeaveMonth == month.Key.Month);

                if (balance == null)
                    continue;

                foreach (var day in month.Value)
                {
                    if (paidLeavesToRestore == 0)
                        break;

                    balance.UsedLeaves--;

                    if (balance.UsedLeaves < 0)
                        balance.UsedLeaves = 0;

                    balance.RemainingLeaves++;

                    paidLeavesToRestore--;
                }

                balance.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
        }

        public async Task<object?> GetLeaveBalanceByEmployeeId(string employeeId)
        {
            if (string.IsNullOrWhiteSpace(employeeId))
                throw new ArgumentException("Employee ID is required.");

            // 1. Check employee exists
            var employee = await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Employee_Id == employeeId);

            if (employee == null)
                return null;

            int currentYear = DateTime.Today.Year;

            // 2. Get Leave Settings (Scoped to Employee's Organization)
            var leaveSettings = await _context.LeaveSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.OrganizationId == employee.OrganizationId);

            if (leaveSettings == null)
            {
                leaveSettings = await _context.LeaveSettings.AsNoTracking().FirstOrDefaultAsync();
            }

            int totalLeaves = leaveSettings?.MaxLeaveDays ?? 12;

            // 3. Get employee monthly balances for current year
            var employeeBalances = await _context.EmployeeMonthlyLeaveBalances
                .AsNoTracking()
                .Where(x =>
                    x.Employee_Id == employeeId &&
                    x.LeaveYear == currentYear)
                .ToListAsync();

            // 4. Paid leaves used
            decimal paidLeaves = employeeBalances.Sum(x => x.UsedLeaves);
            decimal lopLeaves = employeeBalances.Sum(x => x.LopLeaves);
            var autoHalfDayTxDays = await _context.LeaveBalanceTransactions
                .AsNoTracking()
                .Where(t =>
                    t.EmployeeId == employeeId &&
                    t.LeaveYear == currentYear &&
                    t.Source == AttendanceCalculationPolicy.AutoAttendanceSource &&
                    t.TransactionType == "Deduction" &&
                    !t.IsReversed)
                .Select(t => t.Days)
                .ToListAsync();
            decimal autoHalfDayDeductions = autoHalfDayTxDays.Sum();

            // UL should contain only paid leaves actually consumed
            decimal usedLeaves = paidLeaves;

            decimal balanceLeaves = totalLeaves - usedLeaves;

            if (balanceLeaves < 0m)
            {
                balanceLeaves = 0m;
            }

            var latestMonthBalance = employeeBalances
                .OrderByDescending(x => x.LeaveMonth)
                .FirstOrDefault();

            return new
            {
                EmployeeId = employee.Employee_Id,
                EmployeeName = employee.Name,

                TL = (decimal)totalLeaves,
                UL = usedLeaves,
                BL = balanceLeaves,

                TotalLeaves = (decimal)totalLeaves,
                UsedLeaves = usedLeaves,
                RemainingLeaves = latestMonthBalance?.RemainingLeaves ?? balanceLeaves,
                LopLeaves = lopLeaves,
                AutoHalfDayDeductions = autoHalfDayDeductions,
                LeaveCategoryConfigured = false,
                HalfDayLeavePolicyNote = "Pooled monthly leave balance is used because no dedicated auto-deduction leave category is configured in Leave Settings."
            };
        }

        public async Task<object?> GetMyLeaveBalance(ClaimsPrincipal user)
        {
            // 1. Prefer EmployeeId claim from validated JWT (never trust client input); fallback to email
            Employee? employee = null;
            var empIdClaim = user.FindFirst("EmployeeId")?.Value?.Trim();
            if (!string.IsNullOrWhiteSpace(empIdClaim))
            {
                employee = await _context.Employees
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Employee_Id == empIdClaim);
            }

            if (employee == null)
            {
                var email = user.FindFirst(ClaimTypes.Email)?
                    .Value?
                    .Trim()
                    .ToLower();

                if (string.IsNullOrWhiteSpace(email))
                    return null;

                employee = await _context.Employees
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x =>
                        x.Email != null &&
                        x.Email.ToLower() == email);
            }

            if (employee == null)
                return null;

            return await GetLeaveBalanceByEmployeeId(employee.Employee_Id);
        }

        private async Task<bool> IsEmployeeHolidayAsync(Employee employee, DateTime attendanceDate)
        {
            var dayStart = attendanceDate.Date;
            var dayEnd = dayStart.AddDays(1);

            var query = _context.Holidays
                .AsNoTracking()
                .Where(h => h.Holiday_Date >= dayStart && h.Holiday_Date < dayEnd);

            if (employee.OrganizationId.HasValue && employee.OrganizationId.Value > 0)
            {
                query = query.Where(h => h.OrganizationId == employee.OrganizationId.Value);
            }

            return await query.AnyAsync();
        }

        private async Task<bool> IsEmployeeWeeklyOffAsync(string employeeId, DateTime attendanceDate)
        {
            // Check explicit EmployeeWeeklyOffs override first
            var explicitWeeklyOff = await _context.EmployeeWeeklyOffs
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Employee_Id == employeeId &&
                    x.IsActive &&
                    x.EffectiveFrom.Date <= attendanceDate.Date &&
                    (x.EffectiveTo == null || x.EffectiveTo.Value.Date >= attendanceDate.Date));

            if (explicitWeeklyOff != null &&
                explicitWeeklyOff.DayName.Equals(attendanceDate.DayOfWeek.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var memberSchedule = await _context.TeamMembers
                .AsNoTracking()
                .Where(tm => tm.EmployeeId == employeeId && tm.Team != null && tm.Team.IsActive)
                .OrderBy(tm => tm.Id)
                .Select(tm => new
                {
                    tm.Team!.WeeklyOffDays,
                    CustomWeeklyOffDays = tm.TeamMemberOverride != null && tm.TeamMemberOverride.CustomWeeklyOffDays,
                    OverrideWeeklyOffDays = tm.TeamMemberOverride != null
                        ? tm.TeamMemberOverride.OverrideWeeklyOffDays
                        : null
                })
                .FirstOrDefaultAsync();

            var configuredDays = memberSchedule?.CustomWeeklyOffDays == true
                ? memberSchedule.OverrideWeeklyOffDays
                : memberSchedule?.WeeklyOffDays;

            if (string.IsNullOrWhiteSpace(configuredDays))
            {
                return attendanceDate.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            }

            var days = new HashSet<DayOfWeek>();
            foreach (var value in configuredDays.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (Enum.TryParse<DayOfWeek>(value.Trim(), true, out var day))
                    days.Add(day);
            }

            if (days.Count == 0)
            {
                return attendanceDate.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            }

            return days.Contains(attendanceDate.DayOfWeek);
        }

        private async Task<bool> HasApprovedLeaveCoveringDateAsync(string employeeId, DateTime attendanceDate)
        {
            var dayStart = attendanceDate.Date;
            var dayEnd = dayStart.AddDays(1);

            var leaves = await _context.EmployeeLeaves
                .AsNoTracking()
                .Where(l =>
                    l.EmployeeId == employeeId &&
                    l.Status != null &&
                    l.Status.StartsWith("Approved") &&
                    l.FromDate < dayEnd &&
                    l.ToDate >= dayStart)
                .Select(l => new { l.LeaveType, l.ApprovedType, l.Status })
                .ToListAsync();

            return leaves.Any(l =>
                !string.Equals(l.ApprovedType, "WFH", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(l.LeaveType, "Work From Home", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(l.LeaveType, "WFH", StringComparison.OrdinalIgnoreCase) &&
                !(l.Status != null && l.Status.Contains("WFH", StringComparison.OrdinalIgnoreCase)));
        }

        private async Task PropagateSubsequentMonthsAsync(
            string employeeId,
            int? organizationId,
            int fromYear,
            int fromMonth,
            decimal deltaRemaining)
        {
            if (deltaRemaining == 0m)
                return;

            var subsequentBalances = await _context.EmployeeMonthlyLeaveBalances
                .Where(x =>
                    x.Employee_Id == employeeId &&
                    (!organizationId.HasValue || x.OrganizationId == organizationId.Value) &&
                    (x.LeaveYear > fromYear || (x.LeaveYear == fromYear && x.LeaveMonth > fromMonth)))
                .OrderBy(x => x.LeaveYear)
                .ThenBy(x => x.LeaveMonth)
                .ToListAsync();

            foreach (var next in subsequentBalances)
            {
                next.CarryForward = Math.Max(0m, next.CarryForward + deltaRemaining);
                next.AvailableLeaves = Math.Max(0m, next.CarryForward + next.MonthlyCredit);
                next.RemainingLeaves = Math.Max(0m, next.AvailableLeaves - next.UsedLeaves);
                next.UpdatedAt = DateTime.UtcNow;
            }
        }

        public async Task<AutoLeaveDeductionResultDto> ReconcileAutoHalfDayLeaveAsync(
            string employeeId,
            DateTime attendanceDateUtc,
            int? attendanceId,
            string? previousStatus,
            string? newStatus,
            string? actor = null,
            bool saveChanges = true)
        {
            if (string.IsNullOrWhiteSpace(employeeId))
            {
                return new AutoLeaveDeductionResultDto
                {
                    Outcome = "Failed",
                    Message = "Employee ID is required for leave reconciliation."
                };
            }

            var targetDate = attendanceDateUtc.Date;
            bool newIsHalfDay = AttendanceCalculationPolicy.IsAutoHalfDayLeaveStatus(newStatus);
            bool newIsLegacyHalfDay = AttendanceCalculationPolicy.IsHalfDayStatus(newStatus);

            var employee = await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Employee_Id == employeeId);

            if (employee == null)
            {
                return new AutoLeaveDeductionResultDto
                {
                    Outcome = "Failed",
                    Message = "Employee not found for automatic leave reconciliation."
                };
            }

            var orgId = employee.OrganizationId ?? 0;
            var dayStart = targetDate;
            var dayEnd = targetDate.AddDays(1);

            // Fetch existing automatic attendance transactions for this employee + date
            var existingTransactions = await _context.LeaveBalanceTransactions
                .Where(t =>
                    t.EmployeeId == employeeId &&
                    (!employee.OrganizationId.HasValue || t.OrganizationId == employee.OrganizationId.Value) &&
                    t.AttendanceDate >= dayStart &&
                    t.AttendanceDate < dayEnd &&
                    t.Source == AttendanceCalculationPolicy.AutoAttendanceSource &&
                    (t.TransactionType == "Deduction" || t.TransactionType == "Reversal"))
                .OrderByDescending(t => t.Id)
                .ToListAsync();

            var activeDeduction = existingTransactions
                .FirstOrDefault(t => t.TransactionType == "Deduction" && !t.IsReversed);

            int nextDeductionSeq = existingTransactions.Count(t => t.TransactionType == "Deduction") + 1;
            int nextReversalSeq = existingTransactions.Count(t => t.TransactionType == "Reversal") + 1;

            // CASE 1: Status requires automatic 0.5-day deduction ("Half-Day Leave")
            if (newIsHalfDay)
            {
                // Already deducted? Strictly idempotent — never deduct twice.
                if (activeDeduction != null)
                {
                    var currentBalance = await _context.EmployeeMonthlyLeaveBalances
                        .AsNoTracking()
                        .FirstOrDefaultAsync(b =>
                            b.Employee_Id == employeeId &&
                            (!employee.OrganizationId.HasValue || b.OrganizationId == employee.OrganizationId.Value) &&
                            b.LeaveYear == targetDate.Year &&
                            b.LeaveMonth == targetDate.Month);

                    return new AutoLeaveDeductionResultDto
                    {
                        DeductionApplied = activeDeduction.PaidDaysDeducted > 0m,
                        LopApplied = activeDeduction.LopDaysDeducted > 0m,
                        Reversed = false,
                        Outcome = "AlreadyDeducted",
                        Days = activeDeduction.Days,
                        PaidDaysDeducted = activeDeduction.PaidDaysDeducted,
                        LopDaysDeducted = activeDeduction.LopDaysDeducted,
                        RemainingBalance = currentBalance?.RemainingLeaves,
                        UsedLeaves = currentBalance?.UsedLeaves,
                        LeaveCategory = activeDeduction.LeaveCategory,
                        TransactionId = activeDeduction.Id,
                        Message = "Automatic 0.5-day half-day leave deduction was already recorded for this date."
                    };
                }

                // Respect existing Holiday rule
                if (await IsEmployeeHolidayAsync(employee, targetDate))
                {
                    return new AutoLeaveDeductionResultDto
                    {
                        Outcome = "SkippedHoliday",
                        Message = "No automatic leave deducted because the date is a configured holiday."
                    };
                }

                // Respect existing Weekly Off rule
                if (await IsEmployeeWeeklyOffAsync(employeeId, targetDate))
                {
                    return new AutoLeaveDeductionResultDto
                    {
                        Outcome = "SkippedWeeklyOff",
                        Message = "No automatic leave deducted because the date is a weekly off."
                    };
                }

                // Respect existing Approved Leave rule (do not duplicate or overwrite approved leave)
                if (await HasApprovedLeaveCoveringDateAsync(employeeId, targetDate))
                {
                    return new AutoLeaveDeductionResultDto
                    {
                        Outcome = "SkippedApprovedLeave",
                        Message = "No automatic leave deducted because approved leave already covers this date."
                    };
                }

                var balance = await GetOrCreateMonthlyBalance(employeeId, targetDate.Year, targetDate.Month);
                decimal deductionAmount = AttendanceCalculationPolicy.AutoHalfDayDeductionDays;
                decimal balanceBefore = balance.RemainingLeaves;
                decimal paidDeducted = 0m;
                decimal lopDeducted = 0m;
                string outcome;
                string reason;
                string message;

                if (balance.RemainingLeaves >= deductionAmount)
                {
                    paidDeducted = deductionAmount;
                    balance.UsedLeaves += deductionAmount;
                    balance.RemainingLeaves -= deductionAmount;
                    outcome = "Deducted";
                    reason = $"Automatic 0.5-day deduction for Half-Day Leave on {targetDate:yyyy-MM-dd} (working duration below 6 hours).";
                    message = $"0.5 day automatically deducted from leave balance. Remaining balance: {balance.RemainingLeaves:0.##} day(s).";

                    await PropagateSubsequentMonthsAsync(
                        employeeId,
                        employee.OrganizationId,
                        targetDate.Year,
                        targetDate.Month,
                        -deductionAmount);
                }
                else
                {
                    // Existing policy (LeaveBalanceService.ApproveLeaveAsync): never create negative paid balance; record as LOP.
                    lopDeducted = deductionAmount;
                    balance.LopLeaves += deductionAmount;
                    outcome = "InsufficientBalanceLop";
                    reason = $"Insufficient leave balance ({balanceBefore:0.##} day available, requires 0.5 day) for Half-Day Leave on {targetDate:yyyy-MM-dd}. Recorded as 0.5 day LOP per existing policy.";
                    message = $"Insufficient leave balance ({balanceBefore:0.##} day available). 0.5 day recorded as LOP per policy.";
                }

                balance.UpdatedAt = DateTime.UtcNow;

                var tx = new LeaveBalanceTransaction
                {
                    OrganizationId = employee.OrganizationId,
                    BranchId = employee.Branch_Id,
                    EmployeeId = employeeId,
                    AttendanceId = attendanceId,
                    AttendanceDate = targetDate,
                    LeaveYear = targetDate.Year,
                    LeaveMonth = targetDate.Month,
                    LeaveCategory = null, // No auto-deduction leave category configured; uses pooled monthly balance.
                    TransactionType = "Deduction",
                    Days = deductionAmount,
                    PaidDaysDeducted = paidDeducted,
                    LopDaysDeducted = lopDeducted,
                    BalanceBefore = balanceBefore,
                    BalanceAfter = balance.RemainingLeaves,
                    Source = AttendanceCalculationPolicy.AutoAttendanceSource,
                    IsReversed = false,
                    Reason = reason,
                    IdempotencyKey = $"AUTO_ATT:{orgId}:{employeeId}:{targetDate:yyyyMMdd}:D{nextDeductionSeq}",
                    CreatedBy = actor ?? "System",
                    CreatedAtUtc = DateTime.UtcNow
                };

                _context.LeaveBalanceTransactions.Add(tx);

                if (saveChanges)
                {
                    try
                    {
                        await _context.SaveChangesAsync();
                    }
                    catch (DbUpdateException)
                    {
                        // Concurrent duplicate insert prevented by unique IdempotencyKey index.
                        _context.Entry(tx).State = EntityState.Detached;
                        var existing = await _context.LeaveBalanceTransactions
                            .AsNoTracking()
                            .FirstOrDefaultAsync(t => t.IdempotencyKey == tx.IdempotencyKey);

                        if (existing != null)
                        {
                            return new AutoLeaveDeductionResultDto
                            {
                                DeductionApplied = existing.PaidDaysDeducted > 0m,
                                LopApplied = existing.LopDaysDeducted > 0m,
                                Outcome = "AlreadyDeducted",
                                Days = existing.Days,
                                PaidDaysDeducted = existing.PaidDaysDeducted,
                                LopDaysDeducted = existing.LopDaysDeducted,
                                RemainingBalance = existing.BalanceAfter,
                                LeaveCategory = existing.LeaveCategory,
                                TransactionId = existing.Id,
                                Message = "Automatic 0.5-day half-day leave deduction was already recorded concurrently."
                            };
                        }

                        throw;
                    }
                }

                return new AutoLeaveDeductionResultDto
                {
                    DeductionApplied = paidDeducted > 0m,
                    LopApplied = lopDeducted > 0m,
                    Reversed = false,
                    Outcome = outcome,
                    Days = deductionAmount,
                    PaidDaysDeducted = paidDeducted,
                    LopDaysDeducted = lopDeducted,
                    RemainingBalance = balance.RemainingLeaves,
                    UsedLeaves = balance.UsedLeaves,
                    LeaveCategory = tx.LeaveCategory,
                    TransactionId = tx.Id > 0 ? tx.Id : null,
                    Message = message
                };
            }

            // CASE 2: Status is NOT Half-Day Leave (e.g., Present / Late) — reverse active auto deduction if present
            if (!newIsLegacyHalfDay && activeDeduction != null)
            {
                var balance = await _context.EmployeeMonthlyLeaveBalances
                    .FirstOrDefaultAsync(b =>
                        b.Employee_Id == employeeId &&
                        (!employee.OrganizationId.HasValue || b.OrganizationId == employee.OrganizationId.Value) &&
                        b.LeaveYear == activeDeduction.LeaveYear &&
                        b.LeaveMonth == activeDeduction.LeaveMonth);

                decimal balanceBefore = balance?.RemainingLeaves ?? 0m;
                decimal balanceAfter = balanceBefore;

                if (balance != null)
                {
                    if (activeDeduction.PaidDaysDeducted > 0m)
                    {
                        balance.UsedLeaves = Math.Max(0m, balance.UsedLeaves - activeDeduction.PaidDaysDeducted);
                        balance.RemainingLeaves += activeDeduction.PaidDaysDeducted;
                        balanceAfter = balance.RemainingLeaves;

                        await PropagateSubsequentMonthsAsync(
                            employeeId,
                            employee.OrganizationId,
                            activeDeduction.LeaveYear,
                            activeDeduction.LeaveMonth,
                            activeDeduction.PaidDaysDeducted);
                    }

                    if (activeDeduction.LopDaysDeducted > 0m)
                    {
                        balance.LopLeaves = Math.Max(0m, balance.LopLeaves - activeDeduction.LopDaysDeducted);
                    }

                    balance.UpdatedAt = DateTime.UtcNow;
                }

                activeDeduction.IsReversed = true;

                var reversalTx = new LeaveBalanceTransaction
                {
                    OrganizationId = employee.OrganizationId,
                    BranchId = employee.Branch_Id,
                    EmployeeId = employeeId,
                    AttendanceId = attendanceId ?? activeDeduction.AttendanceId,
                    AttendanceDate = targetDate,
                    LeaveYear = activeDeduction.LeaveYear,
                    LeaveMonth = activeDeduction.LeaveMonth,
                    LeaveCategory = activeDeduction.LeaveCategory,
                    TransactionType = "Reversal",
                    Days = activeDeduction.Days,
                    PaidDaysDeducted = activeDeduction.PaidDaysDeducted,
                    LopDaysDeducted = activeDeduction.LopDaysDeducted,
                    BalanceBefore = balanceBefore,
                    BalanceAfter = balanceAfter,
                    Source = AttendanceCalculationPolicy.AutoAttendanceSource,
                    ReversalOfTransactionId = activeDeduction.Id,
                    IsReversed = false,
                    Reason = $"Reversal of automatic 0.5-day deduction for {targetDate:yyyy-MM-dd} after attendance became '{newStatus}'.",
                    IdempotencyKey = $"AUTO_ATT:{orgId}:{employeeId}:{targetDate:yyyyMMdd}:R{nextReversalSeq}",
                    CreatedBy = actor ?? "System",
                    CreatedAtUtc = DateTime.UtcNow
                };

                _context.LeaveBalanceTransactions.Add(reversalTx);

                if (saveChanges)
                {
                    await _context.SaveChangesAsync();
                }

                string reverseMsg = activeDeduction.PaidDaysDeducted > 0m
                    ? $"Automatic {activeDeduction.PaidDaysDeducted:0.##}-day leave deduction reversed. Updated remaining balance: {balanceAfter:0.##} day(s)."
                    : $"Automatic {activeDeduction.LopDaysDeducted:0.##}-day LOP entry reversed after attendance became {newStatus}.";

                return new AutoLeaveDeductionResultDto
                {
                    DeductionApplied = false,
                    LopApplied = false,
                    Reversed = true,
                    Outcome = "Reversed",
                    Days = activeDeduction.Days,
                    PaidDaysDeducted = activeDeduction.PaidDaysDeducted,
                    LopDaysDeducted = activeDeduction.LopDaysDeducted,
                    RemainingBalance = balance?.RemainingLeaves,
                    UsedLeaves = balance?.UsedLeaves,
                    LeaveCategory = activeDeduction.LeaveCategory,
                    TransactionId = reversalTx.Id > 0 ? reversalTx.Id : null,
                    Message = reverseMsg
                };
            }

            // CASE 3: No deduction or reversal needed
            return new AutoLeaveDeductionResultDto
            {
                DeductionApplied = false,
                LopApplied = false,
                Reversed = false,
                Outcome = "NoAction",
                Days = 0m,
                Message = "No leave balance adjustment required."
            };
        }

        public async Task<List<LeaveBalanceTransactionDto>> GetLeaveTransactionsAsync(
            string employeeId,
            int? year = null)
        {
            if (string.IsNullOrWhiteSpace(employeeId))
                return new List<LeaveBalanceTransactionDto>();

            var query = _context.LeaveBalanceTransactions
                .AsNoTracking()
                .Where(t => t.EmployeeId == employeeId.Trim());

            if (year.HasValue)
            {
                query = query.Where(t => t.LeaveYear == year.Value);
            }

            return await query
                .OrderByDescending(t => t.AttendanceDate)
                .ThenByDescending(t => t.Id)
                .Select(t => new LeaveBalanceTransactionDto
                {
                    Id = t.Id,
                    EmployeeId = t.EmployeeId,
                    AttendanceId = t.AttendanceId,
                    AttendanceDate = t.AttendanceDate,
                    LeaveYear = t.LeaveYear,
                    LeaveMonth = t.LeaveMonth,
                    LeaveCategory = t.LeaveCategory,
                    TransactionType = t.TransactionType,
                    Days = t.Days,
                    PaidDaysDeducted = t.PaidDaysDeducted,
                    LopDaysDeducted = t.LopDaysDeducted,
                    BalanceBefore = t.BalanceBefore,
                    BalanceAfter = t.BalanceAfter,
                    Source = t.Source,
                    ReversalOfTransactionId = t.ReversalOfTransactionId,
                    IsReversed = t.IsReversed,
                    Reason = t.Reason,
                    CreatedBy = t.CreatedBy,
                    CreatedAtUtc = t.CreatedAtUtc
                })
                .ToListAsync();
        }
    }
}