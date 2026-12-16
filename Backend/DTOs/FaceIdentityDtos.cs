using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.DTOs
{
    public class FaceIdentitySummaryDto
    {
        public int TotalEmployees { get; set; }
        public int RegisteredFaces { get; set; }
        public int NotRegisteredFaces { get; set; }
        public int NeedsReRegistration { get; set; }

    }

    public class FaceIdentityQueryDto
    {
        public string? Search { get; set; }
        public string? EmployeeId { get; set; }
        public string? EmployeeName { get; set; }
        public string? Department { get; set; }
        public string? Status { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    public class FaceIdentityListItemDto
    {
        public int SerialNumber { get; set; }
        public string EmployeeId { get; set; } = string.Empty;
        public string EmployeeName { get; set; } = string.Empty;
        public string? Department { get; set; }
        public string? RoleName { get; set; }
        public int OrganizationId { get; set; }
        public string Status { get; set; } = "Not Registered";
        public string RegistrationStatus { get; set; } = "Not Registered";
        public string RawStatus { get; set; } = "Pending";
        public bool IsRegistered { get; set; }
        public bool HasRegisteredFace { get; set; }
        public string? FaceReferenceKey { get; set; }
        public string? RegisteredFaceImageUrl { get; set; }
        public DateTime? RegisteredAt { get; set; }
        public DateTime? RegistrationDate { get; set; }
        public DateTime? LastVerifiedAt { get; set; }
        public DateTime? ClearedAt { get; set; }
        public DateTime? RevokedAt { get; set; }
        public int FailureCount { get; set; }
        public bool AllowAlternativeAttendance { get; set; }
    }

    public class FaceIdentityPagedResponseDto
    {
        public IReadOnlyList<FaceIdentityListItemDto> Items { get; set; } = Array.Empty<FaceIdentityListItemDto>();
        public int TotalCount { get; set; }
        public int PageNumber { get; set; }
        public int PageSize { get; set; }
        public int TotalPages { get; set; }
        public IReadOnlyList<string> Departments { get; set; } = Array.Empty<string>();
    }

    public class FaceIdentityDetailDto : FaceIdentityListItemDto
    {
        public DateTime? ConsentAcceptedAt { get; set; }
        public string? ConsentVersion { get; set; }
        public DateTime? ReRegistrationRequestedAt { get; set; }
        public string? ReRegistrationRequestedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }

    public class FaceIdentityImageResponseDto
    {
        public string EmployeeId { get; set; } = string.Empty;
        public bool HasRegisteredFace { get; set; }
        public string? ImageUrl { get; set; }
        public int ExpiresInSeconds { get; set; }
    }

    public class ReRegisterEmployeeFaceRequest
    {
        public Guid? SessionId { get; set; }
        public bool ConsentAccepted { get; set; } = true;
        public string ConsentVersion { get; set; } = "1.0";
        public bool BlinkVerified { get; set; }
        public int BlinkCount { get; set; }
        public string? Reason { get; set; }
        public IFormFile? ApprovedImage { get; set; }
    }

    public class AttendanceFaceOverviewQueryDto
    {
        public DateTime? Date { get; set; }
        public string? Search { get; set; }
        public string? Status { get; set; }
        public string? Department { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    public class AttendanceFaceOverviewItemDto
    {
        public string EmployeeId { get; set; } = string.Empty;
        public string EmployeeName { get; set; } = string.Empty;

        public string? Department { get; set; }

        public string? Status { get; set; }
        public string? AttendanceStatus { get; set; }

        public string? RegisteredFaceImageUrl { get; set; }
        public string? CheckInImageUrl { get; set; }
        public string? CheckOutImageUrl { get; set; }

        public DateTime? CheckInTime { get; set; }
        public DateTime? CheckOutTime { get; set; }

        public DateTime? RegisteredAt { get; set; }
        public DateTime? LastVerifiedAt { get; set; }

        public int FailureCount { get; set; }

        public bool AllowAlternativeAttendance { get; set; }
        public string? AlternativeAttendanceReason { get; set; }
    }

    public class AttendanceFaceOverviewPagedDto
    {
        public string Date { get; set; } = string.Empty;

        public IReadOnlyList<AttendanceFaceOverviewItemDto> Items { get; set; }
            = Array.Empty<AttendanceFaceOverviewItemDto>();

        public IReadOnlyList<string> Departments { get; set; }
            = Array.Empty<string>();

        public int TotalCount { get; set; }
        public int PageNumber { get; set; }
        public int PageSize { get; set; }
        public int TotalPages { get; set; }
    }
}
