using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs;

namespace EmployeeManagementSystem.Interfaces
{
    public interface IFaceLivenessService
    {
        Task<CreateFaceSessionResponseDto> CreateSessionAsync(
            ClaimsPrincipal user,
            CreateFaceSessionRequest request,
            CancellationToken cancellationToken = default);

        Task<CompleteLivenessResponseDto> CompleteLivenessAsync(
            ClaimsPrincipal user,
            CompleteLivenessRequest request,
            CancellationToken cancellationToken = default);
    }
}
