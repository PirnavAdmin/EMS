using System.Security.Claims;
using System.Text;
using ClosedXML.Excel;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Repositories.Logistics;
using EmployeeManagementSystem.Services;
using EmployeeManagementSystem.Services.Logistics;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class LogisticsDashboardTests
    {
        private static LogisticsDashboardService CreateService(
            LogisticsReportTestFixture fixture,
            out ILogisticsDashboardExportService exportService)
        {
            var permSvc = new PermissionService(fixture.AppContext, fixture.MasterContext, new TestTenantProvider());
            var accessResolver = new LogisticsReportAccessResolver(fixture.AppContext, permSvc);
            var repo = new LogisticsDashboardRepository(fixture.AppContext);
            var svc = new LogisticsDashboardService(repo, accessResolver);
            exportService = new LogisticsDashboardExportService(svc);
            return svc;
        }

        private static ClaimsPrincipal AdminOrg1() => new(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "Admin"),
            new Claim("AdminId", "10"),
            new Claim("OrganizationId", "1"),
            new Claim(ClaimTypes.Email, "admin@org1.test")
        }, "TestAuth"));

        private static ClaimsPrincipal BranchOpsOrg1() => new(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "Employee"),
            new Claim("EmployeeId", "OPS-BR1"),
            new Claim("OrganizationId", "1"),
            new Claim(ClaimTypes.Email, "ops1@org1.test")
        }, "TestAuth"));

        [Fact]
        public async Task DashboardKpis_PerformanceFormulas_DeliveryNonInference_And_NoDoubleCounting()
        {
            using var fixture = new LogisticsReportTestFixture();
            var svc = CreateService(fixture, out _);
            var admin = AdminOrg1();

            var baseDate = DateTime.UtcNow.Date.AddDays(-5);

            // Seed extra operational edge cases in Org 1:
            // Trip 101: COMPLETED on time (ScheduledStart <= ActualStart check) & completed duration = 5h
            fixture.AppContext.LogisticsTrips.AddRange(
                new LogisticsTrip
                {
                    Id = 101, OrganizationId = 1, TripNumber = "TRP-D101", TripDate = baseDate,
                    BranchId = 1, VehicleId = 1, DriverProfileId = 1, TripStatus = "COMPLETED",
                    ScheduledStartDate = baseDate.AddHours(8), ActualStartDate = baseDate.AddHours(8),
                    ExpectedArrivalDate = baseDate.AddHours(14), ActualArrivalDate = baseDate.AddHours(13),
                    PlannedDistanceKm = 200m, ActualDistanceKm = 195m, CreatedAt = baseDate
                },
                // Trip 102: COMPLETED trip whose linked Shipment 102 is STILL PENDING delivery (must NOT infer delivery completed!)
                new LogisticsTrip
                {
                    Id = 102, OrganizationId = 1, TripNumber = "TRP-D102", TripDate = baseDate.AddDays(1),
                    BranchId = 2, VehicleId = 2, DriverProfileId = 1, TripStatus = "COMPLETED",
                    ScheduledStartDate = baseDate.AddDays(1).AddHours(9), ActualStartDate = baseDate.AddDays(1).AddHours(11),
                    ExpectedArrivalDate = baseDate.AddDays(1).AddHours(15), ActualArrivalDate = baseDate.AddDays(1).AddHours(18),
                    PlannedDistanceKm = 120m, ActualDistanceKm = 130m, CreatedAt = baseDate.AddDays(1)
                },
                // Trip 103: ACTIVE unassigned & delayed -> triggers operational alerts
                new LogisticsTrip
                {
                    Id = 103, OrganizationId = 1, TripNumber = "TRP-D103", TripDate = DateTime.UtcNow.Date,
                    BranchId = 1, VehicleId = null, DriverProfileId = null, TripStatus = "DELAYED",
                    ExpectedArrivalDate = DateTime.UtcNow.AddHours(-4), DelayReason = "Traffic congestion",
                    PlannedDistanceKm = 80m, CreatedAt = DateTime.UtcNow
                });

            fixture.AppContext.LogisticsShipments.AddRange(
                // Shipment 101: Delivered On Time with 2 duplicate DeliveryRecords -> counted ONCE!
                new LogisticsShipment
                {
                    Id = 101, OrganizationId = 1, ShipmentNumber = "SHP-D101", TripId = 101, CustomerId = 1, BranchId = 1,
                    VehicleId = 1, DriverProfileId = 1, BookingDate = baseDate, DispatchedAt = baseDate.AddHours(8),
                    ExpectedDeliveryDate = baseDate.AddHours(14), ActualDeliveryDate = baseDate.AddHours(13),
                    ShipmentStatus = "DELIVERED", DeliveryStatus = "DELIVERED", OriginName = "Mumbai", DestinationName = "Pune"
                },
                // Shipment 102: On Completed Trip 102, but Delivery is PENDING!
                new LogisticsShipment
                {
                    Id = 102, OrganizationId = 1, ShipmentNumber = "SHP-D102", TripId = 102, CustomerId = 2, BranchId = 2,
                    VehicleId = 2, DriverProfileId = 1, BookingDate = baseDate.AddDays(1),
                    ExpectedDeliveryDate = DateTime.UtcNow.AddHours(-2),
                    ShipmentStatus = "IN_TRANSIT", DeliveryStatus = "PENDING", OriginName = "Delhi", DestinationName = "Jaipur"
                },
                // Shipment 103: Failed Delivery
                new LogisticsShipment
                {
                    Id = 103, OrganizationId = 1, ShipmentNumber = "SHP-D103", TripId = 101, CustomerId = 1, BranchId = 1,
                    VehicleId = 1, DriverProfileId = 1, BookingDate = baseDate, DispatchedAt = DateTime.UtcNow,
                    ExpectedDeliveryDate = baseDate.AddHours(12), ActualDeliveryDate = baseDate.AddHours(15),
                    ShipmentStatus = "DISPATCHED", DeliveryStatus = "FAILED", OriginName = "Mumbai", DestinationName = "Surat"
                });

            fixture.AppContext.LogisticsDeliveryRecords.AddRange(
                new DeliveryRecord { Id = 101, OrganizationId = 1, ShipmentId = 101, TripId = 101, DeliveredAt = baseDate.AddHours(13), DeliveryOutcome = "DELIVERED", IsOnTime = true, DelayMinutes = 0 },
                new DeliveryRecord { Id = 102, OrganizationId = 1, ShipmentId = 101, TripId = 101, DeliveredAt = baseDate.AddHours(13), DeliveryOutcome = "DELIVERED", IsOnTime = true, DelayMinutes = 0 },
                new DeliveryRecord { Id = 103, OrganizationId = 1, ShipmentId = 103, TripId = 101, DeliveredAt = baseDate.AddHours(15), DeliveryOutcome = "FAILED", IsOnTime = false, DelayMinutes = 180 });

            fixture.AppContext.SaveChanges();

            var filter = new LogisticsDashboardFilterDto
            {
                FromDate = baseDate,
                ToDate = DateTime.UtcNow.Date
            };

            var dash = await svc.GetMainDashboardAsync(admin, filter);

            Assert.Equal(3, dash.TripMetrics.TotalTrips.Value);
            Assert.Equal(2, dash.TripMetrics.CompletedTrips.Value);
            Assert.Equal(1, dash.TripMetrics.ActiveTrips.Value);
            Assert.Equal(2, dash.TripMetrics.DelayedTrips.Value); // Trip 102 arrived 3h past ETA + Trip 103 active DELAYED
            Assert.Equal(1, dash.TripMetrics.TripsCreatedToday.Value);

            // Dispatch approval does not exist on schema -> explicitly unavailable (never fabricated)
            Assert.False(dash.DispatchMetrics.ApprovedDispatches.IsAvailable);
            Assert.Null(dash.DispatchMetrics.ApprovedDispatches.Value);

            Assert.Equal(3, dash.DispatchMetrics.TotalDispatches.Value);
            Assert.Equal(1, dash.DispatchMetrics.DispatchedToday.Value);

            // Shipment 101 delivered once (despite 2 DeliveryRecords), Shipment 102 in transit & NOT inferred delivered from Trip 102
            Assert.Equal(1, dash.DeliveryMetrics.DeliveredSuccessfully.Value);
            Assert.Equal(1, dash.DeliveryMetrics.InTransitDeliveries.Value);
            Assert.Equal(0, dash.DeliveryMetrics.PendingDeliveries.Value);
            Assert.Equal(1, dash.DeliveryMetrics.FailedDeliveries.Value);
            Assert.Equal(100m, dash.DeliveryMetrics.OnTimeDeliveryPercentage.Value); // 1/1 completed eligible

            // On-time dispatch: Trip 101 (on time) vs Trip 102 (late) => 1/2 = 50%
            Assert.Equal(50m, dash.PerformanceMetrics.OnTimeDispatchPercentage.Value);
            Assert.Equal(1, dash.PerformanceMetrics.OnTimeDispatchPercentage.Numerator);
            Assert.Equal(2, dash.PerformanceMetrics.OnTimeDispatchPercentage.Denominator);

            // Avg trip duration: (5h + 7h)/2 = 6h
            Assert.Equal(6m, dash.PerformanceMetrics.AverageTripDurationHours.Value);

            // Fleet & Drivers isolated to Org 1
            Assert.Equal(2, dash.FleetMetrics.TotalVehicles.Value);
            Assert.True(dash.FleetMetrics.VehicleUtilizationPercentage.IsAvailable);
            Assert.Equal(1, dash.DriverMetrics.TotalDrivers.Value);

            // Alerts & Activities populated from real records
            Assert.Contains(dash.OperationalAlerts, a => a.AlertType == "UNASSIGNED_ACTIVE_TRIP" && a.ReferenceNumber == "TRP-D103");
            Assert.Contains(dash.OperationalAlerts, a => a.AlertType == "DELAYED_TRIP" && a.ReferenceNumber == "TRP-D103");
            Assert.Contains(dash.OperationalAlerts, a => a.AlertType == "OVERDUE_DELIVERY" && a.ReferenceNumber == "SHP-D102");
            Assert.NotEmpty(dash.RecentActivities);
            Assert.Equal("POLLING", dash.Overview.RefreshMode);
        }

        [Fact]
        public async Task EmptyDataset_ZeroDenominators_Validation_And_DivisionByZeroSafety()
        {
            using var fixture = new LogisticsReportTestFixture();
            var svc = CreateService(fixture, out var exportSvc);
            var admin = AdminOrg1();

            // Far future window with 0 records
            var emptyFilter = new LogisticsDashboardFilterDto
            {
                FromDate = new DateTime(2099, 1, 1),
                ToDate = new DateTime(2099, 1, 31)
            };

            var dash = await svc.GetMainDashboardAsync(admin, emptyFilter);
            Assert.Equal(0m, dash.TripMetrics.TotalTrips.Value);
            Assert.Equal(0m, dash.DispatchMetrics.TotalDispatches.Value);
            Assert.Equal(0m, dash.DeliveryMetrics.TotalDeliveries.Value);
            Assert.False(dash.PerformanceMetrics.OnTimeDeliveryPercentage.IsAvailable);
            Assert.Null(dash.PerformanceMetrics.OnTimeDeliveryPercentage.Value);
            Assert.False(dash.PerformanceMetrics.TripCompletionPercentage.IsAvailable);
            Assert.Null(dash.PerformanceMetrics.TripCompletionPercentage.Value);
            Assert.False(dash.PerformanceMetrics.AverageTripDurationHours.IsAvailable);
            Assert.False(dash.PerformanceMetrics.AverageDeliveryDelayMinutes.IsAvailable);

            // Invalid date range & SortBy rejected cleanly
            await Assert.ThrowsAsync<ArgumentException>(() =>
                svc.GetAllKpisAsync(admin, new LogisticsDashboardFilterDto
                {
                    FromDate = new DateTime(2026, 5, 10),
                    ToDate = new DateTime(2026, 5, 1)
                }));

            await Assert.ThrowsAsync<ArgumentException>(() =>
                svc.GetTripsListAsync(admin, new LogisticsDashboardFilterDto { SortBy = "NonExistentProperty" }, "all"));

            // Empty exports handle gracefully
            var emptyXlsx = await exportSvc.ExportAsync(admin, "trips", new LogisticsDashboardFilterDto { FromDate = new DateTime(2099, 1, 1), ToDate = new DateTime(2099, 1, 5), Format = "excel" });
            Assert.True(emptyXlsx.Content.Length > 0);
            var emptyPdf = await exportSvc.ExportAsync(admin, "alerts", new LogisticsDashboardFilterDto { Format = "pdf" });
            Assert.StartsWith("%PDF", Encoding.ASCII.GetString(emptyPdf.Content.Take(4).ToArray()));
        }

        [Fact]
        public async Task BranchRestriction_TenantIsolation_And_Exports_WithFormulaSanitization()
        {
            using var fixture = new LogisticsReportTestFixture();
            var svc = CreateService(fixture, out var exportSvc);
            var admin = AdminOrg1();
            var opsBr1 = BranchOpsOrg1();

            // Seed Module 1001 if absent and grant RoleId 101 View permission on Module 1001 for Branch 1 user
            if (!fixture.AppContext.Modules.Any(m => m.ModuleId == ModuleIds.LogisticsDashboard))
            {
                fixture.AppContext.Modules.Add(new Module { ModuleId = ModuleIds.LogisticsDashboard, ModuleName = "Logistics Dashboard", Suite = "Logistics" });
            }
            fixture.AppContext.RolePermissions.Add(new RolePermission
            {
                RoleId = 101, OrganizationId = 1, ModuleId = ModuleIds.LogisticsDashboard,
                CanView = true, CanAccess = true
            });
            fixture.AppContext.SaveChanges();

            // Branch 1 user allowed on Branch 1, forbidden on Branch 2
            var br1Perf = await svc.GetBranchPerformanceAsync(opsBr1, new LogisticsDashboardFilterDto());
            Assert.Single(br1Perf);
            Assert.Equal(1, br1Perf[0].BranchId);

            await Assert.ThrowsAsync<LogisticsReportForbiddenException>(() =>
                svc.GetBranchPerformanceAsync(opsBr1, new LogisticsDashboardFilterDto { BranchId = 2 }));

            // Formula-injection neutralization in CustomerName ("=HYPERLINK(...)" from fixture Customer Id 2)
            var dispatchesCsv = await exportSvc.ExportAsync(admin, "dispatches", new LogisticsDashboardFilterDto { Format = "csv" });
            var csvText = Encoding.UTF8.GetString(dispatchesCsv.Content);
            Assert.DoesNotContain("\"=HYPERLINK", csvText);

            var kpiExcel = await exportSvc.ExportAsync(admin, "kpis", new LogisticsDashboardFilterDto { Format = "excel" });
            using var wb = new XLWorkbook(new MemoryStream(kpiExcel.Content));
            Assert.Equal("Logistics Dashboard KPI Summary", wb.Worksheet(1).Cell(1, 1).GetString());

            foreach (var reportType in new[] { "kpis", "trips", "dispatches", "fleet", "drivers", "deliveries", "branches", "alerts" })
            {
                var pdf = await exportSvc.ExportAsync(admin, reportType, new LogisticsDashboardFilterDto { Format = "pdf" });
                Assert.Equal("application/pdf", pdf.ContentType);
                Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf.Content.Take(4).ToArray()));
            }
        }
    }
}
