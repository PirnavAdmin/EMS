using ClosedXML.Excel;
using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Controllers.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class LogisticsReportsSecurityAndExportTests
    {
        [Fact]
        public async Task Security_TenantIsolationAndBranchRestriction_EnforcedStrictly()
        {
            using var fixture = new LogisticsReportTestFixture();

            // Tenant 2 admin cannot see Tenant 1 shipments
            var adminOrg2 = fixture.CreateAdminPrincipal(orgId: 2, adminId: 20, email: "admin@org2.test");
            var org2Shipments = await fixture.ReportService.GetShipmentsReportAsync(adminOrg2, new LogisticsReportFilterDto());
            Assert.Single(org2Shipments.Data);
            Assert.Equal("SHP-ORG2", org2Shipments.Data[0].ShipmentNumber);

            // Employee restricted to Branch 1 (BR-MUM) sees only Branch 1 shipments
            var branch1User = fixture.CreateEmployeePrincipal(orgId: 1, employeeId: "OPS-BR1", email: "ops1@org1.test");
            var branch1Shipments = await fixture.ReportService.GetShipmentsReportAsync(branch1User, new LogisticsReportFilterDto());
            Assert.All(branch1Shipments.Data, s => Assert.NotEqual("SHP-1002", s.ShipmentNumber));

            // Requesting Branch 2 explicitly must throw LogisticsReportForbiddenException (403)
            await Assert.ThrowsAsync<LogisticsReportForbiddenException>(() =>
                fixture.ReportService.GetShipmentsReportAsync(branch1User, new LogisticsReportFilterDto { BranchId = 2 }));

            // Filter master data only returns Branch 1 for branch-restricted user
            var filters = await fixture.ReportService.GetFilterMasterDataAsync(branch1User);
            Assert.Single(filters.Branches);
            Assert.Equal(1, filters.Branches[0].Id);
            Assert.False(filters.HasFinancialAccess);
        }

        [Fact]
        public async Task Security_FinancialPermission_ProtectsFinancialReportsAndRedactsDashboard()
        {
            using var fixture = new LogisticsReportTestFixture();

            // OPS-BR1 has LogisticsReports.View ONLY (no FreightAndBilling or ExpensesAndSettlements)
            var opsUser = fixture.CreateEmployeePrincipal(orgId: 1, employeeId: "OPS-BR1", email: "ops1@org1.test");

            var dashboard = await fixture.ReportService.GetDashboardAsync(opsUser, new LogisticsReportFilterDto());
            Assert.False(dashboard.HasFinancialAccess);
            Assert.Null(dashboard.TotalRevenue);
            Assert.Null(dashboard.TotalExpenses);
            Assert.Null(dashboard.GrossProfit);
            Assert.Null(dashboard.OutstandingPayments);

            await Assert.ThrowsAsync<LogisticsReportForbiddenException>(() =>
                fixture.ReportService.GetProfitabilityReportAsync(opsUser, new LogisticsReportFilterDto()));

            await Assert.ThrowsAsync<LogisticsReportForbiddenException>(() =>
                fixture.ReportService.GetPaymentsReportAsync(opsUser, new LogisticsReportFilterDto()));

            await Assert.ThrowsAsync<LogisticsReportForbiddenException>(() =>
                fixture.ExportService.ExportExcelAsync(opsUser, "profitability", new LogisticsReportFilterDto()));

            // FIN-HQ has FreightAndBilling.View + LogisticsReports.View + Export
            var finUser = fixture.CreateEmployeePrincipal(orgId: 1, employeeId: "FIN-HQ", email: "fin@org1.test");
            var finProfit = await fixture.ReportService.GetProfitabilityReportAsync(finUser, new LogisticsReportFilterDto());
            Assert.NotEmpty(finProfit.Data);
        }

        [Fact]
        public async Task Security_PermissionFilter_BlocksUnauthenticatedAndUnauthorizedRolesAndExports()
        {
            using var fixture = new LogisticsReportTestFixture();

            // Unauthenticated -> 401 UnauthorizedResult
            var unauthCtx = CreateAuthorizationFilterContext(new System.Security.Claims.ClaimsPrincipal());
            var viewFilter = new PermissionFilter(fixture.PermissionService, ModuleIds.LogisticsReports, PermissionAction.View);
            await viewFilter.OnAuthorizationAsync(unauthCtx);
            Assert.IsType<UnauthorizedResult>(unauthCtx.Result);

            // HR-001 has no Logistics permission -> 403 ForbidResult
            var hrUser = fixture.CreateEmployeePrincipal(orgId: 1, employeeId: "HR-001", email: "hr@org1.test");
            var hrCtx = CreateAuthorizationFilterContext(hrUser);
            await viewFilter.OnAuthorizationAsync(hrCtx);
            Assert.IsType<ForbidResult>(hrCtx.Result);

            // OPS-BR1 has View=true, Export=false -> blocked on Export!
            var opsUser = fixture.CreateEmployeePrincipal(orgId: 1, employeeId: "OPS-BR1", email: "ops1@org1.test");
            var exportFilter = new PermissionFilter(fixture.PermissionService, ModuleIds.LogisticsReports, PermissionAction.Export);
            var opsExportCtx = CreateAuthorizationFilterContext(opsUser);
            await exportFilter.OnAuthorizationAsync(opsExportCtx);
            Assert.IsType<ForbidResult>(opsExportCtx.Result);

            // FIN-HQ has Export=true -> allowed!
            var finUser = fixture.CreateEmployeePrincipal(orgId: 1, employeeId: "FIN-HQ", email: "fin@org1.test");
            var finExportCtx = CreateAuthorizationFilterContext(finUser);
            await exportFilter.OnAuthorizationAsync(finExportCtx);
            Assert.Null(finExportCtx.Result);
        }

        [Fact]
        public async Task Export_ExcelAndPdf_ProduceValidFilesWithFormulaSanitizationAndEmptyHandling()
        {
            using var fixture = new LogisticsReportTestFixture();
            var admin = fixture.CreateAdminPrincipal(orgId: 1);

            var reportTypes = new[]
            {
                "shipments", "trip-expenses", "drivers", "vehicles", "customers",
                "transporters", "profitability", "pending-deliveries", "payments",
                "fuel-consumption", "branches", "delivery-delays"
            };

            foreach (var reportType in reportTypes)
            {
                var excel = await fixture.ExportService.ExportExcelAsync(admin, reportType, new LogisticsReportFilterDto());
                Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excel.ContentType);
                Assert.EndsWith(".xlsx", excel.FileName);
                Assert.True(excel.Content.Length > 0);

                var pdf = await fixture.ExportService.ExportPdfAsync(admin, reportType, new LogisticsReportFilterDto());
                Assert.Equal("application/pdf", pdf.ContentType);
                Assert.EndsWith(".pdf", pdf.FileName);
                Assert.True(pdf.Content.Length > 100);
                // Verify PDF magic header %PDF-
                Assert.Equal((byte)'%', pdf.Content[0]);
                Assert.Equal((byte)'P', pdf.Content[1]);
                Assert.Equal((byte)'D', pdf.Content[2]);
                Assert.Equal((byte)'F', pdf.Content[3]);
            }

            // Formula injection neutralization check on Excel customers export (Customer #2 starts with '=')
            var custExcel = await fixture.ExportService.ExportExcelAsync(admin, "customers", new LogisticsReportFilterDto());
            using var ms = new MemoryStream(custExcel.Content);
            using var wb = new XLWorkbook(ms);
            var ws = wb.Worksheet(1);
            var formulaCells = ws.RowsUsed()
                .SelectMany(r => r.CellsUsed())
                .Where(c => c.GetString().Contains("HYPERLINK"))
                .ToList();
            Assert.Single(formulaCells);
            Assert.False(formulaCells[0].HasFormula);
            Assert.Equal(XLDataType.Text, formulaCells[0].DataType);
            Assert.True(formulaCells[0].Style.IncludeQuotePrefix);

            // Filter preservation on Excel export (CustomerId = 1 must exclude Customer #2)
            var filteredExcel = await fixture.ExportService.ExportExcelAsync(admin, "customers", new LogisticsReportFilterDto { CustomerId = 1 });
            using var fms = new MemoryStream(filteredExcel.Content);
            using var fwb = new XLWorkbook(fms);
            var fws = fwb.Worksheet(1);
            var filteredText = string.Join(" ", fws.RowsUsed().SelectMany(r => r.CellsUsed()).Select(c => c.GetString()));
            Assert.Contains("Acme Logistics Ltd", filteredText);
            Assert.DoesNotContain("HYPERLINK", filteredText);

            // Empty filter result export succeeds gracefully
            var emptyFilter = new LogisticsReportFilterDto { FromDate = new DateTime(2020, 1, 1), ToDate = new DateTime(2020, 1, 2) };
            var emptyExcel = await fixture.ExportService.ExportExcelAsync(admin, "shipments", emptyFilter);
            Assert.True(emptyExcel.Content.Length > 0);
            var emptyPdf = await fixture.ExportService.ExportPdfAsync(admin, "shipments", emptyFilter);
            Assert.True(emptyPdf.Content.Length > 100);
        }

        [Fact]
        public async Task Export_LargeDatasetLimit_CapsPdfExportAtSafeMaximum()
        {
            using var fixture = new LogisticsReportTestFixture();
            var admin = fixture.CreateAdminPrincipal(orgId: 1);

            // Seed 2,510 shipments (> MaxPdfExportRows = 2,500) to verify bounded export safety
            var extraShipments = Enumerable.Range(100, 2510).Select(i => new Models.Logistics.LogisticsShipment
            {
                Id = i,
                OrganizationId = 1,
                ShipmentNumber = $"SHP-BULK-{i}",
                CustomerId = 1,
                BranchId = 1,
                OriginName = "Mumbai",
                DestinationName = "Delhi",
                BookingDate = new DateTime(2026, 3, 1),
                ShipmentStatus = "PENDING",
                DeliveryStatus = "PENDING",
                LastStatusUpdatedAt = new DateTime(2026, 3, 1)
            });
            fixture.AppContext.LogisticsShipments.AddRange(extraShipments);
            fixture.AppContext.SaveChanges();

            var pdf = await fixture.ExportService.ExportPdfAsync(admin, "shipments", new LogisticsReportFilterDto());
            Assert.Equal("application/pdf", pdf.ContentType);
            Assert.True(pdf.Content.Length > 1000);
        }

        [Fact]
        public async Task Controller_ReturnsExpectedHttpStatusCodesForValidAndErrorRequests()
        {
            using var fixture = new LogisticsReportTestFixture();
            var controller = new LogisticsReportsController(fixture.ReportService, NullLogger<LogisticsReportsController>.Instance)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = fixture.CreateAdminPrincipal(orgId: 1)
                    }
                }
            };

            var ok = await controller.GetDashboard(new LogisticsReportFilterDto(), CancellationToken.None);
            Assert.IsType<OkObjectResult>(ok);

            var bad = await controller.GetShipments(new LogisticsReportFilterDto { SortBy = "bad_col" }, CancellationToken.None);
            Assert.IsType<BadRequestObjectResult>(bad);

            var exportController = new LogisticsReportExportController(fixture.ExportService, NullLogger<LogisticsReportExportController>.Instance)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = fixture.CreateAdminPrincipal(orgId: 1)
                    }
                }
            };

            var fileResult = await exportController.ExportExcel("shipments", new LogisticsReportFilterDto(), CancellationToken.None);
            var fileContent = Assert.IsType<FileContentResult>(fileResult);
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileContent.ContentType);
        }

        private static AuthorizationFilterContext CreateAuthorizationFilterContext(System.Security.Claims.ClaimsPrincipal user)
        {
            var httpContext = new DefaultHttpContext { User = user };
            var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
            return new AuthorizationFilterContext(actionContext, new List<IFilterMetadata>());
        }
    }
}
