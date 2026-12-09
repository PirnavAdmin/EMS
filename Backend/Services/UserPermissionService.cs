using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Microsoft.EntityFrameworkCore;
using OpenXmlPowerTools;
using EmployeeManagementSystem.Helpers;
using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.Services
{
    public class UserPermissionService : IUserPermissionService
    {
        private readonly AppDbContext _context;
        private readonly MasterDbContext _masterDb;
        private readonly ITenantProvider _tenantProvider;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public UserPermissionService(
            AppDbContext context,
            MasterDbContext masterDb,
            ITenantProvider tenantProvider,
            IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _masterDb = masterDb;
            _tenantProvider = tenantProvider;
            _httpContextAccessor = httpContextAccessor;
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
                    p.OrganizationCode.ToLower() == orgCode.ToLower() &&
                    p.ModuleKey.ToUpper() == "LOGISTICS" &&
                    p.IsEnabled);
        }

        private async Task<string> ResolveRoleSuiteAsync(int roleId, int? orgId)
        {
            var role = await _context.Roles
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.RoleId == roleId);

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

        private async Task<int?> GetTenantOrgIdAsync()
        {
            var user = _httpContextAccessor.HttpContext?.User;
            if (user == null) return null;
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
            return orgId;
        }
        public async Task SavePermissions(SaveUserPermissionDto dto)
        {
            var orgId = await GetTenantOrgIdAsync();

            // =====================================================
            // 1. GET EMPLOYEE
            // =====================================================

            var employee = await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Employee_Id == dto.EmployeeId);

            if (employee == null)
                throw new Exception("Employee not found.");

            if (orgId.HasValue && orgId.Value > 0 && employee.OrganizationId != orgId.Value)
                throw new UnauthorizedAccessException("Cannot manage permissions for an employee outside your organization.");

            if (!employee.AdminId.HasValue)
                throw new Exception(
                    "AdminId is not assigned to this employee.");

            if (!employee.RoleId.HasValue)
                throw new Exception(
                    "RoleId is not assigned to this employee.");

            int adminId = employee.AdminId.Value;
            int roleId = employee.RoleId.Value;


            // =====================================================
            // 2. GET ADMIN ALLOWED PERMISSIONS
            // SuperAdmin -> Admin
            // =====================================================

            var adminPermissions =
                await _context.AdminPermissions
                    .AsNoTracking()
                    .Where(x =>
                        x.AdminId == adminId &&
                        x.CanAccess)
                    .ToListAsync();

            if (!adminPermissions.Any())
                throw new Exception(
                    "No modules are assigned to this Admin.");


            // =====================================================
            // 3. GET ROLE PERMISSIONS
            // Admin -> Role
            // =====================================================

            var rolePermissions =
                await _context.RolePermissions
                    .AsNoTracking()
                    .Where(x =>
                        x.RoleId == roleId &&
                        x.CanAccess)
                    .ToListAsync();


            // =====================================================
            // 4. VALIDATE USER REQUEST
            // =====================================================

            foreach (var module in dto.Modules)
            {
                // -----------------------------
                // Check Admin permission
                // -----------------------------

                var adminPermission =
                    adminPermissions.FirstOrDefault(x =>
                        x.ModuleId == module.ModuleId);

                if (adminPermission == null)
                {
                    throw new Exception(
                        $"Module {module.ModuleId} is not allowed for this Admin.");
                }


                // -----------------------------
                // Check Role permission
                // -----------------------------

                //var rolePermission =
                //    rolePermissions.FirstOrDefault(x =>
                //        x.ModuleId == module.ModuleId);

                //if (rolePermission == null)
                //{
                //    throw new Exception(
                //        $"Module {module.ModuleId} is not allowed for this employee's role.");
                //}


                // =================================================
                // USER CANNOT EXCEED ROLE PERMISSIONS
                // =================================================

                //if (module.CanView &&
                //    !rolePermission.CanView)
                //{
                //    throw new Exception(
                //        $"View permission is not allowed for module {module.ModuleId}.");
                //}

                //if (module.CanAdd &&
                //    !rolePermission.CanAdd)
                //{
                //    throw new Exception(
                //        $"Add permission is not allowed for module {module.ModuleId}.");
                //}

                //if (module.CanEdit &&
                //    !rolePermission.CanEdit)
                //{
                //    throw new Exception(
                //        $"Edit permission is not allowed for module {module.ModuleId}.");
                //}

                //if (module.CanDelete &&
                //    !rolePermission.CanDelete)
                //{
                //    throw new Exception(
                //        $"Delete permission is not allowed for module {module.ModuleId}.");
                //}
            }


            // =====================================================
            // 5. REMOVE OLD USER OVERRIDES ONLY FOR SUBMITTED MODULES
            // =====================================================

            var submittedModuleIds = dto.Modules
                .Select(x => x.ModuleId)
                .Distinct()
                .ToList();

            var existing =
                await _context.UserPermissions
                    .Where(x =>
                        x.EmployeeId == dto.EmployeeId &&
                        submittedModuleIds.Contains(x.ModuleId))
                    .ToListAsync();

            if (existing.Any())
            {
                _context.UserPermissions
                    .RemoveRange(existing);
            }


            // =====================================================
            // 6. CREATE USER OVERRIDES
            // =====================================================

            var list = dto.Modules
                .Select(x => new UserPermission
                {
                    OrganizationId = orgId ?? employee.OrganizationId,

                    EmployeeId = dto.EmployeeId,

                    ModuleId = x.ModuleId,

                    // automatically calculate
                    CanAccess =
                        x.CanView ||
                        x.CanAdd ||
                        x.CanEdit ||
                        x.CanDelete ||
                        x.CanApprove ||
                        x.CanReject ||
                        x.CanAssign ||
                        x.CanDispatch ||
                        x.CanClose ||
                        x.CanExport ||
                        x.CanDownload,

                    CanView = x.CanView,
                    CanAdd = x.CanAdd,
                    CanEdit = x.CanEdit,
                    CanDelete = x.CanDelete,
                    CanApprove = x.CanApprove,
                    CanReject = x.CanReject,
                    CanAssign = x.CanAssign,
                    CanDispatch = x.CanDispatch,
                    CanClose = x.CanClose,
                    CanExport = x.CanExport,
                    CanDownload = x.CanDownload,

                    CreatedAt = DateTime.UtcNow
                })
                .ToList();



            // =====================================================
            // 7. SAVE
            // =====================================================

            await _context.UserPermissions
                .AddRangeAsync(list);

            await _context.SaveChangesAsync();
        }
        public async Task<List<RolePermissionResponseDto>>
       GetPermissions(string employeeId)
        {
            var orgId = await GetTenantOrgIdAsync();

            // =====================================================
            // 1. EMPLOYEE
            // =====================================================

            var normalizedEmployeeId =
     Uri.UnescapeDataString(employeeId ?? string.Empty).Trim();

            var employee =
                await _context.Employees
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x =>
                        x.Employee_Id.Trim() == normalizedEmployeeId);

            if (employee == null)
                throw new Exception(
                    $"Employee not found for EmployeeId: {normalizedEmployeeId}");

            if (orgId.HasValue && orgId.Value > 0 && employee.OrganizationId != orgId.Value)
                throw new UnauthorizedAccessException("Cannot access permissions for an employee outside your organization.");

            if (!employee.AdminId.HasValue)
                throw new Exception(
                    "AdminId is not assigned to employee.");

            if (!employee.RoleId.HasValue)
                throw new Exception(
                    "RoleId is not assigned to employee.");


            int adminId = employee.AdminId.Value;
            int roleId = employee.RoleId.Value;


            // =====================================================
            // 2. ADMIN ALLOWED MODULES
            // =====================================================

            var adminAllowedModuleIds =
                await _context.AdminPermissions
                    .AsNoTracking()
                    .Where(x =>
                        x.AdminId == adminId &&
                        x.CanAccess)
                    .Select(x => x.ModuleId)
                    .ToListAsync();


            // =====================================================
            // 3. ROLE PERMISSIONS
            // =====================================================

            var rolePermissions =
                await _context.RolePermissions
                    .AsNoTracking()
                    .Where(x =>
                        x.RoleId == roleId &&
                        x.CanAccess &&
                        adminAllowedModuleIds.Contains(
                            x.ModuleId))
                    .ToListAsync();


            //var roleModuleIds =
            //    rolePermissions
            //        .Select(x => x.ModuleId)
            //        .ToList();


            //// =====================================================
            //// 4. LOAD ONLY ROLE ALLOWED MODULES
            //// =====================================================

            //var modules =
            //    await _context.Modules
            //        .AsNoTracking()
            //        .Where(x =>
            //            roleModuleIds.Contains(x.ModuleId))
            //        .OrderBy(x => x.ModuleId)
            //        .ToListAsync();

            bool isLogisticsEnabled = await IsLogisticsEnabledForTenantAsync(orgId ?? employee.OrganizationId);
            string roleSuite = await ResolveRoleSuiteAsync(roleId, orgId ?? employee.OrganizationId);

            var allAllowedModules = await _context.Modules
                .AsNoTracking()
                .Where(x => adminAllowedModuleIds.Contains(x.ModuleId))
                .OrderBy(x => x.DisplayOrder)
                .ThenBy(x => x.ModuleId)
                .ToListAsync();

            var modules = allAllowedModules
                .Where(x => ModuleSuiteHelper.IsModuleVisibleForRoleSuite(x.Suite, x.ModuleId, roleSuite, isLogisticsEnabled))
                .ToList();


            // =====================================================
            // 5. USER OVERRIDES
            // =====================================================

            //var userPermissions =
            //    await _context.UserPermissions
            //        .AsNoTracking()
            //        .Where(x =>
            //            x.EmployeeId == employeeId &&
            //            roleModuleIds.Contains(
            //                x.ModuleId))
            //        .ToListAsync();

            var userPermissions =
    await _context.UserPermissions
        .AsNoTracking()
        .Where(x =>
            x.EmployeeId == employeeId &&
            adminAllowedModuleIds.Contains(x.ModuleId))
        .ToListAsync();


            // =====================================================
            // 6. MERGE ROLE + USER
            // =====================================================

            var result = modules.Select(module =>
            {
                //var rolePermission =
                //    rolePermissions.First(x =>
                //        x.ModuleId == module.ModuleId);

                //var userPermission =
                //    userPermissions.FirstOrDefault(x =>
                //        x.ModuleId == module.ModuleId);

                var rolePermission =
    rolePermissions.FirstOrDefault(x =>
        x.ModuleId == module.ModuleId);

                var userPermission =
                    userPermissions.FirstOrDefault(x =>
                        x.ModuleId == module.ModuleId);


                return new RolePermissionResponseDto
                {
                    ModuleId = module.ModuleId,

                    ModuleName = module.ModuleName,

                    Type = module.Type,

                    Suite = ModuleSuiteHelper.NormalizeModuleSuite(module.Suite, module.ModuleId),

                    Category = module.Category,

                    DisplayOrder = module.DisplayOrder,

                    // USER OVERRIDE
                    // otherwise ROLE permission

                    CanAccess =
    userPermission?.CanAccess
    ?? rolePermission?.CanAccess
    ?? false,

                    CanView =
    userPermission?.CanView
    ?? rolePermission?.CanView
    ?? false,

                    CanAdd =
    userPermission?.CanAdd
    ?? rolePermission?.CanAdd
    ?? false,

                    CanEdit =
    userPermission?.CanEdit
    ?? rolePermission?.CanEdit
    ?? false,

                    CanDelete =
    userPermission?.CanDelete
    ?? rolePermission?.CanDelete
    ?? false,

                    CanApprove =
    userPermission?.CanApprove
    ?? rolePermission?.CanApprove
    ?? false,

                    CanReject =
    userPermission?.CanReject
    ?? rolePermission?.CanReject
    ?? false,

                    CanAssign =
    userPermission?.CanAssign
    ?? rolePermission?.CanAssign
    ?? false,

                    CanDispatch =
    userPermission?.CanDispatch
    ?? rolePermission?.CanDispatch
    ?? false,

                    CanClose =
    userPermission?.CanClose
    ?? rolePermission?.CanClose
    ?? false,

                    CanExport =
    userPermission?.CanExport
    ?? rolePermission?.CanExport
    ?? false,

                    CanDownload =
    userPermission?.CanDownload
    ?? rolePermission?.CanDownload
    ?? false
                };

            }).ToList();


            return result;
        }
        public async Task<List<object>>
     GetAllowedModules(string employeeId)
        {
            var orgId = await GetTenantOrgIdAsync();

            // =====================================================
            // 1. GET EMPLOYEE
            // =====================================================

            var employee =
                await _context.Employees
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x =>
                        x.Employee_Id == employeeId);

            if (employee == null)
                return new List<object>();

            if (orgId.HasValue && orgId.Value > 0 && employee.OrganizationId != orgId.Value)
                return new List<object>();

            if (!employee.AdminId.HasValue ||
                !employee.RoleId.HasValue)
            {
                return new List<object>();
            }

            int adminId = employee.AdminId.Value;
            int roleId = employee.RoleId.Value;


            // =====================================================
            // 2. GET ADMIN ALLOWED MODULES
            // =====================================================

            var adminAllowedModuleIds =
                await _context.AdminPermissions
                    .AsNoTracking()
                    .Where(x =>
                        x.AdminId == adminId &&
                        x.CanAccess)
                    .Select(x => x.ModuleId)
                    .ToListAsync();

            if (!adminAllowedModuleIds.Any())
                return new List<object>();


            // =====================================================
            // 3. GET ROLE ALLOWED MODULES
            // =====================================================

            var rolePermissions =
                await _context.RolePermissions
                    .AsNoTracking()
                    .Include(x => x.Module)
                    .Where(x =>
                        x.RoleId == roleId &&
                        adminAllowedModuleIds.Contains(x.ModuleId) &&
                        x.CanAccess)
                    .ToListAsync();

            if (!rolePermissions.Any())
                return new List<object>();


            // =====================================================
            // 4. GET USER PERMISSIONS
            // =====================================================

            var userPermissions =
                await _context.UserPermissions
                    .AsNoTracking()
                    .Where(x =>
                        x.EmployeeId == employeeId &&
                        adminAllowedModuleIds.Contains(x.ModuleId))
                    .ToListAsync();


            // =====================================================
            // 5. MERGE ROLE + USER
            // =====================================================

            bool isLogisticsEnabled = await IsLogisticsEnabledForTenantAsync(orgId ?? employee.OrganizationId);
            string roleSuite = await ResolveRoleSuiteAsync(roleId, orgId ?? employee.OrganizationId);

            var result = new List<(int DisplayOrder, int ModuleId, object Payload)>();

            foreach (var rolePermission in rolePermissions)
            {
                if (!ModuleSuiteHelper.IsModuleVisibleForRoleSuite(rolePermission.Module?.Suite, rolePermission.ModuleId, roleSuite, isLogisticsEnabled))
                    continue;

                var userPermission =
                    userPermissions.FirstOrDefault(x =>
                        x.ModuleId == rolePermission.ModuleId);


                // USER OVERRIDE
                // OTHERWISE ROLE PERMISSION

                bool canAccess =
                    userPermission?.CanAccess
                    ?? rolePermission.CanAccess;


                // If user explicitly disabled module
                if (!canAccess)
                    continue;


                result.Add((
                    rolePermission.Module?.DisplayOrder ?? 0,
                    rolePermission.ModuleId,
                    new
                    {
                        ModuleId = rolePermission.ModuleId,

                        ModuleName = rolePermission.Module.ModuleName,

                        Type = rolePermission.Module.Type,

                        Suite = ModuleSuiteHelper.NormalizeModuleSuite(rolePermission.Module.Suite, rolePermission.ModuleId),

                        Category = rolePermission.Module.Category,

                        DisplayOrder = rolePermission.Module.DisplayOrder,

                        CanAccess = canAccess,

                        CanView =
                            userPermission?.CanView
                            ?? rolePermission.CanView,

                        CanAdd =
                            userPermission?.CanAdd
                            ?? rolePermission.CanAdd,

                        CanEdit =
                            userPermission?.CanEdit
                            ?? rolePermission.CanEdit,

                        CanDelete =
                            userPermission?.CanDelete
                            ?? rolePermission.CanDelete,

                        CanApprove =
                            userPermission?.CanApprove
                            ?? rolePermission.CanApprove,

                        CanReject =
                            userPermission?.CanReject
                            ?? rolePermission.CanReject,

                        CanAssign =
                            userPermission?.CanAssign
                            ?? rolePermission.CanAssign,

                        CanDispatch =
                            userPermission?.CanDispatch
                            ?? rolePermission.CanDispatch,

                        CanClose =
                            userPermission?.CanClose
                            ?? rolePermission.CanClose,

                        CanExport =
                            userPermission?.CanExport
                            ?? rolePermission.CanExport,

                        CanDownload =
                            userPermission?.CanDownload
                            ?? rolePermission.CanDownload
                    }));
            }


            return result
                .OrderBy(x => x.DisplayOrder)
                .ThenBy(x => x.ModuleId)
                .Select(x => x.Payload)
                .ToList();
        }
    }
}