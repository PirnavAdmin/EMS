using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public sealed record LogisticsTenantContext(
        int OrganizationId,
        string OrganizationCode,
        string DatabaseName,
        string ConnectionString);

    public interface ILogisticsTenantContextAccessor
    {
        LogisticsTenantContext? Current { get; set; }
    }

    public interface ILogisticsConnectionResolver
    {
        Task<LogisticsTenantContext> ResolveCurrentTenantAsync(CancellationToken cancellationToken = default);
        Task<LogisticsTenantContext> ResolveFromPrincipalAsync(ClaimsPrincipal? principal, CancellationToken cancellationToken = default);
        Task<LogisticsTenantContext> ResolveForOrganizationAsync(int organizationId, CancellationToken cancellationToken = default);
    }
}
