using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class OrganizationController : ControllerBase
    {
        private readonly MasterDbContext _masterDb;

        public OrganizationController(MasterDbContext masterDb)
        {
            _masterDb = masterDb;
        }

        [HttpGet("theme")]
        public async Task<IActionResult> GetTheme()
        {
            var organizationId = CurrentUserHelper.GetOrganizationId(User);
            if (!organizationId.HasValue || organizationId.Value <= 0)
            {
                return Unauthorized(new { message = "OrganizationId claim is missing or invalid." });
            }

            var org = await _masterDb.Organizations
                .AsNoTracking()
                .Where(o => o.Id == organizationId.Value && !o.IsDeleted)
                .Select(o => new { o.Theme })
                .FirstOrDefaultAsync();

            if (org == null)
            {
                return NotFound(new { message = "Organization not found." });
            }

            var normalizedTheme = string.Equals(org.Theme?.Trim(), "dark", StringComparison.OrdinalIgnoreCase)
                ? "dark"
                : "light";

            return Ok(new { theme = normalizedTheme });
        }

        [HttpPut("theme")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateTheme([FromBody] UpdateOrganizationThemeDto? request)
        {
            var organizationId = CurrentUserHelper.GetOrganizationId(User);
            if (!organizationId.HasValue || organizationId.Value <= 0)
            {
                return Unauthorized(new { message = "OrganizationId claim is missing or invalid." });
            }

            if (request == null || !ModelState.IsValid || string.IsNullOrWhiteSpace(request.Theme))
            {
                return BadRequest(new { message = "Theme must be 'light' or 'dark'." });
            }

            var candidate = request.Theme.Trim().ToLowerInvariant();
            if (candidate != "light" && candidate != "dark")
            {
                return BadRequest(new { message = "Theme must be 'light' or 'dark'." });
            }

            var organization = await _masterDb.Organizations
                .FirstOrDefaultAsync(o => o.Id == organizationId.Value && !o.IsDeleted);

            if (organization == null)
            {
                return NotFound(new { message = "Organization not found." });
            }

            organization.Theme = candidate;
            organization.UpdatedDate = DateTime.UtcNow;
            await _masterDb.SaveChangesAsync();

            return Ok(new { theme = candidate });
        }
    }
}
