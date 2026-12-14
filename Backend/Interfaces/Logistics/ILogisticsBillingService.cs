using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Services.Logistics
{
    public interface ILogisticsBillingService
    {
        // A. Dashboard
        Task<BillingDashboardKpiDto> GetDashboardAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<List<BillingMonthlyTrendDto>> GetMonthlyTrendAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<List<BillingPaymentStatusDto>> GetPaymentStatusDistributionAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<List<BillingCustomerSummaryDto>> GetDashboardCustomerSummaryAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<List<BillingTransporterSummaryDto>> GetDashboardTransporterSummaryAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<BillingAgeingSummaryDto> GetDashboardAgeingSummaryAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);

        // B. Invoices
        Task<LogisticsBillingPagedResponseDto<LogisticsInvoiceListDto>> GetInvoicesAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsInvoiceDetailDto> GetInvoiceByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<LogisticsInvoiceDetailDto> CreateInvoiceAsync(ClaimsPrincipal user, CreateLogisticsInvoiceDto dto, CancellationToken ct = default);
        Task<LogisticsInvoiceDetailDto> UpdateInvoiceAsync(ClaimsPrincipal user, int id, UpdateLogisticsInvoiceDto dto, CancellationToken ct = default);
        Task DeleteInvoiceAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<LogisticsInvoiceDetailDto> SubmitInvoiceAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto? action, CancellationToken ct = default);
        Task<LogisticsInvoiceDetailDto> ApproveInvoiceAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto? action, CancellationToken ct = default);
        Task<LogisticsInvoiceDetailDto> RejectInvoiceAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto action, CancellationToken ct = default);
        Task<LogisticsInvoiceDetailDto> PostInvoiceAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto? action, CancellationToken ct = default);
        Task<LogisticsInvoiceDetailDto> CancelInvoiceAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto action, CancellationToken ct = default);
        Task<List<LogisticsBillingAuditHistoryDto>> GetInvoiceHistoryAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);

        // C. Invoice Line Items
        Task<List<LogisticsInvoiceItemDto>> GetInvoiceItemsAsync(ClaimsPrincipal user, int invoiceId, CancellationToken ct = default);
        Task<LogisticsInvoiceItemDto> AddInvoiceItemAsync(ClaimsPrincipal user, int invoiceId, SaveInvoiceItemDto dto, CancellationToken ct = default);
        Task<LogisticsInvoiceItemDto> UpdateInvoiceItemAsync(ClaimsPrincipal user, int invoiceId, int itemId, SaveInvoiceItemDto dto, CancellationToken ct = default);
        Task DeleteInvoiceItemAsync(ClaimsPrincipal user, int invoiceId, int itemId, CancellationToken ct = default);

        // D. Customer Payments & Receipts
        Task<LogisticsBillingPagedResponseDto<CustomerPaymentDto>> GetCustomerPaymentsAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<CustomerPaymentDto> GetCustomerPaymentByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<CustomerPaymentDto> CreateCustomerPaymentAsync(ClaimsPrincipal user, CreateCustomerPaymentDto dto, CancellationToken ct = default);
        Task<CustomerPaymentDto> UpdateCustomerPaymentAsync(ClaimsPrincipal user, int id, UpdateCustomerPaymentDto dto, CancellationToken ct = default);
        Task<CustomerPaymentDto> AllocateCustomerPaymentAsync(ClaimsPrincipal user, int id, AllocateCustomerPaymentDto dto, CancellationToken ct = default);
        Task<List<CustomerPaymentAllocationDto>> GetCustomerPaymentAllocationsAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<CustomerPaymentDto> ReverseCustomerPaymentAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto action, CancellationToken ct = default);

        // E. Transporter Bills
        Task<LogisticsBillingPagedResponseDto<TransporterBillDto>> GetTransporterBillsAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<TransporterBillDto> GetTransporterBillByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<TransporterBillDto> CreateTransporterBillAsync(ClaimsPrincipal user, CreateTransporterBillDto dto, CancellationToken ct = default);
        Task<TransporterBillDto> UpdateTransporterBillAsync(ClaimsPrincipal user, int id, UpdateTransporterBillDto dto, CancellationToken ct = default);
        Task DeleteTransporterBillAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<TransporterBillDto> SubmitTransporterBillAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto? action, CancellationToken ct = default);
        Task<TransporterBillDto> ApproveTransporterBillAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto? action, CancellationToken ct = default);
        Task<TransporterBillDto> RejectTransporterBillAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto action, CancellationToken ct = default);
        Task<TransporterBillDto> PostTransporterBillAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto? action, CancellationToken ct = default);
        Task<TransporterBillDto> CancelTransporterBillAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto action, CancellationToken ct = default);
        Task<List<LogisticsBillingAuditHistoryDto>> GetTransporterBillHistoryAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);

        // F. Transporter Payments
        Task<LogisticsBillingPagedResponseDto<TransporterPaymentDto>> GetTransporterPaymentsAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<TransporterPaymentDto> GetTransporterPaymentByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<TransporterPaymentDto> CreateTransporterPaymentAsync(ClaimsPrincipal user, CreateTransporterPaymentDto dto, CancellationToken ct = default);
        Task<TransporterPaymentDto> AllocateTransporterPaymentAsync(ClaimsPrincipal user, int id, AllocateTransporterPaymentDto dto, CancellationToken ct = default);
        Task<TransporterPaymentDto> ReverseTransporterPaymentAsync(ClaimsPrincipal user, int id, BillingWorkflowActionDto action, CancellationToken ct = default);

        // G. Credit & Debit Notes
        Task<LogisticsBillingPagedResponseDto<BillingNoteDto>> GetNotesAsync(ClaimsPrincipal user, string noteType, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<BillingNoteDto> GetNoteByIdAsync(ClaimsPrincipal user, string noteType, int id, CancellationToken ct = default);
        Task<BillingNoteDto> CreateNoteAsync(ClaimsPrincipal user, string noteType, CreateBillingNoteDto dto, CancellationToken ct = default);
        Task<BillingNoteDto> SubmitNoteAsync(ClaimsPrincipal user, string noteType, int id, BillingWorkflowActionDto? action, CancellationToken ct = default);
        Task<BillingNoteDto> ApproveNoteAsync(ClaimsPrincipal user, string noteType, int id, BillingWorkflowActionDto? action, CancellationToken ct = default);
        Task<BillingNoteDto> PostNoteAsync(ClaimsPrincipal user, string noteType, int id, BillingWorkflowActionDto? action, CancellationToken ct = default);

        // H. Outstanding Receivables
        Task<LogisticsBillingPagedResponseDto<ReceivableInvoiceDto>> GetReceivablesAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<BillingCustomerSummaryDto>> GetCustomerReceivablesAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<BillingAgeingSummaryDto> GetReceivablesAgeingAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<ReceivableInvoiceDto>> GetReceivablesAgeingDetailsAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<ReceivableInvoiceDto>> GetOverdueReceivablesAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<CustomerStatementDto> GetCustomerStatementAsync(ClaimsPrincipal user, int customerId, LogisticsBillingQueryDto query, CancellationToken ct = default);

        // I. Outstanding Transporter Payables
        Task<LogisticsBillingPagedResponseDto<PayableBillDto>> GetPayablesAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<BillingTransporterSummaryDto>> GetTransporterPayablesAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<BillingAgeingSummaryDto> GetPayablesAgeingAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<PayableBillDto>> GetOverduePayablesAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<TransporterStatementDto> GetTransporterStatementAsync(ClaimsPrincipal user, int transporterId, LogisticsBillingQueryDto query, CancellationToken ct = default);

        // J. Tax & GST
        Task<BillingTaxSummaryDto> GetTaxSummaryAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<List<BillingMonthlyTaxDto>> GetMonthlyTaxAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<BillingCustomerTaxDto>> GetCustomerWiseTaxAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<BillingInvoiceTaxDto>> GetInvoiceWiseTaxAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);

        // K. Billing Reports (12 endpoints)
        Task<LogisticsBillingPagedResponseDto<BillingCustomerSummaryDto>> GetCustomerWiseReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<BillingMonthlyTrendDto>> GetMonthlyReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<LogisticsInvoiceListDto>> GetInvoiceRegisterReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<CustomerPaymentDto>> GetCollectionReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<ReceivableInvoiceDto>> GetOutstandingReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<ReceivableInvoiceDto>> GetOverdueReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<TransporterBillDto>> GetTransporterBillsReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<TransporterPaymentDto>> GetTransporterPaymentsReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<BillingMonthlyTaxDto>> GetGstReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<BillingNoteDto>> GetAdjustmentRegisterReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<ShipmentRevenueReportDto>> GetShipmentRevenueReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingPagedResponseDto<TripRevenueReportDto>> GetTripRevenueReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
    }
}
