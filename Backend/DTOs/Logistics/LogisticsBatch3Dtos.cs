using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    // ================= STEP 7: GPS & LIVE TRACKING =================

    public sealed class GpsPointInputDto
    {
        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        public decimal Latitude { get; set; }
        public decimal Longitude { get; set; }
        public decimal? SpeedKmh { get; set; }
        public decimal? HeadingDegrees { get; set; }
        public decimal? AccuracyMeters { get; set; }

        [Required]
        public DateTime RecordedAtUtc { get; set; }
    }

    public sealed class BatchGpsIngestionDto
    {
        [Required, MinLength(1)]
        public List<GpsPointInputDto> Points { get; set; } = new();
    }

    public sealed class BatchGpsPointResultDto
    {
        public string ClientOperationId { get; set; } = string.Empty;
        public string Outcome { get; set; } = string.Empty; // Applied | Duplicate | OutOfOrder | Rejected
        public int? GpsPointId { get; set; }
        public string? Error { get; set; }
    }

    public sealed class BatchGpsIngestionResultDto
    {
        public int TripId { get; set; }
        public int AcceptedCount { get; set; }
        public int DuplicateCount { get; set; }
        public int OutOfOrderCount { get; set; }
        public int RejectedCount { get; set; }
        public List<BatchGpsPointResultDto> Results { get; set; } = new();
    }

    public sealed class CreateGeofenceDto
    {
        public int? LocationId { get; set; }

        [Required, MaxLength(120)]
        public string Name { get; set; } = string.Empty;

        public decimal CenterLatitude { get; set; }
        public decimal CenterLongitude { get; set; }
        public decimal RadiusMeters { get; set; }
    }

    public sealed class TripLiveTrackingDto
    {
        public int TripId { get; set; }
        public string TripNumber { get; set; } = string.Empty;
        public string TripStatus { get; set; } = string.Empty;
        public string TrackingStatus { get; set; } = "Unknown"; // Unknown | Active | Stale
        public decimal? LatestLatitude { get; set; }
        public decimal? LatestLongitude { get; set; }
        public decimal? LatestSpeedKmh { get; set; }
        public DateTime? LatestRecordedAtUtc { get; set; }
        public DateTime? LastReceivedAtUtc { get; set; }
        public DateTime? MarkedStaleAtUtc { get; set; }
    }

    // ================= STEP 8: POD & OFFLINE SYNC =================

    public sealed class PodItemInputDto
    {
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
    }

    public sealed class SubmitPodDto
    {
        [Required, MaxLength(64)]
        public string ClientOperationId { get; set; } = string.Empty;

        [Required]
        public int ConsignmentId { get; set; }

        public int? TripStopId { get; set; }

        [Required, MaxLength(30)]
        public string DeliveryOutcome { get; set; } = "Delivered"; // Delivered | PartialDelivery | Rejected | Failed

        [Required, MaxLength(120)]
        public string RecipientName { get; set; } = string.Empty;

        [MaxLength(30)]
        public string? RecipientPhone { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public int? PodOtpChallengeId { get; set; }
        public bool SignatureCaptured { get; set; }
        public decimal? DeliveredLatitude { get; set; }
        public decimal? DeliveredLongitude { get; set; }
        public DateTime? DeliveredAtUtc { get; set; }

        public List<PodItemInputDto> Items { get; set; } = new();
    }

    public sealed class IssuePodOtpDto
    {
        [Required]
        public int ConsignmentId { get; set; }

        [Required, MaxLength(30)]
        public string RecipientPhone { get; set; } = string.Empty;
    }

    public sealed class VerifyPodOtpDto
    {
        [Required]
        public int ChallengeId { get; set; }

        [Required, MaxLength(12)]
        public string OtpCode { get; set; } = string.Empty;
    }

    public sealed class PodOtpIssueResultDto
    {
        public int ChallengeId { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
        public int MaxAttempts { get; set; }
        public string DeliveryChannelStatus { get; set; } = "Issued";
    }

    public sealed class PodOtpVerifyResultDto
    {
        public int ChallengeId { get; set; }
        public bool Verified { get; set; }
        public string Status { get; set; } = string.Empty;
        public int RemainingAttempts { get; set; }
    }

    public sealed class PodMediaResponseDto
    {
        public int Id { get; set; }
        public int ProofOfDeliveryId { get; set; }
        public string MediaType { get; set; } = string.Empty;
        public string OriginalFileName { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
        public string Sha256Hash { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
    }

    public sealed class CreateDeliveryExceptionDto
    {
        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [Required]
        public int TripId { get; set; }

        [Required]
        public int ConsignmentId { get; set; }

        public int? ProofOfDeliveryId { get; set; }

        [Required, MaxLength(40)]
        public string ExceptionType { get; set; } = string.Empty;

        [Required, MaxLength(20)]
        public string Severity { get; set; } = "Medium";

        [Required, MaxLength(1000)]
        public string Description { get; set; } = string.Empty;

        public bool CreateEmsTicket { get; set; }
    }

    public sealed class OfflineSyncOperationInputDto
    {
        [Required, MaxLength(64)]
        public string ClientOperationId { get; set; } = string.Empty;

        [Required, MaxLength(40)]
        public string OperationType { get; set; } = string.Empty; // GpsPoint | StopArrival | StopPickup | SubmitPod | ReportException

        public int TripId { get; set; }
        public int? TripStopId { get; set; }
        public GpsPointInputDto? GpsPoint { get; set; }
        public StopArrivalDto? StopArrival { get; set; }
        public ConfirmStopPickupDto? StopPickup { get; set; }
        public SubmitPodDto? Pod { get; set; }
        public CreateDeliveryExceptionDto? Exception { get; set; }
    }

    public sealed class OfflineSyncBatchDto
    {
        [Required, MinLength(1)]
        public List<OfflineSyncOperationInputDto> Operations { get; set; } = new();
    }

    public sealed class OfflineSyncItemResultDto
    {
        public string ClientOperationId { get; set; } = string.Empty;
        public string OperationType { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty; // Applied | Duplicate | Conflict | Rejected
        public int? ResultEntityId { get; set; }
        public string? Message { get; set; }
    }

    public sealed class OfflineSyncBatchResultDto
    {
        public int AppliedCount { get; set; }
        public int DuplicateCount { get; set; }
        public int ConflictCount { get; set; }
        public int RejectedCount { get; set; }
        public List<OfflineSyncItemResultDto> Results { get; set; } = new();
    }

    // ================= STEP 9: TICKET ADAPTER =================

    public sealed class LogisticsTicketCreateRequest
    {
        public int OrganizationId { get; set; }
        public string OrganizationCode { get; set; } = string.Empty;
        public int DeliveryExceptionId { get; set; }
        public int TripId { get; set; }
        public int ConsignmentId { get; set; }
        public string ExceptionType { get; set; } = string.Empty;
        public string Severity { get; set; } = "Medium";
        public string Description { get; set; } = string.Empty;
    }

    public sealed class LogisticsTicketCreateResult
    {
        public string Status { get; set; } = "Disabled"; // Created | Disabled | ConfigurationRequired | Failed
        public int? TicketId { get; set; }
        public string? TicketNumber { get; set; }
        public string Message { get; set; } = string.Empty;
    }
}
