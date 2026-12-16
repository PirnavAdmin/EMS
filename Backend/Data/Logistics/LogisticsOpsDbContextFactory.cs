using System;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Data.Logistics
{
    public interface ILogisticsDbContextFactory
    {
        LogisticsOpsDbContext CreateDbContext(LogisticsTenantContext tenantContext);
    }

    public sealed class LogisticsOpsDbContextFactory : ILogisticsDbContextFactory
    {
        private static readonly MySqlServerVersion DefaultServerVersion = new(new Version(8, 0, 36));

        public LogisticsOpsDbContext CreateDbContext(LogisticsTenantContext tenantContext)
        {
            if (tenantContext == null)
            {
                throw new ArgumentNullException(nameof(tenantContext));
            }

            if (string.IsNullOrWhiteSpace(tenantContext.ConnectionString))
            {
                throw new InvalidOperationException("Logistics tenant connection string is missing.");
            }

            var optionsBuilder = new DbContextOptionsBuilder<LogisticsOpsDbContext>();
            optionsBuilder.UseMySql(
                tenantContext.ConnectionString,
                DefaultServerVersion,
                mysqlOptions =>
                {
                    mysqlOptions.EnableRetryOnFailure(
                        maxRetryCount: 5,
                        maxRetryDelay: TimeSpan.FromSeconds(10),
                        errorNumbersToAdd: null);
                });

            return new LogisticsOpsDbContext(optionsBuilder.Options);
        }
    }
}
