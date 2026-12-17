using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.BackgroundServices.Logistics;
using EmployeeManagementSystem.Controllers.Logistics;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Pomelo.EntityFrameworkCore.MySql.Infrastructure;
using QuestPDF.Infrastructure;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    [Trait("Category", "MySqlIntegration")]
    public class HttpHostAndHangfireIntegrationTests
    {
        private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

        [Fact]
        public async Task N_MySql_HttpHost_EndToEndPipeline_AuthFeatureFlagMultipartMediaQueriesAndDocs()
        {
            QuestPDF.Settings.License = LicenseType.Community;
            const int orgA = 9401;
            const int orgB = 9402;
            const string empId = "EMP9401";

            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgA, "ORG9401");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgA);
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgB);

            var tempRoot = Path.Combine(Path.GetTempPath(), $"ems_logistics_http_test_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempRoot);

            var testConnStr = MySqlIntegrationFixture.BuildVerifiedTestConnectionString();
            var hostState = new TestHostControlState();

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = tempRoot,
                EnvironmentName = "Testing"
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();

            builder.Services.AddSingleton(hostState);
            builder.Services.AddHttpContextAccessor();
            builder.Services
                .AddAuthentication("TestScheme")
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("TestScheme", _ => { });
            builder.Services.AddAuthorization();

            builder.Services.AddScoped<ILogisticsTenantContextAccessor, LogisticsTenantContextAccessor>();
            builder.Services.AddScoped<ILogisticsConnectionResolver>(sp => new TestHostConnectionResolver(sp.GetRequiredService<IHttpContextAccessor>(), testConnStr));
            builder.Services.AddScoped<ILogisticsFeatureFlagService>(sp => new TestHostFeatureFlagService(sp.GetRequiredService<TestHostControlState>()));
            builder.Services.AddSingleton<ILogisticsDbContextFactory, LogisticsOpsDbContextFactory>();
            builder.Services.AddDbContext<LogisticsOpsDbContext>((sp, opts) =>
            {
                var acc = sp.GetRequiredService<ILogisticsTenantContextAccessor>();
                var tenant = acc.Current ?? throw new UnauthorizedAccessException("Missing Logistics tenant.");
                opts.UseMySql(tenant.ConnectionString, new MySqlServerVersion(new Version(8, 0, 46)),
                    mysql => mysql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(2), null));
            });

            builder.Services.AddScoped<IPermissionService>(sp => new TestHostPermissionService(sp.GetRequiredService<TestHostControlState>()));
            builder.Services.AddScoped<IAuditLogService, NoopAuditLogService>();
            builder.Services.AddScoped<ITripStatusWorkflow, TripStatusWorkflow>();
            builder.Services.AddScoped<IConsignmentService, ConsignmentService>();
            builder.Services.AddScoped<ITripService, TripService>();
            builder.Services.AddScoped<IDriverMobileService, DriverMobileService>();
            builder.Services.AddScoped<ILiveTrackingService, LiveTrackingService>();
            builder.Services.AddSingleton<IPodMediaStorage, PodMediaStorageService>();
            builder.Services.AddScoped<ILogisticsTicketAdapter, DisabledTicketAdapter>();
            builder.Services.AddScoped<IPodAndSyncService, PodAndSyncService>();
            builder.Services.AddScoped<IWarehouseInboundService, WarehouseInboundService>();
            builder.Services.AddScoped<IInventoryControlService, InventoryControlService>();
            builder.Services.AddScoped<ILogisticsDocumentService, LogisticsDocumentService>();
            builder.Services.AddScoped<IOpsQueryService, OpsQueryService>();

            builder.Services.AddControllers()
                .AddApplicationPart(typeof(LogisticsWarehouseController).Assembly)
                .AddJsonOptions(o => o.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles);

            await using var app = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseMiddleware<LogisticsTenantMiddleware>();
            app.MapControllers();
            await app.StartAsync();

            try
            {
                var baseUri = new Uri(app.Urls.First());
                using var client = new HttpClient { BaseAddress = baseUri };

                // 1. Unauthenticated -> 401
                var unauthResp = await client.GetAsync("/api/logistics/warehouses");
                Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);

                // 2. Authenticated without permission -> 403
                hostState.GrantPermission = false;
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("TestScheme", $"org={orgA};code=ORG9401;role=Admin;emp={empId}");
                var noPermResp = await client.GetAsync("/api/logistics/warehouses");
                Assert.Equal(HttpStatusCode.Forbidden, noPermResp.StatusCode);

                // 3. Authenticated with permission, but Logistics feature flag disabled -> 403 fail closed
                hostState.GrantPermission = true;
                hostState.FeatureEnabled = false;
                var disabledResp = await client.GetAsync("/api/logistics/warehouses");
                Assert.Equal(HttpStatusCode.Forbidden, disabledResp.StatusCode);

                // Enable feature flag for isolated test run
                hostState.FeatureEnabled = true;

                // 4. Warehouse + Zone + Rack + Bin + Item + GRN HTTP flow
                var whResp = await client.PostAsJsonAsync("/api/logistics/warehouses", new CreateWarehouseDto { WarehouseCode = "WH-HTTP", WarehouseName = "HTTP WH" });
                whResp.EnsureSuccessStatusCode();
                var wh = (await whResp.Content.ReadFromJsonAsync<LogisticsWarehouse>(JsonOpts))!;

                var zResp = await client.PostAsJsonAsync($"/api/logistics/warehouses/{wh.Id}/zones", new CreateWarehouseZoneDto { ZoneCode = "Z1", ZoneName = "Zone 1" });
                zResp.EnsureSuccessStatusCode();
                var zone = (await zResp.Content.ReadFromJsonAsync<WarehouseZone>(JsonOpts))!;

                var rResp = await client.PostAsJsonAsync($"/api/logistics/warehouses/zones/{zone.Id}/racks", new CreateWarehouseRackDto { RackCode = "R1" });
                rResp.EnsureSuccessStatusCode();
                var rack = (await rResp.Content.ReadFromJsonAsync<WarehouseRack>(JsonOpts))!;

                var bResp = await client.PostAsJsonAsync($"/api/logistics/warehouses/racks/{rack.Id}/bins", new CreateWarehouseBinDto { BinCode = "B1" });
                bResp.EnsureSuccessStatusCode();
                var bin = (await bResp.Content.ReadFromJsonAsync<WarehouseBin>(JsonOpts))!;

                var itemResp = await client.PostAsJsonAsync("/api/logistics/warehouses/items", new CreateLogisticsItemDto { ItemCode = "SKU-HTTP", ItemName = "HTTP Item", UnitOfMeasure = "PCS" });
                itemResp.EnsureSuccessStatusCode();
                var item = (await itemResp.Content.ReadFromJsonAsync<LogisticsItemMaster>(JsonOpts))!;

                var grnResp = await client.PostAsJsonAsync("/api/logistics/warehouses/grns", new CreateGrnDto
                {
                    WarehouseId = wh.Id,
                    ClientOperationId = "http-grn-1",
                    Lines = new List<GrnLineInputDto> { new() { ItemId = item.Id, BinId = bin.Id, ReceivedQuantity = 10m, AcceptedQuantity = 10m } }
                });
                grnResp.EnsureSuccessStatusCode();
                var grn = (await grnResp.Content.ReadFromJsonAsync<GoodsReceiptNote>(JsonOpts))!;

                var postGrnResp = await client.PostAsync($"/api/logistics/warehouses/grns/{grn.Id}/post", null);
                postGrnResp.EnsureSuccessStatusCode();

                // 5. Inventory Pick -> Pack -> Outward HTTP flow
                var pickResp = await client.PostAsJsonAsync("/api/logistics/inventory/pick-lists", new CreatePickListDto
                {
                    WarehouseId = wh.Id,
                    Lines = new List<PickListLineInputDto> { new() { ItemId = item.Id, BinId = bin.Id, RequestedQuantity = 4m } }
                });
                pickResp.EnsureSuccessStatusCode();
                var pick = (await pickResp.Content.ReadFromJsonAsync<PickList>(JsonOpts))!;

                var compPickResp = await client.PostAsJsonAsync($"/api/logistics/inventory/pick-lists/{pick.Id}/complete", new CompletePickListDto
                {
                    Lines = new List<CompletePickLineDto> { new() { PickListLineId = pick.Lines.First().Id, PickedQuantity = 4m } }
                });
                compPickResp.EnsureSuccessStatusCode();

                var packResp = await client.PostAsJsonAsync("/api/logistics/inventory/packing", new CreatePackingDto { PickListId = pick.Id, PackageCount = 1 });
                packResp.EnsureSuccessStatusCode();
                var pack = (await packResp.Content.ReadFromJsonAsync<PackingRecord>(JsonOpts))!;

                var outResp = await client.PostAsJsonAsync("/api/logistics/inventory/outwards", new CreateOutwardDto { PackingRecordId = pack.Id, ClientOperationId = "http-out-1" });
                outResp.EnsureSuccessStatusCode();
                var outward = (await outResp.Content.ReadFromJsonAsync<OutwardDispatch>(JsonOpts))!;

                // 6. Read-only Query & QuestPDF Document Download via HTTP
                var balQuery = await client.GetFromJsonAsync<LogisticsPagedResult<OpsStockBalanceDto>>($"/api/logistics/query/stock-balances?warehouseId={wh.Id}", JsonOpts);
                Assert.NotNull(balQuery);
                Assert.Single(balQuery!.Items);
                Assert.Equal(6m, balQuery.Items[0].AvailableQuantity);

                var grnPdfResp = await client.GetAsync($"/api/logistics/documents/grn/{grn.Id}");
                grnPdfResp.EnsureSuccessStatusCode();
                Assert.Equal("application/pdf", grnPdfResp.Content.Headers.ContentType?.MediaType);
                var grnPdfBytes = await grnPdfResp.Content.ReadAsByteArrayAsync();
                Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(grnPdfBytes, 0, 5));

                var gpPdfResp = await client.GetAsync($"/api/logistics/documents/gate-pass/{outward.Id}");
                gpPdfResp.EnsureSuccessStatusCode();
                Assert.Equal("application/pdf", gpPdfResp.Content.Headers.ContentType?.MediaType);

                // 7. Seed InTransit trip/consignment for GPS, POD, Offline Sync, and Multipart Media HTTP flow
                var vehicle = new LogisticsVehicle { OrganizationId = orgA, RegistrationNumber = "MY9401V1", VehicleType = "Truck", CapacityKg = 5000m, OperationalStatus = "Active" };
                var driver = new LogisticsDriverProfile { OrganizationId = orgA, DriverCode = "MY9401D1", IsExternalDriver = false, HrmsEmployeeId = empId, FullName = "Driver 9401", PhoneNumber = "9000009401", LicenseNumber = "DL9401", OperationalStatus = "Active" };
                var cust = new LogisticsCustomer { OrganizationId = orgA, CustomerCode = "C9401", CustomerName = "Cust", PhoneNumber = "9000009402", BillingAddress = "Addr", IsActive = true };
                var loc1 = new LogisticsLocation { OrganizationId = orgA, LocationCode = "L9401A", LocationName = "A", Address = "A", City = "Pune", IsActive = true };
                var loc2 = new LogisticsLocation { OrganizationId = orgA, LocationCode = "L9401B", LocationName = "B", Address = "B", City = "Mumbai", IsActive = true };
                setupDb.Vehicles.Add(vehicle);
                setupDb.DriverProfiles.Add(driver);
                setupDb.Customers.Add(cust);
                setupDb.Locations.AddRange(loc1, loc2);
                await setupDb.SaveChangesAsync();

                var bk = new Booking { OrganizationId = orgA, BookingNumber = "BK-9401-1", ExternalReference = "EXT-9401-1", CustomerId = cust.Id, PickupLocationId = loc1.Id, DeliveryLocationId = loc2.Id, Status = "Consigned", TotalWeightKg = 10m, TotalPackages = 1, CalculatedFreightAmount = 500m, CurrencyCode = "INR" };
                setupDb.Bookings.Add(bk);
                await setupDb.SaveChangesAsync();

                var cons = new Consignment { OrganizationId = orgA, BookingId = bk.Id, LrNumber = "LR-2026-9401", Status = "Assigned", ConsignorNameSnapshot = "Cust", ConsigneeLocationSnapshot = "B", OriginCitySnapshot = "Pune", DestinationCitySnapshot = "Mumbai", TotalWeightKg = 10m, TotalPackages = 1, FreightAmount = 500m, CurrencyCode = "INR", PdfGenerationStatus = "Pending" };
                setupDb.Consignments.Add(cons);
                await setupDb.SaveChangesAsync();

                var trip = new Trip
                {
                    OrganizationId = orgA,
                    TripNumber = "TRP-9401-1",
                    VehicleId = vehicle.Id,
                    DriverProfileId = driver.Id,
                    Status = TripStatusWorkflow.Statuses.InTransit,
                    Consignments = new List<TripConsignment> { new() { OrganizationId = orgA, ConsignmentId = cons.Id, AssignedAtUtc = DateTime.UtcNow, IsActive = true } }
                };
                setupDb.Trips.Add(trip);
                await setupDb.SaveChangesAsync();

                // GPS HTTP submission
                var gpsResp = await client.PostAsJsonAsync($"/api/logistics/driver-mobile/trips/{trip.Id}/gps", new GpsPointInputDto
                {
                    ClientOperationId = "http-gps-1",
                    Latitude = 18.5204m,
                    Longitude = 73.8567m,
                    RecordedAtUtc = DateTime.UtcNow.AddMinutes(-1)
                });
                gpsResp.EnsureSuccessStatusCode();

                // POD HTTP submission + Offline sync retry -> Duplicate
                var podResp = await client.PostAsJsonAsync($"/api/logistics/driver-mobile/trips/{trip.Id}/pod", new SubmitPodDto
                {
                    ClientOperationId = "http-pod-1",
                    ConsignmentId = cons.Id,
                    DeliveryOutcome = "Delivered",
                    RecipientName = "Receiver"
                });
                podResp.EnsureSuccessStatusCode();
                var pod = (await podResp.Content.ReadFromJsonAsync<ProofOfDelivery>(JsonOpts))!;

                var syncRetry = await client.PostAsJsonAsync("/api/logistics/driver-mobile/offline-sync", new OfflineSyncBatchDto
                {
                    Operations = new List<OfflineSyncOperationInputDto>
                    {
                        new() { ClientOperationId = "http-sync-1", OperationType = "GpsPoint", TripId = trip.Id, GpsPoint = new GpsPointInputDto { Latitude = 18.55m, Longitude = 73.88m, RecordedAtUtc = DateTime.UtcNow } }
                    }
                });
                syncRetry.EnsureSuccessStatusCode();
                var syncRes1 = (await syncRetry.Content.ReadFromJsonAsync<OfflineSyncBatchResultDto>(JsonOpts))!;
                Assert.Equal(1, syncRes1.AppliedCount);

                // Multipart upload of PNG bytes + authorized download + cross-org 404 isolation
                var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4 };
                using var form = new MultipartFormDataContent();
                var fileContent = new ByteArrayContent(pngBytes);
                fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                form.Add(fileContent, "file", "pod-photo.png");

                var uploadResp = await client.PostAsync($"/api/logistics/pod/{pod.Id}/media?mediaType=Photo", form);
                uploadResp.EnsureSuccessStatusCode();
                var uploadJson = await uploadResp.Content.ReadAsStringAsync();
                Assert.DoesNotContain("StorageKey", uploadJson, StringComparison.OrdinalIgnoreCase);
                var uploadedMeta = JsonSerializer.Deserialize<PodMediaResponseDto>(uploadJson, JsonOpts)!;

                var dlResp = await client.GetAsync($"/api/logistics/pod/{pod.Id}/media/{uploadedMeta.Id}");
                dlResp.EnsureSuccessStatusCode();
                Assert.Equal("image/png", dlResp.Content.Headers.ContentType?.MediaType);
                Assert.Equal(pngBytes, await dlResp.Content.ReadAsByteArrayAsync());

                // Cross-org user (Org 9402) cannot download Org 9401's POD media
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("TestScheme", $"org={orgB};code=ORG9402;role=Admin;emp=EMP9402");
                var crossDl = await client.GetAsync($"/api/logistics/pod/{pod.Id}/media/{uploadedMeta.Id}");
                Assert.Equal(HttpStatusCode.NotFound, crossDl.StatusCode);
            }
            finally
            {
                await app.StopAsync();
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgA);
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgB);
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, recursive: true);
                }
            }
        }

        [Fact]
        public async Task O_MySql_HangfireStaleGpsJob_IsolatesTenantsAndSkipsDisabledAndDisposes()
        {
            const int orgEnabled = 9403;
            const int orgDisabled = 9404;
            const int orgFailing = 9405;

            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgEnabled, "ORG9403");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgEnabled);
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgDisabled);

            try
            {
                // Seed stale Active trip in orgEnabled and orgDisabled
                async Task<int> SeedStaleTripAsync(int orgId, string suffix)
                {
                    var v = new LogisticsVehicle { OrganizationId = orgId, RegistrationNumber = $"MY{orgId}V", VehicleType = "Truck", CapacityKg = 5000m, OperationalStatus = "Active" };
                    var d = new LogisticsDriverProfile { OrganizationId = orgId, DriverCode = $"MY{orgId}D", IsExternalDriver = false, HrmsEmployeeId = $"EMP{orgId}", FullName = "Driver", PhoneNumber = $"900000{orgId}", LicenseNumber = $"DL{orgId}", OperationalStatus = "Active" };
                    setupDb.Vehicles.Add(v);
                    setupDb.DriverProfiles.Add(d);
                    await setupDb.SaveChangesAsync();

                    var t = new Trip { OrganizationId = orgId, TripNumber = $"TRP-{orgId}-{suffix}", VehicleId = v.Id, DriverProfileId = d.Id, Status = TripStatusWorkflow.Statuses.InTransit };
                    setupDb.Trips.Add(t);
                    await setupDb.SaveChangesAsync();

                    setupDb.TripLiveTrackingStates.Add(new TripLiveTrackingState
                    {
                        OrganizationId = orgId,
                        TripId = t.Id,
                        LatestLatitude = 18.5m,
                        LatestLongitude = 73.8m,
                        LatestRecordedAtUtc = DateTime.UtcNow.AddMinutes(-30),
                        LastReceivedAtUtc = DateTime.UtcNow.AddMinutes(-30),
                        TrackingStatus = "Active",
                        RowVersion = 1
                    });
                    await setupDb.SaveChangesAsync();
                    return t.Id;
                }

                var tripEnabled = await SeedStaleTripAsync(orgEnabled, "1");
                var tripDisabled = await SeedStaleTripAsync(orgDisabled, "1");

                // Isolated MasterDbContext with 3 orgs (including a failing org)
                using var masterDb = LogisticsTestFixture.CreateMasterDbContext();
                masterDb.Organizations.AddRange(
                    new Organization { Id = orgEnabled, OrganizationCode = "ORG9403", OrganizationName = "Enabled", Status = "Active", IsDeleted = false },
                    new Organization { Id = orgDisabled, OrganizationCode = "ORG9404", OrganizationName = "Disabled", Status = "Active", IsDeleted = false },
                    new Organization { Id = orgFailing, OrganizationCode = "ORG9405", OrganizationName = "Failing", Status = "Active", IsDeleted = false });
                await masterDb.SaveChangesAsync();

                var testConnStr = MySqlIntegrationFixture.BuildVerifiedTestConnectionString();
                var resolver = new JobTenantResolver(testConnStr, orgFailing);
                var flagSvc = new JobFeatureFlagService(new HashSet<int> { orgEnabled, orgFailing });
                var job = new LogisticsStaleGpsJob(masterDb, resolver, flagSvc, new LogisticsOpsDbContextFactory(), NullLogger<LogisticsStaleGpsJob>.Instance);

                // First run: orgFailing throws inside loop, orgDisabled is skipped, orgEnabled is marked Stale
                await job.ExecuteAsync(staleThresholdMinutes: 15);
                // Safe retry: idempotent
                await job.ExecuteAsync(staleThresholdMinutes: 15);

                var stateEnabled = await setupDb.TripLiveTrackingStates.AsNoTracking().FirstAsync(s => s.TripId == tripEnabled);
                var stateDisabled = await setupDb.TripLiveTrackingStates.AsNoTracking().FirstAsync(s => s.TripId == tripDisabled);

                Assert.Equal("Stale", stateEnabled.TrackingStatus);
                Assert.NotNull(stateEnabled.MarkedStaleAtUtc);
                Assert.Equal("Active", stateDisabled.TrackingStatus);
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgEnabled);
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgDisabled);
            }
        }

        private sealed class TestHostControlState
        {
            public bool GrantPermission { get; set; } = true;
            public bool FeatureEnabled { get; set; } = true;
        }

        private sealed class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
        {
            public TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
                : base(options, logger, encoder) { }

            protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            {
                if (!Request.Headers.TryGetValue("Authorization", out var authHeader))
                    return Task.FromResult(AuthenticateResult.NoResult());

                var raw = authHeader.ToString();
                if (!raw.StartsWith("TestScheme ", StringComparison.OrdinalIgnoreCase))
                    return Task.FromResult(AuthenticateResult.NoResult());

                var parts = raw["TestScheme ".Length..].Split(';', StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => p.Split('=', 2))
                    .Where(kv => kv.Length == 2)
                    .ToDictionary(kv => kv[0], kv => kv[1], StringComparer.OrdinalIgnoreCase);

                var claims = new List<Claim>
                {
                    new("OrganizationId", parts["org"]),
                    new("OrganizationCode", parts["code"]),
                    new(ClaimTypes.Role, parts["role"]),
                    new("EmployeeId", parts["emp"]),
                    new(ClaimTypes.NameIdentifier, parts["emp"])
                };
                var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestScheme"));
                return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, "TestScheme")));
            }
        }

        private sealed class TestHostConnectionResolver : ILogisticsConnectionResolver
        {
            private readonly IHttpContextAccessor _accessor;
            private readonly string _connStr;

            public TestHostConnectionResolver(IHttpContextAccessor accessor, string connStr)
            {
                _accessor = accessor;
                _connStr = connStr;
            }

            public Task<LogisticsTenantContext> ResolveCurrentTenantAsync(CancellationToken cancellationToken = default)
                => ResolveFromPrincipalAsync(_accessor.HttpContext?.User, cancellationToken);

            public Task<LogisticsTenantContext> ResolveFromPrincipalAsync(ClaimsPrincipal? principal, CancellationToken cancellationToken = default)
            {
                var orgClaim = principal?.FindFirst("OrganizationId")?.Value;
                var codeClaim = principal?.FindFirst("OrganizationCode")?.Value ?? "TEST";
                if (!int.TryParse(orgClaim, out var orgId) || orgId <= 0)
                    throw new UnauthorizedAccessException("Missing authenticated OrganizationId claim.");
                return ResolveForOrganizationAsync(orgId, cancellationToken, codeClaim);
            }

            public Task<LogisticsTenantContext> ResolveForOrganizationAsync(int organizationId, CancellationToken cancellationToken = default)
                => ResolveForOrganizationAsync(organizationId, cancellationToken, $"ORG{organizationId}");

            private Task<LogisticsTenantContext> ResolveForOrganizationAsync(int organizationId, CancellationToken _, string code) =>
                Task.FromResult(new LogisticsTenantContext(organizationId, code, MySqlIntegrationFixture.ApprovedTestDatabase, _connStr));
        }

        private sealed class TestHostFeatureFlagService : ILogisticsFeatureFlagService
        {
            private readonly TestHostControlState _state;
            public TestHostFeatureFlagService(TestHostControlState state) => _state = state;

            public Task<bool> IsLogisticsEnabledAsync(int organizationId, CancellationToken cancellationToken = default)
                => Task.FromResult(_state.FeatureEnabled);

            public Task EnsureLogisticsEnabledAsync(int organizationId, CancellationToken cancellationToken = default)
                => _state.FeatureEnabled ? Task.CompletedTask : throw new UnauthorizedAccessException("Logistics module is disabled.");
        }

        private sealed class TestHostPermissionService : IPermissionService
        {
            private readonly TestHostControlState _state;
            public TestHostPermissionService(TestHostControlState state) => _state = state;

            public Task<List<object>> GetFinalPermissions(string employeeId) => Task.FromResult(new List<object>());
            public Task<bool> HasPermission(ClaimsPrincipal user, int moduleId, string permission) => Task.FromResult(_state.GrantPermission);
            public Task<bool> HasModuleAccessAsync(string employeeId, int moduleId) => Task.FromResult(_state.GrantPermission);
            public Task<HashSet<string>> GetEmployeesWithModuleAccessAsync(IEnumerable<string> employeeIds, int moduleId) => Task.FromResult(new HashSet<string>());
            public Task<bool> HasModulePermissionByNameAsync(ClaimsPrincipal user, string moduleName, string permission = "view", CancellationToken cancellationToken = default) => Task.FromResult(_state.GrantPermission);
        }

        private sealed class DisabledTicketAdapter : ILogisticsTicketAdapter
        {
            public Task<LogisticsTicketCreateResult> CreateTicketForExceptionAsync(LogisticsTicketCreateRequest request, ClaimsPrincipal? actorPrincipal, CancellationToken cancellationToken = default)
                => Task.FromResult(new LogisticsTicketCreateResult { Status = "Disabled", Message = "Disabled in test host." });
        }

        private sealed class JobTenantResolver : ILogisticsConnectionResolver
        {
            private readonly string _connStr;
            private readonly int _failingOrgId;

            public JobTenantResolver(string connStr, int failingOrgId)
            {
                _connStr = connStr;
                _failingOrgId = failingOrgId;
            }

            public Task<LogisticsTenantContext> ResolveCurrentTenantAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
            public Task<LogisticsTenantContext> ResolveFromPrincipalAsync(ClaimsPrincipal? principal, CancellationToken cancellationToken = default) => throw new NotSupportedException();
            public Task<LogisticsTenantContext> ResolveForOrganizationAsync(int organizationId, CancellationToken cancellationToken = default)
            {
                if (organizationId == _failingOrgId)
                    throw new InvalidOperationException("Simulated tenant DB resolution failure.");
                return Task.FromResult(new LogisticsTenantContext(organizationId, $"ORG{organizationId}", MySqlIntegrationFixture.ApprovedTestDatabase, _connStr));
            }
        }

        private sealed class JobFeatureFlagService : ILogisticsFeatureFlagService
        {
            private readonly HashSet<int> _enabledOrgs;
            public JobFeatureFlagService(HashSet<int> enabledOrgs) => _enabledOrgs = enabledOrgs;

            public Task<bool> IsLogisticsEnabledAsync(int organizationId, CancellationToken cancellationToken = default)
                => Task.FromResult(_enabledOrgs.Contains(organizationId));

            public Task EnsureLogisticsEnabledAsync(int organizationId, CancellationToken cancellationToken = default)
                => _enabledOrgs.Contains(organizationId) ? Task.CompletedTask : throw new UnauthorizedAccessException("Disabled.");
        }

        private sealed class NoopAuditLogService : IAuditLogService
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
}
