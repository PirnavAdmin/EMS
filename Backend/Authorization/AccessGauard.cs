using EmployeeManagementSystem.Services;

using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Authorization

{

    // One-line record checks for controllers (see IEmployeeAccessService for the rules).

    public static class AccessGuard

    {

        public const string Employees = "Employees";

        public const string Payroll = "Payroll";

        public const string Attendance = "Attendance";

        public const string Leave = "Leave Management";

        public const string Onboarding = "Onboarding List";

        private static IEmployeeAccessService Service(ControllerBase c) =>

            c.HttpContext.RequestServices.GetRequiredService<IEmployeeAccessService>();

        public static Task<IActionResult?> GuardEmployeeAsync(this ControllerBase c, string? employeeId, string module, PermissionAction action, bool allowSelf = true) =>

            Service(c).CheckAsync(c.User, employeeId == null ? null : Uri.UnescapeDataString(employeeId), module, action, allowSelf);

        // Record looked up by its own id: resolve the owning employee, then apply the same rules.

        // Unknown record = 404 (never reveals whether it exists in another company).

        public static async Task<IActionResult?> GuardOwnerAsync(this ControllerBase c,

            Func<EmployeeManagementSystem.Data.AppDbContext, Task<string?>> ownerLookup,

            string module, PermissionAction action, bool allowSelf = true)

        {

            var db = c.HttpContext.RequestServices.GetRequiredService<EmployeeManagementSystem.Data.AppDbContext>();

            var owner = await ownerLookup(db);

            if (string.IsNullOrWhiteSpace(owner))

            {

                return c.NotFound(new { success = false, message = "Record not found." });

            }

            return await Service(c).CheckAsync(c.User, owner, module, action, allowSelf);

        }

        // Onboarding-candidate records (keyed by OnboardingId). A candidate reaches only their

        // own OnboardingId; staff need the "Onboarding List" permission. Candidates have no

        // company link in the data model, so staff access is permission-based, not company-scoped.

        public static async Task<IActionResult?> GuardOnboardingAsync(this ControllerBase c, string? onboardingId, PermissionAction action)

        {

            if (string.IsNullOrWhiteSpace(onboardingId))

                return c.BadRequest(new { success = false, message = "Onboarding Id is required." });

            if (AuthClaims.IsOnboarding(c.User))

            {

                return string.Equals(AuthClaims.OnboardingId(c.User), onboardingId.Trim(), StringComparison.OrdinalIgnoreCase)

                    ? null

                    : c.StatusCode(403, new { success = false, message = "You can access only your own onboarding details." });

            }

            return await Service(c).HasAsync(c.User, Onboarding, action)

                ? null

                : c.StatusCode(403, new { success = false, message = "You do not have permission to access onboarding details." });

        }

        public static async Task<IActionResult?> GuardOnboardingOwnerAsync(this ControllerBase c,

            Func<EmployeeManagementSystem.Data.AppDbContext, Task<string?>> ownerLookup, PermissionAction action)

        {

            var db = c.HttpContext.RequestServices.GetRequiredService<EmployeeManagementSystem.Data.AppDbContext>();

            var owner = await ownerLookup(db);

            return string.IsNullOrWhiteSpace(owner)

                ? c.NotFound(new { success = false, message = "Record not found." })

                : await c.GuardOnboardingAsync(owner, action);

        }

        // Candidate lists: staff with the permission see all; a candidate sees only their own rows.

        public static async Task<(List<T>? Items, IActionResult? Denied)> VisibleOnboardingAsync<T>(this ControllerBase c, IEnumerable<T> items, Func<T, string?> key)

        {

            if (AuthClaims.IsOnboarding(c.User))

            {

                var own = AuthClaims.OnboardingId(c.User);

                return (items.Where(i => string.Equals(key(i), own, StringComparison.OrdinalIgnoreCase)).ToList(), null);

            }

            return await Service(c).HasAsync(c.User, Onboarding, PermissionAction.View)

                ? (items.ToList(), null)

                : (null, c.StatusCode(403, new { success = false, message = "You do not have permission to access onboarding details." }));

        }

        // Company-wide (no specific employee) operations: module permission required.

        public static async Task<IActionResult?> GuardModuleAsync(this ControllerBase c, string module, PermissionAction action) =>

            !AuthClaims.IsOnboarding(c.User) && await Service(c).HasAsync(c.User, module, action)

                ? null

                : c.StatusCode(403, new { success = false, message = "You do not have permission to perform this action." });

        // Keeps only rows of employees the caller may see (own row, or the company with the permission).

        public static async Task<List<T>> VisibleAsync<T>(this ControllerBase c, IEnumerable<T> items, Func<T, string?> employeeKey, string module)

        {

            var ids = await Service(c).VisibleIdsAsync(c.User, module);

            var list = items.ToList();

            return ids == null ? list : list.Where(i => employeeKey(i) is string k && ids.Contains(k)).ToList();

        }

        public static Task<HashSet<string>?> VisibleIdsAsync(this ControllerBase c, string module) =>

            Service(c).VisibleIdsAsync(c.User, module);

    }

}

