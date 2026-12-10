using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Helpers.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ApiController]
    [Route("api/logistics/drivers")]
    public class DriversController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IDriverService _driverService;
        private readonly IPermissionService _permissionService;

        public DriversController(
            AppDbContext context,
            IDriverService driverService,
            IPermissionService permissionService)
        {
            _context = context;
            _driverService = driverService;
            _permissionService = permissionService;
        }

        [HttpGet("eligible-employees")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.View)]
        public async Task<IActionResult> GetEligibleEmployees()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _driverService.GetEligibleEmployeesAsync(orgId));
        }

        [HttpGet]
        [Permission(ModuleIds.DriverManagement, PermissionAction.View)]
        public async Task<IActionResult> GetDrivers()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _driverService.GetDriversAsync(orgId));
        }

        [HttpGet("{id:int}")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.View)]
        public async Task<IActionResult> GetDriverById(int id)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var item = await _driverService.GetDriverByIdAsync(orgId, id);
            return item == null ? NotFound() : Ok(item);
        }

        [HttpPost]
        [Permission(ModuleIds.DriverManagement, PermissionAction.Add)]
        public async Task<IActionResult> CreateDriver([FromBody] SaveDriverProfileDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _driverService.CreateDriverAsync(orgId, actor, dto, User));
            }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("{id:int}")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateDriver(int id, [FromBody] SaveDriverProfileDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _driverService.UpdateDriverAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPatch("{id:int}/status")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateDriverStatus(int id, [FromBody] LogisticsStatusUpdateDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _driverService.UpdateDriverStatusAsync(orgId, id, actor, dto.Status, dto.Notes ?? dto.Reason, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpDelete("{id:int}")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteDriver(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _driverService.DeleteDriverAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpGet("{driverId:int}/licences")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.View)]
        public async Task<IActionResult> GetLicences(int driverId)
        {
            try
            {
                var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _driverService.GetLicencesAsync(orgId, driverId));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPost("{driverId:int}/licences")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.Add)]
        public async Task<IActionResult> AddLicence(int driverId, [FromForm] SaveDriverLicenceDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _driverService.AddLicenceAsync(orgId, driverId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPost("licences/{licenceId:int}/verify")]
        [HttpPut("licences/{licenceId:int}/verify")]
        public async Task<IActionResult> VerifyLicence(int licenceId, [FromBody] VerifyDocumentDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var action = string.Equals(dto.VerificationStatus?.Trim(), "REJECTED", StringComparison.OrdinalIgnoreCase)
                ? PermissionAction.Reject
                : PermissionAction.Approve;

            if (!await _permissionService.HasPermission(User, ModuleIds.DriverManagement, action.ToString()))
            {
                return Forbid();
            }

            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _driverService.VerifyLicenceAsync(orgId, licenceId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("licences/{licenceId:int}")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteLicence(int licenceId)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _driverService.DeleteLicenceAsync(orgId, licenceId, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpGet("{driverId:int}/assignments")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.View)]
        public async Task<IActionResult> GetAssignments(int driverId)
        {
            try
            {
                var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _driverService.GetAssignmentsAsync(orgId, driverId));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPost("assignments")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.Assign)]
        public async Task<IActionResult> AssignVehicleRoot([FromBody] CreateDriverAssignmentDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (!dto.DriverProfileId.HasValue || dto.DriverProfileId.Value <= 0)
                return BadRequest(new { message = "DriverProfileId is required." });
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _driverService.AssignVehicleAsync(orgId, dto.DriverProfileId.Value, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPost("{driverId:int}/assignments")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.Assign)]
        public async Task<IActionResult> AssignVehicle(int driverId, [FromBody] CreateDriverAssignmentDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _driverService.AssignVehicleAsync(orgId, driverId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPatch("assignments/{assignmentId:int}/end")]
        [HttpPut("assignments/{assignmentId:int}/release")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.Assign)]
        public async Task<IActionResult> ReleaseAssignment(int assignmentId)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _driverService.ReleaseAssignmentAsync(orgId, assignmentId, actor, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpGet("{driverId:int}/duty-logs")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.View)]
        public async Task<IActionResult> GetDutyLogs(int driverId)
        {
            try
            {
                var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _driverService.GetDutyLogsAsync(orgId, driverId));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPost("{driverId:int}/duty-logs/start")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.Add)]
        public async Task<IActionResult> StartDuty(int driverId, [FromBody] StartDriverDutyDto dto)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _driverService.StartDutyAsync(orgId, driverId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPost("duty-logs/{dutyLogId:int}/end")]
        [HttpPut("duty-logs/{dutyLogId:int}/end")]
        [Permission(ModuleIds.DriverManagement, PermissionAction.Edit)]
        public async Task<IActionResult> EndDuty(int dutyLogId, [FromBody] EndDriverDutyDto dto)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _driverService.EndDutyAsync(orgId, dutyLogId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }
    }
}
