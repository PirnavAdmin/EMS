using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Helpers.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Authorization.Logistics
{
    public sealed class LogisticsBillingAccessContext
    {
        public int OrganizationId { get; init; }
        public string Actor { get; init; } = string.Empty;
        public bool IsAdminOrSuperAdmin { get; init; }
        public int? RestrictedBranchId { get; init; }
    }

    public interface ILogisticsBillingAccessResolver
    {
        Task<LogisticsBillingAccessContext> ResolveAsync(
            ClaimsPrincipal user,
            int? requestedBranchId = null,
            CancellationToken cancellationToken = default);

        int? ValidateAndGetEffectiveBranchId(LogisticsBillingAccessContext access, int? requestedBranchId);

        void EnsureBranchAccess(LogisticsBillingAccessContext access, int? entityBranchId, string entityLabel);
    }

    public class LogisticsBillingAccessResolver : ILogisticsBillingAccessResolver
    {
        private readonly AppDbContext _context;

        public LogisticsBillingAccessResolver(AppDbContext context)
        {
            _context = context;
        }

        public async Task<LogisticsBillingAccessContext> ResolveAsync(
            ClaimsPrincipal user,
            int? requestedBranchId = null,
            CancellationToken cancellationToken = default)
        {
            if (user?.Identity == null || !user.Identity.IsAuthenticated)
            {
                throw new UnauthorizedAccessException("Authentication is required.");
            }

            var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, user);

            var roleClaim = user.FindFirst(ClaimTypes.Role)?.Value
                            ?? user.FindFirst("role")?.Value;

            bool isSuperAdmin = string.Equals(roleClaim, "SuperAdmin", StringComparison.OrdinalIgnoreCase)
                                || user.HasClaim(c => c.Type == "SuperAdminId");

            bool isAdmin = isSuperAdmin
                           || string.Equals(roleClaim, "Admin", StringComparison.OrdinalIgnoreCase)
                           || !string.IsNullOrWhiteSpace(user.FindFirst("AdminId")?.Value);

            int? restrictedBranchId = null;

            if (!isAdmin)
            {
                var employeeId = CurrentUserHelper.GetEmployeeId(user);
                string? branchCode = user.FindFirst("BranchId")?.Value;

                if (!string.IsNullOrWhiteSpace(employeeId))
                {
                    var empBranch = await _context.Employees
                        .AsNoTracking()
                        .Where(e => e.OrganizationId == orgId && e.Employee_Id == employeeId)
                        .Select(e => e.Branch_Id)
                        .FirstOrDefaultAsync(cancellationToken);

                    if (!string.IsNullOrWhiteSpace(empBranch))
                    {
                        branchCode = empBranch;
                    }
                }

                if (!string.IsNullOrWhiteSpace(branchCode))
                {
                    var normalized = branchCode.Trim();
                    var branchId = await _context.Branches
                        .AsNoTracking()
                        .Where(b => b.OrganizationId == orgId &&
                                    ((b.Branch_Id != null && b.Branch_Id == normalized) ||
                                     b.Id.ToString() == normalized))
                        .Select(b => (int?)b.Id)
                        .FirstOrDefaultAsync(cancellationToken);

                    if (!branchId.HasValue)
                    {
                        throw new UnauthorizedAccessException("Your assigned branch could not be resolved in this organization.");
                    }

                    restrictedBranchId = branchId.Value;
                }
            }

            var ctx = new LogisticsBillingAccessContext
            {
                OrganizationId = orgId,
                Actor = actor,
                IsAdminOrSuperAdmin = isAdmin,
                RestrictedBranchId = restrictedBranchId
            };

            if (requestedBranchId.HasValue)
            {
                if (restrictedBranchId.HasValue && requestedBranchId.Value != restrictedBranchId.Value)
                {
                    throw new LogisticsReportForbiddenException("You do not have permission to access another branch's billing data.");
                }
            }

            return ctx;
        }

        public int? ValidateAndGetEffectiveBranchId(LogisticsBillingAccessContext access, int? requestedBranchId)
        {
            if (access.RestrictedBranchId.HasValue)
            {
                if (requestedBranchId.HasValue && requestedBranchId.Value != access.RestrictedBranchId.Value)
                {
                    throw new LogisticsReportForbiddenException("You do not have permission to access or target another branch.");
                }

                return access.RestrictedBranchId.Value;
            }

            return requestedBranchId;
        }

        public void EnsureBranchAccess(LogisticsBillingAccessContext access, int? entityBranchId, string entityLabel)
        {
            if (access.RestrictedBranchId.HasValue && entityBranchId != access.RestrictedBranchId.Value)
            {
                throw new LogisticsReportForbiddenException($"You do not have permission to access this {entityLabel} belonging to another branch.");
            }
        }
    }
}
