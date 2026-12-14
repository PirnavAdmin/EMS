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
using EmployeeManagementSystem.Models.Logistics;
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
    public class LogisticsExpensesSettlementsHttpPipelineTests
    {
        private const string JwtKey = "THIS_IS_A_TEST_SUPER_SECRET_KEY_1234567890";
        private const string JwtIssuer = "EMS";
        private const string JwtAudience = "EMSUsers";

        [Fact]
        public async Task HttpPipeline_AllModule1010Endpoints_Swagger_Permissions_UploadsExports_And_Module1011_1013_Regressions()
        {
            using var fixture = new LogisticsReportTestFixture();
            var tempRoot = Path.Combine(Path.GetTempPath(), "EmsHttp1010_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);

            try
            {
                if (!fixture.AppContext.Modules.Any(m => m.ModuleId == ModuleIds.ExpensesAndSettlements))
                {
                    fixture.AppContext.Modules.Add(new Module
                    {
                        ModuleId = ModuleIds.ExpensesAndSettlements,
                        ModuleName = "Expenses & Settlements",
                        Suite = "Logistics"
                    });
                }

                fixture.AppContext.AdminPermissions.Add(new AdminPermission
                {
                    AdminId = 10,
                    ModuleId = ModuleIds.ExpensesAndSettlements,
                    CanView = true, CanAdd = true, CanEdit = true, CanDelete = true, CanAccess = true,
                    CanApprove = true, CanReject = true, CanAssign = true, CanDispatch = true, CanClose = true,
                    CanExport = true, CanDownload = true
                });

                // HQ Finance has View + Add only on Module 1010 (no Approve/Close/Export/Download)
                fixture.AppContext.RolePermissions.Add(new RolePermission
                {
                    RoleId = 102,
                    OrganizationId = 1,
                    ModuleId = ModuleIds.ExpensesAndSettlements,
                    CanView = true, CanAdd = true, CanAccess = true
                });

                fixture.AppContext.LogisticsTrips.Add(new LogisticsTrip
                {
                    Id = 50, OrganizationId = 1, TripNumber = "TRP-HTTP-50", TripDate = new DateTime(2026, 3, 29),
                    BranchId = 1, DriverProfileId = 1, VehicleId = 1, TripStatus = "COMPLETED"
                });
                await fixture.AppContext.SaveChangesAsync();

                await using var host = await StartTestHostAsync(fixture, tempRoot);
                using var client = new HttpClient { BaseAddress = new Uri(host.BaseUrl) };

                // 1. Swagger verification
                var swaggerResp = await client.GetAsync("/swagger/v1/swagger.json");
                Assert.Equal(HttpStatusCode.OK, swaggerResp.StatusCode);
                var swaggerJson = await swaggerResp.Content.ReadAsStringAsync();

                var expectedRoutes = new[]
                {
                    "/api/LogisticsExpensesSettlements/dashboard",
                    "/api/LogisticsExpensesSettlements/categories",
                    "/api/LogisticsExpensesSettlements/expenses",
                    "/api/LogisticsExpensesSettlements/expenses/{id}/submit",
                    "/api/LogisticsExpensesSettlements/expenses/{id}/approve",
                    "/api/LogisticsExpensesSettlements/advances",
                    "/api/LogisticsExpensesSettlements/advances/{id}/issue",
                    "/api/LogisticsExpensesSettlements/adjustments",
                    "/api/LogisticsExpensesSettlements/settlements/generate",
                    "/api/LogisticsExpensesSettlements/settlements/preview",
                    "/api/LogisticsExpensesSettlements/settlements/{id}/close",
                    "/api/LogisticsExpensesSettlements/settlement-payments/pay-driver",
                    "/api/LogisticsExpensesSettlements/settlement-payments/recover-driver",
                    "/api/LogisticsExpensesSettlements/reports/trip-expenses",
                    "/api/LogisticsExpensesSettlements/reports/monthly-expenses"
                };
                foreach (var r in expectedRoutes)
                {
                    Assert.Contains($"\"{r}\"", swaggerJson);
                }

                // 2. Unauthenticated -> 401
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/LogisticsExpensesSettlements/dashboard")).StatusCode);

                // 3. Employee without Module 1010 -> 403
                var opsToken = CreateJwtToken(new[]
                {
                    new Claim(ClaimTypes.Role, "Employee"),
                    new Claim("EmployeeId", "OPS-BR1"),
                    new Claim("OrganizationId", "1")
                });
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", opsToken);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/LogisticsExpensesSettlements/dashboard")).StatusCode);

                // 4. HQ Finance (View+Add only on 1010) -> View 200, Approve/Close/Export/Download 403
                var finToken = CreateJwtToken(new[]
                {
                    new Claim(ClaimTypes.Role, "Employee"),
                    new Claim("EmployeeId", "FIN-HQ"),
                    new Claim("OrganizationId", "1")
                });
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", finToken);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/LogisticsExpensesSettlements/dashboard")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/LogisticsExpensesSettlements/expenses/1/approve", new { })).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/LogisticsExpensesSettlements/reports/trip-expenses?export=excel")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/LogisticsExpensesSettlements/settlements/1/statement/pdf")).StatusCode);

                // 5. Full Admin E2E HTTP Flow
                var adminToken = CreateJwtToken(new[]
                {
                    new Claim(ClaimTypes.Role, "Admin"),
                    new Claim("AdminId", "10"),
                    new Claim("OrganizationId", "1"),
                    new Claim(ClaimTypes.Email, "admin@org1.test")
                });
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

                // Category
                var catResp = await client.PostAsJsonAsync("/api/LogisticsExpensesSettlements/categories", new SaveExpenseCategoryDto
                {
                    CategoryCode = "HTTP-TOLL", CategoryName = "HTTP Toll", ExpenseType = "TOLL"
                });
                Assert.Equal(HttpStatusCode.Created, catResp.StatusCode);

                // Request, Approve, Issue Advance (2000)
                var advResp = await client.PostAsJsonAsync("/api/LogisticsExpensesSettlements/advances", new RequestDriverAdvanceDto
                {
                    DriverId = 1, TripId = 50, RequestedAmount = 2000m, Purpose = "HTTP trip advance"
                });
                Assert.Equal(HttpStatusCode.Created, advResp.StatusCode);
                int advId = JsonDocument.Parse(await advResp.Content.ReadAsStringAsync()).RootElement.GetProperty("data").GetProperty("id").GetInt32();
                Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/LogisticsExpensesSettlements/advances/{advId}/approve", new { })).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/LogisticsExpensesSettlements/advances/{advId}/issue", new IssueDriverAdvanceDto { PaymentMode = "UPI", PaymentReference = "HTTP-ADV-1" })).StatusCode);

                // Create, Upload Receipt, Submit, Approve Expense (3500)
                var expResp = await client.PostAsJsonAsync("/api/LogisticsExpensesSettlements/expenses", new CreateTripExpenseDto
                {
                    TripId = 50, DriverId = 1, ExpenseCategory = "TOLL", Amount = 3500m, PaidBy = "DRIVER", PaymentMode = "UPI"
                });
                Assert.Equal(HttpStatusCode.Created, expResp.StatusCode);
                int expId = JsonDocument.Parse(await expResp.Content.ReadAsStringAsync()).RootElement.GetProperty("data").GetProperty("id").GetInt32();

                using (var form = new MultipartFormDataContent())
                {
                    var bytesContent = new ByteArrayContent(Encoding.UTF8.GetBytes("%PDF-1.4\n%HttpReceipt"));
                    bytesContent.Headers.ContentType = MediaTypeHeaderValue.Parse("application/pdf");
                    form.Add(bytesContent, "file", "http_receipt.pdf");
                    var upResp = await client.PostAsync($"/api/LogisticsExpensesSettlements/expenses/{expId}/attachments", form);
                    Assert.Equal(HttpStatusCode.OK, upResp.StatusCode);
                }
                var dlReceipt = await client.GetAsync($"/api/LogisticsExpensesSettlements/expenses/{expId}/receipt");
                Assert.Equal(HttpStatusCode.OK, dlReceipt.StatusCode);
                Assert.Equal("application/pdf", dlReceipt.Content.Headers.ContentType?.MediaType);

                Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/LogisticsExpensesSettlements/expenses/{expId}/submit", new { })).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/LogisticsExpensesSettlements/expenses/{expId}/approve", new { })).StatusCode);

                // Adjust Advance -> Preview -> Generate Settlement (Payable 1500) -> Approve -> Pay -> Statement PDF
                var adjResp = await client.PostAsJsonAsync("/api/LogisticsExpensesSettlements/adjustments", new CreateAdvanceAdjustmentDto
                {
                    DriverAdvanceId = advId, TripExpenseId = expId, AdjustmentAmount = 2000m
                });
                Assert.Equal(HttpStatusCode.OK, adjResp.StatusCode);

                var setResp = await client.PostAsJsonAsync("/api/LogisticsExpensesSettlements/settlements/generate", new GenerateSettlementRequestDto
                {
                    DriverId = 1, TripId = 50, SubmitImmediately = true
                });
                Assert.Equal(HttpStatusCode.Created, setResp.StatusCode);
                using var setDoc = JsonDocument.Parse(await setResp.Content.ReadAsStringAsync());
                int setId = setDoc.RootElement.GetProperty("data").GetProperty("id").GetInt32();
                Assert.Equal(1500m, setDoc.RootElement.GetProperty("data").GetProperty("netPayable").GetDecimal());

                Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/LogisticsExpensesSettlements/settlements/{setId}/approve", new { })).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/LogisticsExpensesSettlements/settlements/{setId}/close", new { })).StatusCode);

                var payResp = await client.PostAsJsonAsync("/api/LogisticsExpensesSettlements/settlement-payments/pay-driver", new RecordSettlementPaymentDto
                {
                    SettlementId = setId, Amount = 1500m, PaymentMode = "BANK_TRANSFER", TransactionReference = "HTTP-PAY-1500"
                });
                Assert.Equal(HttpStatusCode.Created, payResp.StatusCode);

                var stmtPdf = await client.GetAsync($"/api/LogisticsExpensesSettlements/settlements/{setId}/statement/pdf");
                Assert.Equal(HttpStatusCode.OK, stmtPdf.StatusCode);
                Assert.Equal("application/pdf", stmtPdf.Content.Headers.ContentType?.MediaType);

                // All Dashboard & 12 Report endpoints + Exports
                var getRoutes = new[]
                {
                    "/api/LogisticsExpensesSettlements/dashboard",
                    "/api/LogisticsExpensesSettlements/dashboard/expense-summary",
                    "/api/LogisticsExpensesSettlements/dashboard/advance-summary",
                    "/api/LogisticsExpensesSettlements/dashboard/settlement-summary",
                    "/api/LogisticsExpensesSettlements/dashboard/pending-approvals",
                    "/api/LogisticsExpensesSettlements/dashboard/driver-balances",
                    "/api/LogisticsExpensesSettlements/dashboard/recent-expenses",
                    "/api/LogisticsExpensesSettlements/dashboard/recent-settlements",
                    "/api/LogisticsExpensesSettlements/reports/trip-expenses",
                    "/api/LogisticsExpensesSettlements/reports/driver-expenses",
                    "/api/LogisticsExpensesSettlements/reports/categories",
                    "/api/LogisticsExpensesSettlements/reports/pending-approvals",
                    "/api/LogisticsExpensesSettlements/reports/driver-advances",
                    "/api/LogisticsExpensesSettlements/reports/advance-utilization",
                    "/api/LogisticsExpensesSettlements/reports/settlements",
                    "/api/LogisticsExpensesSettlements/reports/driver-payable",
                    "/api/LogisticsExpensesSettlements/reports/driver-recoverable",
                    "/api/LogisticsExpensesSettlements/reports/settlement-payments",
                    "/api/LogisticsExpensesSettlements/reports/branch-expenses",
                    "/api/LogisticsExpensesSettlements/reports/monthly-expenses"
                };
                foreach (var r in getRoutes)
                {
                    Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(r)).StatusCode);
                }

                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/LogisticsExpensesSettlements/reports/trip-expenses?export=excel")).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/LogisticsExpensesSettlements/reports/trip-expenses?export=csv")).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/LogisticsExpensesSettlements/reports/trip-expenses?export=pdf")).StatusCode);

                // Confirm existing Modules #1011 and #1013 continue returning 200 OK unaffected
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/LogisticsBilling/dashboard")).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/logistics/reports/dashboard")).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/logistics/fleet/vehicles")).StatusCode);
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        [Fact]
        public async Task FleetVehicles_ReturnsAuthorizedTenantScopedVehicles_WithNullRelationsAndStatusFiltering()
        {
            using var fixture = new LogisticsReportTestFixture();
            var tempRoot = Path.Combine(Path.GetTempPath(), "EmsFleetTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);

            try
            {
                // Add a vehicle with nullable VehicleTypeId and HomeLocationId plus a status variant in Org 1
                fixture.AppContext.LogisticsVehicles.AddRange(
                    new Vehicle
                    {
                        Id = 901,
                        OrganizationId = 1,
                        VehicleCode = "VEH-NULL-FK",
                        RegistrationNumber = "MH12ZZ9001",
                        VehicleTypeId = null,
                        HomeLocationId = null,
                        CurrentStatus = "AVAILABLE",
                        IsActive = true,
                        IsDeleted = false
                    },
                    new Vehicle
                    {
                        Id = 902,
                        OrganizationId = 1,
                        VehicleCode = "VEH-MAINT",
                        RegistrationNumber = "MH12ZZ9002",
                        VehicleTypeId = 1,
                        HomeLocationId = 1,
                        CurrentStatus = "UNDER_MAINTENANCE",
                        IsActive = true,
                        IsDeleted = false
                    });

                fixture.AppContext.RolePermissions.Add(new RolePermission
                {
                    RoleId = 102,
                    OrganizationId = 1,
                    ModuleId = ModuleIds.FleetManagement,
                    CanView = true,
                    CanAccess = true
                });
                fixture.AppContext.SaveChanges();

                await using var host = await StartTestHostAsync(fixture, tempRoot);
                using var client = new HttpClient { BaseAddress = new Uri(host.BaseUrl) };

                // Unauthenticated => 401
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/logistics/fleet/vehicles")).StatusCode);

                // Unauthorized HR role (no Module 1003 permission) => 403
                var hrToken = CreateJwtToken(new[]
                {
                    new Claim(ClaimTypes.Role, "Employee"),
                    new Claim("EmployeeId", "HR-001"),
                    new Claim("OrganizationId", "1"),
                    new Claim(ClaimTypes.Email, "hr@org1.test")
                });
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", hrToken);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/logistics/fleet/vehicles")).StatusCode);

                // Authorized Org 1 admin => 200 with only Org 1 vehicles and safe null lookups
                var admin1Token = CreateJwtToken(new[]
                {
                    new Claim(ClaimTypes.Role, "Admin"),
                    new Claim("AdminId", "10"),
                    new Claim("OrganizationId", "1"),
                    new Claim(ClaimTypes.Email, "admin@org1.test")
                });
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin1Token);

                var resp = await client.GetAsync("/api/logistics/fleet/vehicles");
                Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
                var vehicles = await resp.Content.ReadFromJsonAsync<List<VehicleDto>>();
                Assert.NotNull(vehicles);
                Assert.Contains(vehicles!, v => v.Id == 901 && v.VehicleTypeName == null && v.HomeLocationName == null);
                Assert.Contains(vehicles!, v => v.Id == 902 && v.VehicleTypeName != null && v.HomeLocationName != null);
                Assert.DoesNotContain(vehicles!, v => v.Id == 3); // Org 2 vehicle excluded

                // GET by ID respects tenant isolation too
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/logistics/fleet/vehicles/901")).StatusCode);
                Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/logistics/fleet/vehicles/3")).StatusCode);

                // Status filter works case-insensitively
                var filteredResp = await client.GetAsync("/api/logistics/fleet/vehicles?status=under_maintenance");
                Assert.Equal(HttpStatusCode.OK, filteredResp.StatusCode);
                var filtered = await filteredResp.Content.ReadFromJsonAsync<List<VehicleDto>>();
                Assert.NotNull(filtered);
                Assert.All(filtered!, v => Assert.Equal("UNDER_MAINTENANCE", v.CurrentStatus));

                // Role 101 (OPS-BR1) lacks FleetManagement.View => 403
                var opsToken = CreateJwtToken(new[]
                {
                    new Claim(ClaimTypes.Role, "Employee"),
                    new Claim("EmployeeId", "OPS-BR1"),
                    new Claim("OrganizationId", "1"),
                    new Claim(ClaimTypes.Email, "ops1@org1.test")
                });
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", opsToken);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/logistics/fleet/vehicles")).StatusCode);

                // Role 102 (FIN-HQ) has FleetManagement.View => 200
                var finToken = CreateJwtToken(new[]
                {
                    new Claim(ClaimTypes.Role, "Employee"),
                    new Claim("EmployeeId", "FIN-HQ"),
                    new Claim("OrganizationId", "1"),
                    new Claim(ClaimTypes.Email, "fin@org1.test")
                });
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", finToken);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/logistics/fleet/vehicles")).StatusCode);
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
                .AddApplicationPart(typeof(LogisticsExpensesSettlementsController).Assembly)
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
            builder.Services.AddScoped<IPayrollBridgeService, PayrollBridgeService>();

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
