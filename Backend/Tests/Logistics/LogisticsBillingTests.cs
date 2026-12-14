using System.Security.Claims;
using ClosedXML.Excel;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Services;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class LogisticsBillingTests
    {
        private static LogisticsBillingService CreateService(LogisticsReportTestFixture fixture, out ILogisticsBillingExportService exportService)
        {
            var resolver = new LogisticsBillingAccessResolver(fixture.AppContext);
            var audit = new TestNoOpAuditService();
            var svc = new LogisticsBillingService(fixture.AppContext, resolver, audit);
            exportService = new LogisticsBillingExportService(svc);
            return svc;
        }

        private static void GrantFullBillingPermissions(LogisticsReportTestFixture fixture)
        {
            var p10 = fixture.AppContext.AdminPermissions.First(a => a.AdminId == 10 && a.ModuleId == ModuleIds.FreightAndBilling);
            p10.CanAdd = p10.CanEdit = p10.CanDelete = p10.CanApprove = p10.CanReject =
                p10.CanAssign = p10.CanDispatch = p10.CanClose = p10.CanExport = p10.CanDownload = true;

            var p20 = fixture.AppContext.AdminPermissions.First(a => a.AdminId == 20 && a.ModuleId == ModuleIds.FreightAndBilling);
            p20.CanAdd = p20.CanEdit = p20.CanDelete = p20.CanApprove = p20.CanReject =
                p20.CanAssign = p20.CanDispatch = p20.CanClose = p20.CanExport = p20.CanDownload = true;

            fixture.AppContext.LogisticsTaxChargeConfigs.AddRange(
                new TaxChargeConfig
                {
                    OrganizationId = 1,
                    Code = "CGST-9",
                    Name = "CGST 9%",
                    ChargeType = "TAX",
                    CalculationMode = "PERCENTAGE",
                    RateValue = 9m,
                    IsDefault = true,
                    IsActive = true
                },
                new TaxChargeConfig
                {
                    OrganizationId = 1,
                    Code = "SGST-9",
                    Name = "SGST 9%",
                    ChargeType = "TAX",
                    CalculationMode = "PERCENTAGE",
                    RateValue = 9m,
                    IsDefault = true,
                    IsActive = true
                },
                new TaxChargeConfig
                {
                    OrganizationId = 1,
                    Code = "IGST-18",
                    Name = "IGST 18%",
                    ChargeType = "TAX",
                    CalculationMode = "PERCENTAGE",
                    RateValue = 18m,
                    IsDefault = true,
                    IsActive = true
                });

            fixture.AppContext.SaveChanges();
        }

        [Fact]
        public async Task InvoiceLifecycle_TaxCalculation_Numbering_AndAuditHistory_WorkCorrectly()
        {
            using var fixture = new LogisticsReportTestFixture();
            GrantFullBillingPermissions(fixture);
            var svc = CreateService(fixture, out _);
            var admin = fixture.CreateAdminPrincipal();

            // 1. Create Draft Invoice (INTRA_STATE uses configured CGST 9% + SGST 9% = 18%)
            var created = await svc.CreateInvoiceAsync(admin, new CreateLogisticsInvoiceDto
            {
                CustomerId = 1,
                BranchId = 1,
                InvoiceDate = new DateTime(2026, 3, 25),
                GstSupplyType = "INTRA_STATE",
                DiscountAmount = 1000m,
                Remarks = "Freight March",
                Items = new List<SaveInvoiceItemDto>
                {
                    new() { Description = "Linehaul Freight", ChargeType = "FREIGHT", Quantity = 1m, Unit = "TRIP", Rate = 10000m },
                    new() { Description = "Loading Charges", ChargeType = "LOADING", Quantity = 2m, Unit = "TON", Rate = 500m }
                }
            });

            Assert.StartsWith("LINV-", created.InvoiceNumber);
            Assert.Equal("DRAFT", created.InvoiceStatus);
            Assert.Equal(11000m, created.SubTotal);
            Assert.Equal(1000m, created.DiscountAmount);
            Assert.Equal(10000m, created.TaxableAmount);
            Assert.Equal(900m, created.CGST);
            Assert.Equal(900m, created.SGST);
            Assert.Equal(0m, created.IGST);
            Assert.Equal(1800m, created.TotalTax);
            Assert.Equal(11800m, created.GrandTotal);
            Assert.Equal(0m, created.OutstandingAmount); // Draft is not yet receivable

            // 2. Add/Update/Delete Item on Draft & verify proportional discount GST recalculation
            var addedItem = await svc.AddInvoiceItemAsync(admin, created.Id, new SaveInvoiceItemDto
            {
                Description = "Detention Charge",
                ChargeType = "DETENTION",
                Quantity = 1m,
                Unit = "DAY",
                Rate = 2000m
            });
            // SubTotal becomes 13,000, Discount 1,000 => ratio 12/13; 2000 * (12/13) * 1.18 = 2178.45
            Assert.Equal(2178.45m, addedItem.TotalAmount);

            await svc.DeleteInvoiceItemAsync(admin, created.Id, addedItem.Id);

            // 3. Workflow: Submit -> Reject -> Submit -> Approve -> Post
            var submitted = await svc.SubmitInvoiceAsync(admin, created.Id, new BillingWorkflowActionDto { Remarks = "For approval" });
            Assert.Equal("SUBMITTED", submitted.InvoiceStatus);

            var rejected = await svc.RejectInvoiceAsync(admin, created.Id, new BillingWorkflowActionDto { Reason = "Check PO#" });
            Assert.Equal("REJECTED", rejected.InvoiceStatus);

            await svc.SubmitInvoiceAsync(admin, created.Id, null);
            var approved = await svc.ApproveInvoiceAsync(admin, created.Id, null);
            Assert.Equal("APPROVED", approved.InvoiceStatus);

            var posted = await svc.PostInvoiceAsync(admin, created.Id, new BillingWorkflowActionDto { Remarks = "Finalized" });
            Assert.Equal("POSTED", posted.InvoiceStatus);
            Assert.Equal(11800m, posted.OutstandingAmount);

            // 4. Cannot edit or delete posted invoice or its items
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.UpdateInvoiceAsync(admin, posted.Id, new UpdateLogisticsInvoiceDto { CustomerId = 1, InvoiceDate = DateTime.UtcNow }));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.DeleteInvoiceAsync(admin, posted.Id));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.AddInvoiceItemAsync(admin, posted.Id, new SaveInvoiceItemDto { Description = "X", ChargeType = "OTHER", Rate = 100m }));

            // 5. Audit history captured every state transition
            var history = await svc.GetInvoiceHistoryAsync(admin, posted.Id);
            Assert.True(history.Count >= 6);
            Assert.Contains(history, h => h.Action == "POSTED");
        }

        [Fact]
        public async Task CustomerPayments_MultiInvoicePartialAllocation_DuplicateRef_Reversal_AndReportsSync()
        {
            using var fixture = new LogisticsReportTestFixture();
            GrantFullBillingPermissions(fixture);
            var svc = CreateService(fixture, out _);
            var admin = fixture.CreateAdminPrincipal();

            // Create and post 2 invoices for Customer 1
            var inv1 = await svc.CreateInvoiceAsync(admin, new CreateLogisticsInvoiceDto
            {
                CustomerId = 1,
                BranchId = 1,
                InvoiceDate = new DateTime(2026, 3, 22),
                GstSupplyType = "INTER_STATE",
                Items = new() { new SaveInvoiceItemDto { Description = "Trip A", ChargeType = "FREIGHT", Rate = 1000m, TaxRate = 18m } }
            });
            inv1 = await svc.PostInvoiceAsync(admin, inv1.Id, null); // Total 1,180

            var inv2 = await svc.CreateInvoiceAsync(admin, new CreateLogisticsInvoiceDto
            {
                CustomerId = 1,
                BranchId = 1,
                InvoiceDate = new DateTime(2026, 3, 23),
                GstSupplyType = "INTER_STATE",
                Items = new() { new SaveInvoiceItemDto { Description = "Trip B", ChargeType = "FREIGHT", Rate = 2000m, TaxRate = 18m } }
            });
            inv2 = await svc.PostInvoiceAsync(admin, inv2.Id, null); // Total 2,360

            // Record lump-sum payment of 2,500 (advance + partial)
            var payment = await svc.CreateCustomerPaymentAsync(admin, new CreateCustomerPaymentDto
            {
                CustomerId = 1,
                BranchId = 1,
                PaymentDate = new DateTime(2026, 3, 25),
                PaymentMethod = "NEFT",
                TransactionReference = "UTR-BILL-9001",
                AmountReceived = 2500m,
                Allocations = new()
                {
                    new CustomerPaymentAllocationLineDto { InvoiceId = inv1.Id, AllocatedAmount = 1180m },
                    new CustomerPaymentAllocationLineDto { InvoiceId = inv2.Id, AllocatedAmount = 1000m }
                }
            });

            Assert.Equal("PARTIALLY_ALLOCATED", payment.Status);
            Assert.Equal(2180m, payment.AllocatedAmount);
            Assert.Equal(320m, payment.UnallocatedAmount);

            // Prevent duplicate TransactionReference
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.CreateCustomerPaymentAsync(admin, new CreateCustomerPaymentDto
                {
                    CustomerId = 1,
                    TransactionReference = "UTR-BILL-9001",
                    AmountReceived = 500m
                }));

            // Prevent over-allocation beyond UnallocatedAmount (320)
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.AllocateCustomerPaymentAsync(admin, payment.Id, new AllocateCustomerPaymentDto
                {
                    Allocations = new() { new CustomerPaymentAllocationLineDto { InvoiceId = inv2.Id, AllocatedAmount = 500m } }
                }));

            // Check invoice statuses after partial allocation
            var inv1After = await svc.GetInvoiceByIdAsync(admin, inv1.Id);
            var inv2After = await svc.GetInvoiceByIdAsync(admin, inv2.Id);
            Assert.Equal("PAID", inv1After.PaymentStatus);
            Assert.Equal(0m, inv1After.OutstandingAmount);
            Assert.Equal("PARTIAL", inv2After.PaymentStatus);
            Assert.Equal(1360m, inv2After.OutstandingAmount);

            // Verify integration with Module 1013 Reports
            var reportsPayments = await fixture.ReportService.GetPaymentsReportAsync(admin, new LogisticsReportFilterDto
            {
                FromDate = new DateTime(2026, 3, 22),
                ToDate = new DateTime(2026, 3, 25),
                CustomerId = 1
            });
            var reportedInv2 = reportsPayments.Data.First(x => x.InvoiceNumber == inv2.InvoiceNumber);
            Assert.Equal(1000m, reportedInv2.PaidAmount);
            Assert.Equal(1360m, reportedInv2.OutstandingAmount);

            // Reverse payment -> restores invoice balances and syncs reports
            var reversed = await svc.ReverseCustomerPaymentAsync(admin, payment.Id, new BillingWorkflowActionDto { Reason = "Cheque bounce" });
            Assert.Equal("REVERSED", reversed.Status);
            Assert.Equal(0m, reversed.AllocatedAmount);

            var inv1Reversed = await svc.GetInvoiceByIdAsync(admin, inv1.Id);
            Assert.Equal("OVERDUE", inv1Reversed.PaymentStatus);
            Assert.Equal(1180m, inv1Reversed.OutstandingAmount);
        }

        [Fact]
        public async Task TransporterBills_DuplicateTripPrevention_SeparatePayments_CreditDebitNotes_AndAgeing()
        {
            using var fixture = new LogisticsReportTestFixture();
            GrantFullBillingPermissions(fixture);
            var svc = CreateService(fixture, out _);
            var admin = fixture.CreateAdminPrincipal();

            // 1. Transporter bill duplicate check against existing Trip #1 (already has SET-1)
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.CreateTransporterBillAsync(admin, new CreateTransporterBillDto
                {
                    TransporterId = 1,
                    TripId = 1,
                    FreightAmount = 5000m
                }));

            // Create new Trip #10 for clean Transporter Bill test
            var trip = new LogisticsTrip
            {
                OrganizationId = 1,
                TripNumber = "TRP-BILL-10",
                TripDate = new DateTime(2026, 3, 20),
                BranchId = 1,
                TransporterId = 1,
                TripStatus = "COMPLETED",
                TransporterFreightAmount = 8000m
            };
            fixture.AppContext.LogisticsTrips.Add(trip);
            await fixture.AppContext.SaveChangesAsync();

            var bill = await svc.CreateTransporterBillAsync(admin, new CreateTransporterBillDto
            {
                TransporterId = 1,
                TripId = trip.Id,
                BranchId = 1,
                BillDate = new DateTime(2026, 3, 20),
                DueDate = new DateTime(2026, 3, 25),
                FreightAmount = 8000m,
                AdditionalCharges = 500m,
                Deductions = 200m,
                TaxRate = 0m
            });
            Assert.Equal(8300m, bill.TotalPayable);

            bill = await svc.PostTransporterBillAsync(admin, bill.Id, null);
            Assert.Equal("POSTED", bill.Status);
            Assert.Equal(8300m, bill.OutstandingAmount);

            // Separate Transporter Payment
            var tPay = await svc.CreateTransporterPaymentAsync(admin, new CreateTransporterPaymentDto
            {
                TransporterId = 1,
                BranchId = 1,
                PaymentDate = new DateTime(2026, 3, 26),
                PaymentMethod = "RTGS",
                TransactionReference = "TPAY-REF-1",
                AmountPaid = 5000m,
                Allocations = new() { new TransporterPaymentAllocationLineDto { TransporterBillId = bill.Id, AllocatedAmount = 5000m } }
            });
            Assert.Equal("ALLOCATED", tPay.Status);

            var billAfter = await svc.GetTransporterBillByIdAsync(admin, bill.Id);
            Assert.Equal("PARTIAL", billAfter.Status);
            Assert.Equal(3300m, billAfter.OutstandingAmount);

            // Credit Note & Debit Note on INV-1002 (Id=2, TotalAmount=18000, Paid=0)
            var cn = await svc.CreateNoteAsync(admin, "CREDIT_NOTE", new CreateBillingNoteDto
            {
                InvoiceId = 2,
                NoteDate = new DateTime(2026, 3, 20),
                SubTotal = 1000m,
                TaxRate = 0m,
                Reason = "Detention waiver"
            });
            // Over-balance credit note rejected
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.CreateNoteAsync(admin, "CREDIT_NOTE", new CreateBillingNoteDto
                {
                    InvoiceId = 2,
                    SubTotal = 50000m,
                    TaxRate = 0m,
                    Reason = "Excess"
                }));

            await svc.SubmitNoteAsync(admin, "CREDIT_NOTE", cn.Id, null);
            await svc.ApproveNoteAsync(admin, "CREDIT_NOTE", cn.Id, null);
            cn = await svc.PostNoteAsync(admin, "CREDIT_NOTE", cn.Id, null);
            Assert.Equal("POSTED", cn.WorkflowStatus);

            var dn = await svc.CreateNoteAsync(admin, "DEBIT_NOTE", new CreateBillingNoteDto
            {
                InvoiceId = 2,
                NoteDate = new DateTime(2026, 3, 21),
                SubTotal = 500m,
                TaxRate = 0m,
                Reason = "Extra unloading fee",
                SubmitImmediately = true
            });
            await svc.ApproveNoteAsync(admin, "DEBIT_NOTE", dn.Id, null);
            await svc.PostNoteAsync(admin, "DEBIT_NOTE", dn.Id, null);

            var inv2Updated = await svc.GetInvoiceByIdAsync(admin, 2);
            // 18000 - 1000 + 500 = 17500
            Assert.Equal(17500m, inv2Updated.NetAmount);

            // Receivables ageing & statement
            var ageing = await svc.GetReceivablesAgeingAsync(admin, new LogisticsBillingQueryDto());
            Assert.True(ageing.TotalOutstanding > 0m);

            var statement = await svc.GetCustomerStatementAsync(admin, 2, new LogisticsBillingQueryDto());
            Assert.Equal(17500m, statement.ClosingBalance);

            // Dashboard KPI check
            var dash = await svc.GetDashboardAsync(admin, new LogisticsBillingQueryDto());
            Assert.True(dash.TotalInvoices >= 3);
            Assert.True(dash.TotalTransporterBills >= 2);
        }

        [Fact]
        public async Task BillingSecurity_AndExports_EnforceTenantBranchPermissionsAndSanitization()
        {
            using var fixture = new LogisticsReportTestFixture();
            GrantFullBillingPermissions(fixture);
            var svc = CreateService(fixture, out var exportSvc);

            var org2Admin = fixture.CreateAdminPrincipal(orgId: 2, adminId: 20, email: "admin@org2.test");
            var branch1Employee = fixture.CreateEmployeePrincipal(orgId: 1, employeeId: "FIN-BR1", email: "fin@org1.test");

            // Give branch-restricted Finance employee Branch 1
            fixture.AppContext.Employees.Add(new Models.Employee
            {
                Id = 99,
                OrganizationId = 1,
                Employee_Id = "FIN-BR1",
                Name = "Branch1 Finance",
                Department = "Logistics",
                RoleName = "Logistics Finance",
                Status = "Active",
                Branch_Id = "BR-MUM",
                RoleId = 102
            });
            await fixture.AppContext.SaveChangesAsync();

            // Tenant isolation: Org 2 cannot read Org 1 invoice #1
            await Assert.ThrowsAsync<KeyNotFoundException>(() => svc.GetInvoiceByIdAsync(org2Admin, 1));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => exportSvc.ExportInvoicePdfAsync(org2Admin, 1));

            // Branch restriction: BR-MUM employee cannot access BR-DEL invoice #2
            await Assert.ThrowsAsync<LogisticsReportForbiddenException>(() => svc.GetInvoiceByIdAsync(branch1Employee, 2));
            await Assert.ThrowsAsync<LogisticsReportForbiddenException>(() => svc.GetInvoicesAsync(branch1Employee, new LogisticsBillingQueryDto { BranchId = 2 }));

            // Excel export sanitizes formula injection customer (=HYPERLINK(...)) and PDFs generate cleanly
            var admin = fixture.CreateAdminPrincipal();
            var excel = await exportSvc.ExportInvoicesAsync(admin, new LogisticsBillingQueryDto());
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excel.ContentType);

            using (var ms = new MemoryStream(excel.Content))
            using (var wb = new XLWorkbook(ms))
            {
                var ws = wb.Worksheets.First();
                var evilCell = ws.CellsUsed().FirstOrDefault(c => c.GetString().Contains("HYPERLINK"));
                Assert.NotNull(evilCell);
                Assert.Equal(ClosedXML.Excel.XLDataType.Text, evilCell!.DataType);
                Assert.True(evilCell.Style.IncludeQuotePrefix);
                Assert.False(evilCell.HasFormula);
            }

            var invPdf = await exportSvc.ExportInvoicePdfAsync(admin, 1);
            Assert.Equal("application/pdf", invPdf.ContentType);
            Assert.True(invPdf.Content.Length > 500);

            var taxPdf = await exportSvc.ExportTaxReportAsync(admin, new LogisticsBillingQueryDto { Export = "pdf" });
            Assert.Equal("application/pdf", taxPdf.ContentType);
        }

        private sealed class TestNoOpAuditService : Interfaces.IAuditLogService
        {
            public Task LogCreateAsync(string module, string entityName, string entityId, string? description = null, object? newValues = null, string? organizationCode = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
            public Task LogUpdateAsync(string module, string entityName, string entityId, string? description = null, object? oldValues = null, object? newValues = null, string? organizationCode = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
            public Task LogDeleteAsync(string module, string entityName, string entityId, string? description = null, object? oldValues = null, string? organizationCode = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
            public Task LogActionAsync(string action, string module, string? entityName = null, string? entityId = null, string? description = null, object? oldValues = null, object? newValues = null, int statusCode = 200, string? organizationCode = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
            public Task<DTOs.AuditLogPagedResult<DTOs.AuditLogResponseDto>> GetAuditLogsAsync(ClaimsPrincipal user, DTOs.AuditLogQueryParameters queryParams) => Task.FromResult(new DTOs.AuditLogPagedResult<DTOs.AuditLogResponseDto>());
            public Task<DTOs.AuditLogResponseDto?> GetAuditLogByIdAsync(ClaimsPrincipal user, long id) => Task.FromResult<DTOs.AuditLogResponseDto?>(null);
            public Task<DTOs.AuditLogSummaryDto> GetAuditSummaryAsync(ClaimsPrincipal user) => Task.FromResult(new DTOs.AuditLogSummaryDto());
            public Task<byte[]> ExportAuditLogsCsvAsync(ClaimsPrincipal user, DTOs.AuditLogQueryParameters queryParams) => Task.FromResult(Array.Empty<byte>());
            public Task LogAsync(string action, string module, string? entityId = null, string? description = null, string? oldValue = null, string? newValue = null, ClaimsPrincipal? user = null, string? ipAddress = null) => Task.CompletedTask;
            public Task LogStatusChangeAsync(string entityType, string entityId, string? previousStatus, string newStatus, string? reason = null, ClaimsPrincipal? user = null) => Task.CompletedTask;
            public Task CreateSuperAdminNotificationAsync(string title, string message, string type = "Info") => Task.CompletedTask;
        }
    }
}
