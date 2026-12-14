using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ApiController]
    [Route("api/LogisticsBilling")]
    [Produces("application/json")]
    public class LogisticsBillingController : ControllerBase
    {
        private readonly ILogisticsBillingService _billingService;
        private readonly ILogisticsBillingExportService _exportService;
        private readonly IPermissionService _permissionService;

        public LogisticsBillingController(
            ILogisticsBillingService billingService,
            ILogisticsBillingExportService exportService,
            IPermissionService permissionService)
        {
            _billingService = billingService;
            _exportService = exportService;
            _permissionService = permissionService;
        }

        // ================= A. DASHBOARD =================

        [HttpGet("dashboard")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsBillingApiResponseDto<BillingDashboardKpiDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetDashboard([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetDashboardAsync(User, query, ct), "Billing dashboard KPIs retrieved successfully")));

        [HttpGet("dashboard/monthly-trend")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsBillingApiResponseDto<List<BillingMonthlyTrendDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetMonthlyTrend([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetMonthlyTrendAsync(User, query, ct), "Monthly billing trend retrieved successfully")));

        [HttpGet("dashboard/payment-status")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsBillingApiResponseDto<List<BillingPaymentStatusDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetPaymentStatus([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetPaymentStatusDistributionAsync(User, query, ct), "Payment status distribution retrieved successfully")));

        [HttpGet("dashboard/customer-summary")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsBillingApiResponseDto<List<BillingCustomerSummaryDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCustomerSummary([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetDashboardCustomerSummaryAsync(User, query, ct), "Customer billing summary retrieved successfully")));

        [HttpGet("dashboard/transporter-summary")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsBillingApiResponseDto<List<BillingTransporterSummaryDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetTransporterSummary([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetDashboardTransporterSummaryAsync(User, query, ct), "Transporter payable summary retrieved successfully")));

        [HttpGet("dashboard/ageing-summary")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsBillingApiResponseDto<BillingAgeingSummaryDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAgeingSummary([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetDashboardAgeingSummaryAsync(User, query, ct), "Receivables ageing summary retrieved successfully")));

        // ================= B. CUSTOMER INVOICES =================

        [HttpGet("invoices")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsBillingPagedResponseDto<LogisticsInvoiceListDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetInvoices([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetInvoicesAsync(User, query, ct)));

        [HttpGet("invoices/{id:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsBillingApiResponseDto<LogisticsInvoiceDetailDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetInvoiceById(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetInvoiceByIdAsync(User, id, ct), "Invoice retrieved successfully")));

        [HttpPost("invoices")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Add)]
        [ProducesResponseType(typeof(LogisticsBillingApiResponseDto<LogisticsInvoiceDetailDto>), StatusCodes.Status201Created)]
        public async Task<IActionResult> CreateInvoice([FromBody] CreateLogisticsInvoiceDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                var created = await _billingService.CreateInvoiceAsync(User, dto, ct);
                return CreatedAtAction(nameof(GetInvoiceById), new { id = created.Id }, Wrap(created, "Invoice created successfully"));
            });

        [HttpPut("invoices/{id:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Edit)]
        [ProducesResponseType(typeof(LogisticsBillingApiResponseDto<LogisticsInvoiceDetailDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdateInvoice(int id, [FromBody] UpdateLogisticsInvoiceDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.UpdateInvoiceAsync(User, id, dto, ct), "Invoice updated successfully")));

        [HttpDelete("invoices/{id:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Delete)]
        [ProducesResponseType(typeof(LogisticsBillingApiResponseDto<object>), StatusCodes.Status200OK)]
        public async Task<IActionResult> DeleteInvoice(int id, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                await _billingService.DeleteInvoiceAsync(User, id, ct);
                return Ok(Wrap<object>(new { id }, "Draft invoice deleted successfully"));
            });

        [HttpPost("invoices/{id:int}/submit")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Edit)]
        public async Task<IActionResult> SubmitInvoice(int id, [FromBody] BillingWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.SubmitInvoiceAsync(User, id, action, ct), "Invoice submitted for approval")));

        [HttpPost("invoices/{id:int}/approve")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Approve)]
        public async Task<IActionResult> ApproveInvoice(int id, [FromBody] BillingWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.ApproveInvoiceAsync(User, id, action, ct), "Invoice approved successfully")));

        [HttpPost("invoices/{id:int}/reject")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Reject)]
        public async Task<IActionResult> RejectInvoice(int id, [FromBody] BillingWorkflowActionDto action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.RejectInvoiceAsync(User, id, action, ct), "Invoice rejected")));

        [HttpPost("invoices/{id:int}/post")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Close)]
        public async Task<IActionResult> PostInvoice(int id, [FromBody] BillingWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.PostInvoiceAsync(User, id, action, ct), "Invoice posted successfully")));

        [HttpPost("invoices/{id:int}/cancel")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Close)]
        public async Task<IActionResult> CancelInvoice(int id, [FromBody] BillingWorkflowActionDto action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.CancelInvoiceAsync(User, id, action, ct), "Invoice cancelled successfully")));

        [HttpGet("invoices/{id:int}/history")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetInvoiceHistory(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetInvoiceHistoryAsync(User, id, ct), "Invoice audit history retrieved successfully")));

        [HttpGet("invoices/{id:int}/pdf")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Download)]
        public async Task<IActionResult> DownloadInvoicePdf(int id, CancellationToken ct) =>
            await ExecuteFileAsync(() => _exportService.ExportInvoicePdfAsync(User, id, ct));

        [HttpGet("invoices/export")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Export)]
        public async Task<IActionResult> ExportInvoices([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteFileAsync(() => _exportService.ExportInvoicesAsync(User, query, ct));

        // ================= C. INVOICE LINE ITEMS =================

        [HttpGet("invoices/{id:int}/items")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetInvoiceItems(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetInvoiceItemsAsync(User, id, ct), "Invoice items retrieved successfully")));

        [HttpPost("invoices/{id:int}/items")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Add)]
        public async Task<IActionResult> AddInvoiceItem(int id, [FromBody] SaveInvoiceItemDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.AddInvoiceItemAsync(User, id, dto, ct), "Invoice item added successfully")));

        [HttpPut("invoices/{id:int}/items/{itemId:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateInvoiceItem(int id, int itemId, [FromBody] SaveInvoiceItemDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.UpdateInvoiceItemAsync(User, id, itemId, dto, ct), "Invoice item updated successfully")));

        [HttpDelete("invoices/{id:int}/items/{itemId:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteInvoiceItem(int id, int itemId, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                await _billingService.DeleteInvoiceItemAsync(User, id, itemId, ct);
                return Ok(Wrap<object>(new { id, itemId }, "Invoice item deleted successfully"));
            });

        // ================= D. CUSTOMER PAYMENTS & RECEIPTS =================

        [HttpGet("customer-payments")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetCustomerPayments([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetCustomerPaymentsAsync(User, query, ct)));

        [HttpGet("customer-payments/{id:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetCustomerPaymentById(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetCustomerPaymentByIdAsync(User, id, ct), "Customer payment retrieved successfully")));

        [HttpPost("customer-payments")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Add)]
        public async Task<IActionResult> CreateCustomerPayment([FromBody] CreateCustomerPaymentDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                var created = await _billingService.CreateCustomerPaymentAsync(User, dto, ct);
                return CreatedAtAction(nameof(GetCustomerPaymentById), new { id = created.Id }, Wrap(created, "Customer payment recorded successfully"));
            });

        [HttpPut("customer-payments/{id:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateCustomerPayment(int id, [FromBody] UpdateCustomerPaymentDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.UpdateCustomerPaymentAsync(User, id, dto, ct), "Customer payment updated successfully")));

        [HttpPost("customer-payments/{id:int}/allocate")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Assign)]
        public async Task<IActionResult> AllocateCustomerPayment(int id, [FromBody] AllocateCustomerPaymentDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.AllocateCustomerPaymentAsync(User, id, dto, ct), "Customer payment allocated successfully")));

        [HttpGet("customer-payments/{id:int}/allocations")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetCustomerPaymentAllocations(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetCustomerPaymentAllocationsAsync(User, id, ct), "Customer payment allocations retrieved successfully")));

        [HttpPost("customer-payments/{id:int}/reverse")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Close)]
        public async Task<IActionResult> ReverseCustomerPayment(int id, [FromBody] BillingWorkflowActionDto action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.ReverseCustomerPaymentAsync(User, id, action, ct), "Customer payment reversed successfully")));

        [HttpGet("customer-payments/{id:int}/receipt")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Download)]
        public async Task<IActionResult> DownloadCustomerReceipt(int id, CancellationToken ct) =>
            await ExecuteFileAsync(() => _exportService.ExportCustomerPaymentReceiptPdfAsync(User, id, ct));

        [HttpGet("customer-payments/export")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Export)]
        public async Task<IActionResult> ExportCustomerPayments([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteFileAsync(() => _exportService.ExportCustomerPaymentsAsync(User, query, ct));

        // ================= E. TRANSPORTER BILLS =================

        [HttpGet("transporter-bills")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetTransporterBills([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetTransporterBillsAsync(User, query, ct)));

        [HttpGet("transporter-bills/{id:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetTransporterBillById(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetTransporterBillByIdAsync(User, id, ct), "Transporter bill retrieved successfully")));

        [HttpPost("transporter-bills")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Add)]
        public async Task<IActionResult> CreateTransporterBill([FromBody] CreateTransporterBillDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                var created = await _billingService.CreateTransporterBillAsync(User, dto, ct);
                return CreatedAtAction(nameof(GetTransporterBillById), new { id = created.Id }, Wrap(created, "Transporter bill created successfully"));
            });

        [HttpPut("transporter-bills/{id:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateTransporterBill(int id, [FromBody] UpdateTransporterBillDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.UpdateTransporterBillAsync(User, id, dto, ct), "Transporter bill updated successfully")));

        [HttpDelete("transporter-bills/{id:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteTransporterBill(int id, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                await _billingService.DeleteTransporterBillAsync(User, id, ct);
                return Ok(Wrap<object>(new { id }, "Draft transporter bill deleted successfully"));
            });

        [HttpPost("transporter-bills/{id:int}/submit")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Edit)]
        public async Task<IActionResult> SubmitTransporterBill(int id, [FromBody] BillingWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.SubmitTransporterBillAsync(User, id, action, ct), "Transporter bill submitted for approval")));

        [HttpPost("transporter-bills/{id:int}/approve")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Approve)]
        public async Task<IActionResult> ApproveTransporterBill(int id, [FromBody] BillingWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.ApproveTransporterBillAsync(User, id, action, ct), "Transporter bill approved successfully")));

        [HttpPost("transporter-bills/{id:int}/reject")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Reject)]
        public async Task<IActionResult> RejectTransporterBill(int id, [FromBody] BillingWorkflowActionDto action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.RejectTransporterBillAsync(User, id, action, ct), "Transporter bill rejected")));

        [HttpPost("transporter-bills/{id:int}/post")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Close)]
        public async Task<IActionResult> PostTransporterBill(int id, [FromBody] BillingWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.PostTransporterBillAsync(User, id, action, ct), "Transporter bill posted successfully")));

        [HttpPost("transporter-bills/{id:int}/cancel")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Close)]
        public async Task<IActionResult> CancelTransporterBill(int id, [FromBody] BillingWorkflowActionDto action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.CancelTransporterBillAsync(User, id, action, ct), "Transporter bill cancelled successfully")));

        [HttpGet("transporter-bills/{id:int}/history")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetTransporterBillHistory(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetTransporterBillHistoryAsync(User, id, ct), "Transporter bill audit history retrieved successfully")));

        [HttpGet("transporter-bills/{id:int}/pdf")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Download)]
        public async Task<IActionResult> DownloadTransporterBillPdf(int id, CancellationToken ct) =>
            await ExecuteFileAsync(() => _exportService.ExportTransporterBillPdfAsync(User, id, ct));

        [HttpGet("transporter-bills/export")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Export)]
        public async Task<IActionResult> ExportTransporterBills([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteFileAsync(() => _exportService.ExportTransporterBillsAsync(User, query, ct));

        // ================= F. TRANSPORTER PAYMENTS =================

        [HttpGet("transporter-payments")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetTransporterPayments([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetTransporterPaymentsAsync(User, query, ct)));

        [HttpGet("transporter-payments/{id:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetTransporterPaymentById(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetTransporterPaymentByIdAsync(User, id, ct), "Transporter payment retrieved successfully")));

        [HttpPost("transporter-payments")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Add)]
        public async Task<IActionResult> CreateTransporterPayment([FromBody] CreateTransporterPaymentDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                var created = await _billingService.CreateTransporterPaymentAsync(User, dto, ct);
                return CreatedAtAction(nameof(GetTransporterPaymentById), new { id = created.Id }, Wrap(created, "Transporter payment recorded successfully"));
            });

        [HttpPost("transporter-payments/{id:int}/allocate")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Assign)]
        public async Task<IActionResult> AllocateTransporterPayment(int id, [FromBody] AllocateTransporterPaymentDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.AllocateTransporterPaymentAsync(User, id, dto, ct), "Transporter payment allocated successfully")));

        [HttpPost("transporter-payments/{id:int}/reverse")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Close)]
        public async Task<IActionResult> ReverseTransporterPayment(int id, [FromBody] BillingWorkflowActionDto action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.ReverseTransporterPaymentAsync(User, id, action, ct), "Transporter payment reversed successfully")));

        [HttpGet("transporter-payments/{id:int}/voucher")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Download)]
        public async Task<IActionResult> DownloadTransporterPaymentVoucher(int id, CancellationToken ct) =>
            await ExecuteFileAsync(() => _exportService.ExportTransporterPaymentVoucherPdfAsync(User, id, ct));

        [HttpGet("transporter-payments/export")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Export)]
        public async Task<IActionResult> ExportTransporterPayments([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteFileAsync(() => _exportService.ExportTransporterPaymentsAsync(User, query, ct));

        // ================= G. CREDIT & DEBIT NOTES =================

        [HttpGet("credit-notes")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetCreditNotes([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetNotesAsync(User, "CREDIT_NOTE", query, ct)));

        [HttpGet("credit-notes/{id:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetCreditNoteById(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetNoteByIdAsync(User, "CREDIT_NOTE", id, ct), "Credit note retrieved successfully")));

        [HttpPost("credit-notes")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Add)]
        public async Task<IActionResult> CreateCreditNote([FromBody] CreateBillingNoteDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                var created = await _billingService.CreateNoteAsync(User, "CREDIT_NOTE", dto, ct);
                return CreatedAtAction(nameof(GetCreditNoteById), new { id = created.Id }, Wrap(created, "Credit note created successfully"));
            });

        [HttpPost("credit-notes/{id:int}/submit")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Edit)]
        public async Task<IActionResult> SubmitCreditNote(int id, [FromBody] BillingWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.SubmitNoteAsync(User, "CREDIT_NOTE", id, action, ct), "Credit note submitted")));

        [HttpPost("credit-notes/{id:int}/approve")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Approve)]
        public async Task<IActionResult> ApproveCreditNote(int id, [FromBody] BillingWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.ApproveNoteAsync(User, "CREDIT_NOTE", id, action, ct), "Credit note approved")));

        [HttpPost("credit-notes/{id:int}/post")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Close)]
        public async Task<IActionResult> PostCreditNote(int id, [FromBody] BillingWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.PostNoteAsync(User, "CREDIT_NOTE", id, action, ct), "Credit note posted")));

        [HttpGet("credit-notes/{id:int}/pdf")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Download)]
        public async Task<IActionResult> DownloadCreditNotePdf(int id, CancellationToken ct) =>
            await ExecuteFileAsync(() => _exportService.ExportBillingNotePdfAsync(User, "CREDIT_NOTE", id, ct));

        [HttpGet("debit-notes")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetDebitNotes([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetNotesAsync(User, "DEBIT_NOTE", query, ct)));

        [HttpGet("debit-notes/{id:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetDebitNoteById(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetNoteByIdAsync(User, "DEBIT_NOTE", id, ct), "Debit note retrieved successfully")));

        [HttpPost("debit-notes")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Add)]
        public async Task<IActionResult> CreateDebitNote([FromBody] CreateBillingNoteDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                var created = await _billingService.CreateNoteAsync(User, "DEBIT_NOTE", dto, ct);
                return CreatedAtAction(nameof(GetDebitNoteById), new { id = created.Id }, Wrap(created, "Debit note created successfully"));
            });

        [HttpPost("debit-notes/{id:int}/submit")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Edit)]
        public async Task<IActionResult> SubmitDebitNote(int id, [FromBody] BillingWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.SubmitNoteAsync(User, "DEBIT_NOTE", id, action, ct), "Debit note submitted")));

        [HttpPost("debit-notes/{id:int}/approve")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Approve)]
        public async Task<IActionResult> ApproveDebitNote(int id, [FromBody] BillingWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.ApproveNoteAsync(User, "DEBIT_NOTE", id, action, ct), "Debit note approved")));

        [HttpPost("debit-notes/{id:int}/post")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Close)]
        public async Task<IActionResult> PostDebitNote(int id, [FromBody] BillingWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.PostNoteAsync(User, "DEBIT_NOTE", id, action, ct), "Debit note posted")));

        [HttpGet("debit-notes/{id:int}/pdf")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Download)]
        public async Task<IActionResult> DownloadDebitNotePdf(int id, CancellationToken ct) =>
            await ExecuteFileAsync(() => _exportService.ExportBillingNotePdfAsync(User, "DEBIT_NOTE", id, ct));

        // ================= H. OUTSTANDING RECEIVABLES =================

        [HttpGet("receivables")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetReceivables([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetReceivablesAsync(User, query, ct)));

        [HttpGet("receivables/customers")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetCustomerReceivables([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetCustomerReceivablesAsync(User, query, ct)));

        [HttpGet("receivables/ageing")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetReceivablesAgeing([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetReceivablesAgeingAsync(User, query, ct), "Receivables ageing retrieved successfully")));

        [HttpGet("receivables/ageing/details")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetReceivablesAgeingDetails([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetReceivablesAgeingDetailsAsync(User, query, ct)));

        [HttpGet("receivables/overdue")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetOverdueReceivables([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetOverdueReceivablesAsync(User, query, ct)));

        [HttpGet("receivables/customer-statement/{customerId:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetCustomerStatement(int customerId, [FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetCustomerStatementAsync(User, customerId, query, ct), "Customer statement retrieved successfully")));

        // ================= I. OUTSTANDING TRANSPORTER PAYABLES =================

        [HttpGet("payables")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetPayables([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetPayablesAsync(User, query, ct)));

        [HttpGet("payables/transporters")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetTransporterPayables([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetTransporterPayablesAsync(User, query, ct)));

        [HttpGet("payables/ageing")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetPayablesAgeing([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetPayablesAgeingAsync(User, query, ct), "Payables ageing retrieved successfully")));

        [HttpGet("payables/overdue")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetOverduePayables([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetOverduePayablesAsync(User, query, ct)));

        [HttpGet("payables/transporter-statement/{transporterId:int}")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetTransporterStatement(int transporterId, [FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetTransporterStatementAsync(User, transporterId, query, ct), "Transporter statement retrieved successfully")));

        // ================= J. TAX AND GST =================

        [HttpGet("tax/summary")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetTaxSummary([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetTaxSummaryAsync(User, query, ct), "Tax summary retrieved successfully")));

        [HttpGet("tax/monthly")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetMonthlyTax([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _billingService.GetMonthlyTaxAsync(User, query, ct), "Monthly tax summary retrieved successfully")));

        [HttpGet("tax/customer-wise")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetCustomerWiseTax([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetCustomerWiseTaxAsync(User, query, ct)));

        [HttpGet("tax/invoice-wise")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetInvoiceWiseTax([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _billingService.GetInvoiceWiseTaxAsync(User, query, ct)));

        [HttpGet("tax/export")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Export)]
        public async Task<IActionResult> ExportTaxReport([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteFileAsync(() => _exportService.ExportTaxReportAsync(User, query, ct));

        // ================= K. BILLING REPORTS =================

        [HttpGet("reports/customer-wise")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetCustomerWiseReport([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteReportOrExportAsync("customer-wise", query, () => _billingService.GetCustomerWiseReportAsync(User, query, ct), ct);

        [HttpGet("reports/monthly")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetMonthlyReport([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteReportOrExportAsync("monthly", query, () => _billingService.GetMonthlyReportAsync(User, query, ct), ct);

        [HttpGet("reports/invoice-register")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetInvoiceRegisterReport([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteReportOrExportAsync("invoice-register", query, () => _billingService.GetInvoiceRegisterReportAsync(User, query, ct), ct);

        [HttpGet("reports/collection")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetCollectionReport([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteReportOrExportAsync("collection", query, () => _billingService.GetCollectionReportAsync(User, query, ct), ct);

        [HttpGet("reports/outstanding")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetOutstandingReport([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteReportOrExportAsync("outstanding", query, () => _billingService.GetOutstandingReportAsync(User, query, ct), ct);

        [HttpGet("reports/overdue")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetOverdueReport([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteReportOrExportAsync("overdue", query, () => _billingService.GetOverdueReportAsync(User, query, ct), ct);

        [HttpGet("reports/transporter-bills")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetTransporterBillsReport([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteReportOrExportAsync("transporter-bills", query, () => _billingService.GetTransporterBillsReportAsync(User, query, ct), ct);

        [HttpGet("reports/transporter-payments")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetTransporterPaymentsReport([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteReportOrExportAsync("transporter-payments", query, () => _billingService.GetTransporterPaymentsReportAsync(User, query, ct), ct);

        [HttpGet("reports/gst")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetGstReport([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteReportOrExportAsync("gst", query, () => _billingService.GetGstReportAsync(User, query, ct), ct);

        [HttpGet("reports/credit-debit-notes")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetAdjustmentRegisterReport([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteReportOrExportAsync("credit-debit-notes", query, () => _billingService.GetAdjustmentRegisterReportAsync(User, query, ct), ct);

        [HttpGet("reports/shipment-revenue")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetShipmentRevenueReport([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteReportOrExportAsync("shipment-revenue", query, () => _billingService.GetShipmentRevenueReportAsync(User, query, ct), ct);

        [HttpGet("reports/trip-revenue")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetTripRevenueReport([FromQuery] LogisticsBillingQueryDto query, CancellationToken ct) =>
            await ExecuteReportOrExportAsync("trip-revenue", query, () => _billingService.GetTripRevenueReportAsync(User, query, ct), ct);

        // ================= CONTROLLER HELPERS =================

        private async Task<IActionResult> ExecuteReportOrExportAsync<T>(
            string reportKey,
            LogisticsBillingQueryDto query,
            Func<Task<LogisticsBillingPagedResponseDto<T>>> dataAction,
            CancellationToken ct)
        {
            if (!string.IsNullOrWhiteSpace(query.Export))
            {
                bool canExport = await _permissionService.HasPermission(User, ModuleIds.FreightAndBilling, nameof(PermissionAction.Export));
                if (!canExport)
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Export permission is required for Freight & Billing exports." });
                }

                return await ExecuteFileAsync(() => _exportService.ExportBillingReportAsync(User, reportKey, query, ct));
            }

            return await ExecuteAsync(async () => Ok(await dataAction()));
        }

        private async Task<IActionResult> ExecuteAsync(Func<Task<IActionResult>> action)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Validation failed",
                    errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList()
                });
            }

            try
            {
                return await action();
            }
            catch (UnauthorizedAccessException ex)
            {
                return Unauthorized(new { success = false, message = ex.Message });
            }
            catch (LogisticsReportForbiddenException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { success = false, message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
        }

        private async Task<IActionResult> ExecuteFileAsync(Func<Task<LogisticsBillingExportResult>> action)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Validation failed",
                    errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList()
                });
            }

            try
            {
                var result = await action();
                return File(result.Content, result.ContentType, result.FileName);
            }
            catch (UnauthorizedAccessException ex)
            {
                return Unauthorized(new { success = false, message = ex.Message });
            }
            catch (LogisticsReportForbiddenException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { success = false, message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
        }

        private static LogisticsBillingApiResponseDto<T> Wrap<T>(T data, string message) => new()
        {
            Success = true,
            Message = message,
            Data = data
        };
    }
}
