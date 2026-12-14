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
    public class LogisticsBillingHttpPipelineTests
    {
        private const string JwtKey = "THIS_IS_A_TEST_SUPER_SECRET_KEY_1234567890";
        private const string JwtIssuer = "EMS";
        private const string JwtAudience = "EMSUsers";

        [Fact]
        public async Task HttpPipeline_AllFreightBillingEndpoints_Swagger_Permissions_Exports_And_ReportsIntegration_Work()
        {
            using var fixture = new LogisticsReportTestFixture();

            // Enable full Module 1011 permissions for Org 1 Admin in test fixture
            var p10 = fixture.AppContext.AdminPermissions.First(a => a.AdminId == 10 && a.ModuleId == ModuleIds.FreightAndBilling);
            p10.CanAdd = p10.CanEdit = p10.CanDelete = p10.CanApprove = p10.CanReject =
                p10.CanAssign = p10.CanDispatch = p10.CanClose = p10.CanExport = p10.CanDownload = true;

            // Role 102 (HQ Finance) has View/Add/Edit only — NO Approve, Close, Export, or Download
            var rp102 = fixture.AppContext.RolePermissions.First(r => r.RoleId == 102 && r.ModuleId == ModuleIds.FreightAndBilling);
            rp102.CanAdd = rp102.CanEdit = true;
            fixture.AppContext.SaveChanges();

            await using var host = await StartTestHostAsync(fixture);
            using var client = new HttpClient { BaseAddress = new Uri(host.BaseUrl) };

            // 1. Swagger OpenAPI check for LogisticsBilling endpoints
            var swaggerResp = await client.GetAsync("/swagger/v1/swagger.json");
            Assert.Equal(HttpStatusCode.OK, swaggerResp.StatusCode);
            var swaggerJson = await swaggerResp.Content.ReadAsStringAsync();

            var requiredBillingRoutes = new[]
            {
                "/api/LogisticsBilling/dashboard",
                "/api/LogisticsBilling/dashboard/monthly-trend",
                "/api/LogisticsBilling/dashboard/payment-status",
                "/api/LogisticsBilling/dashboard/customer-summary",
                "/api/LogisticsBilling/dashboard/transporter-summary",
                "/api/LogisticsBilling/dashboard/ageing-summary",
                "/api/LogisticsBilling/invoices",
                "/api/LogisticsBilling/invoices/{id}",
                "/api/LogisticsBilling/invoices/{id}/items",
                "/api/LogisticsBilling/invoices/{id}/pdf",
                "/api/LogisticsBilling/invoices/export",
                "/api/LogisticsBilling/customer-payments",
                "/api/LogisticsBilling/customer-payments/{id}/allocate",
                "/api/LogisticsBilling/customer-payments/{id}/receipt",
                "/api/LogisticsBilling/transporter-bills",
                "/api/LogisticsBilling/transporter-bills/{id}/post",
                "/api/LogisticsBilling/transporter-payments",
                "/api/LogisticsBilling/transporter-payments/{id}/voucher",
                "/api/LogisticsBilling/credit-notes",
                "/api/LogisticsBilling/debit-notes",
                "/api/LogisticsBilling/receivables",
                "/api/LogisticsBilling/receivables/ageing",
                "/api/LogisticsBilling/payables",
                "/api/LogisticsBilling/tax/summary",
                "/api/LogisticsBilling/tax/export",
                "/api/LogisticsBilling/reports/customer-wise",
                "/api/LogisticsBilling/reports/gst",
                "/api/LogisticsBilling/reports/shipment-revenue",
                "/api/LogisticsBilling/reports/trip-revenue"
            };
            foreach (var r in requiredBillingRoutes)
            {
                Assert.Contains($"\"{r}\"", swaggerJson);
            }

            // 2. Unauthenticated request => 401
            var unauth = await client.GetAsync("/api/LogisticsBilling/dashboard");
            Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

            // 3. Employee without Module 1011 access => 403
            var opsToken = CreateJwtToken(new[]
            {
                new Claim(ClaimTypes.Role, "Employee"),
                new Claim("EmployeeId", "OPS-BR1"),
                new Claim("OrganizationId", "1")
            });
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", opsToken);
            var forbidden = await client.GetAsync("/api/LogisticsBilling/dashboard");
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

            // 4. HQ Finance (View+Add+Edit only) blocked from Close (post) and Export/Download => 403
            var finToken = CreateJwtToken(new[]
            {
                new Claim(ClaimTypes.Role, "Employee"),
                new Claim("EmployeeId", "FIN-HQ"),
                new Claim("OrganizationId", "1")
            });
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", finToken);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/LogisticsBilling/dashboard")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/LogisticsBilling/invoices/1/post", new { remarks = "test" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/LogisticsBilling/invoices/1/pdf")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/LogisticsBilling/invoices/export")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/LogisticsBilling/reports/gst?export=excel")).StatusCode);

            // 5. Full Admin E2E HTTP Workflow
            var adminToken = CreateJwtToken(new[]
            {
                new Claim(ClaimTypes.Role, "Admin"),
                new Claim("AdminId", "10"),
                new Claim("OrganizationId", "1"),
                new Claim(ClaimTypes.Email, "admin@org1.test")
            });
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            // Create Invoice via HTTP POST
            var createInvResp = await client.PostAsJsonAsync("/api/LogisticsBilling/invoices", new CreateLogisticsInvoiceDto
            {
                CustomerId = 1,
                BranchId = 1,
                InvoiceDate = new DateTime(2026, 3, 28),
                GstSupplyType = "INTRA_STATE",
                Items = new() { new SaveInvoiceItemDto { Description = "HTTP Linehaul", ChargeType = "FREIGHT", Rate = 10000m, TaxRate = 18m } }
            });
            Assert.Equal(HttpStatusCode.Created, createInvResp.StatusCode);
            using var invDoc = JsonDocument.Parse(await createInvResp.Content.ReadAsStringAsync());
            int newInvId = invDoc.RootElement.GetProperty("data").GetProperty("id").GetInt32();

            // Submit -> Approve -> Post via HTTP
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/LogisticsBilling/invoices/{newInvId}/submit", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/LogisticsBilling/invoices/{newInvId}/approve", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/LogisticsBilling/invoices/{newInvId}/post", new { })).StatusCode);

            // Record & allocate Customer Payment via HTTP
            var createPayResp = await client.PostAsJsonAsync("/api/LogisticsBilling/customer-payments", new CreateCustomerPaymentDto
            {
                CustomerId = 1,
                BranchId = 1,
                PaymentDate = new DateTime(2026, 3, 29),
                PaymentMethod = "UPI",
                TransactionReference = "HTTP-UPI-77",
                AmountReceived = 5000m,
                Allocations = new() { new CustomerPaymentAllocationLineDto { InvoiceId = newInvId, AllocatedAmount = 5000m } }
            });
            Assert.Equal(HttpStatusCode.Created, createPayResp.StatusCode);
            using var payDoc = JsonDocument.Parse(await createPayResp.Content.ReadAsStringAsync());
            int newPayId = payDoc.RootElement.GetProperty("data").GetProperty("id").GetInt32();

            // Verify PDF & Excel downloads return 200 with exact MIME types
            var pdfInv = await client.GetAsync($"/api/LogisticsBilling/invoices/{newInvId}/pdf");
            Assert.Equal(HttpStatusCode.OK, pdfInv.StatusCode);
            Assert.Equal("application/pdf", pdfInv.Content.Headers.ContentType?.MediaType);

            var pdfRcpt = await client.GetAsync($"/api/LogisticsBilling/customer-payments/{newPayId}/receipt");
            Assert.Equal(HttpStatusCode.OK, pdfRcpt.StatusCode);
            Assert.Equal("application/pdf", pdfRcpt.Content.Headers.ContentType?.MediaType);

            var xlsTax = await client.GetAsync("/api/LogisticsBilling/tax/export");
            Assert.Equal(HttpStatusCode.OK, xlsTax.StatusCode);
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsTax.Content.Headers.ContentType?.MediaType);

            // Verify all GET analytics, receivables, payables, tax & 12 report endpoints return 200 OK
            var getRoutes = new[]
            {
                "/api/LogisticsBilling/dashboard?financialYear=2025-2026",
                "/api/LogisticsBilling/dashboard/monthly-trend",
                "/api/LogisticsBilling/dashboard/payment-status",
                "/api/LogisticsBilling/dashboard/customer-summary",
                "/api/LogisticsBilling/dashboard/transporter-summary",
                "/api/LogisticsBilling/dashboard/ageing-summary",
                "/api/LogisticsBilling/invoices",
                $"/api/LogisticsBilling/invoices/{newInvId}/history",
                "/api/LogisticsBilling/customer-payments",
                "/api/LogisticsBilling/transporter-bills",
                "/api/LogisticsBilling/transporter-payments",
                "/api/LogisticsBilling/credit-notes",
                "/api/LogisticsBilling/debit-notes",
                "/api/LogisticsBilling/receivables",
                "/api/LogisticsBilling/receivables/customers",
                "/api/LogisticsBilling/receivables/ageing",
                "/api/LogisticsBilling/receivables/ageing/details",
                "/api/LogisticsBilling/receivables/overdue",
                "/api/LogisticsBilling/receivables/customer-statement/1",
                "/api/LogisticsBilling/payables",
                "/api/LogisticsBilling/payables/transporters",
                "/api/LogisticsBilling/payables/ageing",
                "/api/LogisticsBilling/payables/overdue",
                "/api/LogisticsBilling/payables/transporter-statement/1",
                "/api/LogisticsBilling/tax/summary",
                "/api/LogisticsBilling/tax/monthly",
                "/api/LogisticsBilling/tax/customer-wise",
                "/api/LogisticsBilling/tax/invoice-wise",
                "/api/LogisticsBilling/reports/customer-wise",
                "/api/LogisticsBilling/reports/monthly",
                "/api/LogisticsBilling/reports/invoice-register",
                "/api/LogisticsBilling/reports/collection",
                "/api/LogisticsBilling/reports/outstanding",
                "/api/LogisticsBilling/reports/overdue",
                "/api/LogisticsBilling/reports/transporter-bills",
                "/api/LogisticsBilling/reports/transporter-payments",
                "/api/LogisticsBilling/reports/gst",
                "/api/LogisticsBilling/reports/credit-debit-notes",
                "/api/LogisticsBilling/reports/shipment-revenue",
                "/api/LogisticsBilling/reports/trip-revenue"
            };
            foreach (var r in getRoutes)
            {
                var resp = await client.GetAsync(r);
                Assert.True(resp.StatusCode == HttpStatusCode.OK, $"Expected 200 OK for {r}, got {resp.StatusCode}");
            }

            // Cross-check Module 1013 Reports dashboard sees the newly posted 11,800 invoice
            var repDash = await client.GetAsync("/api/logistics/reports/dashboard?fromDate=2026-03-01&toDate=2026-03-31");
            Assert.Equal(HttpStatusCode.OK, repDash.StatusCode);
            using var repDoc = JsonDocument.Parse(await repDash.Content.ReadAsStringAsync());
            // Baseline Mar revenue = 23000 + 18000 = 41000; + 11800 = 52800
            Assert.Equal(52800m, repDoc.RootElement.GetProperty("data").GetProperty("totalRevenue").GetDecimal());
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
                .AddApplicationPart(typeof(LogisticsBillingController).Assembly)
                .ConfigureApiBehaviorOptions(options =>
                {
                    options.InvalidModelStateResponseFactory = context =>
                    {
                        var errors = context.ModelState.Values
                            .SelectMany(v => v.Errors)
                            .Select(e => e.ErrorMessage)
                            .ToList();
                        return new BadRequestObjectResult(new { success = false, message = errors.FirstOrDefault() ?? "Validation failed", errors });
                    };
                });

            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen(options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo { Title = "EmployeeManagementSystem Test API", Version = "v1" });
            });

            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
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
            public RunningTestHost(WebApplication app, string baseUrl) { _app = app; BaseUrl = baseUrl; }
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
