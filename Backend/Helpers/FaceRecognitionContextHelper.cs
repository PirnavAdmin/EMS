using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EmployeeManagementSystem.Helpers
{
    public sealed class FaceVerificationException : Exception
    {
        public int StatusCode { get; }
        public string ErrorCode { get; }

        public FaceVerificationException(int statusCode, string errorCode, string publicMessage)
            : base(publicMessage)
        {
            StatusCode = statusCode;
            ErrorCode = errorCode;
        }
    }

    public static class FaceRecognitionContextHelper
    {
        private static readonly HashSet<string> HrAdminRoles = new(StringComparer.OrdinalIgnoreCase)
        {
            "Admin",
            "Administrator",
            "SuperAdmin",
            "HR",
            "HR Admin",
            "HRAdmin",
            "Human Resources"
        };

        public static bool IsHrOrAdmin(ClaimsPrincipal? user)
        {
            if (user?.Identity == null || !user.Identity.IsAuthenticated)
                return false;

            var roleClaims = user.FindAll(ClaimTypes.Role)
                .Concat(user.FindAll("role"))
                .Select(c => c.Value?.Trim())
                .Where(v => !string.IsNullOrWhiteSpace(v));

            return roleClaims.Any(role => HrAdminRoles.Contains(role!));
        }

        public static async Task<(Employee Employee, int OrganizationId)> RequireAuthenticatedEmployeeAsync(
            AppDbContext context,
            ClaimsPrincipal? user,
            CancellationToken cancellationToken = default)
        {
            if (user?.Identity == null || !user.Identity.IsAuthenticated)
            {
                throw new FaceVerificationException(401, "UNAUTHORIZED", "Authentication is required.");
            }

            var employeeId = CurrentUserHelper.GetEmployeeId(user)?.Trim();
            if (string.IsNullOrWhiteSpace(employeeId))
            {
                throw new FaceVerificationException(403, "EMPLOYEE_IDENTITY_REQUIRED", "Only authenticated employees can access face verification.");
            }

            var employee = await context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Employee_Id == employeeId, cancellationToken);

            if (employee == null)
            {
                throw new FaceVerificationException(401, "EMPLOYEE_NOT_FOUND", "Authenticated employee account was not found.");
            }

            if (!string.Equals(employee.Status?.Trim(), "Active", StringComparison.OrdinalIgnoreCase))
            {
                throw new FaceVerificationException(403, "EMPLOYEE_INACTIVE", "Your employee account is inactive.");
            }

            var claimOrgId = CurrentUserHelper.GetOrganizationId(user);
            if (claimOrgId.HasValue && claimOrgId.Value > 0 &&
                employee.OrganizationId.HasValue && employee.OrganizationId.Value > 0 &&
                claimOrgId.Value != employee.OrganizationId.Value)
            {
                throw new FaceVerificationException(403, "ORGANIZATION_MISMATCH", "Organization ownership could not be verified.");
            }

            var resolvedOrgId = employee.OrganizationId.GetValueOrDefault(claimOrgId.GetValueOrDefault(0));
            return (employee, resolvedOrgId);
        }

        public static async Task<(int? OrganizationId, List<int> AdminIds)> RequireHrOrAdminTenantAsync(
            AppDbContext context,
            ClaimsPrincipal? user,
            CancellationToken cancellationToken = default)
        {
            if (!IsHrOrAdmin(user))
            {
                throw new FaceVerificationException(403, "FORBIDDEN", "HR or Admin authorization is required.");
            }

            return await CurrentUserHelper.GetTenantContextAsync(context, user!);
        }

        public static async Task<(int? OrganizationId, List<int> AdminIds)> RequirePermissionTenantAsync(
            AppDbContext context,
            IPermissionService permissionService,
            ClaimsPrincipal? user,
            string moduleName,
            string action = "view",
            string? deniedMessage = null,
            CancellationToken cancellationToken = default)
        {
            if (user?.Identity == null || !user.Identity.IsAuthenticated)
            {
                throw new FaceVerificationException(401, "UNAUTHORIZED", "Authentication is required.");
            }

            var hasPermission = await permissionService.HasModulePermissionByNameAsync(
                user,
                moduleName,
                action,
                cancellationToken);

            if (!hasPermission)
            {
                throw new FaceVerificationException(
                    403,
                    "FORBIDDEN",
                    deniedMessage ?? $"You do not have '{moduleName}' permission.");
            }

            return await CurrentUserHelper.GetTenantContextAsync(context, user);
        }

        public static async Task<(int? OrganizationId, List<int> AdminIds)> RequireHrAdminOrModuleTenantAsync(
            AppDbContext context,
            IPermissionService permissionService,
            ClaimsPrincipal? user,
            string moduleName,
            string action = "view",
            string? deniedMessage = null,
            CancellationToken cancellationToken = default)
        {
            if (user?.Identity == null || !user.Identity.IsAuthenticated)
            {
                throw new FaceVerificationException(401, "UNAUTHORIZED", "Authentication is required.");
            }

            if (!IsHrOrAdmin(user))
            {
                var hasPermission = await permissionService.HasModulePermissionByNameAsync(
                    user,
                    moduleName,
                    action,
                    cancellationToken);

                if (!hasPermission)
                {
                    throw new FaceVerificationException(
                        403,
                        "FORBIDDEN",
                        deniedMessage ?? $"You do not have '{moduleName}' permission.");
                }
            }

            return await CurrentUserHelper.GetTenantContextAsync(context, user);
        }

        public static string NormalizeAttendanceType(string? attendanceType)
        {
            var normalized = (attendanceType ?? string.Empty).Trim().ToLowerInvariant();
            return normalized switch
            {
                "registration" or "register" => "Registration",
                "checkin" or "check-in" or "check_in" => "CheckIn",
                "checkout" or "check-out" or "check_out" => "CheckOut",
                _ => throw new FaceVerificationException(400, "INVALID_ATTENDANCE_TYPE", "AttendanceType must be Registration, CheckIn, or CheckOut.")
            };
        }

        public static void EnforceRateLimit(
            IMemoryCache cache,
            string scope,
            string subjectKey,
            int maxRequests,
            int windowSeconds)
        {
            if (maxRequests <= 0 || windowSeconds <= 0)
                return;

            var bucket = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / windowSeconds;
            var cacheKey = $"face_rl:{scope}:{subjectKey}:{bucket}";

            var count = cache.GetOrCreate(cacheKey, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(windowSeconds + 5);
                return 0;
            });

            if (count >= maxRequests)
            {
                throw new FaceVerificationException(
                    429,
                    "RATE_LIMITED",
                    "Too many face verification attempts. Please wait a moment and try again.");
            }

            cache.Set(cacheKey, count + 1, TimeSpan.FromSeconds(windowSeconds + 5));
        }

        public static string SanitizeEmployeeKeySegment(string employeeId)
        {
            var cleaned = string.Concat((employeeId ?? string.Empty).Where(char.IsLetterOrDigit));
            return string.IsNullOrWhiteSpace(cleaned) ? "employee" : cleaned;
        }
    }
}
