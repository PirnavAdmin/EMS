using System;
using System.Collections.Generic;
using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace EmployeeManagementSystem.Tests.Logistics
{
    internal static class LogisticsTestFixture
    {
        public static MasterDbContext CreateMasterDbContext()
        {
            var options = new DbContextOptionsBuilder<MasterDbContext>()
                .UseInMemoryDatabase($"MasterDb_{Guid.NewGuid()}")
                .Options;
            return new MasterDbContext(options);
        }

        public static AppDbContext CreateAppDbContext()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase($"AppDb_{Guid.NewGuid()}")
                .Options;
            return new AppDbContext(options);
        }

        public static LogisticsOpsDbContext CreateLogisticsDbContext()
        {
            var options = new DbContextOptionsBuilder<LogisticsOpsDbContext>()
                .UseInMemoryDatabase($"LogisticsDb_{Guid.NewGuid()}")
                .Options;
            return new LogisticsOpsDbContext(options);
        }

        public static IConfiguration CreateConfiguration(string masterDatabase = "ems_master")
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:MasterConnection"] =
                        $"Server=localhost;Port=3306;Database={masterDatabase};User=root;Password=testpass;"
                })
                .Build();
        }

        public static IHttpContextAccessor CreateHttpContextAccessor(
            ClaimsPrincipal? user = null,
            IDictionary<string, string>? headers = null)
        {
            var httpContext = new DefaultHttpContext();
            if (user != null)
            {
                httpContext.User = user;
            }

            if (headers != null)
            {
                foreach (var kv in headers)
                {
                    httpContext.Request.Headers[kv.Key] = kv.Value;
                }
            }

            return new StubHttpContextAccessor(httpContext);
        }

        private sealed class StubHttpContextAccessor : IHttpContextAccessor
        {
            public StubHttpContextAccessor(HttpContext? context) => HttpContext = context;
            public HttpContext? HttpContext { get; set; }
        }

        public static ClaimsPrincipal CreateAuthenticatedUser(
            int? organizationId = null,
            string? organizationCode = null,
            string role = "Admin",
            string? employeeId = null)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Role, role),
                new Claim(ClaimTypes.Email, "user@tenant.test")
            };

            if (organizationId.HasValue)
            {
                claims.Add(new Claim("OrganizationId", organizationId.Value.ToString()));
            }

            if (!string.IsNullOrWhiteSpace(organizationCode))
            {
                claims.Add(new Claim("OrganizationCode", organizationCode));
            }

            if (!string.IsNullOrWhiteSpace(employeeId))
            {
                claims.Add(new Claim("EmployeeId", employeeId));
            }

            return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
        }

        public sealed class StubConnectionResolver : ILogisticsConnectionResolver
        {
            private readonly LogisticsTenantContext _context;

            public StubConnectionResolver(int organizationId, string organizationCode = "ORG1")
            {
                _context = new LogisticsTenantContext(
                    organizationId,
                    organizationCode,
                    $"ems_tenant_{organizationCode.ToLowerInvariant()}",
                    "Server=localhost;Database=test;");
            }

            public Task<LogisticsTenantContext> ResolveCurrentTenantAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(_context);

            public Task<LogisticsTenantContext> ResolveFromPrincipalAsync(ClaimsPrincipal? principal, CancellationToken cancellationToken = default) =>
                Task.FromResult(_context);

            public Task<LogisticsTenantContext> ResolveForOrganizationAsync(int organizationId, CancellationToken cancellationToken = default) =>
                Task.FromResult(_context);
        }

        public sealed class StubFeatureFlagService : ILogisticsFeatureFlagService
        {
            private readonly bool _enabled;

            public StubFeatureFlagService(bool enabled = true)
            {
                _enabled = enabled;
            }

            public Task<bool> IsLogisticsEnabledAsync(int organizationId, CancellationToken cancellationToken = default) =>
                Task.FromResult(_enabled);

            public Task EnsureLogisticsEnabledAsync(int organizationId, CancellationToken cancellationToken = default)
            {
                if (!_enabled)
                {
                    throw new UnauthorizedAccessException("Logistics module is not enabled for this organization.");
                }

                return Task.CompletedTask;
            }
        }
    }
}
