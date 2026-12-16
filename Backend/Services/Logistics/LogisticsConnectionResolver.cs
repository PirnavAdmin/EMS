using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MySqlConnector;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class LogisticsConnectionResolver : ILogisticsConnectionResolver
    {
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly MasterDbContext _masterDb;
        private readonly IConfiguration _configuration;
        private readonly IMemoryCache _cache;
        private readonly ILogger<LogisticsConnectionResolver> _logger;

        public LogisticsConnectionResolver(
            IHttpContextAccessor httpContextAccessor,
            MasterDbContext masterDb,
            IConfiguration configuration,
            IMemoryCache cache,
            ILogger<LogisticsConnectionResolver> logger)
        {
            _httpContextAccessor = httpContextAccessor;
            _masterDb = masterDb;
            _configuration = configuration;
            _cache = cache;
            _logger = logger;
        }

        public Task<LogisticsTenantContext> ResolveCurrentTenantAsync(CancellationToken cancellationToken = default)
        {
            var principal = _httpContextAccessor.HttpContext?.User;
            return ResolveFromPrincipalAsync(principal, cancellationToken);
        }

        public async Task<LogisticsTenantContext> ResolveFromPrincipalAsync(
            ClaimsPrincipal? principal,
            CancellationToken cancellationToken = default)
        {
            if (principal?.Identity == null || !principal.Identity.IsAuthenticated)
            {
                throw new UnauthorizedAccessException("Authenticated user context is required for Logistics access.");
            }

            var orgIdRaw = principal.FindFirst("OrganizationId")?.Value?.Trim();
            var orgCodeRaw = principal.FindFirst("OrganizationCode")?.Value?.Trim();

            int? claimOrgId = null;
            if (!string.IsNullOrWhiteSpace(orgIdRaw))
            {
                if (!int.TryParse(orgIdRaw, out var parsedId) || parsedId <= 0)
                {
                    throw new UnauthorizedAccessException("Invalid OrganizationId claim.");
                }

                claimOrgId = parsedId;
            }

            var claimOrgCode = string.IsNullOrWhiteSpace(orgCodeRaw) ? null : orgCodeRaw;

            if (!claimOrgId.HasValue && claimOrgCode == null)
            {
                throw new UnauthorizedAccessException("Tenant organization claims are missing.");
            }

            if (string.Equals(claimOrgCode, "master", StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException("Master context cannot be used for tenant Logistics operations.");
            }

            Organization? org = null;
            if (claimOrgId.HasValue)
            {
                var cacheKey = $"logistics_org_id_{claimOrgId.Value}";
                if (!_cache.TryGetValue(cacheKey, out org))
                {
                    org = await _masterDb.Organizations
                        .AsNoTracking()
                        .FirstOrDefaultAsync(o => o.Id == claimOrgId.Value, cancellationToken);

                    if (org != null)
                    {
                        _cache.Set(cacheKey, org, TimeSpan.FromMinutes(5));
                    }
                }
            }
            else if (claimOrgCode != null)
            {
                var cacheKey = $"logistics_org_code_{claimOrgCode.ToLowerInvariant()}";
                if (!_cache.TryGetValue(cacheKey, out org))
                {
                    org = await _masterDb.Organizations
                        .AsNoTracking()
                        .FirstOrDefaultAsync(o => o.OrganizationCode == claimOrgCode, cancellationToken);

                    if (org != null)
                    {
                        _cache.Set(cacheKey, org, TimeSpan.FromMinutes(5));
                    }
                }
            }

            if (org == null)
            {
                throw new UnauthorizedAccessException("Authenticated organization was not found.");
            }

            if (claimOrgId.HasValue && org.Id != claimOrgId.Value)
            {
                throw new UnauthorizedAccessException("OrganizationId claim mismatch.");
            }

            if (claimOrgCode != null &&
                !string.Equals(org.OrganizationCode?.Trim(), claimOrgCode, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning(
                    "Logistics tenant claim mismatch for OrganizationId {OrganizationId}.",
                    org.Id);
                throw new UnauthorizedAccessException("OrganizationCode claim does not match OrganizationId.");
            }

            return BuildValidatedContext(org);
        }

        public async Task<LogisticsTenantContext> ResolveForOrganizationAsync(
            int organizationId,
            CancellationToken cancellationToken = default)
        {
            if (organizationId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(organizationId), "OrganizationId must be positive.");
            }

            var org = await _masterDb.Organizations
                .AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == organizationId, cancellationToken);

            if (org == null)
            {
                throw new InvalidOperationException($"Organization {organizationId} was not found.");
            }

            return BuildValidatedContext(org);
        }

        private LogisticsTenantContext BuildValidatedContext(Organization org)
        {
            if (org.IsDeleted)
            {
                throw new UnauthorizedAccessException("Organization is deleted.");
            }

            if (!string.Equals(org.Status?.Trim(), "Active", StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException("Organization is not active.");
            }

            if (string.IsNullOrWhiteSpace(org.OrganizationCode))
            {
                throw new InvalidOperationException($"Organization {org.Id} is missing OrganizationCode.");
            }

            if (string.IsNullOrWhiteSpace(org.DatabaseName))
            {
                throw new InvalidOperationException($"Organization {org.Id} is missing DatabaseName.");
            }

            var masterConnStr = _configuration.GetConnectionString("MasterConnection");
            if (string.IsNullOrWhiteSpace(masterConnStr))
            {
                throw new InvalidOperationException("MasterConnection configuration is missing.");
            }

            var masterBuilder = new MySqlConnectionStringBuilder(masterConnStr);
            if (string.Equals(org.DatabaseName.Trim(), masterBuilder.Database?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Organization {org.Id} cannot target the master database.");
            }

            var host = !string.IsNullOrWhiteSpace(org.DbHost) ? org.DbHost.Trim() : masterBuilder.Server;
            var port = org.DbPort > 0 ? org.DbPort : (masterBuilder.Port > 0 ? (int)masterBuilder.Port : 3306);
            var user = !string.IsNullOrWhiteSpace(org.DbUser) ? org.DbUser.Trim() : masterBuilder.UserID;
            var pass = !string.IsNullOrWhiteSpace(org.DbPassword) ? org.DbPassword : masterBuilder.Password;

            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user))
            {
                throw new InvalidOperationException($"Organization {org.Id} has incomplete database host/user metadata.");
            }

            var tenantBuilder = new MySqlConnectionStringBuilder
            {
                Server = host,
                Port = (uint)port,
                Database = org.DatabaseName.Trim(),
                UserID = user,
                Password = pass,
                SslMode = masterBuilder.SslMode,
                AllowPublicKeyRetrieval = true,
                AllowUserVariables = true,
                Pooling = true,
                MinimumPoolSize = 0,
                MaximumPoolSize = 10,
                ConnectionIdleTimeout = 60,
                ConnectionTimeout = 15
            };

            return new LogisticsTenantContext(
                org.Id,
                org.OrganizationCode.Trim(),
                org.DatabaseName.Trim(),
                tenantBuilder.ConnectionString);
        }
    }
}
