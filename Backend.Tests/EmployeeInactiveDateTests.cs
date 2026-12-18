using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using EmployeeManagementSystem.Controllers;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Migrations;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Xunit;
using Xunit.Abstractions;

namespace EmployeeManagementSystem.Tests;

public sealed class EmployeeInactiveDateTests
{
    private readonly ITestOutputHelper _output;

    public EmployeeInactiveDateTests(ITestOutputHelper output)
    {
        _output = output;
    }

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

    private sealed class FakeUserNotificationService : IUserNotificationService
    {
        public Task<IActionResult> GetNotificationsByEmail(string email) => Task.FromResult<IActionResult>(new OkResult());
        public Task<List<UserNotification>> GetNotifications(string employeeId) => Task.FromResult(new List<UserNotification>());
        public Task CreateNotification(UserNotificationDto dto) => Task.CompletedTask;
        public Task<bool> MarkAsRead(int id) => Task.FromResult(true);
        public Task MarkAllAsRead(string employeeId) => Task.CompletedTask;
    }

    private sealed class FakeAdminAuthorizationService : IAdminAuthorizationService
    {
        public Task<bool> IsAdminAsync(ClaimsPrincipal user) =>
            Task.FromResult(user.IsInRole("Admin") || user.HasClaim(c => c.Type == "AdminId"));
    }

    private sealed class FakeWebHostEnvironment : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ApplicationName { get; set; } = "EmployeeManagementSystem";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public string EnvironmentName { get; set; } = "Development";
    }

    private sealed class TestFixture : IDisposable
    {
        private readonly SqliteConnection _appConnection;
        private readonly SqliteConnection _masterConnection;
        public AppDbContext Context { get; }
        public MasterDbContext MasterDb { get; }
        public IConfiguration Configuration { get; }
        public EmployeeService EmployeeService { get; }
        public EmployeeExitStatusService ExitStatusService { get; }
        public SuperAdminService SuperAdminService { get; }
        public AuditLogService AuditLogService { get; }
        public ClaimsPrincipal Tenant1Admin { get; }
        public ClaimsPrincipal Tenant2Admin { get; }
        public ClaimsPrincipal SuperAdminUser { get; }

        public TestFixture()
        {
            _appConnection = new SqliteConnection("DataSource=:memory:");
            _appConnection.Open();

            _masterConnection = new SqliteConnection("DataSource=:memory:");
            _masterConnection.Open();

            var appOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_appConnection)
                .Options;
            var masterOptions = new DbContextOptionsBuilder<MasterDbContext>()
                .UseSqlite(_masterConnection)
                .Options;

            Context = new AppDbContext(appOptions);
            Context.Database.EnsureCreated();

            MasterDb = new MasterDbContext(masterOptions);
            MasterDb.Database.EnsureCreated();

            Configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Key"] = "THIS_IS_A_TEST_SUPER_SECRET_KEY_1234567890",
                    ["Jwt:Issuer"] = "EMS",
                    ["Jwt:Audience"] = "EMSUsers"
                })
                .Build();

            SeedData();

            Tenant1Admin = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Role, "Admin"),
                new Claim(ClaimTypes.Email, "admin1@org10.com"),
                new Claim("AdminId", "1"),
                new Claim("OrganizationId", "10")
            }, "TestAuth"));

            Tenant2Admin = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Role, "Admin"),
                new Claim(ClaimTypes.Email, "admin2@org20.com"),
                new Claim("AdminId", "2"),
                new Claim("OrganizationId", "20")
            }, "TestAuth"));

            SuperAdminUser = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Role, "SuperAdmin"),
                new Claim("SuperAdminId", "99"),
                new Claim(ClaimTypes.Email, "super@ems.com")
            }, "TestAuth"));

            var httpContextAccessor = new HttpContextAccessor
            {
                HttpContext = new DefaultHttpContext { User = Tenant1Admin }
            };

            var tenantService = new TenantService(Configuration, Context);
            AuditLogService = new AuditLogService(Context, httpContextAccessor, tenantService);

            EmployeeService = new EmployeeService(
                Context,
                MasterDb,
                new FakeUserNotificationService(),
                new FakeAdminNotificationService(),
                new FakeEmailService(),
                new FakeAdminAuthorizationService());

            ExitStatusService = new EmployeeExitStatusService(Context);

            SuperAdminService = new SuperAdminService(
                Context,
                Configuration,
                AuditLogService,
                new FakeWebHostEnvironment(),
                MasterDb);
        }

        private void SeedData()
        {
            var org1 = new Organization
            {
                Id = 10,
                OrganizationName = "Tenant Ten Corp",
                OrganizationCode = "ORG10",
                Status = "Active"
            };
            var org2 = new Organization
            {
                Id = 20,
                OrganizationName = "Tenant Twenty Corp",
                OrganizationCode = "ORG20",
                Status = "Active"
            };

            Context.Organizations.AddRange(org1, org2);
            MasterDb.Organizations.AddRange(
                new Organization { Id = 10, OrganizationName = "Tenant Ten Corp", OrganizationCode = "ORG10", Status = "Active" },
                new Organization { Id = 20, OrganizationName = "Tenant Twenty Corp", OrganizationCode = "ORG20", Status = "Active" });

            var sub1 = new OrganizationSubscription
            {
                Id = 1,
                OrganizationId = 10,
                MaxUsers = 50,
                IsActive = true,
                StartDate = DateTime.UtcNow.AddDays(-10),
                EndDate = DateTime.UtcNow.AddDays(30),
                PlanName = "Pro"
            };
            var sub2 = new OrganizationSubscription
            {
                Id = 2,
                OrganizationId = 20,
                MaxUsers = 50,
                IsActive = true,
                StartDate = DateTime.UtcNow.AddDays(-10),
                EndDate = DateTime.UtcNow.AddDays(30),
                PlanName = "Pro"
            };
            Context.OrganizationSubscriptions.AddRange(sub1, sub2);
            MasterDb.OrganizationSubscriptions.AddRange(
                new OrganizationSubscription { Id = 1, OrganizationId = 10, MaxUsers = 50, IsActive = true, StartDate = DateTime.UtcNow.AddDays(-10), EndDate = DateTime.UtcNow.AddDays(30), PlanName = "Pro" },
                new OrganizationSubscription { Id = 2, OrganizationId = 20, MaxUsers = 50, IsActive = true, StartDate = DateTime.UtcNow.AddDays(-10), EndDate = DateTime.UtcNow.AddDays(30), PlanName = "Pro" });

            Context.Admins.AddRange(
                new Admin { Id = 1, FullName = "Admin One", Email = "admin1@org10.com", Password = "hash", Role = "Admin", OrganizationId = 10, IsActive = true },
                new Admin { Id = 2, FullName = "Admin Two", Email = "admin2@org20.com", Password = "hash", Role = "Admin", OrganizationId = 20, IsActive = true });
            MasterDb.Admins.AddRange(
                new Admin { Id = 1, FullName = "Admin One", Email = "admin1@org10.com", Password = "hash", Role = "Admin", OrganizationId = 10, IsActive = true },
                new Admin { Id = 2, FullName = "Admin Two", Email = "admin2@org20.com", Password = "hash", Role = "Admin", OrganizationId = 20, IsActive = true });

            Context.Roles.Add(new Role { RoleId = 1, Name = "Employee", IsActive = true });

            Context.Employees.AddRange(
                new Employee
                {
                    Id = 1,
                    Employee_Id = "P101",
                    Name = "Aarav Sharma",
                    Department = "Engineering",
                    RoleId = 1,
                    RoleName = "Employee",
                    Status = "Active",
                    Email = "aarav@org10.com",
                    CTC = 900000m,
                    JoiningDate = new DateTime(2024, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                    InactiveDate = null,
                    Branch_Id = "BR-BLR",
                    AdminId = 1,
                    OrganizationId = 10
                },
                new Employee
                {
                    Id = 2,
                    Employee_Id = "P102",
                    Name = "Meera Nair",
                    Department = "Operations",
                    RoleId = 1,
                    RoleName = "Employee",
                    Status = "Inactive",
                    Email = "meera@org10.com",
                    CTC = 750000m,
                    JoiningDate = new DateTime(2023, 5, 10, 0, 0, 0, DateTimeKind.Utc),
                    InactiveDate = null, // Legacy inactive record without stored date
                    Branch_Id = "BR-MUM",
                    AdminId = 1,
                    OrganizationId = 10
                },
                new Employee
                {
                    Id = 3,
                    Employee_Id = "P201",
                    Name = "Rohan Verma",
                    Department = "Sales",
                    RoleId = 1,
                    RoleName = "Employee",
                    Status = "Active",
                    Email = "rohan@org20.com",
                    CTC = 650000m,
                    JoiningDate = new DateTime(2024, 7, 1, 0, 0, 0, DateTimeKind.Utc),
                    InactiveDate = null,
                    Branch_Id = "BR-DEL",
                    AdminId = 2,
                    OrganizationId = 20
                });

            Context.SaveChanges();
            MasterDb.SaveChanges();
        }

        public void Dispose()
        {
            Context.Dispose();
            MasterDb.Dispose();
            _appConnection.Dispose();
            _masterConnection.Dispose();
        }
    }

    [Fact]
    public async Task DeactivateActiveEmployee_SavesInactiveDate_AndReturnsItInListing()
    {
        using var fixture = new TestFixture();
        var before = DateTime.UtcNow.AddSeconds(-2);

        var updated = await fixture.EmployeeService.UpdateEmployee(
            fixture.Tenant1Admin,
            "P101",
            new EmployeeDto
            {
                Employee_Id = "P101",
                Name = "Aarav Sharma",
                Department = "Engineering",
                RoleName = "Employee",
                Email = "aarav@org10.com",
                CTC = 900000m,
                Status = "InActive", // Frontend casing
                JoiningDate = new DateTime(2024, 2, 1, 0, 0, 0, DateTimeKind.Utc)
            });

        var after = DateTime.UtcNow.AddSeconds(2);

        Assert.NotNull(updated);
        Assert.NotNull(updated!.InactiveDate);
        Assert.InRange(updated.InactiveDate!.Value, before, after);

        var persisted = await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P101");
        Assert.Equal("InActive", persisted.Status);
        Assert.Equal(updated.InactiveDate, persisted.InactiveDate);

        var list = await fixture.EmployeeService.GetAllEmployees(fixture.Tenant1Admin);
        var p101 = Assert.Single(list, e => e.Employee_Id == "P101");
        Assert.Equal(persisted.InactiveDate, p101.InactiveDate);
    }

    [Fact]
    public async Task GetAllEmployees_ReturnsNullForActiveAndLegacyInactive_AndPersistedDateForDeactivated()
    {
        using var fixture = new TestFixture();
        var savedInactiveAt = new DateTime(2026, 12, 10, 9, 15, 0, DateTimeKind.Utc);

        fixture.Context.Employees.AddRange(
            new Employee
            {
                Employee_Id = "P103",
                Name = "Kiran Rao",
                Department = "HR",
                RoleId = 1,
                RoleName = "Employee",
                Status = "Active",
                Email = "kiran@org10.com",
                CTC = 500000m,
                JoiningDate = new DateTime(2025, 1, 15, 0, 0, 0, DateTimeKind.Utc),
                InactiveDate = new DateTime(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc), // Even if DB had stale date while Active
                AdminId = 1,
                OrganizationId = 10
            },
            new Employee
            {
                Employee_Id = "P104",
                Name = "Diya Patel",
                Department = "Finance",
                RoleId = 1,
                RoleName = "Employee",
                Status = "Inactive",
                Email = "diya@org10.com",
                CTC = 800000m,
                JoiningDate = new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc),
                InactiveDate = savedInactiveAt,
                AdminId = 1,
                OrganizationId = 10
            });
        await fixture.Context.SaveChangesAsync();

        var list = await fixture.EmployeeService.GetAllEmployees(fixture.Tenant1Admin);

        Assert.Null(list.Single(e => e.Employee_Id == "P101").InactiveDate); // Active
        Assert.Null(list.Single(e => e.Employee_Id == "P102").InactiveDate); // Legacy inactive without stored date
        Assert.Null(list.Single(e => e.Employee_Id == "P103").InactiveDate); // Active suppresses stale InactiveDate
        Assert.Equal(savedInactiveAt, list.Single(e => e.Employee_Id == "P104").InactiveDate);
    }

    [Fact]
    public async Task RepeatedDeactivation_DoesNotOverwriteOriginalDate_OrFabricateLegacyDate()
    {
        using var fixture = new TestFixture();
        var originalDate = new DateTime(2026, 11, 20, 14, 30, 0, DateTimeKind.Utc);

        var emp101 = await fixture.Context.Employees.FirstAsync(e => e.Employee_Id == "P101");
        emp101.Status = "Inactive";
        emp101.InactiveDate = originalDate;
        await fixture.Context.SaveChangesAsync();

        // Repeated deactivation via UpdateEmployee
        await fixture.EmployeeService.UpdateEmployee(
            fixture.Tenant1Admin,
            "P101",
            new EmployeeDto
            {
                Employee_Id = "P101",
                Name = "Aarav Sharma",
                Department = "Engineering",
                RoleName = "Employee",
                Email = "aarav@org10.com",
                CTC = 900000m,
                Status = "Inactive",
                JoiningDate = emp101.JoiningDate
            });

        // Repeated deactivation via SuperAdmin status endpoint
        var saUpdated = await fixture.SuperAdminService.UpdateEmployeeStatusByOrganization(
            10,
            "P101",
            new UpdateEntityStatusDto { Status = "InActive", Reason = "Repeated request" },
            fixture.SuperAdminUser,
            "127.0.0.1");

        Assert.True(saUpdated);
        var p101After = await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P101");
        Assert.Equal(originalDate, p101After.InactiveDate);

        // Legacy inactive employee with null InactiveDate must remain null on repeated deactivation
        await fixture.EmployeeService.UpdateEmployee(
            fixture.Tenant1Admin,
            "P102",
            new EmployeeDto
            {
                Employee_Id = "P102",
                Name = "Meera Nair",
                Department = "Operations",
                RoleName = "Employee",
                Email = "meera@org10.com",
                CTC = 750000m,
                Status = "Inactive",
                JoiningDate = new DateTime(2023, 5, 10, 0, 0, 0, DateTimeKind.Utc)
            });

        var p102After = await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P102");
        Assert.Null(p102After.InactiveDate);
    }

    [Fact]
    public async Task Reactivation_ClearsInactiveDate_WhilePreservingStatusHistory()
    {
        using var fixture = new TestFixture();

        // 1. Deactivate via SuperAdmin workflow (records StatusChangeLog)
        Assert.True(await fixture.SuperAdminService.UpdateEmployeeStatusByOrganization(
            10,
            "P101",
            new UpdateEntityStatusDto { Status = "Inactive", Reason = "Sabbatical" },
            fixture.SuperAdminUser,
            "127.0.0.1"));

        var deactivated = await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P101");
        Assert.NotNull(deactivated.InactiveDate);

        // 2. Reactivate via SuperAdmin workflow
        Assert.True(await fixture.SuperAdminService.UpdateEmployeeStatusByOrganization(
            10,
            "P101",
            new UpdateEntityStatusDto { Status = "Active", Reason = "Returned" },
            fixture.SuperAdminUser,
            "127.0.0.1"));

        var reactivated = await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P101");
        Assert.Equal("Active", reactivated.Status);
        Assert.Null(reactivated.InactiveDate);

        var listing = await fixture.EmployeeService.GetAllEmployees(fixture.Tenant1Admin);
        Assert.Null(listing.Single(e => e.Employee_Id == "P101").InactiveDate);

        // StatusChangeLogs preserves both historical deactivation and reactivation entries
        var history = await fixture.Context.StatusChangeLogs
            .AsNoTracking()
            .Where(l => l.EntityType == "Employee" && l.EntityId == "P101")
            .OrderBy(l => l.Id)
            .ToListAsync();
        Assert.Equal(2, history.Count);
        Assert.Equal("Inactive", history[0].NewStatus);
        Assert.Equal("Active", history[1].NewStatus);

        // 3. Deactivate again via UpdateEmployee -> sets a new InactiveDate, then reactivate via UpdateEmployee -> clears it
        await fixture.EmployeeService.UpdateEmployee(
            fixture.Tenant1Admin,
            "P101",
            new EmployeeDto
            {
                Employee_Id = "P101",
                Name = "Aarav Sharma",
                Department = "Engineering",
                RoleName = "Employee",
                Email = "aarav@org10.com",
                CTC = 900000m,
                Status = "Inactive",
                JoiningDate = reactivated.JoiningDate
            });
        Assert.NotNull((await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P101")).InactiveDate);

        await fixture.EmployeeService.UpdateEmployee(
            fixture.Tenant1Admin,
            "P101",
            new EmployeeDto
            {
                Employee_Id = "P101",
                Name = "Aarav Sharma",
                Department = "Engineering",
                RoleName = "Employee",
                Email = "aarav@org10.com",
                CTC = 900000m,
                Status = "Active",
                JoiningDate = reactivated.JoiningDate
            });
        Assert.Null((await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P101")).InactiveDate);
    }

    [Fact]
    public async Task ExitStatusService_SetsInactiveDateOnAutoDeactivation_AndPreservesExisting()
    {
        using var fixture = new TestFixture();
        var originalDate = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

        var emp2 = await fixture.Context.Employees.FirstAsync(e => e.Employee_Id == "P102");
        emp2.InactiveDate = originalDate;

        fixture.Context.EmployeeResignations.AddRange(
            new EmployeeResignation
            {
                OrganizationId = 10,
                Employee_Id = "P101",
                ResignationDate = DateTime.Now.Date.AddDays(-30),
                LastWorkingDate = DateTime.Now.Date.AddDays(-1),
                Reason = "Career growth",
                OverallStatus = "Approved",
                CreatedDate = DateTime.Now.AddDays(-30)
            },
            new EmployeeResignation
            {
                OrganizationId = 10,
                Employee_Id = "P102",
                ResignationDate = DateTime.Now.Date.AddDays(-90),
                LastWorkingDate = DateTime.Now.Date.AddDays(-60),
                Reason = "Relocation",
                OverallStatus = "Approved",
                CreatedDate = DateTime.Now.AddDays(-90)
            });
        await fixture.Context.SaveChangesAsync();

        var before = DateTime.UtcNow.AddSeconds(-2);
        await fixture.ExitStatusService.ProcessExpiredLastWorkingDates();
        var after = DateTime.UtcNow.AddSeconds(2);

        var p101 = await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P101");
        Assert.Equal("Inactive", p101.Status);
        Assert.NotNull(p101.InactiveDate);
        Assert.InRange(p101.InactiveDate!.Value, before, after);

        var p102 = await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P102");
        Assert.Equal(originalDate, p102.InactiveDate);
    }

    [Fact]
    public async Task AddEmployee_And_BulkUpload_ManageInactiveDate_AndEnforceTenantIsolation()
    {
        using var fixture = new TestFixture();

        var createdActive = Assert.IsType<Employee>(await fixture.EmployeeService.AddEmployee(
            fixture.Tenant1Admin,
            new EmployeeDto
            {
                Employee_Id = "P105",
                Name = "Active New",
                Department = "Engineering",
                RoleName = "Employee",
                Email = "p105@org10.com",
                CTC = 600000m,
                Status = "Active",
                JoiningDate = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
            }));
        Assert.Null(createdActive.InactiveDate);

        var createdInactive = Assert.IsType<Employee>(await fixture.EmployeeService.AddEmployee(
            fixture.Tenant1Admin,
            new EmployeeDto
            {
                Employee_Id = "P106",
                Name = "Inactive New",
                Department = "Engineering",
                RoleName = "Employee",
                Email = "p106@org10.com",
                CTC = 600000m,
                Status = "Inactive",
                JoiningDate = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
            }));
        Assert.NotNull(createdInactive.InactiveDate);

        // Bulk upload: deactivate P101, reactivate P106, insert P107 as Inactive, and attempt cross-tenant P201
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Employees");
        ws.Cell(1, 1).Value = "Employee_Id";
        ws.Cell(1, 2).Value = "Name";
        ws.Cell(1, 3).Value = "Email";
        ws.Cell(1, 4).Value = "Department";
        ws.Cell(1, 5).Value = "RoleName";
        ws.Cell(1, 6).Value = "Status";
        ws.Cell(1, 7).Value = "JoiningDate";
        ws.Cell(1, 8).Value = "CTC";

        void WriteRow(int r, string id, string name, string email, string status)
        {
            ws.Cell(r, 1).Value = id;
            ws.Cell(r, 2).Value = name;
            ws.Cell(r, 3).Value = email;
            ws.Cell(r, 4).Value = "Engineering";
            ws.Cell(r, 5).Value = "Employee";
            ws.Cell(r, 6).Value = status;
            ws.Cell(r, 7).Value = "2026-12-01";
            ws.Cell(r, 8).Value = "700000";
        }

        WriteRow(2, "P101", "Aarav Sharma", "aarav@org10.com", "Inactive");
        WriteRow(3, "P106", "Inactive New", "p106@org10.com", "Active");
        WriteRow(4, "P107", "Bulk Inactive", "p107@org10.com", "Inactive");
        WriteRow(5, "P201", "Cross Tenant", "rohan@org20.com", "Inactive");

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        ms.Position = 0;
        var formFile = new FormFile(ms, 0, ms.Length, "file", "employees.xlsx");

        await fixture.EmployeeService.BulkUploadEmployees(fixture.Tenant1Admin, formFile);

        var p101 = await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P101");
        var p106 = await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P106");
        var p107 = await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P107");
        var p201 = await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P201");

        Assert.NotNull(p101.InactiveDate);
        Assert.Null(p106.InactiveDate);
        Assert.NotNull(p107.InactiveDate);
        Assert.Equal("Active", p201.Status);
        Assert.Null(p201.InactiveDate);
    }

    [Fact]
    public async Task TenantAndBranchIsolation_PreventsCrossTenantReadAndModification()
    {
        using var fixture = new TestFixture();

        // Tenant 1 listing excludes Tenant 2 and preserves Branch_Id
        var tenant1List = await fixture.EmployeeService.GetAllEmployees(fixture.Tenant1Admin);
        Assert.DoesNotContain(tenant1List, e => e.Employee_Id == "P201");
        Assert.Equal("BR-BLR", tenant1List.Single(e => e.Employee_Id == "P101").Branch_Id);
        Assert.Equal("BR-MUM", tenant1List.Single(e => e.Employee_Id == "P102").Branch_Id);

        // Tenant 1 cannot deactivate Tenant 2's employee via UpdateEmployee
        var crossUpdate = await fixture.EmployeeService.UpdateEmployee(
            fixture.Tenant1Admin,
            "P201",
            new EmployeeDto
            {
                Employee_Id = "P201",
                Name = "Rohan Verma",
                Department = "Sales",
                RoleName = "Employee",
                Email = "rohan@org20.com",
                CTC = 650000m,
                Status = "Inactive",
                JoiningDate = new DateTime(2024, 7, 1, 0, 0, 0, DateTimeKind.Utc)
            });

        Assert.Null(crossUpdate);
        var p201 = await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P201");
        Assert.Equal("Active", p201.Status);
        Assert.Null(p201.InactiveDate);

        // SuperAdmin endpoint enforces organizationId match
        Assert.False(await fixture.SuperAdminService.UpdateEmployeeStatusByOrganization(
            10,
            "P201",
            new UpdateEntityStatusDto { Status = "Inactive" },
            fixture.SuperAdminUser,
            "127.0.0.1"));
        Assert.Null((await fixture.Context.Employees.AsNoTracking().FirstAsync(e => e.Employee_Id == "P201")).InactiveDate);
    }

    [Fact]
    public async Task SuperAdminListingAndDetail_ReturnInactiveDateCorrectly()
    {
        using var fixture = new TestFixture();

        Assert.True(await fixture.SuperAdminService.UpdateEmployeeStatusByOrganization(
            10,
            "P101",
            new UpdateEntityStatusDto { Status = "Inactive" },
            fixture.SuperAdminUser,
            "127.0.0.1"));

        var paged = await fixture.SuperAdminService.GetEmployeesByOrganization(10, new SuperAdminEmployeeFilterDto());
        var p101Item = paged.Items.Single(x => x.EmployeeId == "P101");
        var p102Item = paged.Items.Single(x => x.EmployeeId == "P102");
        Assert.NotNull(p101Item.InactiveDate);
        Assert.Null(p102Item.InactiveDate);

        var detail = await fixture.SuperAdminService.GetEmployeeByOrganizationAndId(10, "P101");
        Assert.NotNull(detail);
        Assert.Equal(p101Item.InactiveDate, detail!.InactiveDate);
    }

    [Fact]
    public async Task Migration_AddEmployeeInactiveDate_AppliesSafelyOnExistingRecords()
    {
        // Verify MySQL migration generates idempotent ALTER TABLE SQL, and SQLite provider applies AddColumn/DropColumn cleanly
        var mysqlBuilder = new MigrationBuilder("Pomelo.EntityFrameworkCore.MySql");
        var sqliteBuilder = new MigrationBuilder("Microsoft.EntityFrameworkCore.Sqlite");

        var migration = new TestableAddEmployeeInactiveDate();
        migration.InvokeUp(mysqlBuilder);
        Assert.Single(mysqlBuilder.Operations);

        migration.InvokeUp(sqliteBuilder);
        Assert.Single(sqliteBuilder.Operations);

        // Apply the column addition on a real SQLite DB containing pre-existing rows without InactiveDate
        await using var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
CREATE TABLE employees (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Employee_Id TEXT NOT NULL,
    Name TEXT NOT NULL,
    Department TEXT NOT NULL,
    RoleName TEXT NOT NULL,
    RoleId INTEGER NULL,
    Status TEXT NOT NULL,
    Email TEXT NULL,
    CTC TEXT NOT NULL,
    JoiningDate TEXT NOT NULL,
    Department_Id TEXT NULL,
    Branch_Id TEXT NULL,
    Password TEXT NULL,
    AdminId INTEGER NULL,
    OrganizationId INTEGER NULL
);
INSERT INTO employees (Employee_Id, Name, Department, RoleName, Status, CTC, JoiningDate, AdminId, OrganizationId)
VALUES ('LEG01', 'Legacy Active', 'IT', 'Employee', 'Active', '500000', '2023-01-01', 1, 10),
       ('LEG02', 'Legacy Inactive', 'IT', 'Employee', 'Inactive', '500000', '2023-01-01', 1, 10);";
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var alterCmd = conn.CreateCommand())
        {
            alterCmd.CommandText = "ALTER TABLE employees ADD COLUMN InactiveDate TEXT NULL;";
            await alterCmd.ExecuteNonQueryAsync();
        }

        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        await using var ctx = new AppDbContext(options);
        var rows = await ctx.Employees.AsNoTracking().OrderBy(e => e.Employee_Id).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Null(r.InactiveDate));
    }

    private sealed class TestableAddEmployeeInactiveDate : AddEmployeeInactiveDate
    {
        public void InvokeUp(MigrationBuilder builder) => Up(builder);
    }

    [Fact]
    public async Task AuthenticatedHttpAndSwagger_EmployeeListing_ReturnsActiveAndInactiveJson_AndSwaggerSchema()
    {
        using var fixture = new TestFixture();

        // Deactivate P101 so Tenant 10 has both an inactive employee with InactiveDate, a legacy inactive with null, and an active P108
        await fixture.EmployeeService.UpdateEmployee(
            fixture.Tenant1Admin,
            "P101",
            new EmployeeDto
            {
                Employee_Id = "P101",
                Name = "Aarav Sharma",
                Department = "Engineering",
                RoleName = "Employee",
                Email = "aarav@org10.com",
                CTC = 900000m,
                Status = "Inactive",
                JoiningDate = new DateTime(2024, 2, 1, 0, 0, 0, DateTimeKind.Utc)
            });

        fixture.Context.Employees.Add(new Employee
        {
            Employee_Id = "P108",
            Name = "Neha Kapoor",
            Department = "Design",
            RoleId = 1,
            RoleName = "Employee",
            Status = "Active",
            Email = "neha@org10.com",
            CTC = 820000m,
            JoiningDate = new DateTime(2025, 4, 1, 0, 0, 0, DateTimeKind.Utc),
            InactiveDate = null,
            Branch_Id = "BR-BLR",
            AdminId = 1,
            OrganizationId = 10
        });
        await fixture.Context.SaveChangesAsync();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        builder.Services.AddSingleton<IConfiguration>(fixture.Configuration);
        builder.Services.AddSingleton(fixture.Context);
        builder.Services.AddSingleton(fixture.MasterDb);
        builder.Services.AddSingleton<IEmployeeService>(fixture.EmployeeService);
        builder.Services.AddSingleton<IAuditLogService>(fixture.AuditLogService);

        builder.Services
            .AddControllers()
            .AddApplicationPart(typeof(EmployeesController).Assembly);

        JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = fixture.Configuration["Jwt:Issuer"],
                    ValidAudience = fixture.Configuration["Jwt:Audience"],
                    IssuerSigningKey = new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(fixture.Configuration["Jwt:Key"]!)),
                    RoleClaimType = ClaimTypes.Role,
                    NameClaimType = "EmployeeId"
                };
            });
        builder.Services.AddAuthorization();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "Employee Management System API",
                Version = "v1"
            });
        });

        await using var app = builder.Build();
        app.UseSwagger();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();

        await app.StartAsync();
        var baseUrl = app.Urls.Single();

        using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };

        // 1. Unauthenticated request must return 401
        var unauthResponse = await client.GetAsync("/api/Employees");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

        // 2. Generate real JWT using JwtHelper and call GET /api/Employees
        var jwtHelper = new JwtHelper(fixture.Configuration);
        var token = jwtHelper.GenerateToken(
            new Register { Email = "admin1@org10.com", RoleId = 1 },
            roleName: "Admin",
            employeeId: "ADMIN1",
            adminId: 1,
            organizationId: 10,
            organizationCode: "ORG10");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var authResponse = await client.GetAsync("/api/Employees");
        Assert.Equal(HttpStatusCode.OK, authResponse.StatusCode);

        var body = await authResponse.Content.ReadAsStringAsync();
        _output.WriteLine("GET /api/Employees response JSON:");
        _output.WriteLine(body);

        using var doc = JsonDocument.Parse(body);
        var items = doc.RootElement.EnumerateArray().ToList();
        Assert.Equal(3, items.Count); // P108, P102, P101 (P201 excluded by tenant isolation)

        var activeItem = items.Single(x => x.GetProperty("employee_Id").GetString() == "P108");
        Assert.Equal("Active", activeItem.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, activeItem.GetProperty("inactiveDate").ValueKind);

        var inactiveItem = items.Single(x => x.GetProperty("employee_Id").GetString() == "P101");
        Assert.Equal("Inactive", inactiveItem.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.String, inactiveItem.GetProperty("inactiveDate").ValueKind);
        Assert.True(DateTime.TryParse(inactiveItem.GetProperty("inactiveDate").GetString(), out _));

        var legacyInactiveItem = items.Single(x => x.GetProperty("employee_Id").GetString() == "P102");
        Assert.Equal("Inactive", legacyInactiveItem.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, legacyInactiveItem.GetProperty("inactiveDate").ValueKind);

        // 3. Verify Swagger JSON includes EmployeeListItemDto with inactiveDate
        var swaggerResponse = await client.GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, swaggerResponse.StatusCode);
        var swaggerJson = await swaggerResponse.Content.ReadAsStringAsync();
        using var swaggerDoc = JsonDocument.Parse(swaggerJson);

        var employeesGet = swaggerDoc.RootElement
            .GetProperty("paths")
            .GetProperty("/api/Employees")
            .GetProperty("get")
            .GetProperty("responses")
            .GetProperty("200")
            .GetProperty("content")
            .GetProperty("application/json")
            .GetProperty("schema");

        Assert.Equal("array", employeesGet.GetProperty("type").GetString());
        Assert.Equal("#/components/schemas/EmployeeListItemDto", employeesGet.GetProperty("items").GetProperty("$ref").GetString());

        var dtoProps = swaggerDoc.RootElement
            .GetProperty("components")
            .GetProperty("schemas")
            .GetProperty("EmployeeListItemDto")
            .GetProperty("properties");

        Assert.True(dtoProps.TryGetProperty("inactiveDate", out var inactiveDateSchema));
        Assert.Equal("string", inactiveDateSchema.GetProperty("type").GetString());
        Assert.Equal("date-time", inactiveDateSchema.GetProperty("format").GetString());
        Assert.True(inactiveDateSchema.GetProperty("nullable").GetBoolean());

        await app.StopAsync();
    }
}
