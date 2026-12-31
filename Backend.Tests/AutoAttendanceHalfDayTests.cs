using System.Security.Claims;
using System.Text.Json;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EmployeeManagementSystem.Tests;

public sealed class AutoAttendanceHalfDayTests
{
    private sealed class FakeEmailService : IEmailService
    {
        public Task SendOtpAsync(string toEmail, string otp) => Task.CompletedTask;
        public Task SendEmployeeCredentials(string toEmail, string employeeName) => Task.CompletedTask;
        public Task SendEmailWithAttachment(string toEmail, string subject, string body, string attachmentPath) => Task.CompletedTask;
        public Task SendEmailForPurposeAsync(string purpose, string toEmail, string subject, string body) => Task.CompletedTask;
        public Task SendPayslipEmail(string toEmail, string employeeName, string month, int year, string attachmentPath) => Task.CompletedTask;
        public Task SendLocationMismatchEmail(string adminEmail, string employeeId, string employeeName, string employeeEmail, decimal checkInLatitude, decimal checkInLongitude, decimal checkOutLatitude, decimal checkOutLongitude, decimal distance, string reason) => Task.CompletedTask;
        public Task SendEmailAsync(string toEmail, string subject, string body, string? replyToEmail = null, string? senderDisplayName = null) => Task.CompletedTask;
    }

    private sealed class FakeAdminNotificationService : IAdminNotificationService
    {
        public Task<IActionResult> GetNotifications(ClaimsPrincipal user) => Task.FromResult<IActionResult>(new OkResult());
        public Task<IActionResult> GetUnreadCount(ClaimsPrincipal user) => Task.FromResult<IActionResult>(new OkResult());
        public Task<IActionResult> MarkAsRead(ClaimsPrincipal user, int id) => Task.FromResult<IActionResult>(new OkResult());
        public Task<IActionResult> MarkAllAsRead(ClaimsPrincipal user) => Task.FromResult<IActionResult>(new OkResult());
        public Task CreateNotification(string title, string message, int? organizationId = null) => Task.CompletedTask;
    }

    private sealed class FakeSelfieStorageService : ISelfieStorageService
    {
        public Task<string> UploadAsync(IFormFile file, int? organizationId, string employeeId, string imageType) => Task.FromResult("selfie-key");
        public Task<string> CopyVerifiedSelfieAsync(string sourceStorageKey, int? organizationId, string employeeId, string imageType, CancellationToken cancellationToken = default) => Task.FromResult(sourceStorageKey);
        public Task DeleteAsync(string storageKey) => Task.CompletedTask;
        public string? GetPresignedUrl(string? storageKey) => null;
    }

    private sealed class FakeFaceVerificationService : IFaceVerificationService
    {
        public Task<FaceVerificationResponseDto> VerifyAsync(ClaimsPrincipal user, AttendanceVerificationRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(new FaceVerificationResponseDto());
        public Task<AttendanceTicketValidationResult> ValidateTicketForAttendanceAsync(Employee employee, int organizationId, Guid? verificationId, string? fallbackToken, string attendanceType, bool extendForCheckoutContinuation = false, CancellationToken cancellationToken = default, bool forceRequireFace = false) =>
            Task.FromResult(new AttendanceTicketValidationResult { IsAllowed = true, UsedAlternativeProcedure = true, StatusCode = 200 });
        public Task<bool> ConsumeTicketAtomicallyAsync(Guid verificationSessionId, string employeeId, int organizationId, string attendanceType, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
        public Task<byte[]?> GetTrustedReferenceImageBytesAsync(string? storageKey, CancellationToken cancellationToken = default) =>
            Task.FromResult<byte[]?>(null);
    }

    private sealed class FakePermissionService : IPermissionService
    {
        public bool AllowAttendanceEdit { get; set; }
        public Task<List<object>> GetFinalPermissions(string employeeId) => Task.FromResult(new List<object>());
        public Task<bool> HasPermission(ClaimsPrincipal user, int moduleId, string permission) => Task.FromResult(AllowAttendanceEdit);
        public Task<bool> HasModulePermission(ClaimsPrincipal user, string moduleName, string permission) =>
            Task.FromResult(AllowAttendanceEdit && string.Equals(moduleName, "Attendance", StringComparison.OrdinalIgnoreCase));
        public Task<bool> HasModuleAccessAsync(string employeeId, int moduleId) => Task.FromResult(AllowAttendanceEdit);
        public Task<HashSet<string>> GetEmployeesWithModuleAccessAsync(IEnumerable<string> employeeIds, int moduleId) => Task.FromResult(new HashSet<string>());
        public Task<bool> HasModulePermissionByNameAsync(ClaimsPrincipal user, string moduleName, string permission = "view", CancellationToken cancellationToken = default) =>
            Task.FromResult(AllowAttendanceEdit);
    }

    private sealed class FakeAuditLogService : IAuditLogService
    {
        public List<string> Actions { get; } = new();
        public Task LogCreateAsync(string module, string entityName, string entityId, string? description = null, object? newValues = null, string? organizationCode = null, ClaimsPrincipal? user = null) { Actions.Add($"Create:{module}:{entityId}"); return Task.CompletedTask; }
        public Task LogUpdateAsync(string module, string entityName, string entityId, string? description = null, object? oldValues = null, object? newValues = null, string? organizationCode = null, ClaimsPrincipal? user = null) { Actions.Add($"Update:{module}:{entityId}"); return Task.CompletedTask; }
        public Task LogDeleteAsync(string module, string entityName, string entityId, string? description = null, object? oldValues = null, string? organizationCode = null, ClaimsPrincipal? user = null) { Actions.Add($"Delete:{module}:{entityId}"); return Task.CompletedTask; }
        public Task LogActionAsync(string action, string module, string? entityName = null, string? entityId = null, string? description = null, object? oldValues = null, object? newValues = null, int statusCode = 200, string? organizationCode = null, ClaimsPrincipal? user = null) { Actions.Add($"{action}:{module}:{entityId}:{statusCode}"); return Task.CompletedTask; }
        public Task<AuditLogPagedResult<AuditLogResponseDto>> GetAuditLogsAsync(ClaimsPrincipal user, AuditLogQueryParameters queryParams) => Task.FromResult(new AuditLogPagedResult<AuditLogResponseDto>());
        public Task<AuditLogResponseDto?> GetAuditLogByIdAsync(ClaimsPrincipal user, long id) => Task.FromResult<AuditLogResponseDto?>(null);
        public Task<AuditLogSummaryDto> GetAuditSummaryAsync(ClaimsPrincipal user) => Task.FromResult(new AuditLogSummaryDto());
        public Task<byte[]> ExportAuditLogsCsvAsync(ClaimsPrincipal user, AuditLogQueryParameters queryParams) => Task.FromResult(Array.Empty<byte>());
        public Task LogAsync(string action, string module, string? entityId = null, string? description = null, string? oldValue = null, string? newValue = null, ClaimsPrincipal? user = null, string? ipAddress = null) => Task.CompletedTask;
        public Task LogStatusChangeAsync(string entityType, string entityId, string? previousStatus, string newStatus, string? reason = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
        public Task CreateSuperAdminNotificationAsync(string title, string message, string type = "Info") => Task.CompletedTask;
    }

    private sealed class TestFixture : IDisposable
    {
        private readonly SqliteConnection _connection;
        public AppDbContext Context { get; }
        public LeaveBalanceService LeaveBalanceService { get; }
        public AttendanceService AttendanceService { get; }
        public FakePermissionService PermissionService { get; } = new();
        public FakeAuditLogService AuditLogService { get; } = new();
        public ClaimsPrincipal Org1Admin { get; }
        public ClaimsPrincipal Org2Admin { get; }
        public ClaimsPrincipal Org1Employee { get; }
        public ClaimsPrincipal HrBranchAEmployee { get; }
        public ClaimsPrincipal ManagerEmp { get; }

        public TestFixture()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_connection)
                .Options;

            Context = new AppDbContext(options);
            Context.Database.EnsureCreated();

            Context.Admins.AddRange(
                new Admin
                {
                    Id = 1,
                    FullName = "Org1 Admin",
                    Email = "admin1@org1.com",
                    Password = "hash",
                    Role = "Admin",
                    OrganizationId = 1,
                    IsActive = true
                },
                new Admin
                {
                    Id = 2,
                    FullName = "Org2 Admin",
                    Email = "admin2@org2.com",
                    Password = "hash",
                    Role = "Admin",
                    OrganizationId = 2,
                    IsActive = true
                });

            Context.LeaveSettings.Add(new LeaveSettings
            {
                Id = 1,
                OrganizationId = 1,
                ApprovalRoles = "HR",
                AllowHalfDay = true,
                MaxLeaveDays = 12,
                AdvanceNoticeDays = 1,
                AttachmentRequired = false,
                UpdatedAt = DateTime.UtcNow
            });

            Context.AttendanceSettings.Add(new AttendanceSettings
            {
                Id = 1,
                OrganizationId = 1,
                OfficeStartTime = TimeSpan.FromHours(9),
                OfficeEndTime = TimeSpan.FromHours(18),
                CheckInStartTime = TimeSpan.FromHours(6),
                LateAfterTime = new TimeSpan(9, 15, 0),
                CheckoutTime = TimeSpan.FromHours(23),
                HalfDayHours = 6,
                UpdatedAt = DateTime.UtcNow
            });

            // JoiningDate > 6 months ago so probation is completed and monthly leave credit applies
            var joined = DateTime.UtcNow.Date.AddYears(-1);
            Context.Employees.AddRange(
                new Employee
                {
                    Id = 1,
                    Employee_Id = "EMP001",
                    Name = "Aarav One",
                    Department = "Eng",
                    RoleName = "Employee",
                    Status = "Active",
                    Email = "emp1@org1.com",
                    JoiningDate = joined,
                    Branch_Id = "BR-A",
                    OrganizationId = 1
                },
                new Employee
                {
                    Id = 2,
                    Employee_Id = "EMP002",
                    Name = "Zero Balance",
                    Department = "Eng",
                    RoleName = "Employee",
                    Status = "Active",
                    Email = "emp2@org1.com",
                    JoiningDate = DateTime.UtcNow.Date.AddMonths(-1), // In probation => 0 balance
                    Branch_Id = "BR-A",
                    OrganizationId = 1
                },
                new Employee
                {
                    Id = 3,
                    Employee_Id = "HR-BR-A",
                    Name = "HR Branch A",
                    Department = "HR",
                    RoleName = "HR Admin",
                    Status = "Active",
                    Email = "hr-a@org1.com",
                    JoiningDate = joined,
                    Branch_Id = "BR-A",
                    OrganizationId = 1
                },
                new Employee
                {
                    Id = 4,
                    Employee_Id = "EMP-BR-B",
                    Name = "Branch B Emp",
                    Department = "Sales",
                    RoleName = "Employee",
                    Status = "Active",
                    Email = "emp-b@org1.com",
                    JoiningDate = joined,
                    Branch_Id = "BR-B",
                    OrganizationId = 1
                },
                new Employee
                {
                    Id = 5,
                    Employee_Id = "EMP-ORG2",
                    Name = "Other Org Emp",
                    Department = "Eng",
                    RoleName = "Employee",
                    Status = "Active",
                    Email = "emp@org2.com",
                    JoiningDate = joined,
                    Branch_Id = "BR-A",
                    OrganizationId = 2
                });

            // Seed explicit 2.0-day leave balance for EMP001 for current month
            var today = DateTime.UtcNow.Date;
            Context.EmployeeMonthlyLeaveBalances.Add(new EmployeeMonthlyLeaveBalance
            {
                Employee_Id = "EMP001",
                OrganizationId = 1,
                LeaveYear = today.Year,
                LeaveMonth = today.Month,
                MonthlyCredit = 1m,
                CarryForward = 1m,
                AvailableLeaves = 2m,
                UsedLeaves = 0m,
                LopLeaves = 0m,
                RemainingLeaves = 2m,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            Context.SaveChanges();

            LeaveBalanceService = new LeaveBalanceService(Context);
            AttendanceService = new AttendanceService(
                Context,
                new FakeAdminNotificationService(),
                new FakeEmailService(),
                new HttpContextAccessor(),
                new FakeSelfieStorageService(),
                new FakeFaceVerificationService(),
                LeaveBalanceService,
                PermissionService,
                AuditLogService);

            Org1Admin = MakePrincipal(email: "admin1@org1.com", role: "Admin", adminId: "1", orgId: "1");
            Org2Admin = MakePrincipal(email: "admin2@org2.com", role: "Admin", adminId: "2", orgId: "2");
            Org1Employee = MakePrincipal(email: "emp1@org1.com", role: "Employee", employeeId: "EMP001", orgId: "1");
            HrBranchAEmployee = MakePrincipal(email: "hr-a@org1.com", role: "HR Admin", employeeId: "HR-BR-A", orgId: "1");
            ManagerEmp = MakePrincipal(email: "mgr@org1.com", role: "Manager", employeeId: "MGR1", orgId: "1");
        }

        private static ClaimsPrincipal MakePrincipal(string email, string role, string? adminId = null, string? employeeId = null, string? orgId = null)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.Email, email),
                new(ClaimTypes.Role, role)
            };
            if (adminId != null) claims.Add(new("AdminId", adminId));
            if (employeeId != null) claims.Add(new("EmployeeId", employeeId));
            if (orgId != null) claims.Add(new("OrganizationId", orgId));
            return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
        }

        public DateTime RecentWeekday()
        {
            var d = DateTime.UtcNow.Date.AddDays(-1);
            while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                d = d.AddDays(-1);
            return d;
        }

        public void Dispose()
        {
            Context.Dispose();
            _connection.Dispose();
        }
    }

    // ---------------------------------------------------------
    // 1. PURE THRESHOLD TESTS (3h, 4h, 5h, 5h59m, 6h, 8h)
    // ---------------------------------------------------------

    [Theory]
    [InlineData(180, "Half-Day Leave")] // 3 hours
    [InlineData(240, "Half-Day Leave")] // 4 hours
    [InlineData(300, "Half-Day Leave")] // 5 hours
    [InlineData(359, "Half-Day Leave")] // 5 hours 59 minutes
    [InlineData(360, "Present")]        // Exactly 6 hours
    [InlineData(480, "Present")]        // 8 hours
    public void DetermineStatus_ExactSixHourThreshold(int workingMinutes, string expectedStatus)
    {
        var result = AttendanceCalculationPolicy.DetermineStatus(workingMinutes, "Present", preserveLateOnSufficientHours: false);
        Assert.Equal(expectedStatus, result);
    }

    [Fact]
    public void BreakDeduction_PrefersBreakLogsWithoutDoubleSubtraction()
    {
        var start = new DateTime(2026, 12, 10, 3, 30, 0, DateTimeKind.Utc); // 9:00 AM IST
        var end = new DateTime(2026, 12, 10, 9, 45, 0, DateTimeKind.Utc);   // 3:15 PM IST (6h 15m raw)

        var breakLogs = new List<(DateTime BreakStart, DateTime? BreakEnd, int BreakMinutes)>
        {
            (start.AddHours(3), start.AddHours(3).AddMinutes(30), 30)
        };

        // Stored TotalBreakMinutes is also 30 — must subtract only ONCE (30, not 60!)
        var effectiveBreak = AttendanceCalculationPolicy.ResolveEffectiveBreakMinutes(30, breakLogs);
        Assert.Equal(30, effectiveBreak);

        var worked = AttendanceCalculationPolicy.CalculateWorkingMinutes(start, end, effectiveBreak, excludeBreaks: true);
        Assert.Equal(345, worked); // 375 - 30 = 345 (5h 45m) => Half-Day Leave
        Assert.Equal("Half-Day Leave", AttendanceCalculationPolicy.DetermineStatus(worked));
    }

    [Fact]
    public void OvernightShift_DurationCalculationAcrossMidnight()
    {
        var checkInUtc = new DateTime(2026, 12, 10, 16, 30, 0, DateTimeKind.Utc);  // 10:00 PM IST
        var checkOutSixHours = new DateTime(2026, 12, 10, 22, 30, 0, DateTimeKind.Utc); // 4:00 AM IST next day
        var checkOutFiveHours = new DateTime(2026, 12, 10, 21, 30, 0, DateTimeKind.Utc); // 3:00 AM IST next day

        var sixHrs = AttendanceCalculationPolicy.CalculateWorkingMinutes(checkInUtc, checkOutSixHours);
        var fiveHrs = AttendanceCalculationPolicy.CalculateWorkingMinutes(checkInUtc, checkOutFiveHours);

        Assert.Equal(360, sixHrs);
        Assert.Equal("Present", AttendanceCalculationPolicy.DetermineStatus(sixHrs));
        Assert.Equal(300, fiveHrs);
        Assert.Equal("Half-Day Leave", AttendanceCalculationPolicy.DetermineStatus(fiveHrs));
    }

    // ---------------------------------------------------------
    // 2. END-TO-END DEDUCTION, REVERSAL & IDEMPOTENCY TESTS
    // ---------------------------------------------------------

    [Fact]
    public async Task AdminUpdate_PresentToHalfDay_ThenRepeat_ThenReverseToPresent()
    {
        using var fx = new TestFixture();
        var date = fx.RecentWeekday();

        // Initial: 8 hours => Present (no deduction)
        var res1 = await fx.AttendanceService.AdminUpdateAttendance(
            fx.Org1Admin, "EMP001", date,
            date.AddHours(9), date.AddHours(17));
        Assert.IsType<OkObjectResult>(res1);

        var balAfterPresent = await fx.Context.EmployeeMonthlyLeaveBalances.FirstAsync(b => b.Employee_Id == "EMP001");
        Assert.Equal(2.0m, balAfterPresent.RemainingLeaves);
        Assert.Equal(0.0m, balAfterPresent.UsedLeaves);
        Assert.Empty(await fx.Context.LeaveBalanceTransactions.ToListAsync());

        // Present -> Half-Day Leave (5h 30m) => deduct 0.5
        var res2 = await fx.AttendanceService.AdminUpdateAttendance(
            fx.Org1Admin, "EMP001", date,
            date.AddHours(9), date.AddHours(14).AddMinutes(30));
        var ok2 = Assert.IsType<OkObjectResult>(res2);
        var json2 = JsonSerializer.Serialize(ok2.Value);
        Assert.Contains("Half-Day Leave", json2);
        Assert.Contains("Deducted", json2);

        fx.Context.ChangeTracker.Clear();
        var balAfterHalfDay = await fx.Context.EmployeeMonthlyLeaveBalances.FirstAsync(b => b.Employee_Id == "EMP001");
        Assert.Equal(1.5m, balAfterHalfDay.RemainingLeaves);
        Assert.Equal(0.5m, balAfterHalfDay.UsedLeaves);
        Assert.Equal(1, await fx.Context.LeaveBalanceTransactions.CountAsync());

        // Half-Day Leave -> Half-Day Leave (4h) => NO additional deduction
        var res3 = await fx.AttendanceService.AdminUpdateAttendance(
            fx.Org1Admin, "EMP001", date,
            date.AddHours(9), date.AddHours(13));
        var ok3 = Assert.IsType<OkObjectResult>(res3);
        Assert.Contains("AlreadyDeducted", JsonSerializer.Serialize(ok3.Value));

        fx.Context.ChangeTracker.Clear();
        var balAfterRepeat = await fx.Context.EmployeeMonthlyLeaveBalances.FirstAsync(b => b.Employee_Id == "EMP001");
        Assert.Equal(1.5m, balAfterRepeat.RemainingLeaves);
        Assert.Equal(1, await fx.Context.LeaveBalanceTransactions.CountAsync());

        // Half-Day Leave -> Present (exact 6h: 9:00 AM to 3:00 PM) => reverse 0.5 & preserve history
        var res4 = await fx.AttendanceService.AdminUpdateAttendance(
            fx.Org1Admin, "EMP001", date,
            date.AddHours(9), date.AddHours(15));
        var ok4 = Assert.IsType<OkObjectResult>(res4);
        var json4 = JsonSerializer.Serialize(ok4.Value);
        Assert.Contains("\"Status\":\"Present\"", json4);
        Assert.Contains("Reversed", json4);

        fx.Context.ChangeTracker.Clear();
        var balAfterReverse = await fx.Context.EmployeeMonthlyLeaveBalances.FirstAsync(b => b.Employee_Id == "EMP001");
        Assert.Equal(2.0m, balAfterReverse.RemainingLeaves);
        Assert.Equal(0.0m, balAfterReverse.UsedLeaves);

        var txs = await fx.Context.LeaveBalanceTransactions.OrderBy(t => t.Id).ToListAsync();
        Assert.Equal(2, txs.Count);
        Assert.Equal("Deduction", txs[0].TransactionType);
        Assert.True(txs[0].IsReversed);
        Assert.Equal("Reversal", txs[1].TransactionType);
        Assert.Equal(txs[0].Id, txs[1].ReversalOfTransactionId);
    }

    [Fact]
    public async Task InsufficientBalance_DoesNotGoNegative_RecordsLopPerPolicy()
    {
        using var fx = new TestFixture();
        var date = fx.RecentWeekday();

        // EMP002 is in probation (0.0 available leaves)
        var res = await fx.LeaveBalanceService.ReconcileAutoHalfDayLeaveAsync(
            "EMP002", date, attendanceId: null, previousStatus: "Present", newStatus: "Half-Day Leave", actor: "EMP002");

        Assert.False(res.DeductionApplied);
        Assert.True(res.LopApplied);
        Assert.Equal("InsufficientBalanceLop", res.Outcome);
        Assert.Equal(0.5m, res.LopDaysDeducted);

        var bal = await fx.Context.EmployeeMonthlyLeaveBalances.FirstAsync(b => b.Employee_Id == "EMP002");
        Assert.Equal(0m, bal.RemainingLeaves);
        Assert.Equal(0.5m, bal.LopLeaves);
    }

    [Fact]
    public async Task SkipsHoliday_WeeklyOff_AndApprovedLeave()
    {
        using var fx = new TestFixture();
        var weekday = fx.RecentWeekday();

        // Holiday
        fx.Context.Holidays.Add(new Holiday
        {
            OrganizationId = 1,
            Holiday_Name = "Test Holiday",
            Holiday_Date = weekday,
            Type = "Public",
            CreatedAt = DateTime.UtcNow
        });
        await fx.Context.SaveChangesAsync();

        var holidayRes = await fx.LeaveBalanceService.ReconcileAutoHalfDayLeaveAsync(
            "EMP001", weekday, null, "Present", "Half-Day Leave");
        Assert.Equal("SkippedHoliday", holidayRes.Outcome);

        // Weekly off (Sunday)
        var sunday = weekday;
        while (sunday.DayOfWeek != DayOfWeek.Sunday) sunday = sunday.AddDays(-1);
        var weekendRes = await fx.LeaveBalanceService.ReconcileAutoHalfDayLeaveAsync(
            "EMP001", sunday, null, "Present", "Half-Day Leave");
        Assert.Equal("SkippedWeeklyOff", weekendRes.Outcome);

        // Existing approved leave
        var leaveDate = weekday.AddDays(-7);
        while (leaveDate.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) leaveDate = leaveDate.AddDays(-1);
        fx.Context.EmployeeLeaves.Add(new EmployeeLeave
        {
            OrganizationId = 1,
            EmployeeId = "EMP001",
            EmployeeName = "Aarav One",
            LeaveType = "Casual",
            FromDate = leaveDate,
            ToDate = leaveDate,
            Status = "Approved by Admin",
            ApprovedType = "Leave",
            CreatedAt = DateTime.UtcNow
        });
        await fx.Context.SaveChangesAsync();

        var leaveRes = await fx.LeaveBalanceService.ReconcileAutoHalfDayLeaveAsync(
            "EMP001", leaveDate, null, "Present", "Half-Day Leave");
        Assert.Equal("SkippedApprovedLeave", leaveRes.Outcome);
        Assert.Empty(await fx.Context.LeaveBalanceTransactions.ToListAsync());
    }

    [Fact]
    public async Task UniqueIdempotencyKey_PreventsDuplicateConcurrentDeductions()
    {
        using var fx = new TestFixture();
        var date = fx.RecentWeekday();

        var first = await fx.LeaveBalanceService.ReconcileAutoHalfDayLeaveAsync(
            "EMP001", date, 101, "Present", "Half-Day Leave");
        Assert.Equal("Deducted", first.Outcome);

        // Attempting to insert duplicate IdempotencyKey directly violates unique constraint
        fx.Context.LeaveBalanceTransactions.Add(new LeaveBalanceTransaction
        {
            OrganizationId = 1,
            EmployeeId = "EMP001",
            AttendanceId = 101,
            AttendanceDate = date,
            LeaveYear = date.Year,
            LeaveMonth = date.Month,
            TransactionType = "Deduction",
            Days = 0.5m,
            PaidDaysDeducted = 0.5m,
            Source = AttendanceCalculationPolicy.AutoAttendanceSource,
            IdempotencyKey = $"AUTO_ATT:1:EMP001:{date:yyyyMMdd}:D1",
            CreatedAtUtc = DateTime.UtcNow
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => fx.Context.SaveChangesAsync());
    }

    // ---------------------------------------------------------
    // 3. DUPLICATE CHECKOUT, CHECKOUT CALC & NOTIFICATION TEST
    // ---------------------------------------------------------

    [Fact]
    public async Task CheckOut_BelowSixHours_DeductsHalfDay_Notifies_AndBlocksDuplicate()
    {
        using var fx = new TestFixture();
        var todayUtc = DateTime.UtcNow.Date;
        var checkInUtc = DateTime.UtcNow.AddHours(-4); // 4 hours ago => Half-Day Leave

        // Ensure checkout cutoff is after current IST time
        var attSettings = await fx.Context.AttendanceSettings.FirstAsync();
        attSettings.CheckoutTime = new TimeSpan(23, 59, 0);
        await fx.Context.SaveChangesAsync();

        // Only run test on a working day; if today is weekend, clear weekly off via team override
        if (todayUtc.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            var team = new Team { TeamName = "NoOffTeam", WeeklyOffDays = "Wednesday", IsActive = true, OrganizationId = 1 };
            fx.Context.Teams.Add(team);
            await fx.Context.SaveChangesAsync();
            fx.Context.TeamMembers.Add(new TeamMember { TeamId = team.Id, EmployeeId = "EMP001" });
            await fx.Context.SaveChangesAsync();
        }

        fx.Context.Attendance.Add(new Attendance
        {
            Employee_Id = "EMP001",
            Attendance_Date = todayUtc,
            Check_In = checkInUtc,
            Status = "Present",
            TotalBreakMinutes = 0
        });
        await fx.Context.SaveChangesAsync();

        var dto = new CheckOutLocationDto { Latitude = 17.445m, Longitude = 78.348m };
        var res = await fx.AttendanceService.CheckOut(fx.Org1Employee, dto);
        var ok = Assert.IsType<OkObjectResult>(res);
        var json = JsonSerializer.Serialize(ok.Value);
        Assert.Contains("Half-Day Leave", json);
        Assert.Contains("Deducted", json);

        // Balance reduced by 0.5
        fx.Context.ChangeTracker.Clear();
        var bal = await fx.Context.EmployeeMonthlyLeaveBalances.FirstAsync(b => b.Employee_Id == "EMP001");
        Assert.Equal(1.5m, bal.RemainingLeaves);

        // Notification created for employee
        Assert.True(await fx.Context.UserNotifications.AnyAsync(n => n.Employee_Id == "EMP001" && n.Title.Contains("Half-Day")));

        // Repeated checkout must return 409 Conflict and NOT create a second deduction
        var dupRes = await fx.AttendanceService.CheckOut(fx.Org1Employee, dto);
        Assert.IsType<ConflictObjectResult>(dupRes);
        Assert.Equal(1, await fx.Context.LeaveBalanceTransactions.CountAsync());
    }

    // ---------------------------------------------------------
    // 4. SECURITY: TENANT ISOLATION, BRANCH ISOLATION, RBAC
    // ---------------------------------------------------------

    [Fact]
    public async Task Security_CrossTenant_Branch_And_EmployeePermission_Enforced()
    {
        using var fx = new TestFixture();
        var date = fx.RecentWeekday();

        // Cross-tenant: Org2 admin cannot update Org1 employee
        var crossTenant = await fx.AttendanceService.AdminUpdateAttendance(
            fx.Org2Admin, "EMP001", date, date.AddHours(9), date.AddHours(17));
        var ctObj = Assert.IsType<ObjectResult>(crossTenant);
        Assert.Equal(StatusCodes.Status403Forbidden, ctObj.StatusCode);

        // Regular employee without Attendance:Edit permission denied
        fx.PermissionService.AllowAttendanceEdit = false;
        var unauthEmp = await fx.AttendanceService.AdminUpdateAttendance(
            fx.Org1Employee, "EMP001", date, date.AddHours(9), date.AddHours(17));
        var unauthObj = Assert.IsType<ObjectResult>(unauthEmp);
        Assert.Equal(StatusCodes.Status403Forbidden, unauthObj.StatusCode);

        // Branch isolation: HR employee in BR-A cannot update employee in BR-B
        fx.PermissionService.AllowAttendanceEdit = true;
        var crossBranch = await fx.AttendanceService.AdminUpdateAttendance(
            fx.HrBranchAEmployee, "EMP-BR-B", date, date.AddHours(9), date.AddHours(17));
        var cbObj = Assert.IsType<ObjectResult>(crossBranch);
        Assert.Equal(StatusCodes.Status403Forbidden, cbObj.StatusCode);

        // Branch match: HR employee in BR-A CAN update employee in BR-A
        var sameBranch = await fx.AttendanceService.AdminUpdateAttendance(
            fx.HrBranchAEmployee, "EMP001", date, date.AddHours(9), date.AddHours(15));
        Assert.IsType<OkObjectResult>(sameBranch);
    }

    [Fact]
    public async Task GetMyLeaveBalance_ReturnsDecimalHalfDayPrecision()
    {
        using var fx = new TestFixture();
        var date = fx.RecentWeekday();

        await fx.LeaveBalanceService.ReconcileAutoHalfDayLeaveAsync(
            "EMP001", date, 99, "Present", "Half-Day Leave", actor: "EMP001");

        var balanceObj = await fx.LeaveBalanceService.GetMyLeaveBalance(fx.Org1Employee);
        Assert.NotNull(balanceObj);
        var json = JsonSerializer.Serialize(balanceObj);
        Assert.Contains("\"UsedLeaves\":0.5", json);
        Assert.Contains("\"RemainingLeaves\":1.5", json);
        Assert.Contains("\"AutoHalfDayDeductions\":0.5", json);
        Assert.Contains("\"LeaveCategoryConfigured\":false", json);
    }
}
