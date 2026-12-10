using System.Security.Claims;
using EmployeeManagementSystem.Data;

namespace EmployeeManagementSystem.Helpers.Logistics
{
    public static class LogisticsTenantHelper
    {
        public static (int? AdminId, string? EmployeeId, string Actor) GetActorIds(ClaimsPrincipal user)
        {
            var adminClaim = user.FindFirst("AdminId")?.Value;
            int? adminId = int.TryParse(adminClaim, out var parsedAdmin) ? parsedAdmin : null;
            var employeeId = user.FindFirst("EmployeeId")?.Value;

            var actor =
                employeeId
                ?? adminClaim
                ?? user.FindFirst(ClaimTypes.Email)?.Value
                ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? "system";

            return (adminId, employeeId, actor);
        }

        public static async Task<(int OrganizationId, string Actor)> RequireTenantContextAsync(
            AppDbContext context,
            ClaimsPrincipal user)
        {
            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(context, user);
            if (!orgId.HasValue || orgId.Value <= 0)
            {
                throw new UnauthorizedAccessException("Valid tenant organization context is required.");
            }

            var (_, _, actor) = GetActorIds(user);
            return (orgId.Value, actor);
        }

        public static string NormalizeCode(string? value)
        {
            return (value ?? string.Empty).Trim().ToUpperInvariant();
        }

        public static string? TrimOrNull(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }
            return value.Trim();
        }
    }
}
