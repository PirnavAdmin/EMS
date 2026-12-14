using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Controllers.Logistics;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Repositories.Logistics;
using EmployeeManagementSystem.Services;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class LogisticsDashboardHttpPipelineTests
    {
        private const string JwtKey = "THIS_IS_A_TEST_SUPER_SECRET_KEY_1234567890";
        private const string JwtIssuer = "EMS";
        private const string JwtAudience = "EMSUsers";

        [Fact]
        public async Task HttpPipeline_AllModule1001Endpoints_Swagger_Permissions_Exports_And_Regressions()
        {
            using var fixture = new LogisticsReportTestFixture();
            var tempRoot = Path.Combine(Path.GetTempPath(), "EmsDashHttp_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);

            try
            {
                // Seed Module 1001 if absent + Admin & Role permissions for Module 1001
                if (!fixture.AppContext.Modules.Any(m => m.ModuleId == ModuleIds.LogisticsDashboard))
                {
                    fixture.AppContext.Modules.Add(new Module { ModuleId = ModuleIds.LogisticsDashboard, ModuleName = "Logistics Dashboard", Suite = "Logistics" });
                }

                fixture.AppContext.AdminPermissions.Add(new AdminPermission
                {
                    AdminId = 10,
                    ModuleId = ModuleIds.LogisticsDashboard,
                    CanView = true, CanAccess = true, CanExport = true, CanDownload = true
                });

                // Role 101 (OPS-BR1): View only (NO Export, NO Download), restricted to Branch 1
                fixture.AppContext.RolePermissions.Add(new RolePermission
                {
                    RoleId = 101,
                    OrganizationId = 1,
                    ModuleId = ModuleIds.LogisticsDashboard,
                    CanView = true,
                    CanAccess = true,
                    CanExport = false,
                    CanDownload = false
                });
                fixture.AppContext.SaveChanges();

                await using var host = await StartTestHostAsync(fixture, tempRoot);
                using var client = new HttpClient { BaseAddress = new Uri(host.BaseUrl) };

                // 1. Swagger contains Module #1001 endpoints
                var swaggerJson = await client.GetStringAsync("/swagger/v1/swagger.json");
                Assert.Contains("/api/LogisticsDashboard", swaggerJson);
                Assert.Contains("/api/LogisticsDashboard/kpis/performance", swaggerJson);
                Assert.Contains("/api/LogisticsDashboard/alerts/summary", swaggerJson);

                // 2. Unauthenticated => 401
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/LogisticsDashboard")).StatusCode);

                // 3. Unauthorized HR role (no Module 1001 View) => 403
                var hrToken = CreateJwtToken(new[]
                {
                    new Claim(ClaimTypes.Role, "Employee"),
                    new Claim("EmployeeId", "HR-001"),
                    new Claim("OrganizationId", "1"),
                    new Claim(ClaimTypes.Email, "hr@org1.test")
                });
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", hrToken);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/LogisticsDashboard")).StatusCode);

                // 4. Branch Ops user: allowed on dashboard/branch 1, 403 on Branch 2, 403 on export & download
                var opsToken = CreateJwtToken(new[]
                {
                    new Claim(ClaimTypes.Role, "Employee"),
                    new Claim("EmployeeId", "OPS-BR1"),
                    new Claim("OrganizationId", "1"),
                    new Claim(ClaimTypes.Email, "ops1@org1.test")
                });
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", opsToken);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/LogisticsDashboard")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/LogisticsDashboard?branchId=2")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/LogisticsDashboard/exports/kpis")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/LogisticsDashboard/downloads/kpis")).StatusCode);

                // 5. Admin Org 1 exercises EVERY Module #1001 endpoint + Exports + Downloads
                var adminToken = CreateJwtToken(new[]
                {
                    new Claim(ClaimTypes.Role, "Admin"),
                    new Claim("AdminId", "10"),
                    new Claim("OrganizationId", "1"),
                    new Claim(ClaimTypes.Email, "admin@org1.test")
                });
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

                var dashboardGetRoutes = new[]
                {
                    "/api/LogisticsDashboard",
                    "/api/LogisticsDashboard/kpis",
                    "/api/LogisticsDashboard/kpis/trips",
                    "/api/LogisticsDashboard/kpis/dispatches",
                    "/api/LogisticsDashboard/kpis/fleet",
                    "/api/LogisticsDashboard/kpis/drivers",
                    "/api/LogisticsDashboard/kpis/deliveries",
                    "/api/LogisticsDashboard/kpis/performance",
                    "/api/LogisticsDashboard/operations/active",
                    "/api/LogisticsDashboard/operations/active-trips",
                    "/api/LogisticsDashboard/operations/active-dispatches",
                    "/api/LogisticsDashboard/operations/pending-dispatches",
                    "/api/LogisticsDashboard/operations/delayed-trips",
                    "/api/LogisticsDashboard/operations/pending-deliveries",
                    "/api/LogisticsDashboard/operations/vehicle-status",
                    "/api/LogisticsDashboard/operations/driver-status",
                    "/api/LogisticsDashboard/trips/summary",
                    "/api/LogisticsDashboard/trips/recent",
                    "/api/LogisticsDashboard/trips/delayed",
                    "/api/LogisticsDashboard/trips/completed",
                    "/api/LogisticsDashboard/trips/1/overview",
                    "/api/LogisticsDashboard/dispatches/summary",
                    "/api/LogisticsDashboard/dispatches/active",
                    "/api/LogisticsDashboard/dispatches/pending",
                    "/api/LogisticsDashboard/dispatches/recent",
                    "/api/LogisticsDashboard/dispatches/1/overview",
                    "/api/LogisticsDashboard/fleet/summary",
                    "/api/LogisticsDashboard/fleet/availability",
                    "/api/LogisticsDashboard/fleet/utilization",
                    "/api/LogisticsDashboard/fleet/in-transit",
                    "/api/LogisticsDashboard/fleet/maintenance",
                    "/api/LogisticsDashboard/drivers/summary",
                    "/api/LogisticsDashboard/drivers/availability",
                    "/api/LogisticsDashboard/drivers/assigned",
                    "/api/LogisticsDashboard/drivers/on-trip",
                    "/api/LogisticsDashboard/deliveries/summary",
                    "/api/LogisticsDashboard/deliveries/pending",
                    "/api/LogisticsDashboard/deliveries/delayed",
                    "/api/LogisticsDashboard/deliveries/completed",
                    "/api/LogisticsDashboard/deliveries/performance",
                    "/api/LogisticsDashboard/branches/performance",
                    "/api/LogisticsDashboard/branches/operations-summary",
                    "/api/LogisticsDashboard/activities/recent",
                    "/api/LogisticsDashboard/alerts",
                    "/api/LogisticsDashboard/alerts/summary",
                    "/api/LogisticsDashboard/exports/kpis?format=excel",
                    "/api/LogisticsDashboard/downloads/trips?format=pdf"
                };

                foreach (var route in dashboardGetRoutes)
                {
                    var r = await client.GetAsync(route);
                    Assert.True(r.StatusCode == HttpStatusCode.OK, $"Expected 200 on {route}, got {r.StatusCode}");
                }

                // Missing / cross-tenant trip or dispatch overview => 404
                Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/LogisticsDashboard/trips/99999/overview")).StatusCode);
                Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/LogisticsDashboard/dispatches/99999/overview")).StatusCode);

                // Validation error on invalid date range or unsupported export key => 400
                Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/LogisticsDashboard?fromDate=2026-06-10&toDate=2026-06-01")).StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/LogisticsDashboard/exports/unknown-key")).StatusCode);

                // Regressions: Modules #1010, #1011, #1013 and Group 1 remain healthy
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/logistics/fleet/vehicles")).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/logistics/drivers")).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/LogisticsBilling/dashboard")).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/logistics/reports/dashboard")).StatusCode);

                // 6. Disabled Tenant Feature (LOGISTICS) => 403 Forbidden
                var orgPerm = fixture.MasterContext.OrganizationModulePermissions
                    .First(p => p.OrganizationCode == "ORG1" && p.ModuleKey == "LOGISTICS");
                orgPerm.IsEnabled = false;
                fixture.MasterContext.SaveChanges();

                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/LogisticsDashboard")).StatusCode);
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        private static string CreateJwtToken(IEnumerable<Claim> claims)
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtKey));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
            var token = new JwtSecurityToken(JwtIssuer, JwtAudience, claims, expires: DateTime.UtcNow.AddHours(1), signingCredentials: creds);
            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        private static async Task<RunningTestHost> StartTestHostAsync(LogisticsReportTestFixture fixture, string contentRoot)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Development",
                ContentRootPath = contentRoot
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");

            builder.Services.AddControllers()
                .AddApplicationPart(typeof(LogisticsDashboardController).Assembly)
                .ConfigureApiBehaviorOptions(options =>
                {
                    options.InvalidModelStateResponseFactory = context =>
                    {
                        var errors = context.ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                        return new BadRequestObjectResult(new { success = false, message = errors.FirstOrDefault() ?? "Validation failed", errors });
                    };
                });

            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen(o => o.SwaggerDoc("v1", new OpenApiInfo { Title = "EmployeeManagementSystem Test API", Version = "v1" }));

            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true,
                        ValidIssuer = JwtIssuer, ValidAudience = JwtAudience,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtKey)),
                        RoleClaimType = ClaimTypes.Role, NameClaimType = "EmployeeId"
                    };
                });
            builder.Services.AddAuthorization();

            builder.Services.AddSingleton<AppDbContext>(fixture.AppContext);
            builder.Services.AddSingleton<MasterDbContext>(fixture.MasterContext);
            builder.Services.AddSingleton<ITenantProvider>(new TestTenantProvider());
            builder.Services.AddSingleton<IAuditLogService, NoOpAuditService>();
            builder.Services.AddSingleton<IAdminNotificationService, NoOpAdminNotificationService>();
            builder.Services.AddSingleton<IUserNotificationService, NoOpUserNotificationService>();
            builder.Services.AddScoped<IPermissionService, PermissionService>();

            builder.Services.AddScoped<ILogisticsSettingsService, LogisticsSettingsService>();
            builder.Services.AddScoped<INumberSequenceService, NumberSequenceService>();
            builder.Services.AddScoped<IBasicMastersService, BasicMastersService>();
            builder.Services.AddScoped<IGeofenceService, GeofenceService>();
            builder.Services.AddScoped<ILocationRouteService, LocationRouteService>();
            builder.Services.AddScoped<ICommercialMastersService, CommercialMastersService>();
            builder.Services.AddScoped<IRateCalculationService, RateCalculationService>();
            builder.Services.AddScoped<IFleetService, FleetService>();
            builder.Services.AddScoped<IDriverService, DriverService>();
            builder.Services.AddScoped<IComplianceService, ComplianceService>();
            builder.Services.AddScoped<ILogisticsExpiryAlertService, LogisticsExpiryAlertService>();
            builder.Services.AddScoped<IDispatchEligibilityService, DispatchEligibilityService>();

            builder.Services.AddScoped<ILogisticsReportAccessResolver, LogisticsReportAccessResolver>();
            builder.Services.AddScoped<ILogisticsReportRepository, LogisticsReportRepository>();
            builder.Services.AddScoped<ILogisticsReportService, LogisticsReportService>();
            builder.Services.AddScoped<ILogisticsReportExportService, LogisticsReportExportService>();

            builder.Services.AddScoped<ILogisticsBillingAccessResolver, LogisticsBillingAccessResolver>();
            builder.Services.AddScoped<ILogisticsBillingService, LogisticsBillingService>();
            builder.Services.AddScoped<ILogisticsBillingExportService, LogisticsBillingExportService>();

            builder.Services.AddScoped<IDriverSettlementRepository, DriverSettlementRepository>();
            builder.Services.AddScoped<ILogisticsExpensesSettlementsService, DriverSettlementService>();
            builder.Services.AddScoped<ILogisticsExpensesExportService, LogisticsExpensesExportService>();

            builder.Services.AddScoped<ILogisticsDashboardRepository, LogisticsDashboardRepository>();
            builder.Services.AddScoped<ILogisticsDashboardService, LogisticsDashboardService>();
            builder.Services.AddScoped<ILogisticsDashboardExportService, LogisticsDashboardExportService>();

            var app = builder.Build();
            app.UseSwagger();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();

            await app.StartAsync();
            return new RunningTestHost(app, app.Urls.First());
        }

        private sealed class RunningTestHost : IAsyncDisposable
        {
            private readonly WebApplication _app;
            public string BaseUrl { get; }
            public RunningTestHost(WebApplication app, string url) { _app = app; BaseUrl = url; }
            public ValueTask DisposeAsync() => _app.DisposeAsync();
        }

        private sealed class NoOpAuditService : IAuditLogService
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

        private sealed class NoOpAdminNotificationService : IAdminNotificationService
        {
            public Task<IActionResult> GetNotifications(ClaimsPrincipal user) => Task.FromResult<IActionResult>(new OkResult());
            public Task<IActionResult> GetUnreadCount(ClaimsPrincipal user) => Task.FromResult<IActionResult>(new OkResult());
            public Task<IActionResult> MarkAsRead(ClaimsPrincipal user, int id) => Task.FromResult<IActionResult>(new OkResult());
            public Task<IActionResult> MarkAllAsRead(ClaimsPrincipal user) => Task.FromResult<IActionResult>(new OkResult());
            public Task CreateNotification(string title, string message, int? organizationId = null) => Task.CompletedTask;
        }

        private sealed class NoOpUserNotificationService : IUserNotificationService
        {
            public Task<IActionResult> GetNotificationsByEmail(string email) => Task.FromResult<IActionResult>(new OkResult());
            public Task<List<global::UserNotification>> GetNotifications(string employeeId) => Task.FromResult(new List<global::UserNotification>());
            public Task CreateNotification(UserNotificationDto dto) => Task.CompletedTask;
            public Task<bool> MarkAsRead(int id) => Task.FromResult(true);
            public Task MarkAllAsRead(string employeeId) => Task.CompletedTask;
        }
    }
}
