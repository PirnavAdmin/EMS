using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Services.Logistics
{
    public interface ILogisticsBillingExportService
    {
        // Document PDFs
        Task<LogisticsBillingExportResult> ExportInvoicePdfAsync(ClaimsPrincipal user, int invoiceId, CancellationToken ct = default);
        Task<LogisticsBillingExportResult> ExportCustomerPaymentReceiptPdfAsync(ClaimsPrincipal user, int paymentId, CancellationToken ct = default);
        Task<LogisticsBillingExportResult> ExportTransporterBillPdfAsync(ClaimsPrincipal user, int billId, CancellationToken ct = default);
        Task<LogisticsBillingExportResult> ExportTransporterPaymentVoucherPdfAsync(ClaimsPrincipal user, int paymentId, CancellationToken ct = default);
        Task<LogisticsBillingExportResult> ExportBillingNotePdfAsync(ClaimsPrincipal user, string noteType, int noteId, CancellationToken ct = default);

        // Register & Report Exports (Excel or PDF via query.Export)
        Task<LogisticsBillingExportResult> ExportInvoicesAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingExportResult> ExportCustomerPaymentsAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingExportResult> ExportTransporterBillsAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingExportResult> ExportTransporterPaymentsAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingExportResult> ExportTaxReportAsync(ClaimsPrincipal user, LogisticsBillingQueryDto query, CancellationToken ct = default);
        Task<LogisticsBillingExportResult> ExportBillingReportAsync(ClaimsPrincipal user, string reportKey, LogisticsBillingQueryDto query, CancellationToken ct = default);
    }
}
