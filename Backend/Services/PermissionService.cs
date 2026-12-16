using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace EmployeeManagementSystem.Services
{
    public class PermissionService : IPermissionService
    {
        private readonly AppDbContext _context;
        private readonly MasterDbContext _masterDb;
        private readonly ITenantProvider _tenantProvider;

        public PermissionService(
            AppDbContext context,
            MasterDbContext masterDb,
            ITenantProvider tenantProvider)
        {
            _context = context;
            _masterDb = masterDb;
            _tenantProvider = tenantProvider;
        }

        private async Task<bool> IsLogisticsEnabledForTenantAsync(int? organizationId)
        {
            string? orgCode = null;
            if (organizationId.HasValue && organizationId.Value > 0)
            {
                orgCode = await _masterDb.Organizations
                    .AsNoTracking()
                    .Where(o => o.Id == organizationId.Value && !o.IsDeleted && o.Status == "Active")
                    .Select(o => o.OrganizationCode)
                    .FirstOrDefaultAsync();
            }

            if (string.IsNullOrWhiteSpace(orgCode))
            {
                var currentOrgCode = _tenantProvider.GetCurrentOrganizationCode();
                if (!string.IsNullOrWhiteSpace(currentOrgCode) &&
                    !string.Equals(currentOrgCode, "master", StringComparison.OrdinalIgnoreCase))
                {
                    orgCode = await _masterDb.Organizations
                        .AsNoTracking()
                        .Where(o => o.OrganizationCode == currentOrgCode && !o.IsDeleted && o.Status == "Active")
                        .Select(o => o.OrganizationCode)
                        .FirstOrDefaultAsync();
                }
            }

            if (string.IsNullOrWhiteSpace(orgCode))
            {
                return false;
            }

            var flags = await _masterDb.OrganizationModulePermissions
                .AsNoTracking()
                .Where(p =>
                    p.OrganizationCode.ToLower() == orgCode.ToLower() &&
                    p.ModuleKey.ToUpper() == "LOGISTICS")
                .Select(p => p.IsEnabled)
                .ToListAsync();

            // Fail closed when absent or when conflicting duplicate rows exist
            return flags.Count > 0 && flags.All(isEnabled => isEnabled);
        }

        private async Task<string> ResolveRoleSuiteAsync(int? roleId, int? orgId)
        {
            if (!roleId.HasValue || roleId.Value <= 0)
                return "HRMS";

            var role = await _context.Roles
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.RoleId == roleId.Value);

            if (role == null)
                return "HRMS";

            var explicitSuite = ModuleSuiteHelper.NormalizeRoleSuite(role.SuiteType);
            if (role.DepartmentId.HasValue &&
                (string.IsNullOrWhiteSpace(role.SuiteType) ||
                 string.Equals(role.SuiteType.Trim(), "HRMS", StringComparison.OrdinalIgnoreCase)))
            {
                var depts = await _context.Departments
                    .AsNoTracking()
                    .Where(d => !orgId.HasValue || orgId.Value <= 0 || d.OrganizationId == orgId.Value || d.OrganizationId == 0)
                    .Select(d => new { d.Id, d.ParentDepartmentId, d.DepartmentName })
                    .ToListAsync();

                var lookup = depts.ToDictionary(d => d.Id);
                if (lookup.TryGetValue(role.DepartmentId.Value, out var current))
                {
                    var visited = new HashSet<int>();
                    while (current.ParentDepartmentId.HasValue &&
                           visited.Add(current.Id) &&
                           lookup.TryGetValue(current.ParentDepartmentId.Value, out var parent))
                    {
                        current = parent;
                    }

                    if (string.Equals(current.DepartmentName?.Trim(), "Logistics", StringComparison.OrdinalIgnoreCase))
                        return "Logistics";
                }
            }

            return explicitSuite;
        }

        private static bool EvaluatePermissionAction(
            string permission,
            bool canAccess,
            bool canView,
            bool canAdd,
            bool canEdit,
            bool canDelete,
            bool canApprove,
            bool canReject,
            bool canAssign,
            bool canDispatch,
            bool canClose,
            bool canExport,
            bool canDownload)
        {
            return (permission ?? string.Empty).Trim().ToLower() switch
            {
                "view" => canView,
                "add" => canAdd,
                "edit" => canEdit,
                "delete" => canDelete,
                "approve" => canApprove,
                "reject" => canReject,
                "assign" => canAssign,
                "dispatch" => canDispatch,
                "close" => canClose,
                "export" => canExport,
                "download" => canDownload,
                "access" => canAccess,
                _ => false
            };
        }

        public async Task<List<object>> GetFinalPermissions(string employeeId)
        {
            var employee = await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Employee_Id == employeeId);

            if (employee == null)
                return new List<object>();

            bool isLogisticsEnabled = await IsLogisticsEnabledForTenantAsync(employee.OrganizationId);
            string roleSuite = await ResolveRoleSuiteAsync(employee.RoleId, employee.OrganizationId);

            // Default Role Permissions (tenant-specific with null fallback)
            var allRolePermissions = await _context.RolePermissions
                .AsNoTracking()
                .Include(r => r.Module)
                .Where(r => r.RoleId == employee.RoleId)
                .ToListAsync();

            var rolePermissions = employee.OrganizationId.HasValue
                ? (allRolePermissions.Where(rp => rp.OrganizationId == employee.OrganizationId.Value).ToList() is var tenantPerms && tenantPerms.Any()
                    ? tenantPerms
                    : allRolePermissions.Where(rp => rp.OrganizationId == null).ToList())
                : allRolePermissions.Where(rp => rp.OrganizationId == null).ToList();

            // User Overrides
            var userPermissions = await _context.UserPermissions
                .AsNoTracking()
                .Include(u => u.Module)
                .Where(u => u.EmployeeId == employeeId)
                .ToListAsync();

            var merged = new List<(int DisplayOrder, int ModuleId, object Payload)>();

            // Merge Role + User Permissions
            foreach (var rp in rolePermissions)
            {
                var up = userPermissions.FirstOrDefault(x => x.ModuleId == rp.ModuleId);
                var mod = up?.Module ?? rp.Module;
                if (!ModuleSuiteHelper.IsModuleVisibleForRoleSuite(mod?.Suite, rp.ModuleId, roleSuite, isLogisticsEnabled))
                    continue;

                merged.Add((
                    mod?.DisplayOrder ?? 0,
                    rp.ModuleId,
                    new
                    {
                        ModuleId = rp.ModuleId,
                        ModuleName = mod?.ModuleName,
                        Type = mod?.Type,
                        Suite = ModuleSuiteHelper.NormalizeModuleSuite(mod?.Suite, rp.ModuleId),
                        Category = mod?.Category,
                        DisplayOrder = mod?.DisplayOrder ?? 0,

                        CanAccess = up?.CanAccess ?? rp.CanAccess,
                        CanView = up?.CanView ?? rp.CanView,
                        CanAdd = up?.CanAdd ?? rp.CanAdd,
                        CanEdit = up?.CanEdit ?? rp.CanEdit,
                        CanDelete = up?.CanDelete ?? rp.CanDelete,
                        CanApprove = up?.CanApprove ?? rp.CanApprove,
                        CanReject = up?.CanReject ?? rp.CanReject,
                        CanAssign = up?.CanAssign ?? rp.CanAssign,
                        CanDispatch = up?.CanDispatch ?? rp.CanDispatch,
                        CanClose = up?.CanClose ?? rp.CanClose,
                        CanExport = up?.CanExport ?? rp.CanExport,
                        CanDownload = up?.CanDownload ?? rp.CanDownload
                    }));
            }

            // User-only modules
            foreach (var up in userPermissions)
            {
                if (rolePermissions.Any(r => r.ModuleId == up.ModuleId))
                    continue;

                if (!ModuleSuiteHelper.IsModuleVisibleForRoleSuite(up.Module?.Suite, up.ModuleId, roleSuite, isLogisticsEnabled))
                    continue;

                merged.Add((
                    up.Module?.DisplayOrder ?? 0,
                    up.ModuleId,
                    new
                    {
                        ModuleId = up.ModuleId,
                        ModuleName = up.Module?.ModuleName,
                        Type = up.Module?.Type,
                        Suite = ModuleSuiteHelper.NormalizeModuleSuite(up.Module?.Suite, up.ModuleId),
                        Category = up.Module?.Category,
                        DisplayOrder = up.Module?.DisplayOrder ?? 0,

                        CanAccess = up.CanAccess,
                        CanView = up.CanView,
                        CanAdd = up.CanAdd,
                        CanEdit = up.CanEdit,
                        CanDelete = up.CanDelete,
                        CanApprove = up.CanApprove,
                        CanReject = up.CanReject,
                        CanAssign = up.CanAssign,
                        CanDispatch = up.CanDispatch,
                        CanClose = up.CanClose,
                        CanExport = up.CanExport,
                        CanDownload = up.CanDownload
                    }));
            }

            return merged
                .OrderBy(x => x.DisplayOrder)
                .ThenBy(x => x.ModuleId)
                .Select(x => x.Payload)
                .ToList();
        }

        public async Task<bool> HasPermission(
            ClaimsPrincipal user,
            int moduleId,
            string permission)
        {
            var roleClaim = user.FindFirst(ClaimTypes.Role)?.Value
                            ?? user.FindFirst("role")?.Value;

            // 1. SuperAdmin has unrestricted access
            if (string.Equals(roleClaim, "SuperAdmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim(c => c.Type == "SuperAdminId"))
            {
                return true;
            }

            var targetModule = await _context.Modules
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.ModuleId == moduleId);

            // 2. Admin Permission Check
            if (string.Equals(roleClaim, "Admin", StringComparison.OrdinalIgnoreCase))
            {
                var adminIdClaim = user.FindFirst("AdminId")?.Value;
                if (!int.TryParse(adminIdClaim, out int adminId) || adminId <= 0)
                {
                    return false;
                }

                var admin = await _context.Admins
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Id == adminId);

                if (targetModule != null &&
                    ModuleSuiteHelper.NormalizeModuleSuite(targetModule.Suite, targetModule.ModuleId) == "Logistics" &&
                    !await IsLogisticsEnabledForTenantAsync(admin?.OrganizationId))
                {
                    return false;
                }

                var adminPerm = await _context.AdminPermissions
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.AdminId == adminId && p.ModuleId == moduleId)
                    ?? await _masterDb.AdminPermissions
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.AdminId == adminId && p.ModuleId == moduleId);

                if (adminPerm == null)
                {
                    return false;
                }

                bool adminEffectiveAccess =
                    adminPerm.CanAccess ||
                    adminPerm.CanView ||
                    adminPerm.CanAdd ||
                    adminPerm.CanEdit ||
                    adminPerm.CanDelete ||
                    adminPerm.CanApprove ||
                    adminPerm.CanReject ||
                    adminPerm.CanAssign ||
                    adminPerm.CanDispatch ||
                    adminPerm.CanClose ||
                    adminPerm.CanExport ||
                    adminPerm.CanDownload;

                if (!adminEffectiveAccess)
                    return false;

                permission = (permission ?? "access").Trim().ToLower();

                return permission switch
                {
                    "view" => adminPerm.CanView,
                    "add" => adminPerm.CanAdd,
                    "edit" => adminPerm.CanEdit,
                    "delete" => adminPerm.CanDelete,
                    "approve" => adminPerm.CanApprove,
                    "reject" => adminPerm.CanReject,
                    "assign" => adminPerm.CanAssign,
                    "dispatch" => adminPerm.CanDispatch,
                    "close" => adminPerm.CanClose,
                    "export" => adminPerm.CanExport,
                    "download" => adminPerm.CanDownload,
                    _ => adminEffectiveAccess
                };
            }

            // 3. Employee Permission Check
            var employeeIdClaim = user.FindFirst("EmployeeId")?.Value?.Trim();
            var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim();

            Models.Employee? employee = null;
            if (!string.IsNullOrWhiteSpace(employeeIdClaim))
            {
                employee = await _context.Employees
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Employee_Id == employeeIdClaim);
            }

            if (employee == null && !string.IsNullOrWhiteSpace(email))
            {
                employee = await _context.Employees
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Email == email);
            }

            if (employee == null)
                return false;

            if (ModuleSuiteHelper.NormalizeModuleSuite(targetModule?.Suite, moduleId) == "Logistics" &&
                !await IsLogisticsEnabledForTenantAsync(employee.OrganizationId))
            {
                return false;
            }

            // Get merged permission (user override > tenant role permission > global role permission)
            Models.RolePermission? rolePermission = null;
            if (employee.RoleId.HasValue)
            {
                var rolePermQuery = _context.RolePermissions
                    .AsNoTracking()
                    .Where(x => x.RoleId == employee.RoleId.Value && x.ModuleId == moduleId);

                rolePermission = employee.OrganizationId.HasValue
                    ? await rolePermQuery
                        .OrderByDescending(x => x.OrganizationId == employee.OrganizationId.Value)
                        .FirstOrDefaultAsync(x => x.OrganizationId == employee.OrganizationId.Value || x.OrganizationId == null)
                    : await rolePermQuery
                        .FirstOrDefaultAsync(x => x.OrganizationId == null);
            }

            var userPermission = await _context.UserPermissions
                .AsNoTracking()
                .AsNoTracking()
                .Where(x => x.EmployeeId == employee.Employee_Id && x.ModuleId == moduleId)
                .OrderByDescending(x => employee.OrganizationId.HasValue && x.OrganizationId == employee.OrganizationId.Value)
                .FirstOrDefaultAsync();

            bool canAccess = userPermission?.CanAccess ?? rolePermission?.CanAccess ?? false;
            bool canView = userPermission?.CanView ?? rolePermission?.CanView ?? false;
            bool canAdd = userPermission?.CanAdd ?? rolePermission?.CanAdd ?? false;
            bool canEdit = userPermission?.CanEdit ?? rolePermission?.CanEdit ?? false;
            bool canDelete = userPermission?.CanDelete ?? rolePermission?.CanDelete ?? false;
            bool canApprove = userPermission?.CanApprove ?? rolePermission?.CanApprove ?? false;
            bool canReject = userPermission?.CanReject ?? rolePermission?.CanReject ?? false;
            bool canAssign = userPermission?.CanAssign ?? rolePermission?.CanAssign ?? false;
            bool canDispatch = userPermission?.CanDispatch ?? rolePermission?.CanDispatch ?? false;
            bool canClose = userPermission?.CanClose ?? rolePermission?.CanClose ?? false;
            bool canExport = userPermission?.CanExport ?? rolePermission?.CanExport ?? false;
            bool canDownload = userPermission?.CanDownload ?? rolePermission?.CanDownload ?? false;

            bool effectiveAccess =
                canAccess || canView || canAdd || canEdit || canDelete ||
                canApprove || canReject || canAssign || canDispatch || canClose ||
                canExport || canDownload;

            if (!effectiveAccess)
                return false;

            return EvaluatePermissionAction(
                permission ?? "access",
                effectiveAccess,
                canView,
                canAdd,
                canEdit,
                canDelete,
                canApprove,
                canReject,
                canAssign,
                canDispatch,
                canClose,
                canExport,
                canDownload);
        }

        public async Task<bool> HasModulePermissionByNameAsync(
            ClaimsPrincipal user,
            string moduleName,
            string permission = "view",
            CancellationToken cancellationToken = default)
        {
            if (user?.Identity == null || !user.Identity.IsAuthenticated || string.IsNullOrWhiteSpace(moduleName))
                return false;

            var roleClaim = user.FindFirst(ClaimTypes.Role)?.Value
                            ?? user.FindFirst("role")?.Value;

            if (string.Equals(roleClaim, "SuperAdmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim(c => c.Type == "SuperAdminId"))
            {
                return true;
            }

            var normalizedTarget = moduleName.Trim().ToLowerInvariant();
            if (string.Equals(roleClaim, "Admin", StringComparison.OrdinalIgnoreCase))
            {
                var adminIdClaim = user.FindFirst("AdminId")?.Value;
                if (!int.TryParse(adminIdClaim, out int adminId) || adminId <= 0)
                    return false;

                var tenantModule = await _context.Modules
                    .AsNoTracking()
                    .FirstOrDefaultAsync(m => m.ModuleName.Trim().ToLower() == normalizedTarget, cancellationToken);
                if (tenantModule != null && await HasPermission(user, tenantModule.ModuleId, permission))
                    return true;

                var masterModule = await _masterDb.Modules
                    .AsNoTracking()
                    .FirstOrDefaultAsync(m => m.ModuleName.Trim().ToLower() == normalizedTarget, cancellationToken);
                if (masterModule != null && masterModule.ModuleId != tenantModule?.ModuleId)
                    return await HasPermission(user, masterModule.ModuleId, permission);

                return false;
            }

            var module = await _context.Modules
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.ModuleName.Trim().ToLower() == normalizedTarget, cancellationToken)
                ?? await _masterDb.Modules
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.ModuleName.Trim().ToLower() == normalizedTarget, cancellationToken);

            if (module == null)
                return false;

            return await HasPermission(user, module.ModuleId, permission);
        }

        public async Task<bool> HasModuleAccessAsync(string employeeId, int moduleId) // varsha
        {
            if (string.IsNullOrWhiteSpace(employeeId))
                return false;

            var authorizedIds = await GetEmployeesWithModuleAccessAsync(new[] { employeeId }, moduleId);
            return authorizedIds.Contains(employeeId.Trim());
        }

        public async Task<HashSet<string>> GetEmployeesWithModuleAccessAsync(IEnumerable<string> employeeIds, int moduleId) // varsha
        {
            var normalizedIds = employeeIds?
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList() ?? new List<string>();

            var authorizedEmployeeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!normalizedIds.Any())
                return authorizedEmployeeIds;

            var employees = await _context.Employees
                .AsNoTracking()
                .Where(e => normalizedIds.Contains(e.Employee_Id))
                .Select(e => new { e.Employee_Id, e.RoleId, e.OrganizationId })
                .ToListAsync();

            if (!employees.Any())
                return authorizedEmployeeIds;

            var fetchedEmployeeIds = employees
                .Select(e => e.Employee_Id)
                .ToList();

            // Individual UserPermission overrides for the target module
            var userPermissions = await _context.UserPermissions
                .AsNoTracking()
                .Where(up => fetchedEmployeeIds.Contains(up.EmployeeId) && up.ModuleId == moduleId)
                .ToListAsync();

            // RolePermissions for all non-null RoleIds present among candidate employees
            var roleIds = employees
                .Where(e => e.RoleId.HasValue)
                .Select(e => e.RoleId!.Value)
                .Distinct()
                .ToList();

            var rolePermissions = roleIds.Any()
                ? await _context.RolePermissions
                    .AsNoTracking()
                    .Where(rp => roleIds.Contains(rp.RoleId) && rp.ModuleId == moduleId)
                    .ToListAsync()
                : new List<Models.RolePermission>();

            foreach (var emp in employees)
            {
                // 1. If an individual UserPermission exists for this module, use it exclusively
                var userPermission = userPermissions
                    .Where(up =>
                        string.Equals(up.EmployeeId, emp.Employee_Id, StringComparison.OrdinalIgnoreCase) &&
                        (!emp.OrganizationId.HasValue || up.OrganizationId == null || up.OrganizationId == emp.OrganizationId.Value))
                    .OrderByDescending(up => up.OrganizationId.HasValue && emp.OrganizationId.HasValue && up.OrganizationId.Value == emp.OrganizationId.Value)
                    .FirstOrDefault();

                if (userPermission != null)
                {
                    if (userPermission.CanAccess)
                    {
                        authorizedEmployeeIds.Add(emp.Employee_Id);
                    }
                    continue;
                }

                // 2. Otherwise fall back to RolePermission when RoleId is assigned
                if (!emp.RoleId.HasValue)
                {
                    continue;
                }

                var rolePermission = emp.OrganizationId.HasValue
                    ? rolePermissions.FirstOrDefault(rp => rp.RoleId == emp.RoleId.Value && rp.OrganizationId == emp.OrganizationId.Value)
                      ?? rolePermissions.FirstOrDefault(rp => rp.RoleId == emp.RoleId.Value && rp.OrganizationId == null)
                    : rolePermissions.FirstOrDefault(rp => rp.RoleId == emp.RoleId.Value && rp.OrganizationId == null);

                // 3. Deny access by default if neither UserPermission nor RolePermission enables access
                if (rolePermission != null && rolePermission.CanAccess)
                {
                    authorizedEmployeeIds.Add(emp.Employee_Id);
                }
            }

            return authorizedEmployeeIds;
        }
    }
}