using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_expense_categories")]
    public class LogisticsExpenseCategory : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string CategoryCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        public string CategoryName { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? Description { get; set; }

        [Required]
        [MaxLength(32)]
        public string ExpenseType { get; set; } = "OTHER"; // FUEL, TOLL, PARKING, LOADING, FOOD, ACCOMMODATION, MAINTENANCE, DRIVER, OTHER

        public bool IsSystemDefined { get; set; }
        public bool RequiresReceipt { get; set; }
        public bool RequiresApproval { get; set; } = true;
        public decimal? DefaultApprovalLimit { get; set; }
    }

    [Table("logistics_driver_advances")]
    public class DriverAdvance : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string AdvanceNumber { get; set; } = string.Empty;

        public int? BranchId { get; set; }
        public int? TripId { get; set; }
        public int DriverProfileId { get; set; }
        public int? VehicleId { get; set; }

        public DateTime AdvanceDate { get; set; } = DateTime.UtcNow;
        public decimal RequestedAmount { get; set; }
        public decimal ApprovedAmount { get; set; }
        public decimal IssuedAmount { get; set; }
        public decimal AdjustedAmount { get; set; }

        [MaxLength(16)]
        public string CurrencyCode { get; set; } = "INR";

        [MaxLength(32)]
        public string PaymentMode { get; set; } = "CASH";

        [MaxLength(120)]
        public string? PaymentReference { get; set; }

        public int? SupportingDocumentId { get; set; }
        public int? ActiveSettlementId { get; set; }

        [MaxLength(500)]
        public string? Purpose { get; set; }

        [Required]
        [MaxLength(32)]
        public string Status { get; set; } = "REQUESTED"; // REQUESTED, APPROVED, REJECTED, ISSUED, PARTIALLY_ADJUSTED, FULLY_ADJUSTED, CANCELLED

        [MaxLength(150)]
        public string? RequestedBy { get; set; }

        [MaxLength(150)]
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }

        [MaxLength(150)]
        public string? RejectedBy { get; set; }
        public DateTime? RejectedAt { get; set; }

        [MaxLength(500)]
        public string? RejectionReason { get; set; }

        [MaxLength(150)]
        public string? IssuedBy { get; set; }
        public DateTime? IssuedAt { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public LogisticsTrip? Trip { get; set; }
        public DriverProfile? DriverProfile { get; set; }
        public Vehicle? Vehicle { get; set; }
        public ICollection<AdvanceAdjustment> Adjustments { get; set; } = new List<AdvanceAdjustment>();
    }

    [Table("logistics_advance_adjustments")]
    public class AdvanceAdjustment : LogisticsBaseEntity
    {
        public int DriverAdvanceId { get; set; }
        public int? TripExpenseId { get; set; }
        public int? SettlementId { get; set; }

        [Required]
        [MaxLength(32)]
        public string AdjustmentType { get; set; } = "EXPENSE_ADJUSTMENT"; // EXPENSE_ADJUSTMENT, SETTLEMENT_ADJUSTMENT, REVERSAL

        public decimal AdjustmentAmount { get; set; }
        public DateTime AdjustmentDate { get; set; } = DateTime.UtcNow;

        public bool IsReversed { get; set; }
        public DateTime? ReversedAt { get; set; }

        [MaxLength(150)]
        public string? ReversedBy { get; set; }

        [MaxLength(500)]
        public string? ReversalReason { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public DriverAdvance? DriverAdvance { get; set; }
        public TripExpense? TripExpense { get; set; }
        public DriverSettlement? Settlement { get; set; }
    }

    [Table("logistics_driver_settlements")]
    public class DriverSettlement : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string SettlementNumber { get; set; } = string.Empty;

        public int? BranchId { get; set; }
        public int? TripId { get; set; }
        public int DriverProfileId { get; set; }
        public int? VehicleId { get; set; }

        public DateTime SettlementDate { get; set; } = DateTime.UtcNow;
        public DateTime? PeriodFrom { get; set; }
        public DateTime? PeriodTo { get; set; }

        public decimal TotalApprovedExpenses { get; set; } // Driver-paid eligible expenses
        public decimal CompanyPaidExpenses { get; set; } // Informational company-paid trip expenses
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

        [MaxLength(16)]
        public string CurrencyCode { get; set; } = "INR";

        [Required]
        [MaxLength(32)]
        public string SettlementStatus { get; set; } = "DRAFT"; // DRAFT, SUBMITTED, APPROVED, REJECTED, CLOSED, CANCELLED

        [Required]
        [MaxLength(32)]
        public string PaymentStatus { get; set; } = "UNPAID"; // NO_BALANCE, UNPAID, PARTIAL, PAID, RECOVERY_PENDING, PARTIALLY_RECOVERED, SETTLED

        public int? SupportingDocumentId { get; set; }

        [MaxLength(150)]
        public string? SubmittedBy { get; set; }
        public DateTime? SubmittedAt { get; set; }

        [MaxLength(150)]
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }

        [MaxLength(150)]
        public string? RejectedBy { get; set; }
        public DateTime? RejectedAt { get; set; }

        [MaxLength(500)]
        public string? RejectionReason { get; set; }

        [MaxLength(150)]
        public string? ClosedBy { get; set; }
        public DateTime? ClosedAt { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public LogisticsTrip? Trip { get; set; }
        public DriverProfile? DriverProfile { get; set; }
        public Vehicle? Vehicle { get; set; }
        public ICollection<DriverSettlementDetail> Details { get; set; } = new List<DriverSettlementDetail>();
        public ICollection<SettlementPayment> Payments { get; set; } = new List<SettlementPayment>();
    }

    [Table("logistics_driver_settlement_details")]
    public class DriverSettlementDetail : LogisticsBaseEntity
    {
        public int SettlementId { get; set; }

        [Required]
        [MaxLength(32)]
        public string DetailType { get; set; } = string.Empty; // APPROVED_EXPENSE, COMPANY_EXPENSE, ADVANCE_ISSUED, ADVANCE_ADJUSTMENT, OTHER_RECOVERY, ADDITIONAL_PAYABLE, NET_BALANCE

        public int? ReferenceId { get; set; }

        [Required]
        [MaxLength(300)]
        public string Description { get; set; } = string.Empty;

        public decimal DebitAmount { get; set; }
        public decimal CreditAmount { get; set; }

        [MaxLength(16)]
        public string CurrencyCode { get; set; } = "INR";

        public DriverSettlement? Settlement { get; set; }
    }

    [Table("logistics_settlement_payments")]
    public class SettlementPayment : LogisticsSoftDeletableEntity
    {
        public int SettlementId { get; set; }
        public int DriverProfileId { get; set; }

        [Required]
        [MaxLength(64)]
        public string PaymentNumber { get; set; } = string.Empty;

        public DateTime PaymentDate { get; set; } = DateTime.UtcNow;

        [Required]
        [MaxLength(32)]
        public string PaymentType { get; set; } = "PAYOUT_TO_DRIVER"; // PAYOUT_TO_DRIVER, RECOVERY_FROM_DRIVER

        public decimal Amount { get; set; }

        [Required]
        [MaxLength(32)]
        public string PaymentMode { get; set; } = "BANK_TRANSFER";

        [MaxLength(120)]
        public string? TransactionReference { get; set; }

        [MaxLength(120)]
        public string? BankReference { get; set; }

        public int? ProofDocumentId { get; set; }

        [Required]
        [MaxLength(32)]
        public string Status { get; set; } = "COMPLETED"; // PENDING, COMPLETED, REVERSED

        [MaxLength(150)]
        public string PaidBy { get; set; } = string.Empty;

        [MaxLength(150)]
        public string? ReversedBy { get; set; }
        public DateTime? ReversedAt { get; set; }

        [MaxLength(500)]
        public string? ReversalReason { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public DriverSettlement? Settlement { get; set; }
        public DriverProfile? DriverProfile { get; set; }
    }

    [Table("logistics_expense_approval_histories")]
    public class ExpenseApprovalHistory : LogisticsBaseEntity
    {
        public int ExpenseId { get; set; }

        [Required]
        [MaxLength(64)]
        public string Action { get; set; } = string.Empty;

        [MaxLength(32)]
        public string? PreviousStatus { get; set; }

        [MaxLength(32)]
        public string? NewStatus { get; set; }

        [Required]
        [MaxLength(150)]
        public string ActionBy { get; set; } = string.Empty;

        public DateTime ActionAt { get; set; } = DateTime.UtcNow;

        [MaxLength(500)]
        public string? Comments { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public TripExpense? Expense { get; set; }
    }

    [Table("logistics_settlement_approval_histories")]
    public class SettlementApprovalHistory : LogisticsBaseEntity
    {
        public int SettlementId { get; set; }

        [Required]
        [MaxLength(64)]
        public string Action { get; set; } = string.Empty;

        [MaxLength(32)]
        public string? PreviousStatus { get; set; }

        [MaxLength(32)]
        public string? NewStatus { get; set; }

        [Required]
        [MaxLength(150)]
        public string ActionBy { get; set; } = string.Empty;

        public DateTime ActionAt { get; set; } = DateTime.UtcNow;

        [MaxLength(500)]
        public string? Comments { get; set; }

        public DriverSettlement? Settlement { get; set; }
    }
}
