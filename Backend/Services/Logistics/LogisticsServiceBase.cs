using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.Services.Logistics
{
    public abstract class LogisticsServiceBase
    {
        private readonly ILogisticsConnectionResolver _connectionResolver;
        private readonly ILogisticsFeatureFlagService _featureFlagService;
        private readonly IHttpContextAccessor _httpContextAccessor;

        protected LogisticsServiceBase(
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
        {
            _connectionResolver = connectionResolver;
            _featureFlagService = featureFlagService;
            _httpContextAccessor = httpContextAccessor;
        }

        protected async Task<LogisticsTenantContext> EnsureAuthorizedTenantAsync(CancellationToken cancellationToken = default)
        {
            var tenant = await _connectionResolver.ResolveCurrentTenantAsync(cancellationToken);
            await _featureFlagService.EnsureLogisticsEnabledAsync(tenant.OrganizationId, cancellationToken);
            return tenant;
        }

        protected string? GetCurrentActorIdentifier()
        {
            var user = _httpContextAccessor.HttpContext?.User;
            if (user == null)
            {
                return null;
            }

            return user.FindFirst("EmployeeId")?.Value
                ?? user.FindFirst("AdminId")?.Value
                ?? user.FindFirst(ClaimTypes.Email)?.Value;
        }

        protected static (int Page, int PageSize) NormalizePaging(int page, int pageSize)
        {
            var normalizedPage = page < 1 ? 1 : page;
            var normalizedSize = pageSize < 1 ? 20 : (pageSize > 100 ? 100 : pageSize);
            return (normalizedPage, normalizedSize);
        }
    }
}
