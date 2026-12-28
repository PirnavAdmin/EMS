using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs.AttendanceSecurity;
using EmployeeManagementSystem.Models;

namespace EmployeeManagementSystem.Interfaces
{
    public interface IAttendanceSecuritySchemaInitializer
    {
        Task EnsureSchemaAsync(CancellationToken cancellationToken = default);
        Task EnsureAllTenantsSchemaAsync(CancellationToken cancellationToken = default);
    }

    public interface IPlayIntegrityVerifier
    {
        Task<PlayIntegrityVerificationResult> VerifyStandardTokenAsync(
            string integrityToken,
            string expectedRequestHash,
            CancellationToken cancellationToken = default);
    }

    public interface IAttendanceSecurityService
    {
        Task<AttendanceChallengeResponseDto> CreateChallengeAsync(
            ClaimsPrincipal user,
            CreateAttendanceChallengeRequestDto request,
            CancellationToken cancellationToken = default);

        Task<AttendanceSecurityVerificationResponseDto> VerifySecurityAsync(
            ClaimsPrincipal user,
            VerifyAttendanceSecurityRequestDto request,
            CancellationToken cancellationToken = default);

        Task<AttendanceSecurityValidationResult> ValidateAuthorizationForAttendanceAsync(
            Employee employee,
            int organizationId,
            string attendanceType,
            Guid? securityAttemptId,
            string? securityAuthorizationToken,
            decimal latitude,
            decimal longitude,
            ClaimsPrincipal? user = null,
            CancellationToken cancellationToken = default);

        Task<DateTime?> ExtendAuthorizationForContinuationAsync(
            Guid attemptId,
            string employeeId,
            int organizationId,
            CancellationToken cancellationToken = default);

        Task<bool> ConsumeAuthorizationAtomicallyAsync(
            Guid attemptId,
            string tokenHash,
            string employeeId,
            int organizationId,
            string attendanceType,
            int? committedAttendanceId = null,
            CancellationToken cancellationToken = default);

        Task RecordAttendanceCommittedAsync(
            Guid? attemptId,
            string employeeId,
            int organizationId,
            string attendanceType,
            int attendanceId,
            string validationStatus,
            CancellationToken cancellationToken = default);

        Task RecordHrExceptionEventAsync(
            string adminEmail,
            string employeeId,
            int organizationId,
            DateTime attendanceDate,
            int attendanceId,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<object>> GetAuditEventsAsync(
            ClaimsPrincipal user,
            AttendanceSecurityAuditQueryDto query,
            CancellationToken cancellationToken = default);

        Task<AttendanceSecurityReadinessDto> GetReadinessStatusAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<object>> GetGeofencesAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken = default);

        Task<object> CreateGeofenceAsync(
            ClaimsPrincipal user,
            UpsertAttendanceGeofenceDto dto,
            CancellationToken cancellationToken = default);

        Task<bool> DeactivateGeofenceAsync(
            ClaimsPrincipal user,
            int id,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<object>> GetPoliciesAsync(
            ClaimsPrincipal user,
            string? employeeId = null,
            CancellationToken cancellationToken = default);

        Task<object> UpsertPolicyAsync(
            ClaimsPrincipal user,
            UpsertEmployeeAttendancePolicyDto dto,
            CancellationToken cancellationToken = default);
    }
}
