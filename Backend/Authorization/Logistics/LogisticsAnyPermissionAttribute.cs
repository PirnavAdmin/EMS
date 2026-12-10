using EmployeeManagementSystem.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EmployeeManagementSystem.Authorization.Logistics
{
    public class LogisticsAnyPermissionAttribute : TypeFilterAttribute
    {
        public LogisticsAnyPermissionAttribute(PermissionAction action, params int[] moduleIds)
            : base(typeof(LogisticsAnyPermissionFilter))
        {
            Arguments = new object[] { action, moduleIds };
        }
    }

    public class LogisticsAnyPermissionFilter : IAsyncAuthorizationFilter
    {
        private readonly IPermissionService _permissionService;
        private readonly PermissionAction _action;
        private readonly int[] _moduleIds;

        public LogisticsAnyPermissionFilter(
            IPermissionService permissionService,
            PermissionAction action,
            int[] moduleIds)
        {
            _permissionService = permissionService;
            _action = action;
            _moduleIds = moduleIds ?? Array.Empty<int>();
        }

        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var user = context.HttpContext.User;
            if (user?.Identity == null || !user.Identity.IsAuthenticated)
            {
                context.Result = new UnauthorizedResult();
                return;
            }

            foreach (var moduleId in _moduleIds)
            {
                if (await _permissionService.HasPermission(user, moduleId, _action.ToString()))
                {
                    return;
                }
            }

            context.Result = new ForbidResult();
        }
    }
}
