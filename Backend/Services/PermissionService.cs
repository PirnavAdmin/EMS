using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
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
                    .Where(o => o.Id == organizationId.Value && !o.IsDeleted)
                    .Select(o => o.OrganizationCode)
                    .FirstOrDefaultAsync();
            }

            if (string.IsNullOrWhiteSpace(orgCode))
            {
                var currentOrgCode = _tenantProvider.GetCurrentOrganizationCode();
                if (!string.IsNullOrWhiteSpace(currentOrgCode) &&
                    !string.Equals(currentOrgCode, "master", StringComparison.OrdinalIgnoreCase))
                {
                    orgCode = currentOrgCode;
                }
            }

            if (string.IsNullOrWhiteSpace(orgCode))
            {
                return false;
            }

            return await _masterDb.OrganizationModulePermissions
                .AsNoTracking()
                .AnyAsync(p =>
                    p.OrganizationCode == orgCode &&
                    p.ModuleKey.ToUpper() == "LOGISTICS" &&
                    p.IsEnabled);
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
                if (!isLogisticsEnabled && string.Equals(rp.Module?.Suite, "Logistics", StringComparison.OrdinalIgnoreCase))
                    continue;

                var up = userPermissions.FirstOrDefault(x => x.ModuleId == rp.ModuleId);
                var mod = up?.Module ?? rp.Module;

                merged.Add((
                    mod?.DisplayOrder ?? 0,
                    rp.ModuleId,
                    new
                    {
                        ModuleId = rp.ModuleId,
                        ModuleName = mod?.ModuleName,
                        Type = mod?.Type,
                        Suite = string.IsNullOrWhiteSpace(mod?.Suite) ? "HRMS" : mod!.Suite,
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

                if (!isLogisticsEnabled && string.Equals(up.Module?.Suite, "Logistics", StringComparison.OrdinalIgnoreCase))
                    continue;

                merged.Add((
                    up.Module?.DisplayOrder ?? 0,
                    up.ModuleId,
                    new
                    {
                        ModuleId = up.ModuleId,
                        ModuleName = up.Module?.ModuleName,
                        Type = up.Module?.Type,
                        Suite = string.IsNullOrWhiteSpace(up.Module?.Suite) ? "HRMS" : up.Module!.Suite,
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
                    string.Equals(targetModule.Suite, "Logistics", StringComparison.OrdinalIgnoreCase) &&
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

                if (adminPerm == null || !adminPerm.CanAccess)
                    return false;

                return EvaluatePermissionAction(
                    permission,
                    adminPerm.CanAccess,
                    adminPerm.CanView,
                    adminPerm.CanAdd,
                    adminPerm.CanEdit,
                    adminPerm.CanDelete,
                    adminPerm.CanApprove,
                    adminPerm.CanReject,
                    adminPerm.CanAssign,
                    adminPerm.CanDispatch,
                    adminPerm.CanClose,
                    adminPerm.CanExport,
                    adminPerm.CanDownload);
            }

            // 3. Employee Permission Check
            var email = user.FindFirst(ClaimTypes.Email)?.Value;
            var empIdClaim = user.FindFirst("EmployeeId")?.Value;

            Models.Employee? employee = null;
            if (!string.IsNullOrWhiteSpace(email))
            {
                employee = await _context.Employees
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Email != null && e.Email.ToLower() == email.ToLower());
            }

            if (employee == null && !string.IsNullOrWhiteSpace(empIdClaim))
            {
                employee = await _context.Employees
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Employee_Id == empIdClaim);
            }

            if (employee == null)
                return false;

            if (targetModule != null &&
                string.Equals(targetModule.Suite, "Logistics", StringComparison.OrdinalIgnoreCase) &&
                !await IsLogisticsEnabledForTenantAsync(employee.OrganizationId))
            {
                return false;
            }

            // Get merged permission (tenant-specific RolePermission with null fallback)
            var rolePermissionsForModule = await _context.RolePermissions
                .AsNoTracking()
                .Where(x => x.RoleId == employee.RoleId && x.ModuleId == moduleId)
                .ToListAsync();

            var rolePermission = employee.OrganizationId.HasValue
                ? rolePermissionsForModule.FirstOrDefault(x => x.OrganizationId == employee.OrganizationId.Value)
                  ?? rolePermissionsForModule.FirstOrDefault(x => x.OrganizationId == null)
                : rolePermissionsForModule.FirstOrDefault(x => x.OrganizationId == null);

            var userPermission = await _context.UserPermissions
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.EmployeeId == employee.Employee_Id &&
                    x.ModuleId == moduleId);

            bool canAccess = userPermission?.CanAccess ?? rolePermission?.CanAccess ?? false;
            if (!canAccess)
                return false;

            return EvaluatePermissionAction(
                permission,
                canAccess,
                userPermission?.CanView ?? rolePermission?.CanView ?? false,
                userPermission?.CanAdd ?? rolePermission?.CanAdd ?? false,
                userPermission?.CanEdit ?? rolePermission?.CanEdit ?? false,
                userPermission?.CanDelete ?? rolePermission?.CanDelete ?? false,
                userPermission?.CanApprove ?? rolePermission?.CanApprove ?? false,
                userPermission?.CanReject ?? rolePermission?.CanReject ?? false,
                userPermission?.CanAssign ?? rolePermission?.CanAssign ?? false,
                userPermission?.CanDispatch ?? rolePermission?.CanDispatch ?? false,
                userPermission?.CanClose ?? rolePermission?.CanClose ?? false,
                userPermission?.CanExport ?? rolePermission?.CanExport ?? false,
                userPermission?.CanDownload ?? rolePermission?.CanDownload ?? false);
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