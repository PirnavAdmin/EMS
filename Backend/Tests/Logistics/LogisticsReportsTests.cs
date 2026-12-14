using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class LogisticsReportsTests
    {
        [Fact]
        public async Task Dashboard_ComputesKpisFinancialsAndPreviousPeriodComparisonAccurately()
        {
            using var fixture = new LogisticsReportTestFixture();
            var admin = fixture.CreateAdminPrincipal(orgId: 1);

            var filter = new LogisticsReportFilterDto
            {
                FromDate = new DateTime(2026, 3, 1),
                ToDate = new DateTime(2026, 3, 31)
            };

            var dashboard = await fixture.ReportService.GetDashboardAsync(admin, filter);

            Assert.True(dashboard.HasFinancialAccess);
            Assert.Equal("INR", dashboard.Currency);
            Assert.Equal(5, dashboard.TotalShipments);
            Assert.Equal(2, dashboard.CompletedShipments);
            Assert.Equal(1, dashboard.InTransitShipments);
            Assert.Equal(1, dashboard.PendingShipments);
            Assert.Equal(1, dashboard.CancelledShipments);
            Assert.Equal(50.00m, dashboard.OnTimeDeliveryPercentage); // 1 on-time of 2 completed

            // Revenue: INV-1001 (25000 - 2000 CN = 23000) + INV-1002 (18000) = 41000 (DRAFT/CANCELLED/VOID excluded!)
            Assert.Equal(41000m, dashboard.TotalRevenue);
            // Expenses: Trip1 (Fuel 9000 dedup + Toll 1200 + Food 500) + Trip2 (Driver 1000) + FuelLog#2 standalone (4500) + Settlement#1 net (3000 - 200 = 2800) = 19000
            Assert.Equal(19000m, dashboard.TotalExpenses);
            Assert.Equal(22000m, dashboard.GrossProfit);
            // Outstanding: INV-1001 (23000 - 15000 paid = 8000) + INV-1002 (18000 - 0 = 18000) = 26000
            Assert.Equal(26000m, dashboard.OutstandingPayments);

            // Previous period comparison (31 days before 2026-03-01 => 2026-01-29 to 2026-02-28)
            Assert.NotNull(dashboard.PreviousPeriodComparison);
            Assert.True(dashboard.PreviousPeriodComparison!.HasReliableHistoricalData);
            Assert.Equal(1, dashboard.PreviousPeriodComparison.PreviousTotalShipments);
            Assert.Equal(20000m, dashboard.PreviousPeriodComparison.PreviousTotalRevenue);
            Assert.Equal(105.00m, dashboard.PreviousPeriodComparison.RevenueChangePercentage);
        }

        [Fact]
        public async Task Dashboard_EmptyDatasetAndZeroRevenue_HandledSafely()
        {
            using var fixture = new LogisticsReportTestFixture(seedStandardData: false);
            fixture.MasterContext.Organizations.Add(new Models.Organization { Id = 1, OrganizationCode = "O1", OrganizationName = "O1", DatabaseName = "d", DbHost = "l", DbPort = 3306 });
            fixture.MasterContext.OrganizationModulePermissions.Add(new Models.Master.OrganizationModulePermission { OrganizationCode = "O1", ModuleKey = "LOGISTICS", IsEnabled = true });
            fixture.MasterContext.SaveChanges();
            fixture.AppContext.Admins.Add(new Models.Admin { Id = 1, FullName = "A", Email = "a@t.com", Password = "x", OrganizationId = 1 });
            fixture.AppContext.SaveChanges();

            var superAdmin = fixture.CreateSuperAdminPrincipal();
            var dashboard = await fixture.ReportService.GetDashboardAsync(superAdmin, new LogisticsReportFilterDto
            {
                FromDate = new DateTime(2026, 3, 1),
                ToDate = new DateTime(2026, 3, 31)
            });

            Assert.Equal(0, dashboard.TotalShipments);
            Assert.Equal(0m, dashboard.OnTimeDeliveryPercentage);
            Assert.Equal(0m, dashboard.TotalRevenue);
            Assert.Equal(0m, dashboard.TotalExpenses);
            Assert.Equal(0m, dashboard.GrossProfit);
            Assert.Equal(0m, dashboard.OutstandingPayments);
            Assert.NotNull(dashboard.PreviousPeriodComparison);
            Assert.False(dashboard.PreviousPeriodComparison!.HasReliableHistoricalData);
        }

        [Fact]
        public async Task Analytics_AllEightEndpoints_ReturnExpectedMetrics()
        {
            using var fixture = new LogisticsReportTestFixture();
            var admin = fixture.CreateAdminPrincipal(orgId: 1);
            var marchFilter = new LogisticsReportFilterDto { FromDate = new DateTime(2026, 3, 1), ToDate = new DateTime(2026, 3, 31) };

            var trends = await fixture.ReportService.GetShipmentTrendsAsync(admin, marchFilter);
            Assert.Single(trends);
            Assert.Equal("2026-03", trends[0].Period);
            Assert.Equal(5, trends[0].TotalShipments);

            var revExp = await fixture.ReportService.GetRevenueExpensesAsync(admin, marchFilter);
            Assert.Single(revExp);
            Assert.Equal(41000m, revExp[0].Revenue);
            Assert.Equal(19000m, revExp[0].Expenses);
            Assert.Equal(22000m, revExp[0].GrossProfit);

            var statuses = await fixture.ReportService.GetShipmentStatusDistributionAsync(admin, marchFilter);
            Assert.Equal(5, statuses.Sum(s => s.ShipmentCount));
            Assert.Equal(100m, statuses.Sum(s => s.Percentage));

            var vehicleUtil = await fixture.ReportService.GetVehicleUtilizationAsync(admin, marchFilter);
            Assert.Equal(2, vehicleUtil.Count);
            var veh1 = vehicleUtil.Single(v => v.VehicleId == 1);
            Assert.Equal(3, veh1.ActiveDays); // Mar 2, 3, 4
            Assert.Equal(28, veh1.IdleDays);  // 31 - 3
            Assert.Equal(Math.Round(3m / 31m * 100m, 2), veh1.UtilizationPercentage);

            var driverPerf = await fixture.ReportService.GetDriverPerformanceAsync(admin, marchFilter);
            Assert.Single(driverPerf);
            Assert.Equal(2, driverPerf[0].TotalTrips);
            Assert.Equal(1, driverPerf[0].CompletedTrips);
            Assert.Equal(1, driverPerf[0].DelayedTrips);
            Assert.Equal(50m, driverPerf[0].OnTimeDeliveryPercentage);

            var delivPerf = await fixture.ReportService.GetDeliveryPerformanceAsync(admin, marchFilter);
            Assert.Single(delivPerf);
            Assert.Equal(1, delivPerf[0].OnTimeDeliveries);
            Assert.Equal(1, delivPerf[0].DelayedDeliveries);
            Assert.Equal(2, delivPerf[0].TotalCompletedDeliveries);

            var custPerf = await fixture.ReportService.GetCustomerPerformanceAsync(admin, marchFilter);
            Assert.Equal(2, custPerf.Count);
            var acme = custPerf.Single(c => c.CustomerId == 1);
            Assert.Equal(23000m, acme.TotalRevenue);
            Assert.Equal(8000m, acme.OutstandingAmount);

            var transPerf = await fixture.ReportService.GetTransporterPerformanceAsync(admin, marchFilter);
            Assert.Single(transPerf);
            Assert.Equal(2800m, transPerf[0].TotalFreight);
            Assert.Equal(2000m, transPerf[0].TotalPaid);
            Assert.Equal(800m, transPerf[0].OutstandingAmount);
        }

        [Fact]
        public async Task DetailedReports_AllTwelveEndpoints_FilterSearchSortPaginateCorrectly()
        {
            using var fixture = new LogisticsReportTestFixture();
            var admin = fixture.CreateAdminPrincipal(orgId: 1);
            var marchFilter = new LogisticsReportFilterDto
            {
                FromDate = new DateTime(2026, 3, 1),
                ToDate = new DateTime(2026, 3, 31),
                PageNumber = 1,
                PageSize = 10
            };

            var shipments = await fixture.ReportService.GetShipmentsReportAsync(admin, marchFilter);
            Assert.Equal(5, shipments.Pagination.TotalRecords);

            var tripExpenses = await fixture.ReportService.GetTripExpensesReportAsync(admin, marchFilter);
            Assert.Equal(2, tripExpenses.Pagination.TotalRecords);
            var trip1 = tripExpenses.Data.Single(t => t.TripId == 1);
            Assert.Equal(9000m, trip1.FuelExpense); // Deduplicated!
            Assert.Equal(1200m, trip1.TollExpense);
            Assert.Equal(500m, trip1.FoodExpense);
            Assert.Equal(10700m, trip1.TotalExpense);

            var drivers = await fixture.ReportService.GetDriversReportAsync(admin, marchFilter);
            Assert.Single(drivers.Data);

            var vehicles = await fixture.ReportService.GetVehiclesReportAsync(admin, marchFilter);
            Assert.Equal(2, vehicles.Pagination.TotalRecords);

            var customers = await fixture.ReportService.GetCustomersReportAsync(admin, marchFilter);
            Assert.Equal(2, customers.Pagination.TotalRecords);

            var transporters = await fixture.ReportService.GetTransportersReportAsync(admin, marchFilter);
            Assert.Single(transporters.Data);

            var profitability = await fixture.ReportService.GetProfitabilityReportAsync(admin, marchFilter);
            Assert.Single(profitability.Data);
            Assert.Equal(41000m, profitability.Data[0].TotalRevenue);
            Assert.Equal(13500m, profitability.Data[0].FuelExpenses); // 9000 + 4500 standalone
            Assert.Equal(1200m, profitability.Data[0].TollExpenses);
            Assert.Equal(1000m, profitability.Data[0].DriverExpenses);
            Assert.Equal(3300m, profitability.Data[0].OtherExpenses); // Food 500 + Settlement 2800
            Assert.Equal(19000m, profitability.Data[0].TotalExpenses);
            Assert.Equal(22000m, profitability.Data[0].GrossProfit);

            var pending = await fixture.ReportService.GetPendingDeliveriesReportAsync(admin, marchFilter);
            Assert.Equal(2, pending.Pagination.TotalRecords); // SHP-1003 IN_TRANSIT, SHP-1004 PENDING

            var payments = await fixture.ReportService.GetPaymentsReportAsync(admin, marchFilter);
            Assert.Equal(2, payments.Pagination.TotalRecords); // DRAFT/CANCELLED/VOID excluded

            var fuel = await fixture.ReportService.GetFuelConsumptionReportAsync(admin, marchFilter);
            Assert.Equal(2, fuel.Pagination.TotalRecords);
            var fuel1 = fuel.Data.Single(f => f.TripId == 1);
            Assert.Equal(5.00m, fuel1.FuelEfficiency); // 500km / 100L

            var branches = await fixture.ReportService.GetBranchPerformanceReportAsync(admin, marchFilter);
            Assert.Equal(2, branches.Pagination.TotalRecords);
            var mumBranch = branches.Data.Single(b => b.BranchId == 1);
            Assert.Equal(23000m, mumBranch.Revenue);

            var delays = await fixture.ReportService.GetDeliveryDelaysReportAsync(admin, marchFilter);
            Assert.True(delays.Pagination.TotalRecords >= 1);
            Assert.Contains(delays.Data, d => d.ShipmentNumber == "SHP-1002" && d.DelayDuration == 6.00m);
        }

        [Fact]
        public async Task Filters_PaginationAndValidation_EnforceConstraintsAndRejectInvalidSortBy()
        {
            using var fixture = new LogisticsReportTestFixture();
            var admin = fixture.CreateAdminPrincipal(orgId: 1);

            await Assert.ThrowsAsync<ArgumentException>(() =>
                fixture.ReportService.GetShipmentsReportAsync(admin, new LogisticsReportFilterDto
                {
                    FromDate = new DateTime(2026, 3, 20),
                    ToDate = new DateTime(2026, 3, 1)
                }));

            await Assert.ThrowsAsync<ArgumentException>(() =>
                fixture.ReportService.GetShipmentsReportAsync(admin, new LogisticsReportFilterDto
                {
                    PageSize = 500
                }));

            await Assert.ThrowsAsync<ArgumentException>(() =>
                fixture.ReportService.GetShipmentsReportAsync(admin, new LogisticsReportFilterDto
                {
                    SortBy = "1; DROP TABLE logistics_shipments--"
                }));

            // Pagination page 1 vs page 2
            var page1 = await fixture.ReportService.GetShipmentsReportAsync(admin, new LogisticsReportFilterDto
            {
                FromDate = new DateTime(2026, 3, 1),
                ToDate = new DateTime(2026, 3, 31),
                PageNumber = 1,
                PageSize = 2,
                SortBy = "bookingDate",
                SortDirection = "asc"
            });

            var page2 = await fixture.ReportService.GetShipmentsReportAsync(admin, new LogisticsReportFilterDto
            {
                FromDate = new DateTime(2026, 3, 1),
                ToDate = new DateTime(2026, 3, 31),
                PageNumber = 2,
                PageSize = 2,
                SortBy = "bookingDate",
                SortDirection = "asc"
            });

            Assert.Equal(5, page1.Pagination.TotalRecords);
            Assert.Equal(3, page1.Pagination.TotalPages);
            Assert.Equal(2, page1.Data.Count);
            Assert.Equal(2, page2.Data.Count);
            Assert.NotEqual(page1.Data[0].ShipmentId, page2.Data[0].ShipmentId);

            // Search filter
            var searched = await fixture.ReportService.GetShipmentsReportAsync(admin, new LogisticsReportFilterDto
            {
                Search = "SHP-1002"
            });
            Assert.Single(searched.Data);
            Assert.Equal("SHP-1002", searched.Data[0].ShipmentNumber);
        }

        [Fact]
        public async Task VehicleUtilization_NullDenominatorHandledSafelyAndZeroFuelEfficiencyIsNull()
        {
            using var fixture = new LogisticsReportTestFixture(seedStandardData: false);
            fixture.MasterContext.Organizations.Add(new Models.Organization { Id = 1, OrganizationCode = "O1", OrganizationName = "O1", DatabaseName = "d", DbHost = "l", DbPort = 3306 });
            fixture.MasterContext.OrganizationModulePermissions.Add(new Models.Master.OrganizationModulePermission { OrganizationCode = "O1", ModuleKey = "LOGISTICS", IsEnabled = true });
            fixture.MasterContext.SaveChanges();
            fixture.AppContext.Admins.Add(new Models.Admin { Id = 1, FullName = "A", Email = "a@t.com", Password = "x", OrganizationId = 1 });
            fixture.AppContext.LogisticsVehicles.Add(new Vehicle { Id = 1, OrganizationId = 1, VehicleCode = "V1", RegistrationNumber = "MH01ZZ0001" });
            fixture.AppContext.LogisticsFuelLogs.Add(new FuelLog { Id = 1, OrganizationId = 1, VehicleId = 1, FuelDate = DateTime.UtcNow, QuantityLiters = 0m, TotalCost = 500m, DistanceCoveredKm = 0m });
            fixture.AppContext.SaveChanges();

            var superAdmin = fixture.CreateSuperAdminPrincipal();
            var util = await fixture.ReportService.GetVehicleUtilizationAsync(superAdmin, new LogisticsReportFilterDto());
            Assert.Single(util);
            Assert.Null(util[0].UtilizationPercentage);

            var fuel = await fixture.ReportService.GetFuelConsumptionReportAsync(superAdmin, new LogisticsReportFilterDto());
            Assert.Single(fuel.Data);
            Assert.Null(fuel.Data[0].FuelEfficiency);

            // Zero revenue with expenses > 0 => negative GrossProfit, ProfitMarginPercentage == 0
            var prof = await fixture.ReportService.GetProfitabilityReportAsync(superAdmin, new LogisticsReportFilterDto());
            Assert.Single(prof.Data);
            Assert.Equal(0m, prof.Data[0].TotalRevenue);
            Assert.Equal(500m, prof.Data[0].TotalExpenses);
            Assert.Equal(-500m, prof.Data[0].GrossProfit);
            Assert.Equal(0m, prof.Data[0].ProfitMarginPercentage);
        }

        [Fact]
        public async Task FinancialEdgeCases_DebitNotesMissingAllocationsAndFilterMasterData_HandledAccurately()
        {
            using var fixture = new LogisticsReportTestFixture();
            var admin = fixture.CreateAdminPrincipal(orgId: 1);

            // Add an approved DEBIT_NOTE (+1500) to INV-1002 (no payment allocations)
            fixture.AppContext.LogisticsInvoiceAdjustments.Add(new LogisticsInvoiceAdjustment
            {
                Id = 3,
                OrganizationId = 1,
                AdjustmentNumber = "DN-1",
                InvoiceId = 2,
                AdjustmentType = "DEBIT_NOTE",
                AdjustmentDate = new DateTime(2026, 3, 13),
                Amount = 1500m,
                ApprovalStatus = "APPROVED",
                Reason = "Detention charges"
            });
            fixture.AppContext.SaveChanges();

            var payments = await fixture.ReportService.GetPaymentsReportAsync(admin, new LogisticsReportFilterDto
            {
                FromDate = new DateTime(2026, 3, 1),
                ToDate = new DateTime(2026, 3, 31)
            });

            var inv2 = payments.Data.Single(p => p.InvoiceNumber == "INV-1002");
            Assert.Equal(19500m, inv2.InvoiceAmount); // 18000 + 1500 debit note
            Assert.Equal(0m, inv2.PaidAmount);
            Assert.Equal(19500m, inv2.OutstandingAmount);

            var master = await fixture.ReportService.GetFilterMasterDataAsync(admin);
            Assert.Equal(2, master.Branches.Count);
            Assert.Equal(2, master.Locations.Count);
            Assert.Single(master.Transporters);
            Assert.Equal(2, master.Vehicles.Count);
            Assert.Single(master.Drivers);
            Assert.Equal(2, master.Customers.Count);
            Assert.True(master.HasFinancialAccess);
        }
    }
}
