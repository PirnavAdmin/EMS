using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Services.Logistics
{
    public interface ILogisticsExpensesExportService
    {
        Task<ExpenseExportResult> ExportSettlementStatementPdfAsync(
            ClaimsPrincipal user,
            int settlementId,
            CancellationToken ct = default);

        Task<ExpenseExportResult> ExportReportAsync(
            ClaimsPrincipal user,
            string reportKey,
            LogisticsExpenseQueryDto query,
            CancellationToken ct = default);
    }
}
