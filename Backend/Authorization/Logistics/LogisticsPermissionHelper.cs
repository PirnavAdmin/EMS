using System.Security.Claims;
using EmployeeManagementSystem.Interfaces;

namespace EmployeeManagementSystem.Authorization.Logistics
{
    public static class LogisticsPermissionHelper
    {
        public static async Task<bool> HasAnyModulePermissionAsync(
            IPermissionService permissionService,
            ClaimsPrincipal user,
            PermissionAction action,
            params int[] moduleIds)
        {
            if (user?.Identity == null || !user.Identity.IsAuthenticated)
            {
                return false;
            }

            foreach (var moduleId in moduleIds)
            {
                if (await permissionService.HasPermission(user, moduleId, action.ToString()))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
