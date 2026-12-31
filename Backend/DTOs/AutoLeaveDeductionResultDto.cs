namespace EmployeeManagementSystem.DTOs
{
    /// <summary>
    /// Outcome returned when reconciling automatic Half-Day Leave deduction or reversal
    /// for an attendance record.
    /// </summary>
    public class AutoLeaveDeductionResultDto
    {
        /// <summary>True if a 0.5-day paid leave balance deduction is currently applied/newly applied.</summary>
        public bool DeductionApplied { get; set; }

        /// <summary>True if the 0.5-day deduction was recorded as unpaid LOP due to insufficient balance.</summary>
        public bool LopApplied { get; set; }

        /// <summary>True if an existing automatic deduction was reversed by this operation.</summary>
        public bool Reversed { get; set; }

        /// <summary>
        /// Machine-readable outcome code:
        /// "Deducted", "AlreadyDeducted", "Reversed", "InsufficientBalanceLop",
        /// "SkippedHoliday", "SkippedWeeklyOff", "SkippedApprovedLeave", "NoAction", "Failed".
        /// </summary>
        public string Outcome { get; set; } = "NoAction";

        public decimal Days { get; set; }

        public decimal PaidDaysDeducted { get; set; }

        public decimal LopDaysDeducted { get; set; }

        public decimal? RemainingBalance { get; set; }

        public decimal? UsedLeaves { get; set; }

        public string Source { get; set; } = "AutoAttendance";

        /// <summary>Null when using the pooled monthly balance (no specific auto-deduction category configured).</summary>
        public string? LeaveCategory { get; set; }

        public int? TransactionId { get; set; }

        public string Message { get; set; } = string.Empty;
    }

    /// <summary>
    /// Public API representation of a leave balance transaction entry (deduction or reversal).
    /// </summary>
    public class LeaveBalanceTransactionDto
    {
        public int Id { get; set; }
        public string EmployeeId { get; set; } = string.Empty;
        public int? AttendanceId { get; set; }
        public DateTime AttendanceDate { get; set; }
        public int LeaveYear { get; set; }
        public int LeaveMonth { get; set; }
        public string? LeaveCategory { get; set; }
        public string TransactionType { get; set; } = string.Empty;
        public decimal Days { get; set; }
        public decimal PaidDaysDeducted { get; set; }
        public decimal LopDaysDeducted { get; set; }
        public decimal BalanceBefore { get; set; }
        public decimal BalanceAfter { get; set; }
        public string Source { get; set; } = string.Empty;
        public int? ReversalOfTransactionId { get; set; }
        public bool IsReversed { get; set; }
        public string? Reason { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }
}
