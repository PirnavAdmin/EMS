using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Helpers.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ApiController]
    [Route("api/logistics/eligibility")]
    public class DispatchEligibilityController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IDispatchEligibilityService _eligibilityService;

        public DispatchEligibilityController(AppDbContext context, IDispatchEligibilityService eligibilityService)
        {
            _context = context;
            _eligibilityService = eligibilityService;
        }

        [HttpGet("check")]
        [LogisticsAnyPermission(
            PermissionAction.View,
            ModuleIds.DispatchAndTrips,
            ModuleIds.FleetManagement,
            ModuleIds.DriverManagement,
            ModuleIds.ComplianceAndSafety)]
        public async Task<IActionResult> CheckEligibility(
            [FromQuery] int? vehicleId = null,
            [FromQuery] int? driverProfileId = null,
            [FromQuery] int? materialCategoryId = null,
            [FromQuery] string? requiredLicenceClass = null)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var result = await _eligibilityService.CheckEligibilityAsync(
                orgId,
                vehicleId,
                driverProfileId,
                materialCategoryId,
                requiredLicenceClass);
            return Ok(result);
        }
    }
}
