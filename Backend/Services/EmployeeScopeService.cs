using System.Security.Claims;

using EmployeeManagementSystem.Authorization;

using EmployeeManagementSystem.Data;

using EmployeeManagementSystem.Interfaces;

using EmployeeManagementSystem.Models;

using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services

{

    // Which employees the caller may see for a permission module. Same rules as

    // AdminDeviceController (Device Management):

    //   * the module's Access permission is required (fail closed if the module is missing);

    //   * platform SuperAdmin (role SuperAdmin + SuperAdminId claim): all companies;

    //   * otherwise the caller's AdminId (or the employee's AdminId), widened to every

    //     Admin of the same Organization when the Admin belongs to one.

    // Scope always comes from the JWT, never from request input.

    public sealed record EmployeeScopeResult(

        IQueryable<Employee>? Employees,

        int? DeniedStatus,

        string? DeniedMessage);

    // The caller's own company for company-level settings. IsPlatform = platform

    // SuperAdmin (may manage defaults or any company); otherwise Company is set.

    public sealed record CallerCompanyResult(

        bool IsPlatform,

        CompanyScope? Company,

        int? DeniedStatus,

        string? DeniedMessage);

    public interface IEmployeeScopeService

    {

        Task<EmployeeScopeResult> ResolveAsync(ClaimsPrincipal user, string moduleName);

        Task<CallerCompanyResult> ResolveCompanyAsync(ClaimsPrincipal user, string moduleName);

    }

    public class EmployeeScopeService : IEmployeeScopeService

    {

        private readonly AppDbContext _context;

        private readonly IPermissionService _permissionService;

        public EmployeeScopeService(AppDbContext context, IPermissionService permissionService)

        {

            _context = context;

            _permissionService = permissionService;

        }

        public async Task<EmployeeScopeResult> ResolveAsync(ClaimsPrincipal user, string moduleName)

        {

            if (!await _permissionService.HasModulePermission(user, moduleName, nameof(PermissionAction.Access)))

            {

                return new(null, 403, "You do not have permission to view this information.");

            }

            var employees = _context.Employees.AsNoTracking();

            var role = user.FindFirst(ClaimTypes.Role)?.Value

                ?? user.FindFirst("role")?.Value

                ?? user.FindFirst("Role")?.Value;

            if (string.Equals(role?.Trim(), "SuperAdmin", StringComparison.OrdinalIgnoreCase) &&

                !string.IsNullOrWhiteSpace(user.FindFirst("SuperAdminId")?.Value))

            {

                return new(employees, null, null);

            }

            int? adminId = null;

            if (int.TryParse(user.FindFirst("AdminId")?.Value, out int tokenAdminId))

            {

                adminId = tokenAdminId;

            }

            else

            {

                var employeeId = user.FindFirst("EmployeeId")?.Value;

                if (!string.IsNullOrWhiteSpace(employeeId))

                {

                    adminId = await _context.Employees

                        .AsNoTracking()

                        .Where(e => e.Employee_Id == employeeId)

                        .Select(e => e.AdminId)

                        .FirstOrDefaultAsync();

                }

            }

            if (!adminId.HasValue || adminId.Value <= 0)

            {

                return new(null, 403, "Your account is not assigned to a company.");

            }

            int scopedAdminId = adminId.Value;

            var organizationId = await _context.Admins

                .AsNoTracking()

                .Where(a => a.Id == scopedAdminId)

                .Select(a => a.OrganizationId)

                .FirstOrDefaultAsync();

            if (organizationId.HasValue && organizationId.Value > 0)

            {

                int orgId = organizationId.Value;

                var orgAdminIds = await _context.Admins

                    .AsNoTracking()

                    .Where(a => a.OrganizationId == orgId)

                    .Select(a => a.Id)

                    .ToListAsync();

                return new(employees.Where(e =>

                    e.OrganizationId == orgId ||

                    (e.AdminId.HasValue && orgAdminIds.Contains(e.AdminId.Value))), null, null);

            }

            return new(employees.Where(e => e.AdminId == scopedAdminId), null, null);

        }

        public async Task<CallerCompanyResult> ResolveCompanyAsync(ClaimsPrincipal user, string moduleName)

        {

            if (!await _permissionService.HasModulePermission(user, moduleName, nameof(PermissionAction.Access)))

            {

                return new(false, null, 403, "You do not have permission to manage this information.");

            }

            var role = user.FindFirst(ClaimTypes.Role)?.Value

                ?? user.FindFirst("role")?.Value

                ?? user.FindFirst("Role")?.Value;

            if (string.Equals(role?.Trim(), "SuperAdmin", StringComparison.OrdinalIgnoreCase) &&

                !string.IsNullOrWhiteSpace(user.FindFirst("SuperAdminId")?.Value))

            {

                return new(true, null, null, null);

            }

            int? adminId = null;

            if (int.TryParse(user.FindFirst("AdminId")?.Value, out int tokenAdminId))

            {

                adminId = tokenAdminId;

            }

            else

            {

                var employeeId = user.FindFirst("EmployeeId")?.Value;

                if (!string.IsNullOrWhiteSpace(employeeId))

                {

                    adminId = await _context.Employees

                        .AsNoTracking()

                        .Where(e => e.Employee_Id == employeeId)

                        .Select(e => e.AdminId)

                        .FirstOrDefaultAsync();

                }

            }

            if (!adminId.HasValue || adminId.Value <= 0)

            {

                return new(false, null, 403, "Your account is not assigned to a company.");

            }

            var organizationId = await _context.Admins

                .AsNoTracking()

                .Where(a => a.Id == adminId.Value)

                .Select(a => a.OrganizationId)

                .FirstOrDefaultAsync();

            return new(false,

                organizationId.HasValue && organizationId.Value > 0

                    ? CompanyScope.ForOrganization(organizationId.Value)

                    : CompanyScope.ForAdmin(adminId.Value),

                null, null);

        }

    }

}

