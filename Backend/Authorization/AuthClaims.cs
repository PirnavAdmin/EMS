using System.Security.Claims;

namespace EmployeeManagementSystem.Authorization

{

    // The four login types, read only from the validated JWT:

    //   platform SuperAdmin : role SuperAdmin + SuperAdminId claim

    //   company Admin       : AdminId claim, no EmployeeId

    //   employee            : EmployeeId (+ RoleId, AdminId)

    //   onboarding candidate: UserType=Onboarding + OnboardingId

    public static class AuthClaims

    {

        public const string StaffPolicy = "Staff";

        public const string StaffOrOnboardingPolicy = "StaffOrOnboarding";

        // Role names that only the platform can issue; never valid for employee/admin roles.

        public static readonly string[] ReservedRoleNames = { "SuperAdmin", "Onboarding" };

        public static string? Role(ClaimsPrincipal user) =>

            (user.FindFirst(ClaimTypes.Role)?.Value ?? user.FindFirst("role")?.Value)?.Trim();

        public static bool IsPlatformSuperAdmin(ClaimsPrincipal user) =>

            string.Equals(Role(user), "SuperAdmin", StringComparison.OrdinalIgnoreCase) &&

            !string.IsNullOrWhiteSpace(user.FindFirst("SuperAdminId")?.Value);

        public static bool IsOnboarding(ClaimsPrincipal user) =>

            string.Equals(user.FindFirst("UserType")?.Value, "Onboarding", StringComparison.OrdinalIgnoreCase) ||

            !string.IsNullOrWhiteSpace(user.FindFirst("OnboardingId")?.Value) ||

            string.Equals(Role(user), "Onboarding", StringComparison.OrdinalIgnoreCase);

        public static string? EmployeeId(ClaimsPrincipal user) =>

            NullIfEmpty(user.FindFirst("EmployeeId")?.Value);

        public static string? OnboardingId(ClaimsPrincipal user) =>

            NullIfEmpty(user.FindFirst("OnboardingId")?.Value);

        // The record key a user may always reach as "their own".

        public static string? SelfId(ClaimsPrincipal user) => EmployeeId(user) ?? OnboardingId(user);

        public static int? AdminId(ClaimsPrincipal user) =>

            int.TryParse(user.FindFirst("AdminId")?.Value, out var id) && id > 0 ? id : null;

        public static bool IsAdminLogin(ClaimsPrincipal user) =>

            EmployeeId(user) == null && AdminId(user).HasValue && !IsOnboarding(user);

        public static bool IsSelf(ClaimsPrincipal user, string? recordKey) =>

            !string.IsNullOrWhiteSpace(recordKey) &&

            string.Equals(SelfId(user), recordKey.Trim(), StringComparison.OrdinalIgnoreCase);

        private static string? NullIfEmpty(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    }

}

