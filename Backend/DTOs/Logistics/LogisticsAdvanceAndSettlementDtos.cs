using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    // ================= C. DRIVER ADVANCES & ADJUSTMENTS =================

    public class RequestDriverAdvanceDto
    {
        [Required]
        [Range(1, int.MaxValue)]
        public int DriverId { get; set; }

        public int? TripId { get; set; }
        public int? VehicleId { get; set; }
        public int? BranchId { get; set; }
        public DateTime? AdvanceDate { get; set; }

        [Required]
        [Range(0.01, 999999999)]
        public decimal RequestedAmount { get; set; }

        [MaxLength(16)]
        public string? CurrencyCode { get; set; }

        [MaxLength(32)]
        public string? PaymentMode { get; set; } = "CASH";

        [MaxLength(500)]
        public string? Purpose { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }
    }

    public class UpdateDriverAdvanceDto : RequestDriverAdvanceDto
    {
    }

    public class ApproveDriverAdvanceDto
    {
        [Range(0.01, 999999999)]
        public decimal? ApprovedAmount { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }
    }

    public class IssueDriverAdvanceDto
    {
        [Range(0.01, 999999999)]
        public decimal? IssuedAmount { get; set; }

        [Required]
        [MaxLength(32)]
        public string PaymentMode { get; set; } = "BANK_TRANSFER";

        [MaxLength(120)]
        public string? PaymentReference { get; set; }

        public int? SupportingDocumentId { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }
    }

    public class DriverAdvanceDto
    {
        public int Id { get; set; }
        public string AdvanceNumber { get; set; } = string.Empty;
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public int? TripId { get; set; }
        public string? TripNumber { get; set; }
        public int DriverId { get; set; }
        public string DriverName { get; set; } = string.Empty;
        public int? VehicleId { get; set; }
        public string? VehicleNumber { get; set; }
        public DateTime AdvanceDate { get; set; }
        public decimal RequestedAmount { get; set; }
        public decimal ApprovedAmount { get; set; }
        public decimal IssuedAmount { get; set; }
        public decimal AdjustedAmount { get; set; }
        public decimal AvailableBalance { get; set; }
        public string CurrencyCode { get; set; } = "INR";
        public string PaymentMode { get; set; } = "CASH";
        public string? PaymentReference { get; set; }
        public int? SupportingDocumentId { get; set; }
        public int? ActiveSettlementId { get; set; }
        public string? Purpose { get; set; }
        public string Status { get; set; } = string.Empty;
        public string? RequestedBy { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? IssuedBy { get; set; }
        public DateTime? IssuedAt { get; set; }
        public string? RejectionReason { get; set; }
        public string? Remarks { get; set; }
    }

    public class DriverAdvanceBalanceDto
    {
        public int DriverId { get; set; }
        public string DriverName { get; set; } = string.Empty;
        public decimal TotalRequested { get; set; }
        public decimal TotalApproved { get; set; }
        public decimal TotalIssuedAdvances { get; set; }
        public decimal TotalAdvanceAdjustments { get; set; }
        public decimal AvailableAdvanceBalance { get; set; }
        public int ActiveAdvancesCount { get; set; }
    }

    public class CreateAdvanceAdjustmentDto
    {
        [Required]
        [Range(1, int.MaxValue)]
        public int DriverAdvanceId { get; set; }

        [Required]
        [Range(1, int.MaxValue)]
        public int TripExpenseId { get; set; }

        [Range(0.01, 999999999)]
        public decimal? AdjustmentAmount { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }
    }

    public class AdvanceAdjustmentDto
    {
        public int Id { get; set; }
        public int DriverAdvanceId { get; set; }
        public string AdvanceNumber { get; set; } = string.Empty;
        public int? TripExpenseId { get; set; }
        public string? ExpenseNumber { get; set; }
        public int? SettlementId { get; set; }
        public string AdjustmentType { get; set; } = string.Empty;
        public decimal AdjustmentAmount { get; set; }
        public DateTime AdjustmentDate { get; set; }
        public bool IsReversed { get; set; }
        public DateTime? ReversedAt { get; set; }
        public string? ReversedBy { get; set; }
        public string? ReversalReason { get; set; }
        public string? Remarks { get; set; }
        public string? CreatedBy { get; set; }
    }

    // ================= E & F. DRIVER SETTLEMENTS & PAYMENTS =================

    public class GenerateSettlementRequestDto
    {
        [Required]
        [Range(1, int.MaxValue)]
        public int DriverId { get; set; }

        public int? TripId { get; set; }
        public int? VehicleId { get; set; }
        public int? BranchId { get; set; }
        public DateTime? SettlementDate { get; set; }
        public DateTime? PeriodFrom { get; set; }
        public DateTime? PeriodTo { get; set; }

        [Range(0, 999999999)]
        public decimal OtherRecoveries { get; set; }

        [Range(0, 999999999)]
        public decimal AdditionalPayables { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public bool SubmitImmediately { get; set; } = false;
    }

    public class UpdateDraftSettlementDto
    {
        [Range(0, 999999999)]
        public decimal OtherRecoveries { get; set; }

        [Range(0, 999999999)]
        public decimal AdditionalPayables { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }
    }

    public class DriverSettlementDetailDto
    {
        public int Id { get; set; }
        public int SettlementId { get; set; }
        public string DetailType { get; set; } = string.Empty;
        public int? ReferenceId { get; set; }
        public string Description { get; set; } = string.Empty;
        public decimal DebitAmount { get; set; }
        public decimal CreditAmount { get; set; }
        public string CurrencyCode { get; set; } = "INR";
    }

    public class SettlementApprovalHistoryDto
    {
        public int Id { get; set; }
        public int SettlementId { get; set; }
        public string Action { get; set; } = string.Empty;
        public string? PreviousStatus { get; set; }
        public string? NewStatus { get; set; }
        public string ActionBy { get; set; } = string.Empty;
        public DateTime ActionAt { get; set; }
        public string? Comments { get; set; }
    }

    public class DriverSettlementDto
    {
        public int Id { get; set; }
        public string SettlementNumber { get; set; } = string.Empty;
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public int? TripId { get; set; }
        public string? TripNumber { get; set; }
        public int DriverId { get; set; }
        public string DriverName { get; set; } = string.Empty;
        public int? VehicleId { get; set; }
        public string? VehicleNumber { get; set; }
        public DateTime SettlementDate { get; set; }
        public DateTime? PeriodFrom { get; set; }
        public DateTime? PeriodTo { get; set; }
        public decimal TotalApprovedExpenses { get; set; }
        public decimal CompanyPaidExpenses { get; set; }
        public decimal TotalAdvancesIssued { get; set; }
        public decimal TotalAdvanceAdjustments { get; set; }
        public decimal OtherRecoveries { get; set; }
        public decimal AdditionalPayables { get; set; }
        public decimal NetPayable { get; set; }
        public decimal NetRecoverable { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal RecoveredAmount { get; set; }
        public decimal OutstandingPayable { get; set; }
        public decimal OutstandingRecoverable { get; set; }
        public string CurrencyCode { get; set; } = "INR";
        public string SettlementStatus { get; set; } = string.Empty;
        public string PaymentStatus { get; set; } = string.Empty;
        public string FormulaExplanation { get; set; } =
            "NetDriverBalance = TotalApprovedExpenses (Driver-Paid) + AdditionalPayables - TotalAdvancesIssued - OtherRecoveries";
        public string? SubmittedBy { get; set; }
        public DateTime? SubmittedAt { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? RejectionReason { get; set; }
        public string? ClosedBy { get; set; }
        public DateTime? ClosedAt { get; set; }
        public string? Remarks { get; set; }
        public List<DriverSettlementDetailDto> Details { get; set; } = new();
    }

    public class SettlementBreakdownDto
    {
        public DriverSettlementDto Summary { get; set; } = new();
        public List<TripExpenseDetailDto> DriverPaidExpenses { get; set; } = new();
        public List<TripExpenseDetailDto> CompanyPaidExpenses { get; set; } = new();
        public List<DriverAdvanceDto> AdvancesIncluded { get; set; } = new();
        public List<AdvanceAdjustmentDto> AdvanceAdjustmentsIncluded { get; set; } = new();
        public List<SettlementPaymentDto> Payments { get; set; } = new();
    }

    public class RecordSettlementPaymentDto
    {
        [Required]
        [Range(1, int.MaxValue)]
        public int SettlementId { get; set; }

        public DateTime? PaymentDate { get; set; }

        [Required]
        [Range(0.01, 999999999)]
        public decimal Amount { get; set; }

        [Required]
        [MaxLength(32)]
        public string PaymentMode { get; set; } = "BANK_TRANSFER";

        [MaxLength(120)]
        public string? TransactionReference { get; set; }

        [MaxLength(120)]
        public string? BankReference { get; set; }

        public int? ProofDocumentId { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }
    }

    public class SettlementPaymentDto
    {
        public int Id { get; set; }
        public int SettlementId { get; set; }
        public string SettlementNumber { get; set; } = string.Empty;
        public int DriverId { get; set; }
        public string DriverName { get; set; } = string.Empty;
        public string PaymentNumber { get; set; } = string.Empty;
        public DateTime PaymentDate { get; set; }
        public string PaymentType { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string PaymentMode { get; set; } = string.Empty;
        public string? TransactionReference { get; set; }
        public string? BankReference { get; set; }
        public int? ProofDocumentId { get; set; }
        public string Status { get; set; } = string.Empty;
        public string PaidBy { get; set; } = string.Empty;
        public string? ReversedBy { get; set; }
        public DateTime? ReversedAt { get; set; }
        public string? ReversalReason { get; set; }
        public string? Remarks { get; set; }
    }

    public class OutstandingDriverBalanceDto
    {
        public int DriverId { get; set; }
        public string DriverName { get; set; } = string.Empty;
        public int SettlementCount { get; set; }
        public decimal TotalNetPayable { get; set; }
        public decimal TotalPaid { get; set; }
        public decimal OutstandingPayable { get; set; }
        public decimal TotalNetRecoverable { get; set; }
        public decimal TotalRecovered { get; set; }
        public decimal OutstandingRecoverable { get; set; }
        public decimal AvailableAdvanceBalance { get; set; }
    }

    // ================= DASHBOARD & REPORTS =================

    public class ExpensesDashboardDto
    {
        public ExpenseStatisticsDto ExpenseSummary { get; set; } = new();
        public DriverAdvanceSummaryDto AdvanceSummary { get; set; } = new();
        public SettlementSummaryMetricsDto SettlementSummary { get; set; } = new();
        public PendingApprovalsSummaryDto PendingApprovals { get; set; } = new();
        public List<OutstandingDriverBalanceDto> DriverPayableRecoverableSummary { get; set; } = new();
        public List<TripExpenseDetailDto> RecentExpenses { get; set; } = new();
        public List<DriverSettlementDto> RecentSettlements { get; set; } = new();
        public string CurrencyCode { get; set; } = "INR";
    }

    public class DriverAdvanceSummaryDto
    {
        public int TotalRequests { get; set; }
        public decimal TotalRequestedAmount { get; set; }
        public decimal TotalApprovedAmount { get; set; }
        public decimal TotalIssuedAmount { get; set; }
        public decimal TotalAdjustedAmount { get; set; }
        public decimal TotalUnadjustedBalance { get; set; }
    }

    public class SettlementSummaryMetricsDto
    {
        public int TotalSettlements { get; set; }
        public int ClosedSettlements { get; set; }
        public decimal TotalApprovedExpenses { get; set; }
        public decimal TotalAdvancesIssued { get; set; }
        public decimal TotalNetPayable { get; set; }
        public decimal TotalNetRecoverable { get; set; }
        public decimal TotalPaidOut { get; set; }
        public decimal TotalRecovered { get; set; }
        public decimal OutstandingPayable { get; set; }
        public decimal OutstandingRecoverable { get; set; }
    }

    public class PendingApprovalsSummaryDto
    {
        public int PendingExpensesCount { get; set; }
        public decimal PendingExpensesAmount { get; set; }
        public int PendingAdvancesCount { get; set; }
        public decimal PendingAdvancesAmount { get; set; }
        public int PendingSettlementsCount { get; set; }
        public decimal PendingSettlementsPayableAmount { get; set; }
    }

    public class DriverExpenseReportDto
    {
        public int DriverId { get; set; }
        public string DriverName { get; set; } = string.Empty;
        public int ExpenseCount { get; set; }
        public decimal DriverPaidAmount { get; set; }
        public decimal CompanyPaidAmount { get; set; }
        public decimal TotalExpenseAmount { get; set; }
        public decimal ApprovedAmount { get; set; }
        public decimal PendingAmount { get; set; }
    }

    public class ExpenseCategoryReportDto
    {
        public int? CategoryId { get; set; }
        public string ExpenseType { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public int ExpenseCount { get; set; }
        public decimal BaseAmount { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal TotalAmount { get; set; }
    }

    public class AdvanceUtilizationReportDto
    {
        public int DriverAdvanceId { get; set; }
        public string AdvanceNumber { get; set; } = string.Empty;
        public int DriverId { get; set; }
        public string DriverName { get; set; } = string.Empty;
        public int? TripId { get; set; }
        public string? TripNumber { get; set; }
        public DateTime AdvanceDate { get; set; }
        public decimal IssuedAmount { get; set; }
        public decimal AdjustedAmount { get; set; }
        public decimal UnusedBalance { get; set; }
        public decimal UtilizationPercentage { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    public class BranchExpenseReportDto
    {
        public int BranchId { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public int ExpenseCount { get; set; }
        public decimal TotalExpenses { get; set; }
        public decimal ApprovedExpenses { get; set; }
        public decimal AdvancesIssued { get; set; }
        public decimal SettlementNetPayable { get; set; }
    }

    public class MonthlyExpenseReportDto
    {
        public string Period { get; set; } = string.Empty;
        public int ExpenseCount { get; set; }
        public decimal TotalExpenses { get; set; }
        public decimal ApprovedExpenses { get; set; }
        public decimal AdvancesIssued { get; set; }
        public decimal SettlementsPayable { get; set; }
        public decimal SettlementsRecoverable { get; set; }
    }
}
