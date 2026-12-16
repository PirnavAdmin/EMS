using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.Models.Logistics
{
    public class ProofOfDelivery
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int TripId { get; set; }
        public int ConsignmentId { get; set; }
        public int? TripStopId { get; set; }
        public int? RecordedByDriverProfileId { get; set; }
        public int? PodOtpChallengeId { get; set; }

        [Required, MaxLength(64)]
        public string ClientOperationId { get; set; } = string.Empty;

        [Required, MaxLength(30)]
        public string DeliveryOutcome { get; set; } = "Delivered"; // Delivered | PartialDelivery | Rejected | Failed

        [Required, MaxLength(120)]
        public string RecipientName { get; set; } = string.Empty;

        [MaxLength(30)]
        public string? RecipientPhone { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public bool OtpVerified { get; set; }
        public bool SignatureCaptured { get; set; }
        public decimal? DeliveredLatitude { get; set; }
        public decimal? DeliveredLongitude { get; set; }
        public DateTime DeliveredAtUtc { get; set; }
        public bool IsDeleted { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public Trip? Trip { get; set; }
        public Consignment? Consignment { get; set; }
        public TripStop? TripStop { get; set; }
        public LogisticsDriverProfile? RecordedByDriverProfile { get; set; }
        public PodOtpChallenge? PodOtpChallenge { get; set; }
        public ICollection<PodItem> Items { get; set; } = new List<PodItem>();
        public ICollection<PodMedia> Media { get; set; } = new List<PodMedia>();
    }

    public class PodItem
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int ProofOfDeliveryId { get; set; }
        public int? BookingItemId { get; set; }

        [Required, MaxLength(200)]
        public string ItemDescription { get; set; } = string.Empty;

        public decimal ExpectedQuantity { get; set; }
        public decimal DeliveredQuantity { get; set; }
        public decimal ShortQuantity { get; set; }
        public decimal DamagedQuantity { get; set; }
        public decimal MissingQuantity { get; set; }

        [MaxLength(300)]
        public string? Remarks { get; set; }

        public ProofOfDelivery? ProofOfDelivery { get; set; }
    }

    public class PodMedia
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int ProofOfDeliveryId { get; set; }

        [Required, MaxLength(30)]
        public string MediaType { get; set; } = "Photo"; // Photo | Signature

        [Required, MaxLength(255)]
        public string OriginalFileName { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string ContentType { get; set; } = string.Empty;

        public long FileSizeBytes { get; set; }

        [Required, MaxLength(64)]
        public string Sha256Hash { get; set; } = string.Empty;

        [Required, MaxLength(300)]
        public string StorageKey { get; set; } = string.Empty;

        public DateTime CreatedAtUtc { get; set; }
        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        public ProofOfDelivery? ProofOfDelivery { get; set; }
    }

    public class PodOtpChallenge
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int TripId { get; set; }
        public int ConsignmentId { get; set; }

        [Required, MaxLength(30)]
        public string RecipientPhone { get; set; } = string.Empty;

        [Required, MaxLength(128)]
        public string OtpHash { get; set; } = string.Empty;

        [Required, MaxLength(64)]
        public string OtpSalt { get; set; } = string.Empty;

        public DateTime ExpiresAtUtc { get; set; }
        public int MaxAttempts { get; set; } = 5;
        public int AttemptCount { get; set; }

        [Required, MaxLength(20)]
        public string Status { get; set; } = "Pending"; // Pending | Verified | Expired | Locked | Consumed

        public DateTime? VerifiedAtUtc { get; set; }
        public DateTime? ConsumedAtUtc { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        public Trip? Trip { get; set; }
        public Consignment? Consignment { get; set; }
    }

    public class DeliveryException
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int TripId { get; set; }
        public int ConsignmentId { get; set; }
        public int? ProofOfDeliveryId { get; set; }

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [Required, MaxLength(40)]
        public string ExceptionType { get; set; } = string.Empty; // ShortDelivery | DamagedGoods | MissingItems | RecipientUnavailable | Refused | Delay | Other

        [Required, MaxLength(20)]
        public string Severity { get; set; } = "Medium"; // Low | Medium | High | Critical

        [Required, MaxLength(1000)]
        public string Description { get; set; } = string.Empty;

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Open"; // Open | Acknowledged | Resolved

        public int? LinkedTicketId { get; set; }
        [MaxLength(50)]
        public string? TicketNumber { get; set; }
        [Required, MaxLength(30)]
        public string TicketIntegrationStatus { get; set; } = "NotRequested"; // NotRequested | ConfigurationRequired | Disabled | Created | Failed
        [MaxLength(500)]
        public string? TicketIntegrationMessage { get; set; }

        public DateTime CreatedAtUtc { get; set; }
        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public Trip? Trip { get; set; }
        public Consignment? Consignment { get; set; }
        public ProofOfDelivery? ProofOfDelivery { get; set; }
    }

    public class OfflineSyncOperation
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int DriverProfileId { get; set; }

        [Required, MaxLength(64)]
        public string ClientOperationId { get; set; } = string.Empty;

        [Required, MaxLength(40)]
        public string OperationType { get; set; } = string.Empty;

        [Required, MaxLength(64)]
        public string PayloadHash { get; set; } = string.Empty;

        [Required, MaxLength(20)]
        public string Status { get; set; } = "Applied"; // Applied | Rejected | Conflict

        public int? ResultEntityId { get; set; }
        [MaxLength(500)]
        public string? ResultMessage { get; set; }
        public DateTime ProcessedAtUtc { get; set; }

        public LogisticsDriverProfile? DriverProfile { get; set; }
    }
}
