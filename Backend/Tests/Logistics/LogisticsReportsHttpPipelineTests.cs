using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Controllers.Logistics;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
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
    public class LogisticsReportsHttpPipelineTests
    {
        private const string JwtKey = "THIS_IS_A_TEST_SUPER_SECRET_KEY_1234567890";
        private const string JwtIssuer = "EMS";
        private const string JwtAudience = "EMSUsers";

        [Fact]
        public async Task HttpPipeline_AllReportEndpointsExportsSwaggerSecurityAndGroup1Regression_WorkEndToEnd()
        {
            using var fixture = new LogisticsReportTestFixture();

            await using var host = await StartTestHostAsync(fixture);
            using var client = new HttpClient { BaseAddress = new Uri(host.BaseUrl) };

            // 1. Swagger specification verification
            var swaggerResp = await client.GetAsync("/swagger/v1/swagger.json");
            Assert.Equal(HttpStatusCode.OK, swaggerResp.StatusCode);
            var swaggerJson = await swaggerResp.Content.ReadAsStringAsync();

            var expectedRoutes = new[]
            {
                "/api/logistics/reports/dashboard",
                "/api/logistics/reports/filters",
                "/api/logistics/reports/shipment-trends",
                "/api/logistics/reports/revenue-expenses",
                "/api/logistics/reports/shipment-status",
                "/api/logistics/reports/vehicle-utilization",
                "/api/logistics/reports/driver-performance",
                "/api/logistics/reports/delivery-performance",
                "/api/logistics/reports/customer-performance",
                "/api/logistics/reports/transporter-performance",
                "/api/logistics/reports/shipments",
                "/api/logistics/reports/trip-expenses",
                "/api/logistics/reports/drivers",
                "/api/logistics/reports/vehicles",
                "/api/logistics/reports/customers",
                "/api/logistics/reports/transporters",
                "/api/logistics/reports/profitability",
                "/api/logistics/reports/pending-deliveries",
                "/api/logistics/reports/payments",
                "/api/logistics/reports/fuel-consumption",
                "/api/logistics/reports/branches",
                "/api/logistics/reports/delivery-delays",
                "/api/logistics/reports/export/excel",
                "/api/logistics/reports/export/pdf"
            };

            foreach (var route in expectedRoutes)
            {
                Assert.Contains($"\"{route}\"", swaggerJson);
            }

            // 2. Unauthenticated HTTP request => 401 Unauthorized
            var unauthResp = await client.GetAsync("/api/logistics/reports/dashboard");
            Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);

            // 3. Authenticated Admin => 200 OK on all 24 endpoints
            var adminToken = CreateJwtToken(new[]
            {
                new Claim(ClaimTypes.Role, "Admin"),
                new Claim("AdminId", "10"),
                new Claim("OrganizationId", "1"),
                new Claim(ClaimTypes.Email, "admin@org1.test")
            });
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            foreach (var route in expectedRoutes.Where(r => !r.Contains("/export/")))
            {
                var resp = await client.GetAsync($"{route}?fromDate=2026-03-01&toDate=2026-03-31");
                Assert.True(resp.StatusCode == HttpStatusCode.OK, $"Expected 200 OK for {route}, got {resp.StatusCode}");
                var body = await resp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(body);
                Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
            }

            // Export Excel & PDF over real HTTP
            var excelResp = await client.GetAsync("/api/logistics/reports/export/excel?reportType=shipments&fromDate=2026-03-01&toDate=2026-03-31");
            Assert.Equal(HttpStatusCode.OK, excelResp.StatusCode);
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excelResp.Content.Headers.ContentType?.MediaType);
            Assert.NotNull(excelResp.Content.Headers.ContentDisposition?.FileNameStar ?? excelResp.Content.Headers.ContentDisposition?.FileName);

            var pdfResp = await client.GetAsync("/api/logistics/reports/export/pdf?reportType=profitability&fromDate=2026-03-01&toDate=2026-03-31");
            Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
            Assert.Equal("application/pdf", pdfResp.Content.Headers.ContentType?.MediaType);

            // 4. HTTP 400 validation errors
            var badDateResp = await client.GetAsync("/api/logistics/reports/shipments?fromDate=2026-04-01&toDate=2026-03-01");
            Assert.Equal(HttpStatusCode.BadRequest, badDateResp.StatusCode);

            var badPageSizeResp = await client.GetAsync("/api/logistics/reports/shipments?pageSize=500");
            Assert.Equal(HttpStatusCode.BadRequest, badPageSizeResp.StatusCode);

            var badSortResp = await client.GetAsync("/api/logistics/reports/shipments?sortBy=invalid_col");
            Assert.Equal(HttpStatusCode.BadRequest, badSortResp.StatusCode);

            var missingExportTypeResp = await client.GetAsync("/api/logistics/reports/export/excel");
            Assert.Equal(HttpStatusCode.BadRequest, missingExportTypeResp.StatusCode);

            // 5. Existing Logistics Group 1 API regression checks over real HTTP
            var group1Routes = new[]
            {
                "/api/logistics/settings",
                "/api/logistics/masters/vehicle-types",
                "/api/logistics/masters/customers",
                "/api/logistics/fleet/vehicles",
                "/api/logistics/drivers"
            };

            foreach (var g1Route in group1Routes)
            {
                var g1Resp = await client.GetAsync(g1Route);
                Assert.True(g1Resp.StatusCode == HttpStatusCode.OK, $"Group 1 regression check failed on {g1Route}: {g1Resp.StatusCode}");
            }

            // 6. Security over real HTTP: HR role => 403, Branch/Ops user => 403 on export, financial, and branch 2
            var hrToken = CreateJwtToken(new[]
            {
                new Claim(ClaimTypes.Role, "Employee"),
                new Claim("EmployeeId", "HR-001"),
                new Claim("OrganizationId", "1"),
                new Claim(ClaimTypes.Email, "hr@org1.test")
            });
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", hrToken);
            var hrResp = await client.GetAsync("/api/logistics/reports/dashboard");
            Assert.Equal(HttpStatusCode.Forbidden, hrResp.StatusCode);

            var opsToken = CreateJwtToken(new[]
            {
                new Claim(ClaimTypes.Role, "Employee"),
                new Claim("EmployeeId", "OPS-BR1"),
                new Claim("OrganizationId", "1"),
                new Claim(ClaimTypes.Email, "ops1@org1.test")
            });
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", opsToken);

            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/logistics/reports/shipments")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/logistics/reports/shipments?branchId=2")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/logistics/reports/profitability")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/logistics/reports/export/excel?reportType=shipments")).StatusCode);
        }

        private static string CreateJwtToken(IEnumerable<Claim> claims)
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtKey));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
            var token = new JwtSecurityToken(
                issuer: JwtIssuer,
                audience: JwtAudience,
                claims: claims,
                expires: DateTime.UtcNow.AddHours(1),
                signingCredentials: creds);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        private static async Task<RunningTestHost> StartTestHostAsync(LogisticsReportTestFixture fixture)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Development"
            });

            builder.WebHost.UseUrls("http://127.0.0.1:0");

            builder.Services.AddControllers()
                .AddApplicationPart(typeof(LogisticsReportsController).Assembly)
                .ConfigureApiBehaviorOptions(options =>
                {
                    options.SuppressModelStateInvalidFilter = true;
                });

            builder.Services.AddHttpContextAccessor();
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen(options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo { Title = "Employee Management System API", Version = "v1" });
            });

            JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();
            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.RequireHttpsMetadata = false;
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        ValidIssuer = JwtIssuer,
                        ValidAudience = JwtAudience,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtKey)),
                        RoleClaimType = ClaimTypes.Role,
                        NameClaimType = "EmployeeId"
                    };
                });
            builder.Services.AddAuthorization();

            builder.Services.AddSingleton<AppDbContext>(fixture.AppContext);
            builder.Services.AddSingleton<MasterDbContext>(fixture.MasterContext);
            builder.Services.AddSingleton<ITenantProvider>(new TestTenantProvider());
            builder.Services.AddSingleton<IAuditLogService, NoOpAuditLogService>();
            builder.Services.AddSingleton<IAdminNotificationService, NoOpAdminNotificationService>();
            builder.Services.AddSingleton<IUserNotificationService, NoOpUserNotificationService>();
            builder.Services.AddScoped<IPermissionService, PermissionService>();

            // Logistics Group 1 services (for regression controller activation)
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

            // Logistics Reports services
            builder.Services.AddScoped<ILogisticsReportAccessResolver, LogisticsReportAccessResolver>();
            builder.Services.AddScoped<ILogisticsReportRepository, LogisticsReportRepository>();
            builder.Services.AddScoped<ILogisticsReportService, LogisticsReportService>();
            builder.Services.AddScoped<ILogisticsReportExportService, LogisticsReportExportService>();

            // Logistics Freight & Billing services
            builder.Services.AddScoped<ILogisticsBillingAccessResolver, LogisticsBillingAccessResolver>();
            builder.Services.AddScoped<ILogisticsBillingService, LogisticsBillingService>();
            builder.Services.AddScoped<ILogisticsBillingExportService, LogisticsBillingExportService>();

            var app = builder.Build();
            app.UseSwagger();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();

            await app.StartAsync();
            var url = app.Urls.First();
            return new RunningTestHost(app, url);
        }

        private sealed class RunningTestHost : IAsyncDisposable
        {
            private readonly WebApplication _app;
            public string BaseUrl { get; }

            public RunningTestHost(WebApplication app, string baseUrl)
            {
                _app = app;
                BaseUrl = baseUrl;
            }

            public ValueTask DisposeAsync() => _app.DisposeAsync();
        }

        private sealed class NoOpAuditLogService : IAuditLogService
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
