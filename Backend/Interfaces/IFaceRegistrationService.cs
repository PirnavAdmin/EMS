using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs;

namespace EmployeeManagementSystem.Interfaces
{
    public interface IFaceRegistrationService
    {
        Task<FaceStatusResponseDto> GetStatusAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken = default);

        Task<FaceStatusResponseDto> RegisterAsync(
            ClaimsPrincipal user,
            FaceRegistrationRequest request,
            CancellationToken cancellationToken = default);

        Task<FaceStatusResponseDto> RequestReRegistrationAsync(
            ClaimsPrincipal user,
            AdminReRegisterFaceRequest? request,
            CancellationToken cancellationToken = default);

        Task<FaceStatusResponseDto> RevokeAsync(
            ClaimsPrincipal user,
            AdminRevokeFaceRequest? request,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<AdminFaceProfileSummaryDto>> GetOrganizationProfilesAsync(
            ClaimsPrincipal user,
            string? search = null,
            string? status = null,
            CancellationToken cancellationToken = default);

        Task<FaceStatusResponseDto> SetAlternativeAttendanceAsync(
            ClaimsPrincipal user,
            AdminAlternativeAttendanceRequest request,
            CancellationToken cancellationToken = default);

        Task<FaceIdentitySummaryDto> GetFaceIdentitySummaryAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken = default);

        Task<FaceIdentityPagedResponseDto> GetFaceIdentityRegistrationsAsync(
            ClaimsPrincipal user,
            FaceIdentityQueryDto query,
            CancellationToken cancellationToken = default);

        Task<FaceIdentityDetailDto> GetFaceIdentityDetailAsync(
            ClaimsPrincipal user,
            string employeeId,
            CancellationToken cancellationToken = default);

        Task<FaceIdentityImageResponseDto> GetRegisteredFaceImageAsync(
            ClaimsPrincipal user,
            string employeeId,
            CancellationToken cancellationToken = default);

        Task<FaceIdentityDetailDto> RegisterEmployeeFaceAsync(
            ClaimsPrincipal user,
            string employeeId,
            ReRegisterEmployeeFaceRequest request,
            CancellationToken cancellationToken = default);

        Task<FaceIdentityDetailDto> ReRegisterEmployeeFaceAsync(
            ClaimsPrincipal user,
            string employeeId,
            ReRegisterEmployeeFaceRequest request,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<FaceVerificationLogDto>> GetEmployeeFaceHistoryAsync(
            ClaimsPrincipal user,
            string employeeId,
            int limit = 50,
            CancellationToken cancellationToken = default);

        Task<AttendanceFaceOverviewPagedDto> GetAttendanceFaceOverviewAsync(
            ClaimsPrincipal user,
            AttendanceFaceOverviewQueryDto query,
            CancellationToken cancellationToken = default);
    }
}
