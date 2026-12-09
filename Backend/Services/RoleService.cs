namespace EmployeeManagementSystem.Services
{
    using EmployeeManagementSystem.Data;
    using EmployeeManagementSystem.DTOs;
    using EmployeeManagementSystem.Helpers;
    using EmployeeManagementSystem.Interfaces;
    using EmployeeManagementSystem.Models;
    using Microsoft.AspNetCore.Http;
    using Microsoft.EntityFrameworkCore;

    public class RoleService : IRoleService
    {
        private readonly AppDbContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public RoleService(AppDbContext context, IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _httpContextAccessor = httpContextAccessor;
        }

        private static string NormalizeSuiteType(string? suiteType) =>
            ModuleSuiteHelper.NormalizeRoleSuite(suiteType);

        private async Task<List<Department>> GetTenantDepartmentsAsync(int? orgId)
        {
            var deptQuery = _context.Departments.AsNoTracking();
            if (orgId.HasValue && orgId.Value > 0)
            {
                deptQuery = deptQuery.Where(d => d.OrganizationId == orgId.Value || d.OrganizationId == 0);
            }
            return await deptQuery.ToListAsync();
        }

        private static (Department? Direct, Department? Parent, Department? Root) ResolveHierarchy(
            int? departmentId,
            Dictionary<int, Department> deptLookup)
        {
            if (!departmentId.HasValue || !deptLookup.TryGetValue(departmentId.Value, out var direct))
                return (null, null, null);

            Department? directParent = null;
            if (direct.ParentDepartmentId.HasValue && deptLookup.TryGetValue(direct.ParentDepartmentId.Value, out var p))
            {
                directParent = p;
            }

            var root = direct;
            var visited = new HashSet<int> { direct.Id };
            while (root.ParentDepartmentId.HasValue &&
                   deptLookup.TryGetValue(root.ParentDepartmentId.Value, out var ancestor) &&
                   visited.Add(ancestor.Id))
            {
                root = ancestor;
            }

            return (direct, directParent, root);
        }

        private async Task ValidateDepartmentForTenantAsync(int? departmentId, int? orgId)
        {
            if (!departmentId.HasValue)
                return;

            var deptExists = await _context.Departments
                .AsNoTracking()
                .AnyAsync(d =>
                    d.Id == departmentId.Value &&
                    (!orgId.HasValue || orgId.Value <= 0 || d.OrganizationId == orgId.Value || d.OrganizationId == 0));

            if (!deptExists)
                throw new Exception("Selected department does not exist in the current organization.");
        }

        public async Task<Role> CreateRole(CreateRoleDto dto)
        {
            var user = _httpContextAccessor.HttpContext?.User;
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, user);

            var exists = await _context.Roles
                .AnyAsync(r => r.Name.ToLower() == dto.Name.ToLower() &&
                               (r.OrganizationId == orgId || r.OrganizationId == null));

            if (exists)
                throw new Exception("Role already exists");

            await ValidateDepartmentForTenantAsync(dto.DepartmentId, orgId);

            var role = new Role
            {
                OrganizationId = orgId,
                Name = dto.Name.Trim(),
                IsActive = dto.IsActive,
                DepartmentId = dto.DepartmentId,
                SuiteType = NormalizeSuiteType(dto.SuiteType)
            };

            _context.Roles.Add(role);
            await _context.SaveChangesAsync();

            return role;
        }

        public async Task<List<RoleResponseDto>> GetRoles(int? departmentId = null, string? suiteType = null)
        {
            var user = _httpContextAccessor.HttpContext?.User;
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, user);

            var rolesQuery = _context.Roles.AsNoTracking();
            if (orgId.HasValue && orgId.Value > 0)
            {
                rolesQuery = rolesQuery.Where(r => r.OrganizationId == null || r.OrganizationId == orgId.Value);
            }

            if (!string.IsNullOrWhiteSpace(suiteType))
            {
                var normalizedSuite = NormalizeSuiteType(suiteType);
                rolesQuery = rolesQuery.Where(r => (r.SuiteType ?? "HRMS").ToLower() == normalizedSuite.ToLower());
            }

            var departments = await GetTenantDepartmentsAsync(orgId);
            var deptLookup = departments.ToDictionary(d => d.Id);

            HashSet<int>? matchingDeptIds = null;
            if (departmentId.HasValue)
            {
                matchingDeptIds = new HashSet<int> { departmentId.Value };
                var (_, _, root) = ResolveHierarchy(departmentId.Value, deptLookup);
                if (root != null)
                    matchingDeptIds.Add(root.Id);

                // Also include all descendants if filtering by a parent department
                bool added = true;
                while (added)
                {
                    added = false;
                    foreach (var d in departments)
                    {
                        if (d.ParentDepartmentId.HasValue && matchingDeptIds.Contains(d.ParentDepartmentId.Value))
                        {
                            if (matchingDeptIds.Add(d.Id))
                                added = true;
                        }
                    }
                }
            }

            var rawRoles = await rolesQuery
                .Select(r => new
                {
                    r.RoleId,
                    r.Name,
                    r.IsActive,
                    r.DepartmentId,
                    r.SuiteType,
                    UsersCount = _context.Employees.Count(e => e.RoleId == r.RoleId && (!orgId.HasValue || e.OrganizationId == orgId.Value))
                })
                .ToListAsync();

            if (matchingDeptIds != null)
            {
                rawRoles = rawRoles
                    .Where(r => r.DepartmentId.HasValue && matchingDeptIds.Contains(r.DepartmentId.Value))
                    .ToList();
            }

            return rawRoles.Select(r =>
            {
                var (direct, parent, root) = ResolveHierarchy(r.DepartmentId, deptLookup);
                var displayName = direct == null
                    ? null
                    : (parent != null && !string.IsNullOrWhiteSpace(parent.DepartmentName)
                        ? $"{parent.DepartmentName} / {direct.DepartmentName}"
                        : direct.DepartmentName);

                return new RoleResponseDto
                {
                    Id = r.RoleId,
                    Name = r.Name,
                    IsActive = r.IsActive,
                    DepartmentId = r.DepartmentId,
                    DepartmentName = displayName,
                    ParentDepartmentId = direct?.ParentDepartmentId,
                    ParentDepartmentName = parent?.DepartmentName,
                    RootDepartmentId = root?.Id,
                    RootDepartmentName = root?.DepartmentName,
                    SuiteType = NormalizeSuiteType(r.SuiteType),
                    UsersCount = r.UsersCount
                };
            }).ToList();
        }

        public async Task<Role?> UpdateRole(int roleId, CreateRoleDto dto)
        {
            var user = _httpContextAccessor.HttpContext?.User;
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, user);

            var role = await _context.Roles
                .FirstOrDefaultAsync(r => r.RoleId == roleId);
           
            if (role == null)
                return null;

            if (orgId.HasValue && role.OrganizationId.HasValue && role.OrganizationId.Value != orgId.Value)
                throw new Exception("You do not have permission to modify this role.");

            await ValidateDepartmentForTenantAsync(dto.DepartmentId, orgId);

            role.Name = dto.Name.Trim();
            role.IsActive = dto.IsActive;
            role.DepartmentId = dto.DepartmentId;
            role.SuiteType = NormalizeSuiteType(dto.SuiteType);

            await _context.SaveChangesAsync();

            return role;
        }

        public async Task<bool> DeleteRole(int roleId)
        {
            var user = _httpContextAccessor.HttpContext?.User;
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, user);

            var role = await _context.Roles
                .FirstOrDefaultAsync(r => r.RoleId == roleId);

            if (role == null)
                return false;

            if (role.OrganizationId == null)
                throw new Exception("System default roles cannot be deleted.");

            if (orgId.HasValue && role.OrganizationId.Value != orgId.Value)
                throw new Exception("You do not have permission to delete this role.");

            var isUsed = await _context.Users
                .AnyAsync(u => u.RoleId == roleId);

            if (isUsed)
                throw new Exception("Role is assigned to users. Cannot delete.");

            _context.Roles.Remove(role);
            await _context.SaveChangesAsync();

            return true;
        }
    }
}