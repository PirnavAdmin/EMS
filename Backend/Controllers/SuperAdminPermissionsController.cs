using System;
using System.Linq;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models.Master;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EmployeeManagementSystem.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class SuperAdminPermissionsController : ControllerBase
    {
        private readonly MasterDbContext _masterDb;
        private readonly ITenantProvider _tenantProvider;
        private readonly IMemoryCache _cache;

        public SuperAdminPermissionsController(MasterDbContext masterDb, ITenantProvider tenantProvider, IMemoryCache cache)
        {
            _masterDb = masterDb;
            _tenantProvider = tenantProvider;
            _cache = cache;
        }

        // ============================================================
        // GET MODULE PERMISSIONS FOR AN ORGANIZATION (SuperAdmin Only)
        // ============================================================
        [Authorize(Roles = "SuperAdmin")]
        [HttpGet("{orgCode}")]
        public async Task<IActionResult> GetPermissions(string orgCode)
        {
            if (string.IsNullOrWhiteSpace(orgCode))
                return BadRequest(new { message = "Organization code is required." });

            var normalizedOrgCode = orgCode.Trim();
            var permissions = await _masterDb.OrganizationModulePermissions
                .Where(p => p.OrganizationCode.ToLower() == normalizedOrgCode.ToLower())
                .Select(p => new
                {
                    p.Id,
                    p.OrganizationCode,
                    p.ModuleKey,
                    p.IsEnabled,
                    p.UpdatedAt
                })
                .ToListAsync();

            return Ok(new
            {
                organizationCode = normalizedOrgCode,
                permissions = permissions
            });
        }

        // ============================================================
        // TOGGLE MODULE PERMISSION (SuperAdmin Only)
        // ============================================================
        [Authorize(Roles = "SuperAdmin")]
        [HttpPost("{orgCode}/toggle")]
        public async Task<IActionResult> TogglePermission(string orgCode, [FromBody] ToggleModulePermissionDto dto)
        {
            if (string.IsNullOrWhiteSpace(orgCode) || string.IsNullOrWhiteSpace(dto.ModuleKey))
                return BadRequest(new { message = "Organization code and module key are required." });

            var normalizedKey = dto.ModuleKey.Trim().ToUpperInvariant();
            var normalizedOrgCode = orgCode.Trim();

            var perm = await _masterDb.OrganizationModulePermissions
                .FirstOrDefaultAsync(p =>
                    p.OrganizationCode.ToLower() == normalizedOrgCode.ToLower() &&
                    p.ModuleKey.ToUpper() == normalizedKey);

            if (perm == null)
            {
                perm = new OrganizationModulePermission
                {
                    OrganizationCode = normalizedOrgCode,
                    ModuleKey = normalizedKey,
                    IsEnabled = dto.IsEnabled,
                    UpdatedAt = DateTime.UtcNow
                };
                _masterDb.OrganizationModulePermissions.Add(perm);
            }
            else
            {
                perm.ModuleKey = normalizedKey;
                perm.IsEnabled = dto.IsEnabled;
                perm.UpdatedAt = DateTime.UtcNow;
            }

            await _masterDb.SaveChangesAsync();

            var orgId = await _masterDb.Organizations
                .AsNoTracking()
                .Where(o => o.OrganizationCode.ToLower() == normalizedOrgCode.ToLower())
                .Select(o => o.Id)
                .FirstOrDefaultAsync();
            if (orgId > 0)
            {
                _cache.Remove($"logistics_enabled_{orgId}");
            }

            return Ok(new
            {
                success = true,
                message = $"Module '{normalizedKey}' for organization '{normalizedOrgCode}' set to {(dto.IsEnabled ? "ENABLED" : "DISABLED")}.",
                organizationCode = normalizedOrgCode,
                moduleKey = normalizedKey,
                isEnabled = dto.IsEnabled
            });
        }

        // ============================================================
        // GET CURRENT TENANT MODULE PERMISSIONS (For Active Tenant UI)
        // ============================================================
        [HttpGet("tenant-modules")]
        public async Task<IActionResult> GetCurrentTenantModules()
        {
            var isSuperAdminCaller =
                User.IsInRole("SuperAdmin") ||
                User.HasClaim(c => c.Type == "SuperAdminId");

            var orgCode = _tenantProvider.GetCurrentOrganizationCode();

            if (!isSuperAdminCaller &&
                (string.IsNullOrWhiteSpace(orgCode) || string.Equals(orgCode, "master", StringComparison.OrdinalIgnoreCase)))
            {
                orgCode = User.FindFirst("OrganizationCode")?.Value?.Trim();

                if (string.IsNullOrWhiteSpace(orgCode))
                {
                    var orgIdClaim = User.FindFirst("OrganizationId")?.Value;
                    if (int.TryParse(orgIdClaim, out var parsedOrgId) && parsedOrgId > 0)
                    {
                        orgCode = await _masterDb.Organizations
                            .AsNoTracking()
                            .Where(o => o.Id == parsedOrgId && !o.IsDeleted)
                            .Select(o => o.OrganizationCode)
                            .FirstOrDefaultAsync();
                    }
                }

                if (string.IsNullOrWhiteSpace(orgCode))
                {
                    var adminIdClaim = User.FindFirst("AdminId")?.Value;
                    if (int.TryParse(adminIdClaim, out var parsedAdminId) && parsedAdminId > 0)
                    {
                        orgCode = await (
                            from a in _masterDb.Admins.AsNoTracking()
                            join o in _masterDb.Organizations.AsNoTracking() on a.OrganizationId equals o.Id
                            where a.Id == parsedAdminId && !o.IsDeleted
                            select o.OrganizationCode
                        ).FirstOrDefaultAsync();
                    }
                }
            }

            if (isSuperAdminCaller || string.Equals(orgCode, "master", StringComparison.OrdinalIgnoreCase))
            {
                return Ok(new
                {
                    organizationCode = orgCode ?? "master",
                    isSuperAdminCatalog = true,
                    coreHrmsEnabled = true,
                    sharedEnabled = true,
                    logisticsEnabled = true,
                    modules = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["HRMS"] = true,
                        ["LOGISTICS"] = true,
                        ["SHARED"] = true
                    }
                });
            }

            if (string.IsNullOrWhiteSpace(orgCode))
            {
                return Ok(new
                {
                    organizationCode = string.Empty,
                    isSuperAdminCatalog = false,
                    coreHrmsEnabled = true,
                    sharedEnabled = true,
                    logisticsEnabled = false,
                    modules = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["HRMS"] = true,
                        ["LOGISTICS"] = false,
                        ["SHARED"] = true
                    }
                });
            }

            var rawPermissions = await _masterDb.OrganizationModulePermissions
                .AsNoTracking()
                .Where(p => p.OrganizationCode.ToLower() == orgCode.ToLower())
                .ToListAsync();

            var modules = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var groupedPermissions = rawPermissions
                .Where(p => !string.IsNullOrWhiteSpace(p.ModuleKey))
                .GroupBy(p => p.ModuleKey.Trim().ToUpperInvariant());

            foreach (var group in groupedPermissions)
            {
                var distinctValues = group.Select(g => g.IsEnabled).Distinct().ToList();
                // Fail closed if conflicting duplicate rows exist for the same module key
                modules[group.Key] = distinctValues.Count == 1 && distinctValues[0];
            }

            modules["HRMS"] = true;
            modules["SHARED"] = true;
            if (!modules.ContainsKey("LOGISTICS"))
            {
                modules["LOGISTICS"] = false;
            }

            return Ok(new
            {
                organizationCode = orgCode,
                isSuperAdminCatalog = false,
                coreHrmsEnabled = true,
                sharedEnabled = true,
                logisticsEnabled = modules["LOGISTICS"],
                modules
            });
        }
    }

    public class ToggleModulePermissionDto
    {
        public string ModuleKey { get; set; } = string.Empty;
        public bool IsEnabled { get; set; }
    }
}
