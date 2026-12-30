using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/users/me/theme")]
    [Authorize]
    public class UserThemeController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly MasterDbContext _masterDb;

        public UserThemeController(AppDbContext context, MasterDbContext masterDb)
        {
            _context = context;
            _masterDb = masterDb;
        }

        [HttpGet]
        public async Task<IActionResult> GetTheme()
        {
            var employeeId = AuthClaims.EmployeeId(User);
            if (!string.IsNullOrWhiteSpace(employeeId))
            {
                var emp = await _context.Employees
                    .AsNoTracking()
                    .Where(e => e.Employee_Id == employeeId)
                    .Select(e => new { e.Theme, e.OrganizationId })
                    .FirstOrDefaultAsync();

                if (emp == null)
                {
                    return NotFound(new { message = "Employee not found." });
                }

                var tokenOrgId = CurrentUserHelper.GetOrganizationId(User);
                if (tokenOrgId.HasValue && emp.OrganizationId.HasValue && emp.OrganizationId.Value != tokenOrgId.Value)
                {
                    return Forbid();
                }

                return Ok(new { theme = NormalizeTheme(emp.Theme) });
            }

            if (AuthClaims.IsAdminLogin(User))
            {
                var adminId = AuthClaims.AdminId(User)!.Value;
                var admin = await _masterDb.Admins
                    .AsNoTracking()
                    .Where(a => a.Id == adminId)
                    .Select(a => new { a.Theme, a.OrganizationId })
                    .FirstOrDefaultAsync();

                if (admin == null)
                {
                    return NotFound(new { message = "Admin not found." });
                }

                var tokenOrgId = CurrentUserHelper.GetOrganizationId(User);
                if (tokenOrgId.HasValue && admin.OrganizationId.HasValue && admin.OrganizationId.Value != tokenOrgId.Value)
                {
                    return Forbid();
                }

                return Ok(new { theme = NormalizeTheme(admin.Theme) });
            }

            return Unauthorized(new { message = "Token does not identify an Admin or Employee user." });
        }

        [HttpPut]
        public async Task<IActionResult> UpdateTheme([FromBody] UpdateUserThemeDto? request)
        {
            if (request == null || !ModelState.IsValid || string.IsNullOrWhiteSpace(request.Theme))
            {
                return BadRequest(new { message = "Theme must be 'light' or 'dark'." });
            }

            var candidate = request.Theme.Trim().ToLowerInvariant();
            if (candidate != "light" && candidate != "dark")
            {
                return BadRequest(new { message = "Theme must be 'light' or 'dark'." });
            }

            var employeeId = AuthClaims.EmployeeId(User);
            if (!string.IsNullOrWhiteSpace(employeeId))
            {
                var employee = await _context.Employees
                    .FirstOrDefaultAsync(e => e.Employee_Id == employeeId);

                if (employee == null)
                {
                    return NotFound(new { message = "Employee not found." });
                }

                var tokenOrgId = CurrentUserHelper.GetOrganizationId(User);
                if (tokenOrgId.HasValue && employee.OrganizationId.HasValue && employee.OrganizationId.Value != tokenOrgId.Value)
                {
                    return Forbid();
                }

                employee.Theme = candidate;
                await _context.SaveChangesAsync();

                return Ok(new { theme = candidate });
            }

            if (AuthClaims.IsAdminLogin(User))
            {
                var adminId = AuthClaims.AdminId(User)!.Value;
                var admin = await _masterDb.Admins
                    .FirstOrDefaultAsync(a => a.Id == adminId);

                if (admin == null)
                {
                    return NotFound(new { message = "Admin not found." });
                }

                var tokenOrgId = CurrentUserHelper.GetOrganizationId(User);
                if (tokenOrgId.HasValue && admin.OrganizationId.HasValue && admin.OrganizationId.Value != tokenOrgId.Value)
                {
                    return Forbid();
                }

                admin.Theme = candidate;
                await _masterDb.SaveChangesAsync();

                return Ok(new { theme = candidate });
            }

            return Unauthorized(new { message = "Token does not identify an Admin or Employee user." });
        }

        private static string NormalizeTheme(string? theme)
        {
            return string.Equals(theme?.Trim(), "dark", StringComparison.OrdinalIgnoreCase)
                ? "dark"
                : "light";
        }
    }
}
