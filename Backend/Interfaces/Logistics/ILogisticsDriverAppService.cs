using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface ILogisticsDriverAppService
    {
        Task<DriverActivityResponseDto> GetDriverActivityAsync(
            int page = 1,
            int pageSize = 20,
            string? status = null,
            string? search = null,
            CancellationToken cancellationToken = default);

        Task<LogisticsPagedResult<DriverPodSummaryDto>> GetPodsAsync(
            int page = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default);

        Task<LogisticsPagedResult<OfflineQueueItemDto>> GetOfflineQueueAsync(
            int page = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default);
    }
}

