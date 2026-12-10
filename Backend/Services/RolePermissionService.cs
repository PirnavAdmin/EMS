using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services
{
    public class RolePermissionService : IRolePermissionService
    {
        private readonly AppDbContext _context;
        private readonly MasterDbContext _masterDb;
        private readonly ITenantProvider _tenantProvider;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IFaceVerificationSchemaInitializer? _schemaInitializer;

        public RolePermissionService(
            
            AppDbContext context,
           
            MasterDbContext masterDb,
            ITenantProvider tenantProvider,
            IHttpContextAccessor httpContextAccessor,
            IFaceVerificationSchemaInitializer? schemaInitializer = null)
        {
            _context = context;
            _masterDb = masterDb;
            _tenantProvider = tenantProvider;
            _httpContextAccessor = httpContextAccessor;
            _schemaInitializer = schemaInitializer;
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

        private async Task<string> ResolveRoleEffectiveSuiteAsync(Role role, int? orgId)
        {
            if (!string.IsNullOrWhiteSpace(role.SuiteType))
            {
                var explicitSuite = ModuleSuiteHelper.NormalizeRoleSuite(role.SuiteType);
                if (role.DepartmentId.HasValue)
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

                        if (string.Equals(role.SuiteType.Trim(), "HRMS", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(current.DepartmentName?.Trim(), "Logistics", StringComparison.OrdinalIgnoreCase))
                        {
                            return "Logistics";
                        }
                    }
                }

                return explicitSuite;
            }

            if (role.DepartmentId.HasValue)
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

            return "HRMS";
        }

        // Save Permissions (RoleName based)
        public async Task SavePermissions(
     int adminId,
     SaveRolePermissionDto dto)
        {
            // =====================================================
            // 1. VALIDATE ADMIN & ORG
            // =====================================================

            var admin = await _context.Admins
                .FirstOrDefaultAsync(a => a.Id == adminId);

            if (admin == null)
                throw new Exception("Admin not found.");

            var orgId = admin.OrganizationId;


            // =====================================================
            // 2. GET ROLE
            // =====================================================

            var role = await _context.Roles
                .Where(r => r.Name == dto.RoleName &&
                            (!orgId.HasValue || r.OrganizationId == orgId.Value || r.OrganizationId == null))
                .OrderByDescending(r => orgId.HasValue && r.OrganizationId == orgId.Value)
                .FirstOrDefaultAsync();

            if (role == null)
                throw new Exception("Invalid Role Name");


            // =====================================================
            // 3. GET MODULES ALLOWED BY SUPERADMIN
            // =====================================================

            var adminAllowedPermissions = await _context.AdminPermissions
                .AsNoTracking()
                .Where(x =>
                    x.AdminId == adminId &&
                    x.CanAccess)
                .ToListAsync();

            if (!adminAllowedPermissions.Any())
                throw new Exception(
                    "No modules are assigned to this Admin by SuperAdmin.");


            // =====================================================
            // 4. VALIDATE REQUESTED MODULES
            // =====================================================

            foreach (var module in dto.Modules)
            {
                var adminPermission = adminAllowedPermissions
                    .FirstOrDefault(x =>
                        x.ModuleId == module.ModuleId);

                if (adminPermission == null)
                {
                    throw new Exception(
                        $"Module {module.ModuleId} is not allowed for this Admin.");
                }


                // Admin cannot give VIEW if SuperAdmin didn't give VIEW
                if (module.CanView &&
                    !adminPermission.CanView)
                {
                    throw new Exception(
                        $"View permission is not allowed for module {module.ModuleId}.");
                }


                // Admin cannot give ADD if SuperAdmin didn't give ADD
                if (module.CanAdd &&
                    !adminPermission.CanAdd)
                {
                    throw new Exception(
                        $"Add permission is not allowed for module {module.ModuleId}.");
                }


                // Admin cannot give EDIT if SuperAdmin didn't give EDIT
                if (module.CanEdit &&
                    !adminPermission.CanEdit)
                {
                    throw new Exception(
                        $"Edit permission is not allowed for module {module.ModuleId}.");
                }


                // Admin cannot give DELETE if SuperAdmin didn't give DELETE
                if (module.CanDelete &&
                    !adminPermission.CanDelete)
                {
                    throw new Exception(
                        $"Delete permission is not allowed for module {module.ModuleId}.");
                }

                if (module.CanApprove && !adminPermission.CanApprove)
                    throw new Exception($"Approve permission is not allowed for module {module.ModuleId}.");

                if (module.CanReject && !adminPermission.CanReject)
                    throw new Exception($"Reject permission is not allowed for module {module.ModuleId}.");

                if (module.CanAssign && !adminPermission.CanAssign)
                    throw new Exception($"Assign permission is not allowed for module {module.ModuleId}.");

                if (module.CanDispatch && !adminPermission.CanDispatch)
                    throw new Exception($"Dispatch permission is not allowed for module {module.ModuleId}.");

                if (module.CanClose && !adminPermission.CanClose)
                    throw new Exception($"Close permission is not allowed for module {module.ModuleId}.");

                if (module.CanExport && !adminPermission.CanExport)
                    throw new Exception($"Export permission is not allowed for module {module.ModuleId}.");

                if (module.CanDownload && !adminPermission.CanDownload)
                    throw new Exception($"Download permission is not allowed for module {module.ModuleId}.");
            }


            // =====================================================
            // 5. REMOVE EXISTING ROLE PERMISSIONS
            // ONLY FOR MODULES SUBMITTED IN THIS SAVE REQUEST
            // (Preserves saved permissions belonging to other suites)
            // =====================================================

            var submittedModuleIds = dto.Modules
                .Select(x => x.ModuleId)
                .Distinct()
                .ToList();


            var existingPermissions = await _context.RolePermissions
                .Where(rp =>
                    rp.RoleId == role.RoleId &&
                    (!orgId.HasValue || rp.OrganizationId == orgId.Value) &&
                    submittedModuleIds.Contains(rp.ModuleId))
                .ToListAsync();


            if (existingPermissions.Any())
            {
                _context.RolePermissions
                    .RemoveRange(existingPermissions);
            }


            // =====================================================
            // 6. SAVE NEW ROLE PERMISSIONS
            // =====================================================
            var newPermissions = dto.Modules
                .Select(m => new RolePermission
                {
                    RoleId = role.RoleId,
                    OrganizationId = orgId,
                    ModuleId = m.ModuleId,

                    // Automatically allow module if ANY permission is given
                    CanAccess =
                        m.CanView ||
                        m.CanAdd ||
                        m.CanEdit ||
                        m.CanDelete ||
                        m.CanApprove ||
                        m.CanReject ||
                        m.CanAssign ||
                        m.CanDispatch ||
                        m.CanClose ||
                        m.CanExport ||
                        m.CanDownload,

                    CanView = m.CanView,
                    CanAdd = m.CanAdd,
                    CanEdit = m.CanEdit,
                    CanDelete = m.CanDelete,
                    CanApprove = m.CanApprove,
                    CanReject = m.CanReject,
                    CanAssign = m.CanAssign,
                    CanDispatch = m.CanDispatch,
                    CanClose = m.CanClose,
                    CanExport = m.CanExport,
                    CanDownload = m.CanDownload
                })
                .ToList();


            await _context.RolePermissions
                .AddRangeAsync(newPermissions);


            await _context.SaveChangesAsync();
        }
        // Get Permissions (RoleName based)
        public async Task<List<RolePermissionResponseDto>> GetPermissions(
       int adminId,
       string roleName)
        {
            if (_schemaInitializer != null)
            {
                await _schemaInitializer.EnsureSchemaAsync();
            }

            // =====================================================
            // 1. VALIDATE ADMIN
            // =====================================================

            var admin = await _context.Admins
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == adminId);

            if (admin == null)
                throw new Exception("Admin not found.");

            var orgId = admin.OrganizationId;


            // =====================================================
            // 2. GET ROLE
            // =====================================================

            var role = await _context.Roles
                .AsNoTracking()
                .Where(r => r.Name == roleName &&
                            (!orgId.HasValue || r.OrganizationId == orgId.Value || r.OrganizationId == null))
                .OrderByDescending(r => orgId.HasValue && r.OrganizationId == orgId.Value)
                .FirstOrDefaultAsync();

            if (role == null)
                throw new Exception("Role not found");


            // =====================================================
            // 3. GET MODULES GIVEN TO ADMIN BY SUPERADMIN
            // =====================================================

            var adminPermissions = await _context.AdminPermissions
                .AsNoTracking()
                .Where(ap =>
                    ap.AdminId == adminId &&
                    ap.CanAccess)
                .ToListAsync();


            var allowedModuleIds = adminPermissions
                .Select(x => x.ModuleId)
                .ToList();


            // =====================================================
            // 4. GET ALLOWED MODULE DETAILS FILTERED BY ROLE SUITE
            // =====================================================

            bool isLogisticsEnabled = await IsLogisticsEnabledForTenantAsync(orgId);
            string roleSuite = await ResolveRoleEffectiveSuiteAsync(role, orgId);

            var allAllowedModules = await _context.Modules
                .AsNoTracking()
                .Where(m => allowedModuleIds.Contains(m.ModuleId))
                .OrderBy(m => m.DisplayOrder)
                .ThenBy(m => m.ModuleId)
                .ToListAsync();


            // =====================================================
            // 5. GET ROLE PERMISSIONS (TENANT SPECIFIC WITH DEFAULT FALLBACK)
            // =====================================================

            var rolePermissionsQuery = _context.RolePermissions
                .AsNoTracking()
                .Where(rp =>
                    rp.RoleId == role.RoleId &&
                    allowedModuleIds.Contains(rp.ModuleId));

            List<RolePermission> rolePermissions;
            if (orgId.HasValue)
            {
                var tenantPermissions = await rolePermissionsQuery
                    .Where(rp => rp.OrganizationId == orgId.Value)
                    .ToListAsync();

                if (!tenantPermissions.Any())
                {
                    tenantPermissions = await rolePermissionsQuery
                        .Where(rp => rp.OrganizationId == null)
                        .ToListAsync();
                }
                rolePermissions = tenantPermissions;
            }
            else
            {
                rolePermissions = await rolePermissionsQuery
                    .Where(rp => rp.OrganizationId == null)
                    .ToListAsync();
            }

            var modules = allAllowedModules
                .Where(m =>
                {
                    if (ModuleSuiteHelper.IsModuleVisibleForRoleSuite(m.Suite, m.ModuleId, roleSuite, isLogisticsEnabled))
                        return true;

                    if (roleSuite == "Shared")
                    {
                        var existingPerm = rolePermissions.FirstOrDefault(rp => rp.ModuleId == m.ModuleId);
                        if (existingPerm != null && existingPerm.CanAccess)
                        {
                            var normalizedSuite = ModuleSuiteHelper.NormalizeModuleSuite(m.Suite, m.ModuleId);
                            return normalizedSuite != "Logistics" || isLogisticsEnabled;
                        }
                    }

                    return false;
                })
                .ToList();


            // =====================================================
            // 6. MERGE
            // =====================================================

            var result = modules.Select(module =>
            {
                var rolePermission = rolePermissions
                    .FirstOrDefault(p =>
                        p.ModuleId == module.ModuleId);

                return new RolePermissionResponseDto
                {
                    ModuleId = module.ModuleId,

                    ModuleName = module.ModuleName,

                    Type = module.Type,

                    Suite = ModuleSuiteHelper.NormalizeModuleSuite(module.Suite, module.ModuleId),

                    Category = module.Category,

                    DisplayOrder = module.DisplayOrder,

                    // ROLE'S CURRENT PERMISSIONS

                    CanAccess =
                        rolePermission?.CanAccess ?? false,

                    CanView =
                        rolePermission?.CanView ?? false,

                    CanAdd =
                        rolePermission?.CanAdd ?? false,

                    CanEdit =
                        rolePermission?.CanEdit ?? false,

                    CanDelete =
                        rolePermission?.CanDelete ?? false,

                    CanApprove =
                        rolePermission?.CanApprove ?? false,

                    CanReject =
                        rolePermission?.CanReject ?? false,

                    CanAssign =
                        rolePermission?.CanAssign ?? false,

                    CanDispatch =
                        rolePermission?.CanDispatch ?? false,

                    CanClose =
                        rolePermission?.CanClose ?? false,

                    CanExport =
                        rolePermission?.CanExport ?? false,

                    CanDownload =
                        rolePermission?.CanDownload ?? false
                };
            })
            .ToList();


            return result;
        }
        public async Task<List<object>> GetEmployeesByRole(string roleName)
        {
            var user = _httpContextAccessor.HttpContext?.User;
            var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);

            var role = await _context.Roles
                .FirstOrDefaultAsync(r => r.Name == roleName);

            if (role == null)
                throw new Exception("Role not found");

            var tenantEmployees = CurrentUserHelper.FilterEmployeesByTenant(_context, orgId, adminIds);

            var employees = await tenantEmployees
                .Where(e => e.RoleId == role.RoleId)
                .Select(e => new
                {
                    e.Employee_Id,
                    EmployeeName = e.Name,
                    Role = role.Name,
                    e.Status
                })
                .OrderBy(e => e.Employee_Id)
                .ToListAsync();

            return employees.Cast<object>().ToList();
        }
        // Get Allowed Modules for Logged-in User
        public async Task<List<object>> GetAllowedModules(
       int adminId,
       int roleId)
        {
            // ============================================
            // 1. GET MODULES ALLOWED TO ADMIN
            // ============================================

            var admin = await _context.Admins
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == adminId);

            var orgId = admin?.OrganizationId;

            var adminAllowedModuleIds =
                await _context.AdminPermissions
                    .AsNoTracking()
                    .Where(ap =>
                        ap.AdminId == adminId &&
                        ap.CanAccess)
                    .Select(ap => ap.ModuleId)
                    .ToListAsync();

            if (!adminAllowedModuleIds.Any())
            {
                return new List<object>();
            }


            // ============================================
            // 2. GET ROLE PERMISSIONS (TENANT SPECIFIC WITH DEFAULT FALLBACK)
            // ============================================

            var rolePermissionsQuery = _context.RolePermissions
                .AsNoTracking()
                .Include(rp => rp.Module)
                .Where(rp =>
                    rp.RoleId == roleId &&
                    adminAllowedModuleIds.Contains(rp.ModuleId) &&
                    rp.CanAccess);

            List<RolePermission> dataList;
            if (orgId.HasValue)
            {
                var tenantPermissions = await rolePermissionsQuery
                    .Where(rp => rp.OrganizationId == orgId.Value)
                    .ToListAsync();

                if (!tenantPermissions.Any())
                {
                    tenantPermissions = await rolePermissionsQuery
                        .Where(rp => rp.OrganizationId == null)
                        .ToListAsync();
                }
                dataList = tenantPermissions;
            }
            else
            {
                dataList = await rolePermissionsQuery
                    .Where(rp => rp.OrganizationId == null)
                    .ToListAsync();
            }

            bool isLogisticsEnabled = await IsLogisticsEnabledForTenantAsync(orgId);
            var role = await _context.Roles
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.RoleId == roleId);
            string roleSuite = role != null
                ? await ResolveRoleEffectiveSuiteAsync(role, orgId)
                : "HRMS";

            var data = dataList
                .Where(rp => rp.Module != null &&
                    ModuleSuiteHelper.IsModuleVisibleForRoleSuite(rp.Module.Suite, rp.Module.ModuleId, roleSuite, isLogisticsEnabled))
                .Select(rp => new
                {
                    ModuleId = rp.Module.ModuleId,
                    ModuleName = rp.Module.ModuleName,
                    Type = rp.Module.Type,
                    Suite = ModuleSuiteHelper.NormalizeModuleSuite(rp.Module.Suite, rp.Module.ModuleId),
                    Category = rp.Module.Category,
                    DisplayOrder = rp.Module.DisplayOrder,
                    CanAccess = rp.CanAccess,
                    CanView = rp.CanView,
                    CanAdd = rp.CanAdd,
                    CanEdit = rp.CanEdit,
                    CanDelete = rp.CanDelete,
                    CanApprove = rp.CanApprove,
                    CanReject = rp.CanReject,
                    CanAssign = rp.CanAssign,
                    CanDispatch = rp.CanDispatch,
                    CanClose = rp.CanClose,
                    CanExport = rp.CanExport,
                    CanDownload = rp.CanDownload
                })
                .OrderBy(x => x.DisplayOrder)
                .ThenBy(x => x.ModuleId)
                .ToList();

            return data.Cast<object>().ToList();
        }
    }
}