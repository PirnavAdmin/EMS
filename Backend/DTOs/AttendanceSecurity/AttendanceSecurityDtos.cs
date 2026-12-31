using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.AttendanceSecurity
{
    public class CreateAttendanceChallengeRequestDto
    {
        [Required]
        [MaxLength(32)]
        public string AttendanceType { get; set; } = string.Empty; // CheckIn | CheckOut

        [Required]
        [MaxLength(32)]
        public string Platform { get; set; } = "Web"; // Android | iOS | Web

        [MaxLength(128)]
        public string? DeviceIdHash { get; set; }

        [MaxLength(64)]
        public string? AppVersion { get; set; }
    }

    public class GeofenceSummaryDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int RadiusMeters { get; set; }
    }

    public class AttendanceChallengeResponseDto
    {
        public Guid AttemptId { get; set; }
        public string ChallengeNonce { get; set; } = string.Empty;
        public string AttendanceType { get; set; } = string.Empty;
        public string Platform { get; set; } = string.Empty;
        public string EffectiveMode { get; set; } = string.Empty;
        public string AttendanceMode { get; set; } = string.Empty;
        public bool RequireIntegrityToken { get; set; }
        public bool RequireGeofence { get; set; }
        public double MaxGpsAccuracyMeters { get; set; }
        public DateTime IssuedAtUtc { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
        public string CanonicalHashTemplate { get; set; } = string.Empty;
        public IReadOnlyList<GeofenceSummaryDto> ApprovedGeofences { get; set; } =
            Array.Empty<GeofenceSummaryDto>();
    }

    public class VerifyAttendanceSecurityRequestDto
    {
        [Required]
        public Guid AttemptId { get; set; }

        [MaxLength(32)]
        public string? Platform { get; set; }

        public decimal? Latitude { get; set; }

        public decimal? Longitude { get; set; }

        public decimal? AccuracyMeters { get; set; }

        public long? LocationTimestampMs { get; set; }

        public bool? IsMockLocationReported { get; set; }

        [MaxLength(8192)]
        public string? IntegrityToken { get; set; }

        [MaxLength(128)]
        public string? DeviceIdHash { get; set; }

        [MaxLength(64)]
        public string? AppVersion { get; set; }

        public bool? IsVpnOrProxyDetected { get; set; }

        [MaxLength(64)]
        public string? NetworkTransport { get; set; }

        public Guid? FaceVerificationSessionId { get; set; }
    }

    public class AttendanceSecurityVerificationResponseDto
    {
        public Guid AttemptId { get; set; }
        public bool Authorized { get; set; }
        public string? SecurityAuthorizationToken { get; set; }
        public DateTime? AuthorizationExpiresAtUtc { get; set; }
        public string EffectiveMode { get; set; } = string.Empty;
        public string AttendanceMode { get; set; } = string.Empty;
        public string IntegrityStatus { get; set; } = string.Empty;
        public string LocationStatus { get; set; } = string.Empty;
        public decimal? DistanceMeters { get; set; }
        public int? GeofenceRadiusMeters { get; set; }
        public int? MatchedGeofenceId { get; set; }
        public string? MatchedGeofenceName { get; set; }
        public string RiskLevel { get; set; } = "Low";
        public IReadOnlyList<string> RiskSignals { get; set; } = Array.Empty<string>();
        public string? ErrorCode { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class AttendanceSecurityValidationResult
    {
        public bool IsAllowed { get; set; }
        public int StatusCode { get; set; } = 200;
        public string EffectiveMode { get; set; } = "AUDIT_ONLY";
        public string ValidationStatus { get; set; } = "Disabled";
        public Guid? AttemptId { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public bool ShouldConsumeAuthorization { get; set; }
        public string? TokenHash { get; set; }
    }

    public class PlayIntegrityVerificationResult
    {
        public bool IsValid { get; set; }
        public bool ServiceUnavailable { get; set; }
        public string Status { get; set; } = "Failed";
        public string? PackageName { get; set; }
        public string? RequestHash { get; set; }
        public string? AppRecognitionVerdict { get; set; }
        public IReadOnlyList<string> DeviceRecognitionVerdicts { get; set; } = Array.Empty<string>();
        public long? RequestTimestampMillis { get; set; }
        public string? ErrorCode { get; set; }
        public string? FailureReason { get; set; }
    }

    public class UpsertAttendanceGeofenceDto
    {
        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        public int? BranchId { get; set; }

        [Range(-90, 90)]
        public decimal Latitude { get; set; }

        [Range(-180, 180)]
        public decimal Longitude { get; set; }

        [Range(10, 50000)]
        public int RadiusMeters { get; set; } = 150;

        public bool IsActive { get; set; } = true;
    }

    public class UpsertEmployeeAttendancePolicyDto
    {
        [Required]
        [MaxLength(255)]
        public string EmployeeId { get; set; } = string.Empty;

        [Required]
        [MaxLength(32)]
        public string AttendanceMode { get; set; } = "Office"; // Office, WFH, Field, Exempt

        public int? ApprovedGeofenceId { get; set; }

        public bool? RequireStrictOfficeGeofence { get; set; }

        [MaxLength(500)]
        public string? Reason { get; set; }

        public DateTime? EffectiveFrom { get; set; }

        public DateTime? EffectiveTo { get; set; }

        public bool IsActive { get; set; } = true;
    }

    public class AttendanceSecurityAuditQueryDto
    {
        public string? EmployeeId { get; set; }
        public string? EventType { get; set; }
        public DateTime? FromUtc { get; set; }
        public DateTime? ToUtc { get; set; }
        public int Limit { get; set; } = 100;
    }

    public class AttendanceSecurityReadinessDto
    {
        public bool SchemaReady { get; set; }
        public string EffectiveMode { get; set; } = string.Empty;
        public string AndroidEffectiveMode { get; set; } = string.Empty;
        public string WebEffectiveMode { get; set; } = string.Empty;
        public string AndroidPackageName { get; set; } = string.Empty;
        public bool PlayIntegrityCredentialsConfigured { get; set; }
        public bool RequireIntegrityInEnforcedMode { get; set; }
        public bool RequestIntegrityInAuditOnly { get; set; }
        public bool GeofenceRequiredByDefault { get; set; }
        public int ActiveGeofenceCount { get; set; }
        public int ActivePolicyCount { get; set; }
        public double MaxGpsAccuracyMeters { get; set; }
        public double CheckoutLocationChangeThresholdMeters { get; set; }
        public int ChallengeExpirySeconds { get; set; }
        public int AuthorizationExpirySeconds { get; set; }
        public int ContinuationGraceMinutes { get; set; }
        public DateTime ServerUtcNow { get; set; }
    }
}
