using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.AttendanceSecurity
{
    [Table("attendancesecurityattempts")]
    public class AttendanceSecurityAttempt
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        [MaxLength(255)]
        public string EmployeeId { get; set; } = string.Empty;

        public int OrganizationId { get; set; }

        [MaxLength(100)]
        public string OrganizationCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(32)]
        public string AttendanceType { get; set; } = string.Empty; // CheckIn, CheckOut

        [Required]
        [MaxLength(32)]
        public string Platform { get; set; } = string.Empty; // Android, iOS, Web

        [Required]
        [MaxLength(128)]
        public string ChallengeNonce { get; set; } = string.Empty;

        public DateTime ChallengeCreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime ChallengeExpiresAt { get; set; }

        [MaxLength(128)]
        public string? RequestHashExpected { get; set; }

        [MaxLength(128)]
        public string? AuthorizationTokenHash { get; set; }

        public DateTime? AuthorizationIssuedAt { get; set; }

        public DateTime? AuthorizationExpiresAt { get; set; }

        public DateTime? AuthorizationConsumedAt { get; set; }

        [Required]
        [MaxLength(50)]
        public string Status { get; set; } = "ChallengeIssued"; // ChallengeIssued, Verified, Rejected, Expired, Consumed

        [Required]
        [MaxLength(32)]
        public string PolicyModeEvaluated { get; set; } = "AUDIT_ONLY"; // DISABLED, AUDIT_ONLY, ENFORCED

        [Required]
        [MaxLength(50)]
        public string AttendanceMode { get; set; } = "Office"; // Office, WFH, Field, Exempt

        [MaxLength(128)]
        public string? DeviceIdHash { get; set; }

        [MaxLength(150)]
        public string? AppPackageName { get; set; }

        [MaxLength(64)]
        public string? AppVersion { get; set; }

        [MaxLength(64)]
        public string? AppRecognitionVerdict { get; set; }

        [MaxLength(250)]
        public string? DeviceRecognitionVerdicts { get; set; }

        [Required]
        [MaxLength(50)]
        public string IntegrityStatus { get; set; } = "Pending";

        [Required]
        [MaxLength(50)]
        public string LocationStatus { get; set; } = "Pending";

        [Required]
        [MaxLength(32)]
        public string RiskLevel { get; set; } = "Low";

        [MaxLength(1000)]
        public string? RiskSignals { get; set; }

        [Column(TypeName = "decimal(10,7)")]
        public decimal? Latitude { get; set; }

        [Column(TypeName = "decimal(10,7)")]
        public decimal? Longitude { get; set; }

        [Column(TypeName = "decimal(10,2)")]
        public decimal? AccuracyMeters { get; set; }

        public DateTime? LocationTimestampUtc { get; set; }

        public bool? ClientMockReported { get; set; }

        public int? MatchedGeofenceId { get; set; }

        [Column(TypeName = "decimal(12,2)")]
        public decimal? DistanceFromGeofenceMeters { get; set; }

        [MaxLength(100)]
        public string? ClientIpAddress { get; set; }

        public bool VpnOrProxySignal { get; set; }

        [MaxLength(128)]
        public string? IdempotencyKey { get; set; }

        public bool ContinuationExtended { get; set; }

        public Guid? FaceVerificationSessionId { get; set; }

        public int? CommittedAttendanceId { get; set; }

        [MaxLength(100)]
        public string? FailureCode { get; set; }

        [MaxLength(500)]
        public string? FailureReason { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
