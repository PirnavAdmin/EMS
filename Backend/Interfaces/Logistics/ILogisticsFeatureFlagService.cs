using System.Threading;
using System.Threading.Tasks;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface ILogisticsFeatureFlagService
    {
        Task<bool> IsLogisticsEnabledAsync(int organizationId, CancellationToken cancellationToken = default);
        Task EnsureLogisticsEnabledAsync(int organizationId, CancellationToken cancellationToken = default);
    }
}
