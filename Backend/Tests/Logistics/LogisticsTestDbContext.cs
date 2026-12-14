using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public sealed class TestTenantProvider : ITenantProvider
    {
        private string? _orgCode = "TESTORG";
        public string GetTenantConnectionString() => string.Empty;
        public string? GetCurrentOrganizationCode() => _orgCode;
        public void SetCurrentTenant(string organizationCode) => _orgCode = organizationCode;
    }

    public sealed class LogisticsTestAppDbContext : AppDbContext
    {
        public LogisticsTestAppDbContext(DbContextOptions<AppDbContext> options)
            : base(options)
        {
        }

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            base.ConfigureConventions(configurationBuilder);
            // SQLite cannot execute SQL Sum() on decimal directly without double conversion
            if (Database.IsSqlite())
            {
                configurationBuilder.Properties<decimal>().HaveConversion<double>();
                configurationBuilder.Properties<decimal?>().HaveConversion<double?>();
            }
        }
    }

    public sealed class LogisticsTestMasterDbContext : MasterDbContext
    {
        public LogisticsTestMasterDbContext(DbContextOptions<MasterDbContext> options)
            : base(options)
        {
        }
    }
}
