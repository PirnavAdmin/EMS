using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class LogisticsFeatureFlagService : ILogisticsFeatureFlagService
    {
        private readonly MasterDbContext _masterDb;
        private readonly IMemoryCache _cache;

        public LogisticsFeatureFlagService(MasterDbContext masterDb, IMemoryCache cache)
        {
            _masterDb = masterDb;
            _cache = cache;
        }

        public async Task<bool> IsLogisticsEnabledAsync(int organizationId, CancellationToken cancellationToken = default)
        {
            if (organizationId <= 0)
            {
                return false;
            }

            var cacheKey = $"logistics_enabled_{organizationId}";
            if (_cache.TryGetValue(cacheKey, out bool cachedEnabled))
            {
                return cachedEnabled;
            }

            var org = await _masterDb.Organizations
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    o => o.Id == organizationId && !o.IsDeleted,
                    cancellationToken);

            if (org == null ||
                !string.Equals(org.Status?.Trim(), "Active", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(org.OrganizationCode))
            {
                return false;
            }

            var normalizedOrgCode = org.OrganizationCode.Trim().ToLowerInvariant();

            var flags = await _masterDb.OrganizationModulePermissions
                .AsNoTracking()
                .Where(p =>
                    p.OrganizationCode.ToLower() == normalizedOrgCode &&
                    p.ModuleKey.ToUpper() == "LOGISTICS")
                .Select(p => p.IsEnabled)
                .ToListAsync(cancellationToken);

            // Fail closed: disabled when absent or when conflicting duplicate rows exist
            var enabled = flags.Count > 0 && flags.All(isEnabled => isEnabled);
            _cache.Set(cacheKey, enabled, TimeSpan.FromMinutes(2));
            return enabled;
        }

        public async Task EnsureLogisticsEnabledAsync(int organizationId, CancellationToken cancellationToken = default)
        {
            if (!await IsLogisticsEnabledAsync(organizationId, cancellationToken))
            {
                throw new UnauthorizedAccessException("Logistics module is not enabled for this organization.");
            }
        }
    }
}
