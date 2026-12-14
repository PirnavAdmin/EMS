using System;
using System.Security.Claims;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Authorization.Logistics
{
    public sealed class PortalIdentityContext
    {
        public int OrganizationId { get; init; }
        public int CustomerId { get; init; }
        public int CustomerUserId { get; init; }
        public string OrganizationCode { get; init; } = string.Empty;
        public string Email { get; init; } = string.Empty;
        public string CustomerName { get; init; } = string.Empty;
    }

    public class CustomerIsolationFilter : IAsyncActionFilter
    {
        public const string HttpContextItemKey = "PortalIdentityContext";
        private readonly AppDbContext _context;

        public CustomerIsolationFilter(AppDbContext context)
        {
            _context = context;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var user = context.HttpContext.User;
            if (user?.Identity == null || !user.Identity.IsAuthenticated)
            {
                context.Result = new UnauthorizedObjectResult(new { success = false, message = "Authentication required." });
                return;
            }

            var accountType = user.FindFirst("AccountType")?.Value ?? user.FindFirst("SubjectType")?.Value;
            var role = user.FindFirst(ClaimTypes.Role)?.Value ?? user.FindFirst("role")?.Value;

            if (!string.Equals(accountType, "CustomerPortal", StringComparison.Ordinal) ||
                !string.Equals(role, "Customer", StringComparison.Ordinal))
            {
                context.Result = new ObjectResult(new { success = false, message = "Customer portal access required." }) { StatusCode = 403 };
                return;
            }

            if (!int.TryParse(user.FindFirst("OrganizationId")?.Value, out int orgId) || orgId <= 0 ||
                !int.TryParse(user.FindFirst("CustomerId")?.Value, out int customerId) || customerId <= 0 ||
                !int.TryParse(user.FindFirst("CustomerUserId")?.Value, out int customerUserId) || customerUserId <= 0)
            {
                context.Result = new ObjectResult(new { success = false, message = "Invalid customer portal identity claims." }) { StatusCode = 403 };
                return;
            }

            var portalUser = await _context.LogisticsCustomerPortalUsers
                .AsNoTracking()
                .FirstOrDefaultAsync(u =>
                    u.Id == customerUserId &&
                    u.OrganizationId == orgId &&
                    u.CustomerId == customerId &&
                    !u.IsDeleted &&
                    u.IsActive);

            if (portalUser == null)
            {
                context.Result = new ObjectResult(new { success = false, message = "Customer portal account is inactive or unauthorized." }) { StatusCode = 403 };
                return;
            }

            var customer = await _context.LogisticsCustomers
                .AsNoTracking()
                .FirstOrDefaultAsync(c =>
                    c.Id == customerId &&
                    c.OrganizationId == orgId &&
                    !c.IsDeleted &&
                    c.IsActive);

            if (customer == null)
            {
                context.Result = new ObjectResult(new { success = false, message = "Customer account is inactive or does not belong to this organization." }) { StatusCode = 403 };
                return;
            }

            context.HttpContext.Items[HttpContextItemKey] = new PortalIdentityContext
            {
                OrganizationId = orgId,
                CustomerId = customerId,
                CustomerUserId = customerUserId,
                OrganizationCode = user.FindFirst("OrganizationCode")?.Value ?? string.Empty,
                Email = portalUser.Email,
                CustomerName = customer.CustomerName
            };

            await next();
        }
    }
}
