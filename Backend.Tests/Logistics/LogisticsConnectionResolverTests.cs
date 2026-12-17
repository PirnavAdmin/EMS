using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class LogisticsConnectionResolverTests
    {
        [Fact]
        public async Task ResolveCurrentTenantAsync_RejectsUnauthenticatedHeaderOnlySpoofing()
        {
            using var masterDb = LogisticsTestFixture.CreateMasterDbContext();
            masterDb.Organizations.Add(new Organization
            {
                Id = 1,
                OrganizationName = "Org One",
                OrganizationCode = "ORG1",
                Status = "Active",
                DatabaseName = "ems_tenant_org1",
                IsDeleted = false
            });
            await masterDb.SaveChangesAsync();

            var accessor = LogisticsTestFixture.CreateHttpContextAccessor(
                user: null,
                headers: new Dictionary<string, string>
                {
                    ["X-Organization-Code"] = "ORG1",
                    ["X-Tenant-ID"] = "ORG1"
                });

            var resolver = new LogisticsConnectionResolver(
                accessor,
                masterDb,
                LogisticsTestFixture.CreateConfiguration(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<LogisticsConnectionResolver>.Instance);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => resolver.ResolveCurrentTenantAsync());
        }

        [Fact]
        public async Task ResolveCurrentTenantAsync_RejectsClaimMismatchBetweenOrgIdAndOrgCode()
        {
            using var masterDb = LogisticsTestFixture.CreateMasterDbContext();
            masterDb.Organizations.Add(new Organization
            {
                Id = 1,
                OrganizationName = "Org One",
                OrganizationCode = "ORG1",
                Status = "Active",
                DatabaseName = "ems_tenant_org1",
                IsDeleted = false
            });
            await masterDb.SaveChangesAsync();

            var user = LogisticsTestFixture.CreateAuthenticatedUser(organizationId: 1, organizationCode: "ORG2");
            var resolver = new LogisticsConnectionResolver(
                LogisticsTestFixture.CreateHttpContextAccessor(user),
                masterDb,
                LogisticsTestFixture.CreateConfiguration(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<LogisticsConnectionResolver>.Instance);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => resolver.ResolveCurrentTenantAsync());
        }

        [Fact]
        public async Task ResolveCurrentTenantAsync_RejectsInactiveOrDeletedOrganization()
        {
            using var masterDb = LogisticsTestFixture.CreateMasterDbContext();
            masterDb.Organizations.AddRange(
                new Organization
                {
                    Id = 1,
                    OrganizationName = "Inactive Org",
                    OrganizationCode = "INACT",
                    Status = "Inactive",
                    DatabaseName = "ems_tenant_inact",
                    IsDeleted = false
                },
                new Organization
                {
                    Id = 2,
                    OrganizationName = "Deleted Org",
                    OrganizationCode = "DEL",
                    Status = "Active",
                    DatabaseName = "ems_tenant_del",
                    IsDeleted = true
                });
            await masterDb.SaveChangesAsync();

            var inactiveResolver = new LogisticsConnectionResolver(
                LogisticsTestFixture.CreateHttpContextAccessor(
                    LogisticsTestFixture.CreateAuthenticatedUser(1, "INACT")),
                masterDb,
                LogisticsTestFixture.CreateConfiguration(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<LogisticsConnectionResolver>.Instance);

            var deletedResolver = new LogisticsConnectionResolver(
                LogisticsTestFixture.CreateHttpContextAccessor(
                    LogisticsTestFixture.CreateAuthenticatedUser(2, "DEL")),
                masterDb,
                LogisticsTestFixture.CreateConfiguration(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<LogisticsConnectionResolver>.Instance);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => inactiveResolver.ResolveCurrentTenantAsync());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => deletedResolver.ResolveCurrentTenantAsync());
        }

        [Fact]
        public async Task ResolveCurrentTenantAsync_RejectsMasterDatabaseTarget()
        {
            using var masterDb = LogisticsTestFixture.CreateMasterDbContext();
            masterDb.Organizations.Add(new Organization
            {
                Id = 1,
                OrganizationName = "Bad Org",
                OrganizationCode = "BAD",
                Status = "Active",
                DatabaseName = "ems_master",
                IsDeleted = false
            });
            await masterDb.SaveChangesAsync();

            var resolver = new LogisticsConnectionResolver(
                LogisticsTestFixture.CreateHttpContextAccessor(
                    LogisticsTestFixture.CreateAuthenticatedUser(1, "BAD")),
                masterDb,
                LogisticsTestFixture.CreateConfiguration("ems_master"),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<LogisticsConnectionResolver>.Instance);

            await Assert.ThrowsAsync<InvalidOperationException>(() => resolver.ResolveCurrentTenantAsync());
        }

        [Fact]
        public async Task ResolveCurrentTenantAsync_ResolvesValidActiveTenant()
        {
            using var masterDb = LogisticsTestFixture.CreateMasterDbContext();
            masterDb.Organizations.Add(new Organization
            {
                Id = 7,
                OrganizationName = "Valid Org",
                OrganizationCode = "VAL7",
                Status = "Active",
                DatabaseName = "ems_tenant_val7",
                IsDeleted = false
            });
            await masterDb.SaveChangesAsync();

            var resolver = new LogisticsConnectionResolver(
                LogisticsTestFixture.CreateHttpContextAccessor(
                    LogisticsTestFixture.CreateAuthenticatedUser(7, "VAL7")),
                masterDb,
                LogisticsTestFixture.CreateConfiguration(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<LogisticsConnectionResolver>.Instance);

            var ctx = await resolver.ResolveCurrentTenantAsync();

            Assert.Equal(7, ctx.OrganizationId);
            Assert.Equal("VAL7", ctx.OrganizationCode);
            Assert.Equal("ems_tenant_val7", ctx.DatabaseName);
            Assert.Contains("ems_tenant_val7", ctx.ConnectionString, StringComparison.OrdinalIgnoreCase);
        }
    }
}
