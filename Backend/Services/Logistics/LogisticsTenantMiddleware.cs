using System;
using System.Threading.Tasks;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class LogisticsTenantMiddleware
    {
        private readonly RequestDelegate _next;

        public LogisticsTenantMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(
            HttpContext context,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            ILogisticsTenantContextAccessor tenantContextAccessor)
        {
            if (!context.Request.Path.StartsWithSegments("/api/logistics", StringComparison.OrdinalIgnoreCase))
            {
                await _next(context);
                return;
            }

            if (context.User?.Identity == null || !context.User.Identity.IsAuthenticated)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new { message = "Authentication is required for Logistics access." });
                return;
            }

            try
            {
                var tenantContext = await connectionResolver.ResolveCurrentTenantAsync(context.RequestAborted);
                await featureFlagService.EnsureLogisticsEnabledAsync(tenantContext.OrganizationId, context.RequestAborted);
                tenantContextAccessor.Current = tenantContext;
            }
            catch (UnauthorizedAccessException ex)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { message = ex.Message });
                return;
            }
            catch (InvalidOperationException ex)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { message = ex.Message });
                return;
            }

            await _next(context);
        }
    }
}
