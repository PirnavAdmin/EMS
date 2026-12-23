using System;
using System.Linq;
using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services
{
    public class TenantProvider : ITenantProvider
    {
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IConfiguration _config;
        private readonly IServiceProvider _serviceProvider;
        private readonly IMemoryCache _cache;
        private string? _explicitOrgCode;

        public TenantProvider(
            IHttpContextAccessor httpContextAccessor,
            IConfiguration config,
            IServiceProvider serviceProvider,
            IMemoryCache cache)
        {
            _httpContextAccessor = httpContextAccessor;
            _config = config;
            _serviceProvider = serviceProvider;
            _cache = cache;
        }

        public string? GetCurrentOrganizationCode()
        {
            if (!string.IsNullOrEmpty(_explicitOrgCode))
                return _explicitOrgCode;

            var httpContext = _httpContextAccessor.HttpContext;
            if (httpContext == null)
                return null;

            var isSuperAdmin =
                httpContext.User.IsInRole("SuperAdmin") ||
                httpContext.User.HasClaim(c => c.Type == "SuperAdminId");

            // 0. SuperAdmin paths or SuperAdmin role -> always route to master database
            var path = httpContext.Request.Path.Value ?? string.Empty;
            if (path.StartsWith("/api/SuperAdmin", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/api/superadmin", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/api/DemoRequests", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/api/Settings/landing-page-contact", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/api/SuperAdminPermissions", StringComparison.OrdinalIgnoreCase) ||
                isSuperAdmin)
            {
                return "master";
            }

            // 1. Check Claims
            var orgCodeClaim = httpContext.User.FindFirst("OrganizationCode")?.Value;
            if (!string.IsNullOrWhiteSpace(orgCodeClaim))
                return orgCodeClaim.Trim();

            // Fail closed for authenticated non-SuperAdmin users lacking an OrganizationCode claim:
            // never let a caller-supplied tenant header redirect an authenticated employee/admin into another tenant.
            if (httpContext.User?.Identity?.IsAuthenticated == true)
            {
                return null;
            }

            // 2. Unauthenticated public/login flows may supply explicit tenant header
            if (httpContext.Request.Headers.TryGetValue("X-Organization-Code", out var headerVal) && !string.IsNullOrWhiteSpace(headerVal))
                return headerVal.ToString().Trim();

            if (httpContext.Request.Headers.TryGetValue("X-Tenant-ID", out var tenantVal) && !string.IsNullOrWhiteSpace(tenantVal))
                return tenantVal.ToString().Trim();

            return null;
        }

        public bool HasConflictingTenantHeader(out string? headerOrgCode, out string? claimOrgCode)
        {
            headerOrgCode = null;
            claimOrgCode = null;

            var httpContext = _httpContextAccessor.HttpContext;
            if (httpContext == null || httpContext.User?.Identity?.IsAuthenticated != true)
                return false;

            if (httpContext.User.IsInRole("SuperAdmin") ||
                httpContext.User.HasClaim(c => c.Type == "SuperAdminId"))
            {
                return false;
            }

            claimOrgCode = httpContext.User.FindFirst("OrganizationCode")?.Value?.Trim();

            if (httpContext.Request.Headers.TryGetValue("X-Organization-Code", out var orgHeader) &&
                !string.IsNullOrWhiteSpace(orgHeader))
            {
                headerOrgCode = orgHeader.ToString().Trim();
            }
            else if (httpContext.Request.Headers.TryGetValue("X-Tenant-ID", out var tenantHeader) &&
                     !string.IsNullOrWhiteSpace(tenantHeader))
            {
                headerOrgCode = tenantHeader.ToString().Trim();
            }

            if (string.IsNullOrWhiteSpace(headerOrgCode))
                return false;

            return string.IsNullOrWhiteSpace(claimOrgCode) ||
                   !string.Equals(headerOrgCode, claimOrgCode, StringComparison.OrdinalIgnoreCase);
        }

        public void SetCurrentTenant(string organizationCode)
        {
            _explicitOrgCode = organizationCode?.Trim();
        }

        public string GetTenantConnectionString()
        {
            var orgCode = GetCurrentOrganizationCode();

            if (string.Equals(orgCode, "master", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(orgCode))
            {
                return _config.GetConnectionString("MasterConnection")!;
            }

            string cacheKey = $"tenant_conn_{orgCode.ToLower()}";
            if (_cache.TryGetValue(cacheKey, out string? cachedConnStr) && !string.IsNullOrWhiteSpace(cachedConnStr))
            {
                return cachedConnStr;
            }

            try
            {
                using var scope = _serviceProvider.CreateScope();
                var masterDb = scope.ServiceProvider.GetService(typeof(MasterDbContext)) as MasterDbContext;
                if (masterDb != null)
                {
                   var org = masterDb.Organizations
    .AsNoTracking()
    .FirstOrDefault(o =>
        o.OrganizationCode == orgCode &&
        !o.IsDeleted);

                    if (org != null && !string.IsNullOrWhiteSpace(org.DatabaseName))
                    {
                        var masterConnStr = _config.GetConnectionString("MasterConnection") ?? "";
                        var masterBuilder = new MySqlConnectionStringBuilder(masterConnStr);

                        // var template = _config.GetConnectionString("TenantConnectionTemplate")
                        //     ?? "Server={Host};Port={Port};Database={Database};User={User};Password={Password};SslMode=None;AllowPublicKeyRetrieval=True;Allow User Variables=True;";

                        var host = !string.IsNullOrWhiteSpace(org.DbHost) ? org.DbHost : masterBuilder.Server;
                        var port = org.DbPort > 0 ? org.DbPort : (masterBuilder.Port > 0 ? (int)masterBuilder.Port : 3306);
                        var user = !string.IsNullOrWhiteSpace(org.DbUser) ? org.DbUser : masterBuilder.UserID;
                        var pass = !string.IsNullOrWhiteSpace(org.DbPassword) ? org.DbPassword : masterBuilder.Password;

                       var tenantBuilder = new MySqlConnectionStringBuilder
{
    Server = host,
    Port = (uint)port,
    Database = org.DatabaseName,
    UserID = user,
    Password = pass,

    SslMode = MySqlSslMode.None,
    AllowPublicKeyRetrieval = true,
    AllowUserVariables = true,

    Pooling = true,
    MinimumPoolSize = 0,
    MaximumPoolSize = 10,
    ConnectionIdleTimeout = 60,
    ConnectionTimeout = 15
};

var connStr = tenantBuilder.ConnectionString;

// Cache normalized connection string
_cache.Set(
    cacheKey,
    connStr,
    TimeSpan.FromMinutes(10)
);

return connStr;
                    }
                }
            }
            catch
            {
                // Fallback to MasterConnection if Master DB query fails
            }

            return _config.GetConnectionString("MasterConnection")!;
        }
    }
}
