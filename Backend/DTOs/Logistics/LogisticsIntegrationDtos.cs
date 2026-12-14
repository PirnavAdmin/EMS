using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class PayrollTransferPreviewRequestDto
    {
        [Required]
        public string SourceType { get; set; } = "DRIVER_SETTLEMENT";
        [Range(1, int.MaxValue)]
        public int SourceId { get; set; }
        [Required]
        public string TransferType { get; set; } = "EARNING";
        [Required, MaxLength(16)]
        public string PayrollPeriod { get; set; } = string.Empty; // yyyy-MM
    }

    public class PayrollTransferRequestDto : PayrollTransferPreviewRequestDto
    {
        [MaxLength(500)]
        public string? Notes { get; set; }
    }

    public class PayrollTransferPreviewDto
    {
        public int OrganizationId { get; set; }
        public int DriverProfileId { get; set; }
        public string EmployeeId { get; set; } = string.Empty;
        public string EmployeeName { get; set; } = string.Empty;
        public string SourceType { get; set; } = string.Empty;
        public int SourceId { get; set; }
        public string SourceReference { get; set; } = string.Empty;
        public string TransferType { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string PayrollMonth { get; set; } = string.Empty;
        public int PayrollYear { get; set; }
        public string PayrollPeriod { get; set; } = string.Empty;
        public bool AlreadyTransferred { get; set; }
        public bool IsEligible { get; set; }
        public string? EligibilityMessage { get; set; }
    }

    public class PayrollTransferLogDto
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int DriverProfileId { get; set; }
        public string EmployeeId { get; set; } = string.Empty;
        public string SourceType { get; set; } = string.Empty;
        public int SourceId { get; set; }
        public string TransferType { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string PayrollMonth { get; set; } = string.Empty;
        public int PayrollYear { get; set; }
        public string PayrollPeriod { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string ReferenceNumber { get; set; } = string.Empty;
        public int? PaySlipId { get; set; }
        public int AttemptCount { get; set; }
        public DateTime? LastAttemptAt { get; set; }
        public DateTime? TransferredAt { get; set; }
        public string? FailureReason { get; set; }
        public string? Notes { get; set; }
        public bool WasDuplicate { get; set; }
    }

    public class GenerateEwayBillRequestDto
    {
        [Required]
        public string DocumentType { get; set; } = "INVOICE"; // INVOICE | SHIPMENT | TRIP
        [Range(1, int.MaxValue)]
        public int DocumentId { get; set; }
        [MaxLength(64)]
        public string? VehicleNumber { get; set; }
        [Range(0, 100000)]
        public decimal? DistanceKm { get; set; }
    }

    public class CancelEwayBillRequestDto
    {
        [Required, MaxLength(300)]
        public string Reason { get; set; } = string.Empty;
    }

    public class EwayBillRecordDto
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public string DocumentType { get; set; } = string.Empty;
        public int DocumentId { get; set; }
        public int? BookingId { get; set; }
        public int? TripId { get; set; }
        public int? ShipmentId { get; set; }
        public int? InvoiceId { get; set; }
        public string Provider { get; set; } = string.Empty;
        public string RequestReference { get; set; } = string.Empty;
        public string? EwayBillNumber { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime? GeneratedAt { get; set; }
        public DateTime? ValidFrom { get; set; }
        public DateTime? ValidUntil { get; set; }
        public int RetryCount { get; set; }
        public int MaxRetries { get; set; }
        public DateTime? LastAttemptAt { get; set; }
        public int? LastStatusCode { get; set; }
        public string? FailureCode { get; set; }
        public string? FailureReason { get; set; }
        public DateTime? CancelledAt { get; set; }
        public string? CancellationReason { get; set; }
    }
}
