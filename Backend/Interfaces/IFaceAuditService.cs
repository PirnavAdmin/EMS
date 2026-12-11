using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs;

namespace EmployeeManagementSystem.Interfaces
{
    public interface IFaceAuditService
    {
        Task LogVerificationAttemptAsync(
            string employeeId,
            int organizationId,
            Guid? verificationSessionId,
            string attendanceType,
            string matchStatus,
            decimal? matchScore,
            string livenessStatus,
            string blinkStatus,
            string? failureReason,
            DateTime? verifiedAt,
            ClaimsPrincipal? user = null,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<FaceVerificationLogDto>> GetEmployeeHistoryAsync(
            ClaimsPrincipal user,
            int limit = 50,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<FaceVerificationLogDto>> GetAdminLogsAsync(
            ClaimsPrincipal user,
            string? employeeId = null,
            int limit = 100,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<FaceVerificationLogDto>> GetEmployeeHistoryForIdentityAsync(
            ClaimsPrincipal user,
            string employeeId,
            int limit = 30,
            CancellationToken cancellationToken = default);
    }
}
