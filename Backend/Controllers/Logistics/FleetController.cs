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
    [Route("api/logistics/fleet")]
    public class FleetController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IFleetService _fleetService;
        private readonly IPermissionService _permissionService;

        public FleetController(
            AppDbContext context,
            IFleetService fleetService,
            IPermissionService permissionService)
        {
            _context = context;
            _fleetService = fleetService;
            _permissionService = permissionService;
        }

        [HttpGet("vehicles")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.View)]
        public async Task<IActionResult> GetVehicles([FromQuery] string? status = null)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _fleetService.GetVehiclesAsync(orgId, status));
        }

        [HttpGet("vehicles/{id:int}")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.View)]
        public async Task<IActionResult> GetVehicleById(int id)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var item = await _fleetService.GetVehicleByIdAsync(orgId, id);
            return item == null ? NotFound() : Ok(item);
        }

        [HttpPost("vehicles")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Add)]
        public async Task<IActionResult> CreateVehicle([FromBody] SaveVehicleDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.CreateVehicleAsync(orgId, actor, dto, User));
            }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("vehicles/{id:int}")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateVehicle(int id, [FromBody] SaveVehicleDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.UpdateVehicleAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("vehicles/{id:int}")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteVehicle(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _fleetService.DeleteVehicleAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPatch("vehicles/{id:int}/status")]
        [HttpPut("vehicles/{id:int}/status")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateVehicleStatus(int id, [FromBody] UpdateVehicleStatusDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.UpdateVehicleStatusAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpGet("vehicles/{vehicleId:int}/documents")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.View)]
        public async Task<IActionResult> GetDocuments(int vehicleId)
        {
            try
            {
                var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.GetVehicleDocumentsAsync(orgId, vehicleId));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPost("vehicles/{vehicleId:int}/documents")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Add)]
        public async Task<IActionResult> UploadDocument(int vehicleId, [FromForm] UploadVehicleDocumentDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.AddVehicleDocumentAsync(orgId, vehicleId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPost("documents/{documentId:int}/verify")]
        [HttpPut("documents/{documentId:int}/verify")]
        public async Task<IActionResult> VerifyDocument(int documentId, [FromBody] VerifyDocumentDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var action = string.Equals(dto.VerificationStatus?.Trim(), "REJECTED", StringComparison.OrdinalIgnoreCase)
                ? PermissionAction.Reject
                : PermissionAction.Approve;

            if (!await _permissionService.HasPermission(User, ModuleIds.FleetManagement, action.ToString()))
            {
                return Forbid();
            }

            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.VerifyVehicleDocumentAsync(orgId, documentId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpGet("documents/{documentId:int}/download")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Download)]
        public async Task<IActionResult> DownloadDocument(int documentId)
        {
            try
            {
                var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                var (fullPath, fileName, contentType) = await _fleetService.GetVehicleDocumentFileAsync(orgId, documentId);
                return PhysicalFile(fullPath, contentType, fileName);
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpDelete("documents/{documentId:int}")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteDocument(int documentId)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _fleetService.DeleteVehicleDocumentAsync(orgId, documentId, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpGet("maintenance")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.View)]
        public async Task<IActionResult> GetAllMaintenance()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _fleetService.GetVehicleMaintenanceAsync(orgId));
        }

        [HttpGet("vehicles/{vehicleId:int}/maintenance")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.View)]
        public async Task<IActionResult> GetVehicleMaintenance(int vehicleId)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _fleetService.GetVehicleMaintenanceAsync(orgId, vehicleId));
        }

        [HttpPost("maintenance")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Add)]
        public async Task<IActionResult> CreateMaintenance([FromBody] CreateVehicleMaintenanceDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (!dto.VehicleId.HasValue || dto.VehicleId.Value <= 0)
                return BadRequest(new { message = "VehicleId is required." });
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.StartMaintenanceAsync(orgId, dto.VehicleId.Value, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPost("vehicles/{vehicleId:int}/maintenance")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Add)]
        public async Task<IActionResult> StartMaintenance(int vehicleId, [FromBody] CreateVehicleMaintenanceDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.StartMaintenanceAsync(orgId, vehicleId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPut("maintenance/{maintenanceId:int}")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateMaintenance(int maintenanceId, [FromBody] CreateVehicleMaintenanceDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.UpdateMaintenanceAsync(orgId, maintenanceId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPatch("maintenance/{maintenanceId:int}/status")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateMaintenanceStatus(int maintenanceId, [FromBody] LogisticsStatusUpdateDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.UpdateMaintenanceStatusAsync(orgId, maintenanceId, actor, dto.Status, dto.Notes ?? dto.Reason, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPut("maintenance/{maintenanceId:int}/complete")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Edit)]
        public async Task<IActionResult> CompleteMaintenance(int maintenanceId, [FromBody] CompleteVehicleMaintenanceDto dto)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.CompleteMaintenanceAsync(orgId, maintenanceId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpDelete("maintenance/{maintenanceId:int}")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteMaintenance(int maintenanceId)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _fleetService.DeleteMaintenanceAsync(orgId, maintenanceId, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpGet("fuel-logs")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.View)]
        public async Task<IActionResult> GetAllFuelLogs([FromQuery] int? vehicleId = null)
        {
            try
            {
                var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.GetFuelLogsAsync(orgId, vehicleId));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpGet("vehicles/{vehicleId:int}/fuel-logs")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.View)]
        public async Task<IActionResult> GetFuelLogs(int vehicleId)
        {
            try
            {
                var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.GetFuelLogsAsync(orgId, vehicleId));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPost("fuel-logs")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Add)]
        public async Task<IActionResult> CreateFuelLog([FromBody] CreateFuelLogDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (!dto.VehicleId.HasValue || dto.VehicleId.Value <= 0)
                return BadRequest(new { message = "VehicleId is required." });
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.AddFuelLogAsync(orgId, dto.VehicleId.Value, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPost("vehicles/{vehicleId:int}/fuel-logs")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Add)]
        public async Task<IActionResult> AddFuelLog(int vehicleId, [FromBody] CreateFuelLogDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.AddFuelLogAsync(orgId, vehicleId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPut("fuel-logs/{fuelLogId:int}")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateFuelLog(int fuelLogId, [FromBody] CreateFuelLogDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _fleetService.UpdateFuelLogAsync(orgId, fuelLogId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpDelete("fuel-logs/{fuelLogId:int}")]
        [Permission(ModuleIds.FleetManagement, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteFuelLog(int fuelLogId)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _fleetService.DeleteFuelLogAsync(orgId, fuelLogId, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }
    }
}
