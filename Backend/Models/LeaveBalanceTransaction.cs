using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models
{
    /// <summary>
    /// Immutable leave balance transaction ledger supporting automatic attendance
    /// half-day leave deductions, reversals, and idempotency guarantees.
    /// Historical rows are never deleted; reversals append a new transaction row.
    /// </summary>
    [Table("leavebalancetransactions")]
    public class LeaveBalanceTransaction
    {
        [Key]
        public int Id { get; set; }

        public int? OrganizationId { get; set; }

        [MaxLength(100)]
        public string? BranchId { get; set; }

        [Required]
        [MaxLength(255)]
        public string EmployeeId { get; set; } = string.Empty;

        public int? AttendanceId { get; set; }

        public DateTime AttendanceDate { get; set; }

        public int LeaveYear { get; set; }

        public int LeaveMonth { get; set; }

        /// <summary>
        /// Leave category used for the deduction. Null when the tenant uses the
        /// pooled EmployeeMonthlyLeaveBalance without a configured auto-deduction leave category.
        /// </summary>
        [MaxLength(100)]
        public string? LeaveCategory { get; set; }

        /// <summary>
        /// Transaction type: "Deduction", "Reversal", or "DeductionFailed".
        /// </summary>
        [Required]
        [MaxLength(32)]
        public string TransactionType { get; set; } = "Deduction";

        /// <summary>Total days represented by this transaction (e.g., 0.50).</summary>
        [Column(TypeName = "decimal(5,2)")]
        public decimal Days { get; set; }

        /// <summary>Paid leave days deducted from (or restored to) RemainingLeaves.</summary>
        [Column(TypeName = "decimal(5,2)")]
        public decimal PaidDaysDeducted { get; set; }

        /// <summary>Unpaid LOP days recorded (or reversed) when paid balance was insufficient.</summary>
        [Column(TypeName = "decimal(5,2)")]
        public decimal LopDaysDeducted { get; set; }

        [Column(TypeName = "decimal(10,2)")]
        public decimal BalanceBefore { get; set; }

        [Column(TypeName = "decimal(10,2)")]
        public decimal BalanceAfter { get; set; }

        /// <summary>Source of the transaction, e.g., "AutoAttendance".</summary>
        [Required]
        [MaxLength(64)]
        public string Source { get; set; } = "AutoAttendance";

        /// <summary>For Reversal rows, points to the original Deduction transaction ID.</summary>
        public int? ReversalOfTransactionId { get; set; }

        /// <summary>True once a Deduction row has been reversed by a subsequent Reversal row.</summary>
        public bool IsReversed { get; set; } = false;

        [MaxLength(500)]
        public string? Reason { get; set; }

        /// <summary>Unique idempotency key preventing duplicate concurrent deductions for the same employee/date/event.</summary>
        [Required]
        [MaxLength(160)]
        public string IdempotencyKey { get; set; } = string.Empty;

        [MaxLength(255)]
        public string? CreatedBy { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
