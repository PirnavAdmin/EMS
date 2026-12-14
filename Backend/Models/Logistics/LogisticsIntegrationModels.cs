using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_payroll_transfer_logs")]
    public class PayrollTransferLog : LogisticsBaseEntity
    {
        public int DriverProfileId { get; set; }

        [Required, MaxLength(64)]
        public string EmployeeId { get; set; } = string.Empty;

        [Required, MaxLength(40)]
        public string SourceType { get; set; } = "DRIVER_SETTLEMENT";

        public int SourceId { get; set; }

        [Required, MaxLength(24)]
        public string TransferType { get; set; } = "EARNING"; // EARNING | DEDUCTION

        [Column(TypeName = "decimal(14,2)")]
        public decimal Amount { get; set; }

        [Required, MaxLength(24)]
        public string PayrollMonth { get; set; } = string.Empty;

        public int PayrollYear { get; set; }

        [Required, MaxLength(16)]
        public string PayrollPeriod { get; set; } = string.Empty; // yyyy-MM

        [Required, MaxLength(24)]
        public string Status { get; set; } = "PENDING"; // PENDING | TRANSFERRED | FAILED

        [Required, MaxLength(64)]
        public string ReferenceNumber { get; set; } = string.Empty;

        public int? PaySlipId { get; set; }

        public int AttemptCount { get; set; } = 0;

        public DateTime? LastAttemptAt { get; set; }

        public DateTime? TransferredAt { get; set; }

        [MaxLength(500)]
        public string? FailureReason { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }
    }

    [Table("logistics_eway_bills")]
    public class EwayBillRecord : LogisticsSoftDeletableEntity
    {
        [Required, MaxLength(32)]
        public string DocumentType { get; set; } = "INVOICE"; // INVOICE | SHIPMENT | TRIP

        public int DocumentId { get; set; }

        public int? BookingId { get; set; }
        public int? TripId { get; set; }
        public int? ShipmentId { get; set; }
        public int? InvoiceId { get; set; }

        [Required, MaxLength(64)]
        public string Provider { get; set; } = "MOCK";

        [Required, MaxLength(64)]
        public string RequestReference { get; set; } = string.Empty;

        [MaxLength(64)]
        public string? EwayBillNumber { get; set; }

        [Required, MaxLength(32)]
        public string Status { get; set; } = "PENDING"; // PENDING | GENERATED | FAILED | CANCELLED

        public DateTime? GeneratedAt { get; set; }
        public DateTime? ValidFrom { get; set; }
        public DateTime? ValidUntil { get; set; }

        public int RetryCount { get; set; } = 0;
        public int MaxRetries { get; set; } = 3;
        public DateTime? LastAttemptAt { get; set; }
        public int? LastStatusCode { get; set; }

        [MaxLength(64)]
        public string? FailureCode { get; set; }

        [MaxLength(500)]
        public string? FailureReason { get; set; }

        [MaxLength(1000)]
        public string? SanitizedRequestSummary { get; set; }

        [MaxLength(1000)]
        public string? SanitizedResponseSummary { get; set; }

        public DateTime? CancelledAt { get; set; }

        [MaxLength(300)]
        public string? CancellationReason { get; set; }
    }

    [Table("logistics_customer_portal_users")]
    public class CustomerPortalUser : LogisticsSoftDeletableEntity
    {
        public int CustomerId { get; set; }

        [Required, MaxLength(150)]
        public string Email { get; set; } = string.Empty;

        [Required, MaxLength(255)]
        public string PasswordHash { get; set; } = string.Empty;

        [Required, MaxLength(150)]
        public string FullName { get; set; } = string.Empty;

        [MaxLength(32)]
        public string? Phone { get; set; }

        public DateTime? LastLoginAt { get; set; }
    }
}
