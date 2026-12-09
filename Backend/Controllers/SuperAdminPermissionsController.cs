using System;
using System.Linq;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models.Master;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class SuperAdminPermissionsController : ControllerBase
    {
        private readonly MasterDbContext _masterDb;
        private readonly ITenantProvider _tenantProvider;

        public SuperAdminPermissionsController(MasterDbContext masterDb, ITenantProvider tenantProvider)
        {
            _masterDb = masterDb;
            _tenantProvider = tenantProvider;
        }

        // ============================================================
        // GET MODULE PERMISSIONS FOR AN ORGANIZATION (SuperAdmin Only)
        // ============================================================
        [HttpGet("{orgCode}")]
        public async Task<IActionResult> GetPermissions(string orgCode)
        {
            if (string.IsNullOrWhiteSpace(orgCode))
                return BadRequest(new { message = "Organization code is required." });

            var permissions = await _masterDb.OrganizationModulePermissions
                .Where(p => p.OrganizationCode == orgCode)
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
                organizationCode = orgCode,
                permissions = permissions
            });
        }

        // ============================================================
        // TOGGLE MODULE PERMISSION (SuperAdmin Only)
        // ============================================================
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
            var orgCode = _tenantProvider.GetCurrentOrganizationCode();

            if (string.IsNullOrWhiteSpace(orgCode) || string.Equals(orgCode, "master", StringComparison.OrdinalIgnoreCase))
            {
                return Ok(new
                {
                    organizationCode = orgCode ?? string.Empty,
                    isSuperAdminCatalog = true,
                    coreHrmsEnabled = true,
                    sharedEnabled = true,
                    logisticsEnabled = true,
                    modules = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["HRMS"] = true,
                        ["SHARED"] = true
                    }
                });
            }

            var rawPermissions = await _masterDb.OrganizationModulePermissions
                .AsNoTracking()
                .Where(p => p.OrganizationCode.ToLower() == orgCode.ToLower())
                .ToListAsync();

            var modules = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var permission in rawPermissions)
            {
                var key = (permission.ModuleKey ?? string.Empty).Trim().ToUpperInvariant();
                if (!string.IsNullOrEmpty(key))
                {
                    modules[key] = permission.IsEnabled;
                }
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
