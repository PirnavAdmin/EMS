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
    }
}
