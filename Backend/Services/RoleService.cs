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

        private static string NormalizeSuiteType(string? suiteType)
        {
            var normalized = (suiteType ?? string.Empty).Trim();
            if (string.Equals(normalized, "Logistics", StringComparison.OrdinalIgnoreCase))
                return "Logistics";
            if (string.Equals(normalized, "Shared", StringComparison.OrdinalIgnoreCase))
                return "Shared";
            return "HRMS";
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

            var query = _context.Roles.AsNoTracking();
            if (orgId.HasValue && orgId.Value > 0)
            {
                query = query.Where(r => r.OrganizationId == null || r.OrganizationId == orgId.Value);
            }

            if (departmentId.HasValue)
            {
                query = query.Where(r => r.DepartmentId == departmentId.Value);
            }

            if (!string.IsNullOrWhiteSpace(suiteType))
            {
                var normalizedSuite = NormalizeSuiteType(suiteType);
                query = query.Where(r => (r.SuiteType ?? "HRMS").ToLower() == normalizedSuite.ToLower());
            }

            return await (
                from r in query
                join d in _context.Departments.AsNoTracking()
                    on r.DepartmentId equals d.Id into deptJoin
                from d in deptJoin.DefaultIfEmpty()
                select new RoleResponseDto
                {
                    Id = r.RoleId,
                    Name = r.Name,
                    IsActive = r.IsActive,
                    DepartmentId = r.DepartmentId,
                    DepartmentName = d != null ? d.DepartmentName : null,
                    SuiteType = string.IsNullOrWhiteSpace(r.SuiteType) ? "HRMS" : r.SuiteType,
                    UsersCount = _context.Employees.Count(e => e.RoleId == r.RoleId && (!orgId.HasValue || e.OrganizationId == orgId.Value))
                }
            ).ToListAsync();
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