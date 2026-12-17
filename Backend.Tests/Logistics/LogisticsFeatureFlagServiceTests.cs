using System;
using System.Threading.Tasks;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.Master;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class LogisticsFeatureFlagServiceTests
    {
        [Fact]
        public async Task IsLogisticsEnabledAsync_ReturnsFalseByDefaultWhenMissing()
        {
            using var masterDb = LogisticsTestFixture.CreateMasterDbContext();
            masterDb.Organizations.Add(new Organization
            {
                Id = 1,
                OrganizationName = "Org 1",
                OrganizationCode = "ORG1",
                Status = "Active",
                DatabaseName = "ems_tenant_org1"
            });
            await masterDb.SaveChangesAsync();

            var service = new LogisticsFeatureFlagService(masterDb, new MemoryCache(new MemoryCacheOptions()));

            Assert.False(await service.IsLogisticsEnabledAsync(1));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.EnsureLogisticsEnabledAsync(1));
        }

        [Fact]
        public async Task IsLogisticsEnabledAsync_FailsClosedOnConflictingDuplicateRows()
        {
            using var masterDb = LogisticsTestFixture.CreateMasterDbContext();
            masterDb.Organizations.Add(new Organization
            {
                Id = 1,
                OrganizationName = "Org 1",
                OrganizationCode = "ORG1",
                Status = "Active",
                DatabaseName = "ems_tenant_org1"
            });
            masterDb.OrganizationModulePermissions.AddRange(
                new OrganizationModulePermission { OrganizationCode = "ORG1", ModuleKey = "LOGISTICS", IsEnabled = true },
                new OrganizationModulePermission { OrganizationCode = "ORG1", ModuleKey = "LOGISTICS", IsEnabled = false });
            await masterDb.SaveChangesAsync();

            var service = new LogisticsFeatureFlagService(masterDb, new MemoryCache(new MemoryCacheOptions()));

            Assert.False(await service.IsLogisticsEnabledAsync(1));
        }

        [Fact]
        public async Task IsLogisticsEnabledAsync_ReturnsTrueWhenEnabledForActiveOrg()
        {
            using var masterDb = LogisticsTestFixture.CreateMasterDbContext();
            masterDb.Organizations.Add(new Organization
            {
                Id = 1,
                OrganizationName = "Org 1",
                OrganizationCode = "ORG1",
                Status = "Active",
                DatabaseName = "ems_tenant_org1"
            });
            masterDb.OrganizationModulePermissions.Add(
                new OrganizationModulePermission { OrganizationCode = "ORG1", ModuleKey = "LOGISTICS", IsEnabled = true });
            await masterDb.SaveChangesAsync();

            var service = new LogisticsFeatureFlagService(masterDb, new MemoryCache(new MemoryCacheOptions()));

            Assert.True(await service.IsLogisticsEnabledAsync(1));
        }
    }
}
