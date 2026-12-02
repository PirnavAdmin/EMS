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

        public PermissionService(AppDbContext context, MasterDbContext masterDb)
        {
            _context = context;
            _masterDb = masterDb;
        }

        public async Task<List<object>> GetFinalPermissions(string employeeId)
        {
            var employee = await _context.Employees
                .FirstOrDefaultAsync(e => e.Employee_Id == employeeId);

            if (employee == null)
                return new List<object>();

            // Default Role Permissions
            var rolePermissions = await _context.RolePermissions
                .Include(r => r.Module)
                .Where(r => r.RoleId == employee.RoleId)
                .ToListAsync();

            // User Overrides
            var userPermissions = await _context.UserPermissions
                .Include(u => u.Module)
                .Where(u => u.EmployeeId == employeeId)
                .ToListAsync();

            var result = new List<object>();

            // Merge Role + User Permissions
            foreach (var rp in rolePermissions)
            {
                var up = userPermissions.FirstOrDefault(x => x.ModuleId == rp.ModuleId);

                result.Add(new
                {
                    ModuleId = rp.ModuleId,
                    ModuleName = rp.Module?.ModuleName,
                    Type = rp.Module?.Type,

                    CanAccess = up?.CanAccess ?? rp.CanAccess,
                    CanView = up?.CanView ?? rp.CanView,
                    CanAdd = up?.CanAdd ?? rp.CanAdd,
                    CanEdit = up?.CanEdit ?? rp.CanEdit,
                    CanDelete = up?.CanDelete ?? rp.CanDelete
                });
            }

            // User-only modules
            foreach (var up in userPermissions)
            {
                if (!rolePermissions.Any(r => r.ModuleId == up.ModuleId))
                {
                    result.Add(new
                    {
                        ModuleId = up.ModuleId,
                        ModuleName = up.Module?.ModuleName,
                        Type = up.Module?.Type,

                        CanAccess = up.CanAccess,
                        CanView = up.CanView,
                        CanAdd = up.CanAdd,
                        CanEdit = up.CanEdit,
                        CanDelete = up.CanDelete
                    });
                }
            }

            return result;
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

            // 2. Admin Permission Check
            if (string.Equals(roleClaim, "Admin", StringComparison.OrdinalIgnoreCase))
            {
                var adminIdClaim = user.FindFirst("AdminId")?.Value;
                if (!int.TryParse(adminIdClaim, out int adminId) || adminId <= 0)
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

                permission = permission.Trim().ToLower();
                return permission switch
                {
                    "view" => adminPerm.CanView,
                    "add" => adminPerm.CanAdd,
                    "edit" => adminPerm.CanEdit,
                    "delete" => adminPerm.CanDelete,
                    _ => adminPerm.CanAccess
                };
            }

            // 3. Employee Permission Check
            var email = user.FindFirst(ClaimTypes.Email)?.Value;

            if (string.IsNullOrWhiteSpace(email))
                return false;

            var employee = await _context.Employees
                .FirstOrDefaultAsync(e => e.Email == email);

            if (employee == null)
                return false;

            // Get merged permission
            var rolePermission = await _context.RolePermissions
                .FirstOrDefaultAsync(x =>
                    x.RoleId == employee.RoleId &&
                    x.ModuleId == moduleId);

            var userPermission = await _context.UserPermissions
                .FirstOrDefaultAsync(x =>
                    x.EmployeeId == employee.Employee_Id &&
                    x.ModuleId == moduleId);

            bool canAccess = userPermission?.CanAccess ?? rolePermission?.CanAccess ?? false;
            bool canView = userPermission?.CanView ?? rolePermission?.CanView ?? false;
            bool canAdd = userPermission?.CanAdd ?? rolePermission?.CanAdd ?? false;
            bool canEdit = userPermission?.CanEdit ?? rolePermission?.CanEdit ?? false;
            bool canDelete = userPermission?.CanDelete ?? rolePermission?.CanDelete ?? false;

            if (!canAccess)
                return false;

            permission = permission.Trim().ToLower();

            return permission switch
            {
                "view" => canView,
                "add" => canAdd,
                "edit" => canEdit,
                "delete" => canDelete,
                _ => false
            };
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