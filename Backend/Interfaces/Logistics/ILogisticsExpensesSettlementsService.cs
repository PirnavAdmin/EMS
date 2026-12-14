using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;
using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.Services.Logistics
{
    public interface ILogisticsExpensesSettlementsService
    {
        // Dashboard
        Task<ExpensesDashboardDto> GetDashboardAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpenseStatisticsDto> GetExpenseSummaryAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<DriverAdvanceSummaryDto> GetAdvanceSummaryAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<SettlementSummaryMetricsDto> GetSettlementSummaryAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<PendingApprovalsSummaryDto> GetPendingApprovalsSummaryAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<List<OutstandingDriverBalanceDto>> GetDriverPayableRecoverableSummaryAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<List<TripExpenseDetailDto>> GetRecentExpensesAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<List<DriverSettlementDto>> GetRecentSettlementsAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);

        // Categories
        Task<ExpensePagedResponseDto<ExpenseCategoryDto>> GetExpenseCategoriesAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpenseCategoryDto> GetExpenseCategoryByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<ExpenseCategoryDto> CreateExpenseCategoryAsync(ClaimsPrincipal user, SaveExpenseCategoryDto dto, CancellationToken ct = default);
        Task<ExpenseCategoryDto> UpdateExpenseCategoryAsync(ClaimsPrincipal user, int id, SaveExpenseCategoryDto dto, CancellationToken ct = default);
        Task<ExpenseCategoryDto> ToggleExpenseCategoryStatusAsync(ClaimsPrincipal user, int id, bool isActive, CancellationToken ct = default);
        Task DeleteExpenseCategoryAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);

        // Trip Expenses
        Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetExpensesAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<TripExpenseDetailDto> GetExpenseByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetExpensesByTripAsync(ClaimsPrincipal user, int tripId, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetExpensesByDriverAsync(ClaimsPrincipal user, int driverId, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetExpensesByVehicleAsync(ClaimsPrincipal user, int vehicleId, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetExpensesByBranchAsync(ClaimsPrincipal user, int branchId, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<TripExpenseDetailDto> CreateExpenseAsync(ClaimsPrincipal user, CreateTripExpenseDto dto, CancellationToken ct = default);
        Task<TripExpenseDetailDto> UpdateExpenseAsync(ClaimsPrincipal user, int id, UpdateTripExpenseDto dto, CancellationToken ct = default);
        Task DeleteExpenseAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<TripExpenseDetailDto> SubmitExpenseAsync(ClaimsPrincipal user, int id, ExpenseWorkflowActionDto? action, CancellationToken ct = default);
        Task<TripExpenseDetailDto> ApproveExpenseAsync(ClaimsPrincipal user, int id, ExpenseWorkflowActionDto? action, CancellationToken ct = default);
        Task<TripExpenseDetailDto> RejectExpenseAsync(ClaimsPrincipal user, int id, ExpenseWorkflowActionDto action, CancellationToken ct = default);
        Task<List<ExpenseApprovalHistoryDto>> GetExpenseHistoryAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<ExpenseStatisticsDto> GetExpenseStatisticsAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<List<ExpenseAttachmentDto>> GetExpenseAttachmentsAsync(ClaimsPrincipal user, int expenseId, CancellationToken ct = default);
        Task<ExpenseAttachmentDto> UploadExpenseReceiptAsync(ClaimsPrincipal user, int expenseId, IFormFile file, string? category, CancellationToken ct = default);
        Task<(string FileName, string ContentType, byte[] Bytes)> DownloadExpenseReceiptAsync(ClaimsPrincipal user, int expenseId, int? fileId = null, CancellationToken ct = default);

        // Advances & Adjustments
        Task<ExpensePagedResponseDto<DriverAdvanceDto>> GetAdvancesAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<DriverAdvanceDto> GetAdvanceByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<DriverAdvanceDto>> GetAdvancesByDriverAsync(ClaimsPrincipal user, int driverId, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<DriverAdvanceDto>> GetAdvancesByTripAsync(ClaimsPrincipal user, int tripId, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<DriverAdvanceDto> RequestAdvanceAsync(ClaimsPrincipal user, RequestDriverAdvanceDto dto, CancellationToken ct = default);
        Task<DriverAdvanceDto> UpdateAdvanceAsync(ClaimsPrincipal user, int id, UpdateDriverAdvanceDto dto, CancellationToken ct = default);
        Task<DriverAdvanceDto> ApproveAdvanceAsync(ClaimsPrincipal user, int id, ApproveDriverAdvanceDto? dto, CancellationToken ct = default);
        Task<DriverAdvanceDto> RejectAdvanceAsync(ClaimsPrincipal user, int id, ExpenseWorkflowActionDto action, CancellationToken ct = default);
        Task<DriverAdvanceDto> IssueAdvanceAsync(ClaimsPrincipal user, int id, IssueDriverAdvanceDto dto, CancellationToken ct = default);
        Task<DriverAdvanceBalanceDto> GetDriverAdvanceBalanceAsync(ClaimsPrincipal user, int driverId, CancellationToken ct = default);
        Task<List<DriverAdvanceDto>> GetAdvanceHistoryByDriverAsync(ClaimsPrincipal user, int driverId, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<AdvanceAdjustmentDto>> GetAdvanceAdjustmentsAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, int? advanceId = null, CancellationToken ct = default);
        Task<AdvanceAdjustmentDto> CreateAdvanceAdjustmentAsync(ClaimsPrincipal user, CreateAdvanceAdjustmentDto dto, CancellationToken ct = default);
        Task<AdvanceAdjustmentDto> ReverseAdvanceAdjustmentAsync(ClaimsPrincipal user, int adjustmentId, ExpenseWorkflowActionDto action, CancellationToken ct = default);

        // Settlements
        Task<ExpensePagedResponseDto<DriverSettlementDto>> GetSettlementsAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<DriverSettlementDto> GetSettlementByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<DriverSettlementDto>> GetSettlementsByDriverAsync(ClaimsPrincipal user, int driverId, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<DriverSettlementDto>> GetSettlementsByTripAsync(ClaimsPrincipal user, int tripId, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<SettlementBreakdownDto> PreviewSettlementAsync(ClaimsPrincipal user, GenerateSettlementRequestDto dto, CancellationToken ct = default);
        Task<DriverSettlementDto> GenerateSettlementAsync(ClaimsPrincipal user, GenerateSettlementRequestDto dto, CancellationToken ct = default);
        Task<SettlementBreakdownDto> GetSettlementBreakdownAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<DriverSettlementDto> UpdateDraftSettlementAsync(ClaimsPrincipal user, int id, UpdateDraftSettlementDto dto, CancellationToken ct = default);
        Task<DriverSettlementDto> SubmitSettlementAsync(ClaimsPrincipal user, int id, ExpenseWorkflowActionDto? action, CancellationToken ct = default);
        Task<DriverSettlementDto> ApproveSettlementAsync(ClaimsPrincipal user, int id, ExpenseWorkflowActionDto? action, CancellationToken ct = default);
        Task<DriverSettlementDto> RejectSettlementAsync(ClaimsPrincipal user, int id, ExpenseWorkflowActionDto action, CancellationToken ct = default);
        Task<DriverSettlementDto> CloseSettlementAsync(ClaimsPrincipal user, int id, ExpenseWorkflowActionDto? action, CancellationToken ct = default);
        Task<List<SettlementApprovalHistoryDto>> GetSettlementHistoryAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<List<DriverSettlementDetailDto>> GetSettlementDetailsAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<SettlementBreakdownDto> GetSettlementStatementAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);

        // Settlement Payments
        Task<ExpensePagedResponseDto<SettlementPaymentDto>> GetSettlementPaymentsAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<SettlementPaymentDto> GetSettlementPaymentByIdAsync(ClaimsPrincipal user, int id, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<SettlementPaymentDto>> GetPaymentsBySettlementAsync(ClaimsPrincipal user, int settlementId, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<SettlementPaymentDto>> GetPaymentsByDriverAsync(ClaimsPrincipal user, int driverId, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<SettlementPaymentDto> RecordDriverPayoutAsync(ClaimsPrincipal user, RecordSettlementPaymentDto dto, CancellationToken ct = default);
        Task<SettlementPaymentDto> RecordDriverRecoveryAsync(ClaimsPrincipal user, RecordSettlementPaymentDto dto, CancellationToken ct = default);
        Task<SettlementPaymentDto> ReverseSettlementPaymentAsync(ClaimsPrincipal user, int paymentId, ExpenseWorkflowActionDto action, CancellationToken ct = default);
        Task<List<SettlementPaymentDto>> GetPaymentHistoryAsync(ClaimsPrincipal user, int? settlementId, int? driverId, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<OutstandingDriverBalanceDto>> GetOutstandingDriverBalancesAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);

        // Reports
        Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetTripExpenseReportAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<DriverExpenseReportDto>> GetDriverExpenseReportAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<ExpenseCategoryReportDto>> GetExpenseCategoryReportAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<TripExpenseDetailDto>> GetPendingExpenseApprovalReportAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<DriverAdvanceDto>> GetDriverAdvanceReportAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<AdvanceUtilizationReportDto>> GetAdvanceUtilizationReportAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<DriverSettlementDto>> GetDriverSettlementReportAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<DriverSettlementDto>> GetDriverPayableReportAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<DriverSettlementDto>> GetDriverRecoverableReportAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<SettlementPaymentDto>> GetSettlementPaymentReportAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<BranchExpenseReportDto>> GetBranchExpenseReportAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
        Task<ExpensePagedResponseDto<MonthlyExpenseReportDto>> GetMonthlyExpenseReportAsync(ClaimsPrincipal user, LogisticsExpenseQueryDto query, CancellationToken ct = default);
    }
}
