using System;

namespace EmployeeManagementSystem.DTOs
{
    public class FaceStatusResponseDto
    {
        public bool IsRegistered { get; set; }

        // True when at least one Admin in the organization
        // has enabled Module 81 (Face Identity).
        public bool IsFaceVerificationRequired { get; set; }

        public string Status { get; set; } = "Pending";
        public DateTime? ConsentAcceptedAt { get; set; }
        public string? ConsentVersion { get; set; }
        public DateTime? RegisteredAt { get; set; }
        public DateTime? LastVerifiedAt { get; set; }
        public int FailureCount { get; set; }
        public bool AllowAlternativeAttendance { get; set; }
        public string? AlternativeAttendanceReason { get; set; }
        public bool RequiresRegistration { get; set; }
        public bool RequiresReRegistration { get; set; }
        public bool IsRevoked { get; set; }
        public string? Message { get; set; }
    }
    public class FaceLivenessCredentialsDto
    {
        public string AccessKeyId { get; set; } = string.Empty;
        public string SecretAccessKey { get; set; } = string.Empty;
        public string SessionToken { get; set; } = string.Empty;
        public DateTime Expiration { get; set; }
    }

    public class CreateFaceSessionResponseDto
    {
        public Guid SessionId { get; set; }
        public string AwsSessionId { get; set; } = string.Empty;
        public string Region { get; set; } = string.Empty;
        public string AttendanceType { get; set; } = string.Empty;
        public DateTime ExpiresAt { get; set; }
        public FaceLivenessCredentialsDto Credentials { get; set; } = new();
    }

    public class CompleteLivenessResponseDto
    {
        public Guid SessionId { get; set; }
        public string AwsSessionId { get; set; } = string.Empty;
        public string LivenessStatus { get; set; } = string.Empty;
        public decimal? LivenessConfidence { get; set; }
        public bool Passed { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class FaceVerificationResponseDto
    {
        public Guid? VerificationId { get; set; }
        public Guid SessionId { get; set; }
        public string AttendanceType { get; set; } = string.Empty;
        public string LivenessStatus { get; set; } = string.Empty;
        public string MatchStatus { get; set; } = string.Empty;
        public decimal? MatchScore { get; set; }
        public decimal MatchThreshold { get; set; }
        public bool Verified { get; set; }
        public DateTime? ExpiresAt { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class FaceVerificationLogDto
    {
        public long Id { get; set; }
        public string EmployeeId { get; set; } = string.Empty;
        public string? EmployeeName { get; set; }
        public Guid? VerificationSessionId { get; set; }
        public string AttendanceType { get; set; } = string.Empty;
        public string MatchStatus { get; set; } = string.Empty;
        public decimal? MatchScore { get; set; }
        public string LivenessStatus { get; set; } = string.Empty;
        public string BlinkStatus { get; set; } = string.Empty;
        public string? FailureReason { get; set; }
        public DateTime? VerifiedAt { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class AdminFaceProfileSummaryDto
    {
        public string EmployeeId { get; set; } = string.Empty;
        public string EmployeeName { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public string RoleName { get; set; } = string.Empty;
        public bool IsRegistered { get; set; }
        public string Status { get; set; } = "Pending";
        public DateTime? ConsentAcceptedAt { get; set; }
        public DateTime? RegisteredAt { get; set; }
        public DateTime? LastVerifiedAt { get; set; }
        public int FailureCount { get; set; }
        public bool AllowAlternativeAttendance { get; set; }
        public string? AlternativeAttendanceReason { get; set; }
        public DateTime? RevokedAt { get; set; }
        public string? RevocationReason { get; set; }
        public string? RegisteredFaceImageUrl { get; set; }
    }

    public class AdminReRegisterFaceRequest
    {
        public string? EmployeeId { get; set; }
        public string? Reason { get; set; }
    }

    public class AdminRevokeFaceRequest
    {
        public string? EmployeeId { get; set; }
        public string? Reason { get; set; }
    }

    public class AdminAlternativeAttendanceRequest
    {
        public string EmployeeId { get; set; } = string.Empty;
        public bool AllowAlternativeAttendance { get; set; }
        public string? Reason { get; set; }
    }
}
