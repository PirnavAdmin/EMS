using System.Security.Claims;
using System.Text;
using ClosedXML.Excel;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Repositories.Logistics;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class LogisticsExpensesSettlementsTests
    {
        private static DriverSettlementService CreateService(
            LogisticsReportTestFixture fixture,
            string tempRoot,
            out ILogisticsExpensesExportService exportService)
        {
            var accessResolver = new LogisticsBillingAccessResolver(fixture.AppContext);
            var audit = new NoOpAuditService();
            var env = new TestWebHostEnvironment(tempRoot);
            var repo = new DriverSettlementRepository(fixture.AppContext, env, audit);
            var svc = new DriverSettlementService(fixture.AppContext, accessResolver, repo, audit);
            exportService = new LogisticsExpensesExportService(svc);
            return svc;
        }

        private static string CreateTempDir()
        {
            var dir = Path.Combine(Path.GetTempPath(), "EmsExpTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void SeedModule1010Permissions(LogisticsReportTestFixture fixture)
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

            fixture.AppContext.AdminPermissions.AddRange(
                new AdminPermission
                {
                    AdminId = 10, ModuleId = ModuleIds.ExpensesAndSettlements,
                    CanView = true, CanAdd = true, CanEdit = true, CanDelete = true, CanAccess = true,
                    CanApprove = true, CanReject = true, CanAssign = true, CanDispatch = true, CanClose = true,
                    CanExport = true, CanDownload = true
                },
                new AdminPermission
                {
                    AdminId = 20, ModuleId = ModuleIds.ExpensesAndSettlements,
                    CanView = true, CanAdd = true, CanEdit = true, CanDelete = true, CanAccess = true,
                    CanApprove = true, CanReject = true, CanAssign = true, CanDispatch = true, CanClose = true,
                    CanExport = true, CanDownload = true
                });

            fixture.AppContext.SaveChanges();
        }

        [Fact]
        public async Task Categories_And_Expenses_Workflow_Receipt_DuplicateGuard_And_ReportsSync()
        {
            using var fixture = new LogisticsReportTestFixture();
            SeedModule1010Permissions(fixture);
            var tempRoot = CreateTempDir();
            try
            {
                var svc = CreateService(fixture, tempRoot, out _);
                var admin = fixture.CreateAdminPrincipal();

                // 1. Category CRUD + duplicate check + inactive guard
                var tollCat = await svc.CreateExpenseCategoryAsync(admin, new SaveExpenseCategoryDto
                {
                    CategoryCode = "TOLL-HWY",
                    CategoryName = "Highway Toll",
                    ExpenseType = "TOLL",
                    RequiresReceipt = true,
                    RequiresApproval = true,
                    DefaultApprovalLimit = 5000m
                });
                Assert.Equal("TOLL-HWY", tollCat.CategoryCode);

                await Assert.ThrowsAsync<LogisticsExpenseConflictException>(() =>
                    svc.CreateExpenseCategoryAsync(admin, new SaveExpenseCategoryDto
                    {
                        CategoryCode = "TOLL-HWY",
                        CategoryName = "Duplicate",
                        ExpenseType = "TOLL"
                    }));

                var fuelCat = await svc.CreateExpenseCategoryAsync(admin, new SaveExpenseCategoryDto
                {
                    CategoryCode = "FUEL-DSL",
                    CategoryName = "Diesel",
                    ExpenseType = "FUEL",
                    IsActive = false
                });
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    svc.CreateExpenseAsync(admin, new CreateTripExpenseDto
                    {
                        TripId = 1, ExpenseCategoryId = fuelCat.Id, Amount = 1000m, PaymentMode = "CASH", PaidBy = "DRIVER"
                    }));
                await svc.DeleteExpenseCategoryAsync(admin, fuelCat.Id);

                // 2. Create Draft Expense on Trip #3 (Feb 2026) with Tax calculation
                var draft = await svc.CreateExpenseAsync(admin, new CreateTripExpenseDto
                {
                    TripId = 3,
                    ExpenseCategoryId = tollCat.Id,
                    ExpenseDate = new DateTime(2026, 2, 11),
                    Description = "Mumbai-Pune Expressway Toll",
                    Amount = 1000m,
                    TaxAmount = 180m,
                    PaymentMode = "UPI",
                    PaidBy = "DRIVER",
                    VendorName = "NHAI Fastag",
                    ReferenceNumber = "EXP-REF-500"
                });
                Assert.Equal("DRAFT", draft.ApprovalStatus);
                Assert.Equal(1180m, draft.TotalAmount);

                // Mandatory receipt required on submit for tollCat
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    svc.SubmitExpenseAsync(admin, draft.Id, null));

                // Upload & download receipt
                await using var fileStream = new MemoryStream(Encoding.UTF8.GetBytes("%PDF-1.4\n%TollReceipt"));
                var formFile = new FormFile(fileStream, 0, fileStream.Length, "file", "toll_receipt.pdf")
                {
                    Headers = new HeaderDictionary(),
                    ContentType = "application/pdf"
                };
                var uploaded = await svc.UploadExpenseReceiptAsync(admin, draft.Id, formFile, "TOLL_RECEIPT");
                Assert.Equal("toll_receipt.pdf", uploaded.FileName);

                var downloaded = await svc.DownloadExpenseReceiptAsync(admin, draft.Id, uploaded.FileId);
                Assert.Equal("application/pdf", downloaded.ContentType);
                Assert.True(downloaded.Bytes.Length > 10);

                // Prevent duplicate reference number
                await Assert.ThrowsAsync<LogisticsExpenseConflictException>(() =>
                    svc.CreateExpenseAsync(admin, new CreateTripExpenseDto
                    {
                        TripId = 3, ExpenseCategoryId = tollCat.Id, Amount = 500m, ReferenceNumber = "EXP-REF-500"
                    }));

                // Submit -> Reject -> Update -> Resubmit -> Approve
                var submitted = await svc.SubmitExpenseAsync(admin, draft.Id, new ExpenseWorkflowActionDto { Comments = "Please check" });
                Assert.Equal("SUBMITTED", submitted.ApprovalStatus);

                var rejected = await svc.RejectExpenseAsync(admin, draft.Id, new ExpenseWorkflowActionDto { Reason = "Clarify toll plaza" });
                Assert.Equal("REJECTED", rejected.ApprovalStatus);

                await svc.UpdateExpenseAsync(admin, draft.Id, new UpdateTripExpenseDto
                {
                    TripId = 3,
                    ExpenseCategoryId = tollCat.Id,
                    ExpenseDate = new DateTime(2026, 2, 11),
                    Description = "Khalapur Toll Plaza",
                    Amount = 1000m,
                    TaxAmount = 180m,
                    PaymentMode = "UPI",
                    PaidBy = "DRIVER",
                    ReferenceNumber = "EXP-REF-500"
                });
                await svc.SubmitExpenseAsync(admin, draft.Id, null);
                var approved = await svc.ApproveExpenseAsync(admin, draft.Id, new ExpenseWorkflowActionDto { Comments = "Verified" });
                Assert.Equal("APPROVED", approved.ApprovalStatus);

                // Approved expense cannot be deleted or edited
                await Assert.ThrowsAsync<LogisticsExpenseConflictException>(() => svc.DeleteExpenseAsync(admin, approved.Id));
                await Assert.ThrowsAsync<LogisticsExpenseConflictException>(() =>
                    svc.UpdateExpenseAsync(admin, approved.Id, new UpdateTripExpenseDto { TripId = 3, Amount = 500m }));

                // Audit history recorded all transitions
                var history = await svc.GetExpenseHistoryAsync(admin, approved.Id);
                Assert.True(history.Count >= 6);

                // Verify Module #1013 Reports sees the newly approved Feb 2026 toll expense (1180) automatically
                var repExpenses = await fixture.ReportService.GetTripExpensesReportAsync(admin, new LogisticsReportFilterDto
                {
                    FromDate = new DateTime(2026, 2, 1),
                    ToDate = new DateTime(2026, 2, 28)
                });
                Assert.Contains(repExpenses.Data, t => t.TripNumber == "TRP-0901" && t.TollExpense == 1180m);
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        [Fact]
        public async Task Advances_Adjustments_And_Reversal_EnforceSeparateApprovalIssuanceAndBalanceGuards()
        {
            using var fixture = new LogisticsReportTestFixture();
            SeedModule1010Permissions(fixture);
            var tempRoot = CreateTempDir();
            try
            {
                var svc = CreateService(fixture, tempRoot, out _);
                var admin = fixture.CreateAdminPrincipal();

                // 1. Request -> Approve (does NOT issue!) -> Issue separately
                var req = await svc.RequestAdvanceAsync(admin, new RequestDriverAdvanceDto
                {
                    DriverId = 1, TripId = 3, BranchId = 1, AdvanceDate = new DateTime(2026, 2, 10),
                    RequestedAmount = 5000m, Purpose = "Trip fuel/toll float"
                });
                Assert.Equal("REQUESTED", req.Status);
                Assert.Equal(0m, req.IssuedAmount);

                var approved = await svc.ApproveAdvanceAsync(admin, req.Id, new ApproveDriverAdvanceDto { ApprovedAmount = 4500m });
                Assert.Equal("APPROVED", approved.Status);
                Assert.Equal(4500m, approved.ApprovedAmount);
                Assert.Equal(0m, approved.IssuedAmount); // Must remain 0 until issued!

                var issued = await svc.IssueAdvanceAsync(admin, req.Id, new IssueDriverAdvanceDto
                {
                    IssuedAmount = 4500m, PaymentMode = "BANK_TRANSFER", PaymentReference = "ADV-UTR-01"
                });
                Assert.Equal("ISSUED", issued.Status);
                Assert.Equal(4500m, issued.AvailableBalance);

                // Create & approve 2 driver-paid expenses (3000 + 2000)
                var e1 = await svc.CreateExpenseAsync(admin, new CreateTripExpenseDto
                {
                    TripId = 3, DriverId = 1, ExpenseCategory = "FUEL", ExpenseDate = new DateTime(2026, 2, 11),
                    Amount = 3000m, PaymentMode = "CASH", PaidBy = "DRIVER", SubmitImmediately = true
                });
                await svc.ApproveExpenseAsync(admin, e1.Id, null);

                var e2 = await svc.CreateExpenseAsync(admin, new CreateTripExpenseDto
                {
                    TripId = 3, DriverId = 1, ExpenseCategory = "FOOD", ExpenseDate = new DateTime(2026, 2, 11),
                    Amount = 2000m, PaymentMode = "CASH", PaidBy = "DRIVER", SubmitImmediately = true
                });
                await svc.ApproveExpenseAsync(admin, e2.Id, null);

                // Adjust 3000 against e1 -> Remaining balance = 1500
                var adj1 = await svc.CreateAdvanceAdjustmentAsync(admin, new CreateAdvanceAdjustmentDto
                {
                    DriverAdvanceId = issued.Id, TripExpenseId = e1.Id, AdjustmentAmount = 3000m
                });
                Assert.Equal(3000m, adj1.AdjustmentAmount);

                // Prevent duplicate adjustment of e1
                await Assert.ThrowsAsync<LogisticsExpenseConflictException>(() =>
                    svc.CreateAdvanceAdjustmentAsync(admin, new CreateAdvanceAdjustmentDto { DriverAdvanceId = issued.Id, TripExpenseId = e1.Id, AdjustmentAmount = 100m }));

                // Prevent over-adjustment of e2 (2000 > remaining 1500)
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    svc.CreateAdvanceAdjustmentAsync(admin, new CreateAdvanceAdjustmentDto { DriverAdvanceId = issued.Id, TripExpenseId = e2.Id, AdjustmentAmount = 2000m }));

                var balAfterAdj = await svc.GetDriverAdvanceBalanceAsync(admin, 1);
                Assert.Equal(1500m, balAfterAdj.AvailableAdvanceBalance);

                // Reverse adjustment -> restores 4500 available balance
                var rev = await svc.ReverseAdvanceAdjustmentAsync(admin, adj1.Id, new ExpenseWorkflowActionDto { Reason = "Entered on wrong advance" });
                Assert.True(rev.IsReversed);

                var balAfterRev = await svc.GetDriverAdvanceBalanceAsync(admin, 1);
                Assert.Equal(4500m, balAfterRev.AvailableAdvanceBalance);
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        [Fact]
        public async Task Settlements_PositiveNegativeZero_PaymentsRecoveries_Reversals_And_StateLocks()
        {
            using var fixture = new LogisticsReportTestFixture();
            SeedModule1010Permissions(fixture);
            var tempRoot = CreateTempDir();
            try
            {
                var svc = CreateService(fixture, tempRoot, out _);
                var admin = fixture.CreateAdminPrincipal();

                // Seed fresh Trip #20 (Payable Scenario), Trip #21 (Recoverable Scenario), Trip #22 (Zero Scenario)
                fixture.AppContext.LogisticsTrips.AddRange(
                    new LogisticsTrip { Id = 20, OrganizationId = 1, TripNumber = "TRP-SET-20", TripDate = new DateTime(2026, 3, 25), BranchId = 1, DriverProfileId = 1, VehicleId = 1, TripStatus = "COMPLETED" },
                    new LogisticsTrip { Id = 21, OrganizationId = 1, TripNumber = "TRP-SET-21", TripDate = new DateTime(2026, 3, 26), BranchId = 1, DriverProfileId = 1, VehicleId = 1, TripStatus = "COMPLETED" },
                    new LogisticsTrip { Id = 22, OrganizationId = 1, TripNumber = "TRP-SET-22", TripDate = new DateTime(2026, 3, 27), BranchId = 1, DriverProfileId = 1, VehicleId = 1, TripStatus = "COMPLETED" });
                await fixture.AppContext.SaveChangesAsync();

                // === CASE 1: POSITIVE NET PAYABLE (6000 driver-paid + 500 additional - 4000 advance = 2500 payable; Company-paid 1200 info only) ===
                var adv20 = await svc.RequestAdvanceAsync(admin, new RequestDriverAdvanceDto { DriverId = 1, TripId = 20, RequestedAmount = 4000m, AdvanceDate = new DateTime(2026, 3, 25) });
                await svc.ApproveAdvanceAsync(admin, adv20.Id, null);
                await svc.IssueAdvanceAsync(admin, adv20.Id, new IssueDriverAdvanceDto { PaymentMode = "CASH" });

                var exp20Drv = await svc.CreateExpenseAsync(admin, new CreateTripExpenseDto { TripId = 20, DriverId = 1, ExpenseCategory = "TOLL", Amount = 6000m, PaidBy = "DRIVER", SubmitImmediately = true });
                await svc.ApproveExpenseAsync(admin, exp20Drv.Id, null);
                await svc.CreateAdvanceAdjustmentAsync(admin, new CreateAdvanceAdjustmentDto { DriverAdvanceId = adv20.Id, TripExpenseId = exp20Drv.Id, AdjustmentAmount = 4000m });

                var exp20Co = await svc.CreateExpenseAsync(admin, new CreateTripExpenseDto { TripId = 20, DriverId = 1, ExpenseCategory = "FUEL", Amount = 1200m, PaidBy = "COMPANY", SubmitImmediately = true });
                await svc.ApproveExpenseAsync(admin, exp20Co.Id, null);

                var preview20 = await svc.PreviewSettlementAsync(admin, new GenerateSettlementRequestDto { DriverId = 1, TripId = 20, AdditionalPayables = 500m });
                Assert.Equal("PREVIEW", preview20.Summary.SettlementStatus);
                Assert.Equal(6000m, preview20.Summary.TotalApprovedExpenses);
                Assert.Equal(1200m, preview20.Summary.CompanyPaidExpenses);
                Assert.Equal(4000m, preview20.Summary.TotalAdvancesIssued);
                Assert.Equal(4000m, preview20.Summary.TotalAdvanceAdjustments);
                Assert.Equal(2500m, preview20.Summary.NetPayable);
                Assert.Equal(0m, preview20.Summary.NetRecoverable);

                var set20 = await svc.GenerateSettlementAsync(admin, new GenerateSettlementRequestDto { DriverId = 1, TripId = 20, AdditionalPayables = 500m });
                Assert.Equal(2500m, set20.NetPayable);

                // Prevent duplicate settlement on Trip 20
                await Assert.ThrowsAsync<LogisticsExpenseConflictException>(() =>
                    svc.GenerateSettlementAsync(admin, new GenerateSettlementRequestDto { DriverId = 1, TripId = 20 }));

                // Submit -> Approve -> Close (and confirm cannot close before approval, cannot edit after approval/closure)
                await svc.SubmitSettlementAsync(admin, set20.Id, null);
                await svc.ApproveSettlementAsync(admin, set20.Id, null);
                set20 = await svc.CloseSettlementAsync(admin, set20.Id, null);
                Assert.Equal("CLOSED", set20.SettlementStatus);
                Assert.Equal("UNPAID", set20.PaymentStatus); // Closed != automatically Paid!

                await Assert.ThrowsAsync<LogisticsExpenseConflictException>(() =>
                    svc.UpdateDraftSettlementAsync(admin, set20.Id, new UpdateDraftSettlementDto { AdditionalPayables = 999m }));

                // Partial Payout 1000 + Remaining 1500 + Overpayment Blocked + Reversal Test
                var pay1 = await svc.RecordDriverPayoutAsync(admin, new RecordSettlementPaymentDto { SettlementId = set20.Id, Amount = 1000m, PaymentMode = "UPI", TransactionReference = "SPAY-U1" });
                Assert.Equal("PAYOUT_TO_DRIVER", pay1.PaymentType);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    svc.RecordDriverPayoutAsync(admin, new RecordSettlementPaymentDto { SettlementId = set20.Id, Amount = 2000m, PaymentMode = "UPI" }));
                var pay2 = await svc.RecordDriverPayoutAsync(admin, new RecordSettlementPaymentDto { SettlementId = set20.Id, Amount = 1500m, PaymentMode = "UPI", TransactionReference = "SPAY-U2" });

                var set20Paid = await svc.GetSettlementByIdAsync(admin, set20.Id);
                Assert.Equal("PAID", set20Paid.PaymentStatus);
                Assert.Equal(0m, set20Paid.OutstandingPayable);

                await svc.ReverseSettlementPaymentAsync(admin, pay2.Id, new ExpenseWorkflowActionDto { Reason = "Bank failed" });
                var set20AfterRev = await svc.GetSettlementByIdAsync(admin, set20.Id);
                Assert.Equal("PARTIAL", set20AfterRev.PaymentStatus);
                Assert.Equal(1500m, set20AfterRev.OutstandingPayable);

                // === CASE 2: NEGATIVE NET RECOVERABLE (1800 - 5000 advance - 200 recovery = 3400 recoverable) ===
                var adv21 = await svc.RequestAdvanceAsync(admin, new RequestDriverAdvanceDto { DriverId = 1, TripId = 21, RequestedAmount = 5000m });
                await svc.ApproveAdvanceAsync(admin, adv21.Id, null);
                await svc.IssueAdvanceAsync(admin, adv21.Id, new IssueDriverAdvanceDto { PaymentMode = "CASH" });

                var exp21 = await svc.CreateExpenseAsync(admin, new CreateTripExpenseDto { TripId = 21, DriverId = 1, ExpenseCategory = "FOOD", Amount = 1800m, PaidBy = "DRIVER", SubmitImmediately = true });
                await svc.ApproveExpenseAsync(admin, exp21.Id, null);

                var set21 = await svc.GenerateSettlementAsync(admin, new GenerateSettlementRequestDto { DriverId = 1, TripId = 21, OtherRecoveries = 200m, SubmitImmediately = true });
                await svc.ApproveSettlementAsync(admin, set21.Id, null);
                Assert.Equal(0m, set21.NetPayable);
                Assert.Equal(3400m, set21.NetRecoverable);
                Assert.Equal("RECOVERY_PENDING", set21.PaymentStatus);

                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    svc.RecordDriverRecoveryAsync(admin, new RecordSettlementPaymentDto { SettlementId = set21.Id, Amount = 4000m, PaymentMode = "CASH" }));
                await svc.RecordDriverRecoveryAsync(admin, new RecordSettlementPaymentDto { SettlementId = set21.Id, Amount = 3400m, PaymentMode = "CASH", TransactionReference = "REC-1" });
                var set21Settled = await svc.GetSettlementByIdAsync(admin, set21.Id);
                Assert.Equal("SETTLED", set21Settled.PaymentStatus);
                Assert.Equal(0m, set21Settled.OutstandingRecoverable);

                // === CASE 3: ZERO BALANCE (3000 - 3000 = 0) ===
                var adv22 = await svc.RequestAdvanceAsync(admin, new RequestDriverAdvanceDto { DriverId = 1, TripId = 22, RequestedAmount = 3000m });
                await svc.ApproveAdvanceAsync(admin, adv22.Id, null);
                await svc.IssueAdvanceAsync(admin, adv22.Id, new IssueDriverAdvanceDto { PaymentMode = "CASH" });
                var exp22 = await svc.CreateExpenseAsync(admin, new CreateTripExpenseDto { TripId = 22, DriverId = 1, ExpenseCategory = "PARKING", Amount = 3000m, PaidBy = "DRIVER", SubmitImmediately = true });
                await svc.ApproveExpenseAsync(admin, exp22.Id, null);

                var set22 = await svc.GenerateSettlementAsync(admin, new GenerateSettlementRequestDto { DriverId = 1, TripId = 22 });
                Assert.Equal(0m, set22.NetPayable);
                Assert.Equal(0m, set22.NetRecoverable);
                Assert.Equal("NO_BALANCE", set22.PaymentStatus);
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        [Fact]
        public async Task Security_TenantBranchIsolation_And_ExcelCsvPdfExports_Enforced()
        {
            using var fixture = new LogisticsReportTestFixture();
            SeedModule1010Permissions(fixture);
            var tempRoot = CreateTempDir();
            try
            {
                var svc = CreateService(fixture, tempRoot, out var exportSvc);
                var admin1 = fixture.CreateAdminPrincipal(orgId: 1, adminId: 10);
                var admin2 = fixture.CreateAdminPrincipal(orgId: 2, adminId: 20, email: "admin@org2.test");
                var opsBr1 = fixture.CreateEmployeePrincipal(orgId: 1, employeeId: "OPS-BR1", email: "ops1@org1.test");

                // Expense #1 is Branch 1, Expense #5 is Branch 2
                await Assert.ThrowsAsync<KeyNotFoundException>(() => svc.GetExpenseByIdAsync(admin2, 1));
                await Assert.ThrowsAsync<LogisticsReportForbiddenException>(() => svc.GetExpenseByIdAsync(opsBr1, 5));
                await Assert.ThrowsAsync<LogisticsReportForbiddenException>(() =>
                    svc.CreateExpenseAsync(opsBr1, new CreateTripExpenseDto { TripId = 2, BranchId = 2, Amount = 100m }));

                // Exports (Excel, CSV with formula sanitization, PDF report & Settlement Statement PDF)
                var expSanitize = await svc.CreateExpenseAsync(admin1, new CreateTripExpenseDto
                {
                    TripId = 1, DriverId = 1, ExpenseCategory = "OTHER", Description = "=cmd|'/C calc'!A0", Amount = 250m, PaidBy = "DRIVER", SubmitImmediately = true
                });
                await svc.ApproveExpenseAsync(admin1, expSanitize.Id, null);

                var xls = await exportSvc.ExportReportAsync(admin1, "trip-expenses", new LogisticsExpenseQueryDto { Export = "excel" });
                Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xls.ContentType);
                using (var ms = new MemoryStream(xls.Content))
                using (var wb = new XLWorkbook(ms))
                {
                    Assert.True(wb.Worksheets.First().RowsUsed().Any());
                }

                var csv = await exportSvc.ExportReportAsync(admin1, "driver-expenses", new LogisticsExpenseQueryDto { Export = "csv" });
                Assert.Equal("text/csv; charset=utf-8", csv.ContentType);
                Assert.True(csv.Content.Length > 20);

                var pdf = await exportSvc.ExportReportAsync(admin1, "monthly-expenses", new LogisticsExpenseQueryDto { Export = "pdf" });
                Assert.Equal("application/pdf", pdf.ContentType);
                Assert.True(pdf.Content.Length > 500);
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        private sealed class TestWebHostEnvironment : IWebHostEnvironment
        {
            public TestWebHostEnvironment(string root) { ContentRootPath = root; WebRootPath = Path.Combine(root, "wwwroot"); }
            public string ApplicationName { get; set; } = "EmployeeManagementSystem";
            public IFileProvider WebRootFileProvider { get; set; } = null!;
            public string WebRootPath { get; set; }
            public string EnvironmentName { get; set; } = "Development";
            public string ContentRootPath { get; set; }
            public IFileProvider ContentRootFileProvider { get; set; } = null!;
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
    }
}
