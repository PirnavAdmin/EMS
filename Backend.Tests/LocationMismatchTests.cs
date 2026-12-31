using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EmployeeManagementSystem.Tests;

public sealed class LocationMismatchTests
{
    private sealed record SentEmail(string To, string Subject, string Body);

    private sealed class FakeEmailService : IEmailService
    {
        public List<SentEmail> SentEmails { get; } = new();
        public Exception? ThrowOnSend { get; set; }

        public Task SendOtpAsync(string toEmail, string otp) => Task.CompletedTask;
        public Task SendEmployeeCredentials(string toEmail, string employeeName) => Task.CompletedTask;
        public Task SendEmailWithAttachment(string toEmail, string subject, string body, string attachmentPath) => Task.CompletedTask;
        public Task SendEmailForPurposeAsync(string purpose, string toEmail, string subject, string body) => Task.CompletedTask;
        public Task SendPayslipEmail(string toEmail, string employeeName, string month, int year, string attachmentPath) => Task.CompletedTask;
        public Task SendLocationMismatchEmail(string adminEmail, string employeeId, string employeeName, string employeeEmail, decimal checkInLatitude, decimal checkInLongitude, decimal checkOutLatitude, decimal checkOutLongitude, decimal distance, string reason) => Task.CompletedTask;

        public Task SendEmailAsync(
            string toEmail,
            string subject,
            string body,
            string? replyToEmail = null,
            string? senderDisplayName = null)
        {
            if (ThrowOnSend != null)
            {
                throw ThrowOnSend;
            }

            SentEmails.Add(new SentEmail(toEmail, subject, body));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAdminNotificationService : IAdminNotificationService
    {
        public Task<IActionResult> GetNotifications(ClaimsPrincipal user) => Task.FromResult<IActionResult>(new OkResult());
        public Task<IActionResult> GetUnreadCount(ClaimsPrincipal user) => Task.FromResult<IActionResult>(new OkResult());
        public Task<IActionResult> MarkAsRead(ClaimsPrincipal user, int id) => Task.FromResult<IActionResult>(new OkResult());
        public Task<IActionResult> MarkAllAsRead(ClaimsPrincipal user) => Task.FromResult<IActionResult>(new OkResult());
        public Task CreateNotification(string title, string message, int? organizationId = null) => Task.CompletedTask;
    }

    private sealed class FakeLeaveBalanceService : ILeaveBalanceService
    {
        public int RestoreLeaveCallCount { get; private set; }

        public Task<(int PaidLeaves, int LopDays)> ApproveLeaveAsync(EmployeeLeave leave) => Task.FromResult((0, 0));

        public Task RestoreLeaveAsync(EmployeeLeave leave)
        {
            RestoreLeaveCallCount++;
            return Task.CompletedTask;
        }

        public Task<object?> GetLeaveBalanceByEmployeeId(string employeeId) => Task.FromResult<object?>(null);
        public Task<object?> GetMyLeaveBalance(ClaimsPrincipal user) => Task.FromResult<object?>(null);
        public Task<AutoLeaveDeductionResultDto> ReconcileAutoHalfDayLeaveAsync(
            string employeeId,
            DateTime attendanceDateUtc,
            int? attendanceId,
            string? previousStatus,
            string? newStatus,
            string? actor = null,
            bool saveChanges = true) => Task.FromResult(new AutoLeaveDeductionResultDto());
        public Task<List<LeaveBalanceTransactionDto>> GetLeaveTransactionsAsync(string employeeId, int? year = null) =>
            Task.FromResult(new List<LeaveBalanceTransactionDto>());
    }

    private sealed class FakePermissionService : IPermissionService
    {
        public Task<List<object>> GetFinalPermissions(string employeeId) => Task.FromResult(new List<object>());
        public Task<bool> HasPermission(ClaimsPrincipal user, int moduleId, string permission) => Task.FromResult(true);
        public Task<bool> HasModulePermission(ClaimsPrincipal user, string moduleName, string permission) => Task.FromResult(true);
        public Task<bool> HasModuleAccessAsync(string employeeId, int moduleId) => Task.FromResult(true);
        public Task<HashSet<string>> GetEmployeesWithModuleAccessAsync(IEnumerable<string> employeeIds, int moduleId) => Task.FromResult(new HashSet<string>());
        public Task<bool> HasModulePermissionByNameAsync(ClaimsPrincipal user, string moduleName, string permission = "view", CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class TestFixture : IDisposable
    {
        private readonly SqliteConnection _connection;
        public AppDbContext Context { get; }
        public FakeEmailService EmailService { get; } = new();
        public FakeLeaveBalanceService LeaveBalanceService { get; } = new();
        public EmployeeLeaveService Service { get; }
        public ClaimsPrincipal AdminUser { get; }

        public TestFixture()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_connection)
                .Options;

            Context = new AppDbContext(options);
            Context.Database.EnsureCreated();

            Context.Admins.Add(new Admin
            {
                Id = 1,
                FullName = "HR Admin",
                Email = "admin@company.com",
                Password = "hash",
                Role = "Admin",
                OrganizationId = 10,
                IsActive = true
            });

            Context.Employees.AddRange(
                new Employee
                {
                    Id = 1,
                    Employee_Id = "EMP001",
                    Name = "Aarav Sharma",
                    Department = "Engineering",
                    RoleName = "Employee",
                    Status = "Active",
                    Email = "aarav.sharma@company.com",
                    JoiningDate = new DateTime(2024, 1, 1),
                    AdminId = 1,
                    OrganizationId = 10
                },
                new Employee
                {
                    Id = 2,
                    Employee_Id = "EMP002",
                    Name = "Meera Nair",
                    Department = "Operations",
                    RoleName = "Employee",
                    Status = "Active",
                    Email = "meera.nair@company.com",
                    JoiningDate = new DateTime(2024, 1, 1),
                    AdminId = 1,
                    OrganizationId = 10
                });

            Context.SaveChanges();

            AdminUser = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Role, "Admin"),
                new Claim(ClaimTypes.Email, "admin@company.com"),
                new Claim("AdminId", "1"),
                new Claim("OrganizationId", "10")
            }, "TestAuth"));

            var httpContextAccessor = new HttpContextAccessor
            {
                HttpContext = new DefaultHttpContext { User = AdminUser }
            };

            Service = new EmployeeLeaveService(
                Context,
                new FakeAdminNotificationService(),
                EmailService,
                LeaveBalanceService,
                httpContextAccessor,
                new FakePermissionService());
        }

        public Attendance SeedMismatch(
            string employeeId,
            DateTime date,
            string attendanceStatus = "Present",
            string reason = "Client visit",
            string locationStatus = "MISMATCH")
        {
            var att = new Attendance
            {
                Employee_Id = employeeId,
                Attendance_Date = date.Date,
                Check_In = date.Date.AddHours(9),
                Check_Out = date.Date.AddHours(18),
                WorkingMinutes = 540,
                Status = attendanceStatus,
                IsLocationMismatch = true,
                LocationStatus = locationStatus,
                LocationChangeReason = reason,
                CheckInLatitude = 12.9716m,
                CheckInLongitude = 77.5946m,
                CheckOutLatitude = 13.0000m,
                CheckOutLongitude = 77.6200m
            };

            Context.Attendance.Add(att);
            Context.SaveChanges();
            return att;
        }

        public async Task<List<AttendanceLocationMismatchResponseDto>> GetMismatchesAsync()
        {
            var result = await Service.GetAllLocationMismatches(AdminUser);
            var ok = Assert.IsType<OkObjectResult>(result);
            return Assert.IsAssignableFrom<List<AttendanceLocationMismatchResponseDto>>(ok.Value);
        }

        public void Dispose()
        {
            Context.Dispose();
            _connection.Dispose();
        }
    }

    [Fact]
    public async Task FirstMismatchWarning_SentOnce_AndNotShownOrAllowedForRepeatedMismatches()
    {
        using var fixture = new TestFixture();
        var first = fixture.SeedMismatch("EMP001", new DateTime(2026, 12, 1), reason: "First offsite");
        var second = fixture.SeedMismatch("EMP001", new DateTime(2026, 12, 5), reason: "Second offsite");

        var initialList = await fixture.GetMismatchesAsync();
        Assert.Equal(2, initialList.Count);

        var firstDto = initialList.Single(x => x.Id == first.Id);
        var secondDto = initialList.Single(x => x.Id == second.Id);

        Assert.True(firstDto.IsFirstMismatch);
        Assert.True(firstDto.CanSendWarning);
        Assert.False(firstDto.WarningSent);

        Assert.False(secondDto.IsFirstMismatch);
        Assert.False(secondDto.CanSendWarning);
        Assert.False(secondDto.WarningSent);

        // Sending warning on repeated mismatch must be rejected
        var repeatedWarnResult = await fixture.Service.SendLocationMismatchWarning(second.Id, fixture.AdminUser);
        Assert.IsType<BadRequestObjectResult>(repeatedWarnResult);
        Assert.Empty(fixture.EmailService.SentEmails);

        // Sending warning on first mismatch succeeds with improved professional content
        var firstWarnResult = await fixture.Service.SendLocationMismatchWarning(first.Id, fixture.AdminUser);
        Assert.IsType<OkObjectResult>(firstWarnResult);

        Assert.Single(fixture.EmailService.SentEmails);
        var sentEmail = fixture.EmailService.SentEmails[0];
        Assert.Equal("aarav.sharma@company.com", sentEmail.To);
        Assert.Contains("Warning", sentEmail.Subject);
        Assert.Contains("Dear Aarav Sharma", sentEmail.Body);
        Assert.Contains("01-Dec-2026", sentEmail.Body);
        Assert.Contains("permitted work location", sentEmail.Body);
        Assert.Contains("HR/Admin Team", sentEmail.Body);

        // Retrying warning on first mismatch is blocked as Conflict (no duplicate email)
        var duplicateWarnResult = await fixture.Service.SendLocationMismatchWarning(first.Id, fixture.AdminUser);
        Assert.IsType<ConflictObjectResult>(duplicateWarnResult);
        Assert.Single(fixture.EmailService.SentEmails);

        // After warning, both records reflect employee warning sent and CanSendWarning == false
        var refreshedList = await fixture.GetMismatchesAsync();
        Assert.All(refreshedList, item =>
        {
            Assert.True(item.EmployeeWarningSent);
            Assert.False(item.CanSendWarning);
        });
        Assert.True(refreshedList.Single(x => x.Id == first.Id).WarningSent);
        Assert.False(refreshedList.Single(x => x.Id == second.Id).WarningSent);
    }

    [Fact]
    public async Task ApproveAndReject_RemainVisibleInList_WithCorrectStatusAndReason()
    {
        using var fixture = new TestFixture();
        var rec1 = fixture.SeedMismatch("EMP001", new DateTime(2026, 12, 2), attendanceStatus: "Late");
        var rec2 = fixture.SeedMismatch("EMP002", new DateTime(2026, 12, 3), attendanceStatus: "Present");

        var approveResult = await fixture.Service.ApproveLocationMismatch(rec1.Id, fixture.AdminUser);
        Assert.IsType<OkObjectResult>(approveResult);

        var rejectEmpty = await fixture.Service.RejectLocationMismatch(rec2.Id, "   ", fixture.AdminUser);
        Assert.IsType<BadRequestObjectResult>(rejectEmpty);
        Assert.Empty(fixture.EmailService.SentEmails);

        var rejectResult = await fixture.Service.RejectLocationMismatch(
            rec2.Id,
            "Checked out outside approved branch boundary.",
            fixture.AdminUser);
        Assert.IsType<OkObjectResult>(rejectResult);

        // Both records stay visible after refresh
        var list = await fixture.GetMismatchesAsync();
        Assert.Equal(2, list.Count);

        var approvedDto = list.Single(x => x.Id == rec1.Id);
        Assert.Equal("Approved", approvedDto.Status);
        Assert.Null(approvedDto.RejectionReason);

        var rejectedDto = list.Single(x => x.Id == rec2.Id);
        Assert.Equal("Rejected", rejectedDto.Status);
        Assert.Equal("Checked out outside approved branch boundary.", rejectedDto.RejectionReason);

        // Verify email sent only to the employee associated with rec2
        Assert.Single(fixture.EmailService.SentEmails);
        var email = fixture.EmailService.SentEmails[0];
        Assert.Equal("meera.nair@company.com", email.To);
        Assert.Equal("Attendance Location Mismatch – Rejection Notification", email.Subject);
        Assert.Contains("Dear Meera Nair", email.Body);
        Assert.Contains("03-Dec-2026", email.Body);
        Assert.Contains("Checked out outside approved branch boundary.", email.Body);
        Assert.Contains("marked as LOP (Loss of Pay)", email.Body);
        Assert.DoesNotContain("marked as Leave", email.Body);

        // Verify attendance updated to LOP and no Leave Management entry created
        var dbAtt2 = await fixture.Context.Attendance.AsNoTracking().FirstAsync(a => a.Id == rec2.Id);
        Assert.Equal("REJECTED", dbAtt2.LocationStatus);
        Assert.Equal("LOP", dbAtt2.Status);
        Assert.Equal(0, fixture.Context.EmployeeLeaves.Count(l => l.EmployeeId == "EMP002"));

        // Duplicate reject API call cannot send duplicate email or create duplicate attendance/LOP records
        var dupReject = await fixture.Service.RejectLocationMismatch(rec2.Id, "Another reason", fixture.AdminUser);
        Assert.IsType<BadRequestObjectResult>(dupReject);
        Assert.Single(fixture.EmailService.SentEmails);
        Assert.Equal(0, fixture.Context.EmployeeLeaves.Count(l => l.EmployeeId == "EMP002"));
        Assert.Equal(1, fixture.Context.Attendance.Count(a => a.Employee_Id == "EMP002" && a.Status == "LOP"));
    }

    [Fact]
    public async Task Reject_WhenEmailFails_PersistsOnceAndPreventsDuplicatesOnRetry()
    {
        using var fixture = new TestFixture();
        var rec = fixture.SeedMismatch("EMP001", new DateTime(2026, 12, 4));
        fixture.EmailService.ThrowOnSend = new InvalidOperationException("SMTP unavailable");

        var rejectResult = await fixture.Service.RejectLocationMismatch(rec.Id, "Unauthorized location", fixture.AdminUser);
        Assert.IsType<OkObjectResult>(rejectResult);

        Assert.Equal(0, fixture.Context.EmployeeLeaves.Count(l => l.EmployeeId == "EMP001"));
        var dbAtt = await fixture.Context.Attendance.AsNoTracking().FirstAsync(a => a.Id == rec.Id);
        Assert.Equal("REJECTED", dbAtt.LocationStatus);
        Assert.Equal("LOP", dbAtt.Status);

        // Retrying after SMTP failure is blocked cleanly with no duplicate records
        fixture.EmailService.ThrowOnSend = null;
        var retryResult = await fixture.Service.RejectLocationMismatch(rec.Id, "Unauthorized location", fixture.AdminUser);
        Assert.IsType<BadRequestObjectResult>(retryResult);
        Assert.Equal(0, fixture.Context.EmployeeLeaves.Count(l => l.EmployeeId == "EMP001"));
        Assert.Equal(1, fixture.Context.Attendance.Count(a => a.Employee_Id == "EMP001" && a.Status == "LOP"));
        Assert.Empty(fixture.EmailService.SentEmails);
    }

    [Fact]
    public async Task Reject_PreservesUnrelatedLeave_AndDoesNotModifyLeaveBalance()
    {
        using var fixture = new TestFixture();

        // Pre-existing unrelated leave on EMP002's mismatch date
        fixture.Context.EmployeeLeaves.Add(new EmployeeLeave
        {
            OrganizationId = 10,
            EmployeeId = "EMP002",
            EmployeeName = "Meera Nair",
            LeaveType = "Sick Leave",
            RequestedType = "Sick Leave",
            ApprovedType = "Leave",
            FromDate = new DateTime(2026, 12, 6),
            ToDate = new DateTime(2026, 12, 6),
            Reason = "Fever",
            Status = "Approved",
            PaidLeaveDays = 1,
            LOPDays = 0,
            CreatedAt = DateTime.UtcNow
        });
        fixture.Context.SaveChanges();

        var recEmp2 = fixture.SeedMismatch("EMP002", new DateTime(2026, 12, 6), attendanceStatus: "Present");

        Assert.IsType<OkObjectResult>(await fixture.Service.RejectLocationMismatch(recEmp2.Id, "Outside zone", fixture.AdminUser));
        var dbAtt = await fixture.Context.Attendance.AsNoTracking().FirstAsync(a => a.Id == recEmp2.Id);
        Assert.Equal("LOP", dbAtt.Status);
        Assert.Equal("REJECTED", dbAtt.LocationStatus);
        Assert.Single(fixture.Context.EmployeeLeaves.Where(l => l.EmployeeId == "EMP002"));
        Assert.Equal("Sick Leave", fixture.Context.EmployeeLeaves.Single(l => l.EmployeeId == "EMP002").LeaveType);
        Assert.Equal(0, fixture.LeaveBalanceService.RestoreLeaveCallCount);
    }

    [Fact]
    public async Task ApprovedFirstMismatch_DoesNotTreatSecondMismatchAsFirst()
    {
        using var fixture = new TestFixture();
        var first = fixture.SeedMismatch("EMP001", new DateTime(2026, 12, 1));
        Assert.IsType<OkObjectResult>(await fixture.Service.ApproveLocationMismatch(first.Id, fixture.AdminUser));

        var second = fixture.SeedMismatch("EMP001", new DateTime(2026, 12, 8));
        var list = await fixture.GetMismatchesAsync();

        var firstDto = list.Single(x => x.Id == first.Id);
        var secondDto = list.Single(x => x.Id == second.Id);

        Assert.True(firstDto.IsFirstMismatch);
        Assert.Equal("Approved", firstDto.Status);
        Assert.False(firstDto.CanSendWarning);

        Assert.False(secondDto.IsFirstMismatch);
        Assert.Equal("Pending", secondDto.Status);
        Assert.False(secondDto.CanSendWarning);

        var warnSecond = await fixture.Service.SendLocationMismatchWarning(second.Id, fixture.AdminUser);
        Assert.IsType<BadRequestObjectResult>(warnSecond);
        Assert.Empty(fixture.EmailService.SentEmails);
    }

    [Fact]
    public async Task Controller_RejectRequiresReason_And_PersistsRejectedStatus()
    {
        using var fixture = new TestFixture();
        var mismatch = fixture.SeedMismatch("EMP001", new DateTime(2026, 12, 9));

        var controller = new EmployeeLeaveController(
            fixture.Service,
            new FakeAuditLogService(),
            fixture.Context)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = fixture.AdminUser }
            }
        };

        var emptyReject = await controller.RejectLocationMismatch(mismatch.Id, new RejectLocationMismatchDto { Reason = "" });
        Assert.IsType<BadRequestObjectResult>(emptyReject);

        var validReject = await controller.RejectLocationMismatch(
            mismatch.Id,
            new RejectLocationMismatchDto { Reason = "Outside geofence" });
        Assert.IsType<OkObjectResult>(validReject);

        var afterReject = await fixture.GetMismatchesAsync();
        Assert.Equal("Rejected", afterReject.Single().Status);
        Assert.Equal("Outside geofence", afterReject.Single().RejectionReason);
    }

    private sealed class FakeAuditLogService : IAuditLogService
    {
        public Task LogCreateAsync(string module, string entityName, string entityId, string? description = null, object? newValues = null, string? organizationCode = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
        public Task LogUpdateAsync(string module, string entityName, string entityId, string? description = null, object? oldValues = null, object? newValues = null, string? organizationCode = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
        public Task LogDeleteAsync(string module, string entityName, string entityId, string? description = null, object? oldValues = null, string? organizationCode = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
        public Task LogActionAsync(string action, string module, string? entityName = null, string? entityId = null, string? description = null, object? oldValues = null, object? newValues = null, int statusCode = 200, string? organizationCode = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
        public Task<AuditLogPagedResult<AuditLogResponseDto>> GetAuditLogsAsync(ClaimsPrincipal user, AuditLogQueryParameters queryParams) => Task.FromResult(new AuditLogPagedResult<AuditLogResponseDto>());
        public Task<AuditLogResponseDto?> GetAuditLogByIdAsync(ClaimsPrincipal user, long id) => Task.FromResult<AuditLogResponseDto?>(null);
        public Task<AuditLogSummaryDto> GetAuditSummaryAsync(ClaimsPrincipal user) => Task.FromResult(new AuditLogSummaryDto());
        public Task<byte[]> ExportAuditLogsCsvAsync(ClaimsPrincipal user, AuditLogQueryParameters queryParams) => Task.FromResult(Array.Empty<byte>());
        public Task LogAsync(string action, string module, string? entityId = null, string? description = null, string? oldValue = null, string? newValue = null, ClaimsPrincipal? user = null, string? ipAddress = null) => Task.CompletedTask;
        public Task LogStatusChangeAsync(string entityType, string entityId, string? previousStatus, string newStatus, string? reason = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
        public Task CreateSuperAdminNotificationAsync(string title, string message, string type = "Info") => Task.CompletedTask;
    }
}
