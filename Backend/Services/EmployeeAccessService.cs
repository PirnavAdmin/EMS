using System.Security.Claims;

using EmployeeManagementSystem.Authorization;

using EmployeeManagementSystem.Interfaces;

using Microsoft.AspNetCore.Mvc;

using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services

{

    // Record-level access to one employee's data:

    //   * the employee themself (EmployeeId, or OnboardingId for candidates) when allowSelf;

    //   * the platform SuperAdmin;

    //   * otherwise the module permission for the action AND the employee must be in the

    //     caller's company (IEmployeeScopeService). Outside the company = 404 (no leak).

    public interface IEmployeeAccessService

    {

        Task<IActionResult?> CheckAsync(ClaimsPrincipal user, string? employeeId, string module, PermissionAction action, bool allowSelf);

        // Employee ids a list endpoint may return: null = all (SuperAdmin); otherwise the

        // company scope when the caller holds the module permission, else only their own id.

        Task<HashSet<string>?> VisibleIdsAsync(ClaimsPrincipal user, string module);

        Task<bool> HasAsync(ClaimsPrincipal user, string module, PermissionAction action);

    }

    public class EmployeeAccessService : IEmployeeAccessService

    {

        private readonly IEmployeeScopeService _scope;

        private readonly IPermissionService _permissions;

        public EmployeeAccessService(IEmployeeScopeService scope, IPermissionService permissions)

        {

            _scope = scope;

            _permissions = permissions;

        }

        public Task<bool> HasAsync(ClaimsPrincipal user, string module, PermissionAction action) =>

            AuthClaims.IsPlatformSuperAdmin(user)

                ? Task.FromResult(true)

                : _permissions.HasModulePermission(user, module, action.ToString());

        public async Task<IActionResult?> CheckAsync(ClaimsPrincipal user, string? employeeId, string module, PermissionAction action, bool allowSelf)

        {

            if (string.IsNullOrWhiteSpace(employeeId))

            {

                return new BadRequestObjectResult(new { success = false, message = "Employee Id is required." });

            }

            employeeId = employeeId.Trim();

            if (allowSelf && AuthClaims.IsSelf(user, employeeId)) return null;

            if (AuthClaims.IsPlatformSuperAdmin(user)) return null;

            if (AuthClaims.IsOnboarding(user) || !await _permissions.HasModulePermission(user, module, action.ToString()))

            {

                return new ObjectResult(new { success = false, message = "You do not have permission to access this employee's information." }) { StatusCode = 403 };

            }

            var scope = await _scope.ResolveAsync(user, module);

            if (scope.Employees == null)

            {

                return new ObjectResult(new { success = false, message = scope.DeniedMessage }) { StatusCode = scope.DeniedStatus ?? 403 };

            }

            if (!await scope.Employees.AnyAsync(e => e.Employee_Id == employeeId))

            {

                return new NotFoundObjectResult(new { success = false, message = "Employee not found." });

            }

            return null;

        }

        public async Task<HashSet<string>?> VisibleIdsAsync(ClaimsPrincipal user, string module)

        {

            if (AuthClaims.IsPlatformSuperAdmin(user)) return null;

            var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var self = AuthClaims.SelfId(user);

            if (self != null) own.Add(self);

            if (AuthClaims.IsOnboarding(user)) return own;

            var scope = await _scope.ResolveAsync(user, module);

            if (scope.Employees == null) return own;

            var ids = await scope.Employees.Select(e => e.Employee_Id).ToListAsync();

            foreach (var id in ids) own.Add(id);

            return own;

        }

    }

}

