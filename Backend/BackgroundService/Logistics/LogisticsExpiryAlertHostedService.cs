using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EmployeeManagementSystem.BackgroundService.Logistics
{
    public class LogisticsExpiryAlertHostedService : Microsoft.Extensions.Hosting.BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<LogisticsExpiryAlertHostedService> _logger;

        public LogisticsExpiryAlertHostedService(
            IServiceScopeFactory scopeFactory,
            ILogger<LogisticsExpiryAlertHostedService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Logistics Expiry Alert Hosted Service started.");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var masterScope = _scopeFactory.CreateScope();
                    var masterDb = masterScope.ServiceProvider.GetRequiredService<MasterDbContext>();

                    var enabledOrgCodes = await masterDb.OrganizationModulePermissions
                        .AsNoTracking()
                        .Where(p => p.ModuleKey.ToUpper() == "LOGISTICS" && p.IsEnabled)
                        .Select(p => p.OrganizationCode.ToLower())
                        .Distinct()
                        .ToListAsync(stoppingToken);

                    var orgs = await masterDb.Organizations
                        .AsNoTracking()
                        .Where(o => !o.IsDeleted && enabledOrgCodes.Contains(o.OrganizationCode.ToLower()))
                        .Select(o => new { o.Id, o.OrganizationCode })
                        .ToListAsync(stoppingToken);

                    foreach (var org in orgs)
                    {
                        if (string.IsNullOrWhiteSpace(org.OrganizationCode) ||
                            string.Equals(org.OrganizationCode, "master", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        try
                        {
                            using var tenantScope = _scopeFactory.CreateScope();
                            var tenantProvider = tenantScope.ServiceProvider.GetRequiredService<ITenantProvider>();
                            tenantProvider.SetCurrentTenant(org.OrganizationCode);

                            var alertService = tenantScope.ServiceProvider.GetRequiredService<ILogisticsExpiryAlertService>();
                            await alertService.ScanOrganizationAlertsAsync(org.Id, "system", stoppingToken);
                        }
                        catch (Exception orgEx)
                        {
                            _logger.LogWarning("Logistics expiry scan failed for {OrgCode}: {Error}", org.OrganizationCode, orgEx.Message);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error in Logistics Expiry Alert Hosted Service.");
                }

                try
                {
                    await Task.Delay(TimeSpan.FromHours(6), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
