using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EmployeeManagementSystem.BackgroundServices.Logistics
{
    /// <summary>
    /// Tenant-isolated background job for detecting stale GPS tracking states.
    /// Enumerates active organizations from MasterDbContext and resolves each tenant independently
    /// without capturing any request-scoped tenant state.
    /// </summary>
    public sealed class LogisticsStaleGpsJob
    {
        private readonly MasterDbContext _masterDb;
        private readonly ILogisticsConnectionResolver _connectionResolver;
        private readonly ILogisticsFeatureFlagService _featureFlagService;
        private readonly ILogisticsDbContextFactory _dbContextFactory;
        private readonly ILogger<LogisticsStaleGpsJob> _logger;

        public LogisticsStaleGpsJob(
            MasterDbContext masterDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            ILogisticsDbContextFactory dbContextFactory,
            ILogger<LogisticsStaleGpsJob> logger)
        {
            _masterDb = masterDb;
            _connectionResolver = connectionResolver;
            _featureFlagService = featureFlagService;
            _dbContextFactory = dbContextFactory;
            _logger = logger;
        }

        public async Task ExecuteAsync(int staleThresholdMinutes = 15, CancellationToken cancellationToken = default)
        {
            var activeOrgIds = await _masterDb.Organizations
                .AsNoTracking()
                .Where(o => !o.IsDeleted && o.Status == "Active")
                .Select(o => o.Id)
                .ToListAsync(cancellationToken);

            foreach (var orgId in activeOrgIds)
            {
                try
                {
                    if (!await _featureFlagService.IsLogisticsEnabledAsync(orgId, cancellationToken))
                    {
                        continue;
                    }

                    var tenant = await _connectionResolver.ResolveForOrganizationAsync(orgId, cancellationToken);
                    using var tenantDb = _dbContextFactory.CreateDbContext(tenant);

                    var trackingService = new LiveTrackingService(
                        tenantDb,
                        _connectionResolver,
                        _featureFlagService,
                        new HttpContextAccessor());

                    var markedCount = await trackingService.DetectAndMarkStaleTripsForOrganizationAsync(
                        orgId,
                        staleThresholdMinutes,
                        cancellationToken);

                    if (markedCount > 0)
                    {
                        _logger.LogInformation(
                            "Marked {Count} InTransit trip(s) as Stale for Organization {OrganizationId}.",
                            markedCount,
                            orgId);
                    }
                }
                catch (Exception ex)
                {
                    // Isolate tenant failures so one organization never blocks or redirects another.
                    _logger.LogWarning(
                        ex,
                        "Stale GPS check failed for Organization {OrganizationId}.",
                        orgId);
                }
            }
        }
    }
}
