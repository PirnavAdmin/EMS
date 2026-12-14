using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Helpers.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [ApiController]
    [Route("api/portal/auth")]
    public class CustomerAuthController : ControllerBase
    {
        private readonly ICustomerPortalService _portalService;
        private readonly AppDbContext _context;

        public CustomerAuthController(ICustomerPortalService portalService, AppDbContext context)
        {
            _portalService = portalService;
            _context = context;
        }

        [AllowAnonymous]
        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] CustomerPortalLoginDto request, CancellationToken ct = default)
        {
            try
            {
                var response = await _portalService.LoginAsync(request, ct);
                return Ok(response);
            }
            catch (UnauthorizedAccessException ex)
            {
                return Unauthorized(new { status = false, message = ex.Message });
            }
        }

        [Authorize]
        [Permission(ModuleIds.LogisticsMasters, PermissionAction.Add)]
        [HttpPost("register")]
        public async Task<IActionResult> RegisterPortalUser([FromBody] RegisterCustomerPortalUserDto request, CancellationToken ct = default)
        {
            try
            {
                var tenant = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                var profile = await _portalService.RegisterPortalUserAsync(tenant.OrganizationId, request, tenant.Actor, ct);
                return Ok(new { status = true, data = profile });
            }
            catch (UnauthorizedAccessException ex) { return Unauthorized(new { status = false, message = ex.Message }); }
            catch (KeyNotFoundException ex) { return NotFound(new { status = false, message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { status = false, message = ex.Message }); }
        }
    }
}
