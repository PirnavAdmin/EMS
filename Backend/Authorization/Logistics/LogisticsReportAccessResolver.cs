using System.Security.Claims;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Helpers.Logistics;
using EmployeeManagementSystem.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Authorization.Logistics
{
    public sealed class LogisticsReportAccessContext
    {
        public int OrganizationId { get; init; }
        public string Actor { get; init; } = string.Empty;
        public int? RestrictedBranchId { get; init; }
        public int? EffectiveBranchId { get; init; }
        public bool HasFinancialAccess { get; init; }
    }

    public interface ILogisticsReportAccessResolver
    {
        Task<LogisticsReportAccessContext> ResolveAsync(
            ClaimsPrincipal user,
            int? requestedBranchId,
            bool requireFinancialAccess,
            CancellationToken cancellationToken = default);
    }

    public class LogisticsReportAccessResolver : ILogisticsReportAccessResolver
    {
        private readonly AppDbContext _context;
        private readonly IPermissionService _permissionService;

        public LogisticsReportAccessResolver(
            AppDbContext context,
            IPermissionService permissionService)
        {
            _context = context;
            _permissionService = permissionService;
        }

        public async Task<LogisticsReportAccessContext> ResolveAsync(
            ClaimsPrincipal user,
            int? requestedBranchId,
            bool requireFinancialAccess,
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

            if (!isSuperAdmin && !isAdmin)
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

            if (restrictedBranchId.HasValue &&
                requestedBranchId.HasValue &&
                requestedBranchId.Value != restrictedBranchId.Value)
            {
                throw new LogisticsReportForbiddenException("Access denied: requested branch is outside your permitted branch scope.");
            }

            bool hasFinancialAccess = isSuperAdmin
                || user.HasClaim(c =>
                    string.Equals(c.Type, "Permission", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(c.Value, "Logistics.Reports.ViewFinancials", StringComparison.OrdinalIgnoreCase))
                || await LogisticsPermissionHelper.HasAnyModulePermissionAsync(
                    _permissionService,
                    user,
                    PermissionAction.View,
                    ModuleIds.FreightAndBilling,
                    ModuleIds.ExpensesAndSettlements);

            if (requireFinancialAccess && !hasFinancialAccess)
            {
                throw new LogisticsReportForbiddenException("Access denied: financial report permission is required.");
            }

            return new LogisticsReportAccessContext
            {
                OrganizationId = orgId,
                Actor = actor,
                RestrictedBranchId = restrictedBranchId,
                EffectiveBranchId = restrictedBranchId ?? requestedBranchId,
                HasFinancialAccess = hasFinancialAccess
            };
        }
    }

    public class LogisticsReportForbiddenException : Exception
    {
        public LogisticsReportForbiddenException(string message) : base(message)
        {
        }
    }
}
