using System.Threading.Tasks;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.Master;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class LogisticsTenantMiddlewareTests
    {
        [Fact]
        public async Task Middleware_Returns401ForUnauthenticatedLogisticsRequest()
        {
            using var masterDb = LogisticsTestFixture.CreateMasterDbContext();
            var resolver = new LogisticsConnectionResolver(
                new HttpContextAccessor(),
                masterDb,
                LogisticsTestFixture.CreateConfiguration(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<LogisticsConnectionResolver>.Instance);
            var flagService = new LogisticsFeatureFlagService(masterDb, new MemoryCache(new MemoryCacheOptions()));
            var accessor = new LogisticsTenantContextAccessor();

            bool nextCalled = false;
            var middleware = new LogisticsTenantMiddleware(_ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            });

            var ctx = new DefaultHttpContext();
            ctx.Request.Path = "/api/logistics/bookings";

            await middleware.InvokeAsync(ctx, resolver, flagService, accessor);

            Assert.False(nextCalled);
            Assert.Equal(401, ctx.Response.StatusCode);
            Assert.Null(accessor.Current);
        }

        [Fact]
        public async Task Middleware_Returns403ForSuperAdminWithoutTenantAndInactiveOrg()
        {
            using var masterDb = LogisticsTestFixture.CreateMasterDbContext();
            masterDb.Organizations.Add(new Organization
            {
                Id = 2,
                OrganizationName = "Inactive Org",
                OrganizationCode = "INACT",
                Status = "Inactive",
                DatabaseName = "ems_tenant_inact"
            });
            await masterDb.SaveChangesAsync();

            var resolver = new LogisticsConnectionResolver(
                new HttpContextAccessor(),
                masterDb,
                LogisticsTestFixture.CreateConfiguration(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<LogisticsConnectionResolver>.Instance);
            var flagService = new LogisticsFeatureFlagService(masterDb, new MemoryCache(new MemoryCacheOptions()));

            bool nextCalled = false;
            var middleware = new LogisticsTenantMiddleware(_ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            });

            // 1. SuperAdmin without tenant OrganizationId
            var superAdminCtx = new DefaultHttpContext();
            superAdminCtx.Request.Path = "/api/logistics/trips";
            superAdminCtx.User = LogisticsTestFixture.CreateAuthenticatedUser(organizationId: null, organizationCode: "master", role: "SuperAdmin");
            var accessor1 = new LogisticsTenantContextAccessor();
            // ConnectionResolver reads IHttpContextAccessor.HttpContext?.User
            var resolver1 = new LogisticsConnectionResolver(
                LogisticsTestFixture.CreateHttpContextAccessor(superAdminCtx.User),
                masterDb,
                LogisticsTestFixture.CreateConfiguration(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<LogisticsConnectionResolver>.Instance);

            await middleware.InvokeAsync(superAdminCtx, resolver1, flagService, accessor1);
            Assert.False(nextCalled);
            Assert.Equal(403, superAdminCtx.Response.StatusCode);

            // 2. Inactive org
            var inactiveCtx = new DefaultHttpContext();
            inactiveCtx.Request.Path = "/api/logistics/trips";
            inactiveCtx.User = LogisticsTestFixture.CreateAuthenticatedUser(2, "INACT", "Admin");
            var accessor2 = new LogisticsTenantContextAccessor();
            var resolver2 = new LogisticsConnectionResolver(
                LogisticsTestFixture.CreateHttpContextAccessor(inactiveCtx.User),
                masterDb,
                LogisticsTestFixture.CreateConfiguration(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<LogisticsConnectionResolver>.Instance);

            await middleware.InvokeAsync(inactiveCtx, resolver2, flagService, accessor2);
            Assert.False(nextCalled);
            Assert.Equal(403, inactiveCtx.Response.StatusCode);
        }

        [Fact]
        public async Task Middleware_PopulatesTenantAccessorForValidEnabledOrgAndSkipsHrmsRoutes()
        {
            using var masterDb = LogisticsTestFixture.CreateMasterDbContext();
            masterDb.Organizations.Add(new Organization
            {
                Id = 1,
                OrganizationName = "Active Org",
                OrganizationCode = "ORG1",
                Status = "Active",
                DatabaseName = "ems_tenant_org1"
            });
            masterDb.OrganizationModulePermissions.Add(new OrganizationModulePermission
            {
                OrganizationCode = "ORG1",
                ModuleKey = "LOGISTICS",
                IsEnabled = true
            });
            await masterDb.SaveChangesAsync();

            var flagService = new LogisticsFeatureFlagService(masterDb, new MemoryCache(new MemoryCacheOptions()));
            bool nextCalled = false;
            var middleware = new LogisticsTenantMiddleware(ctx =>
            {
                nextCalled = true;
                ctx.Response.StatusCode = 200;
                return Task.CompletedTask;
            });

            // 1. Valid Logistics request
            var logisticsCtx = new DefaultHttpContext();
            logisticsCtx.Request.Path = "/api/logistics/bookings";
            logisticsCtx.User = LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1", "Admin");
            var accessor = new LogisticsTenantContextAccessor();
            var resolver = new LogisticsConnectionResolver(
                LogisticsTestFixture.CreateHttpContextAccessor(logisticsCtx.User),
                masterDb,
                LogisticsTestFixture.CreateConfiguration(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<LogisticsConnectionResolver>.Instance);

            await middleware.InvokeAsync(logisticsCtx, resolver, flagService, accessor);
            Assert.True(nextCalled);
            Assert.Equal(200, logisticsCtx.Response.StatusCode);
            Assert.NotNull(accessor.Current);
            Assert.Equal(1, accessor.Current!.OrganizationId);

            // 2. Non-Logistics HRMS route passes through without touching Logistics accessor
            nextCalled = false;
            var hrmsCtx = new DefaultHttpContext();
            hrmsCtx.Request.Path = "/api/employees";
            var hrmsAccessor = new LogisticsTenantContextAccessor();
            await middleware.InvokeAsync(hrmsCtx, resolver, flagService, hrmsAccessor);
            Assert.True(nextCalled);
            Assert.Null(hrmsAccessor.Current);
        }
    }
}
