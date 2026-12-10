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
    [Route("api/logistics/compliance")]
    public class ComplianceController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IComplianceService _complianceService;
        private readonly ILogisticsExpiryAlertService _expiryAlertService;
        private readonly IPermissionService _permissionService;

        public ComplianceController(
            AppDbContext context,
            IComplianceService complianceService,
            ILogisticsExpiryAlertService expiryAlertService,
            IPermissionService permissionService)
        {
            _context = context;
            _complianceService = complianceService;
            _expiryAlertService = expiryAlertService;
            _permissionService = permissionService;
        }

        // ================= INSPECTION TEMPLATES =================
        [HttpGet("inspection-templates")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.View)]
        public async Task<IActionResult> GetTemplates()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _complianceService.GetTemplatesAsync(orgId));
        }

        [HttpPost("inspection-templates")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Add)]
        public async Task<IActionResult> CreateTemplate([FromBody] SaveInspectionTemplateDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _complianceService.CreateTemplateAsync(orgId, actor, dto, User));
            }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("inspection-templates/{id:int}")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateTemplate(int id, [FromBody] SaveInspectionTemplateDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _complianceService.UpdateTemplateAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("inspection-templates/{id:int}")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteTemplate(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _complianceService.DeleteTemplateAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        // ================= VEHICLE INSPECTIONS =================
        [HttpGet("inspections")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.View)]
        public async Task<IActionResult> GetInspections([FromQuery] int? vehicleId = null)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _complianceService.GetInspectionsAsync(orgId, vehicleId));
        }

        [HttpPost("inspections")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Add)]
        public async Task<IActionResult> CreateInspection([FromBody] CreateVehicleInspectionDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _complianceService.CreateInspectionAsync(orgId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPut("inspections/{id:int}")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateInspection(int id, [FromBody] CreateVehicleInspectionDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _complianceService.UpdateInspectionAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPost("inspections/{id:int}/signoff")]
        [HttpPut("inspections/{id:int}/clear-block")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Approve)]
        public async Task<IActionResult> SignoffInspection(int id, [FromBody] InspectionSignoffDto? dto = null)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _complianceService.ClearInspectionBlockAsync(orgId, id, actor, dto?.Notes, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpDelete("inspections/{id:int}")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteInspection(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _complianceService.DeleteInspectionAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        // ================= INCIDENTS =================
        [HttpGet("incidents")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.View)]
        public async Task<IActionResult> GetIncidents()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _complianceService.GetIncidentsAsync(orgId));
        }

        [HttpPost("incidents")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Add)]
        public async Task<IActionResult> CreateIncident([FromBody] SaveIncidentDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _complianceService.CreateIncidentAsync(orgId, actor, dto, User));
        }

        [HttpPut("incidents/{id:int}")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateIncident(int id, [FromBody] SaveIncidentDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _complianceService.UpdateIncidentAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPatch("incidents/{id:int}/status")]
        public async Task<IActionResult> UpdateIncidentStatus(int id, [FromBody] LogisticsStatusUpdateDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var action = string.Equals(dto.Status?.Trim(), "CLOSED", StringComparison.OrdinalIgnoreCase)
                ? PermissionAction.Close
                : PermissionAction.Edit;
            if (!await _permissionService.HasPermission(User, ModuleIds.ComplianceAndSafety, action.ToString()))
                return Forbid();

            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _complianceService.UpdateIncidentStatusAsync(orgId, id, actor, dto.Status!, dto.Notes ?? dto.Reason, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPut("incidents/{id:int}/close")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Close)]
        public async Task<IActionResult> CloseIncident(int id, [FromBody] Dictionary<string, string>? body)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                string? notes = body != null && body.TryGetValue("resolutionNotes", out var rn) ? rn : null;
                return Ok(await _complianceService.CloseIncidentAsync(orgId, id, actor, notes, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpDelete("incidents/{id:int}")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteIncident(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _complianceService.DeleteIncidentAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        // ================= INSURANCE CLAIMS =================
        [HttpGet("insurance-claims")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.View)]
        public async Task<IActionResult> GetClaims()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _complianceService.GetClaimsAsync(orgId));
        }

        [HttpPost("insurance-claims")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Add)]
        public async Task<IActionResult> CreateClaim([FromBody] SaveInsuranceClaimDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _complianceService.CreateClaimAsync(orgId, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPut("insurance-claims/{id:int}")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateClaim(int id, [FromBody] SaveInsuranceClaimDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _complianceService.UpdateClaimAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPatch("insurance-claims/{id:int}/status")]
        public async Task<IActionResult> UpdateClaimStatus(int id, [FromBody] LogisticsStatusUpdateDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var action = string.Equals(dto.Status?.Trim(), "APPROVED", StringComparison.OrdinalIgnoreCase)
                ? PermissionAction.Approve
                : PermissionAction.Edit;
            if (!await _permissionService.HasPermission(User, ModuleIds.ComplianceAndSafety, action.ToString()))
                return Forbid();

            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _complianceService.UpdateClaimStatusAsync(orgId, id, actor, dto.Status!, dto.Notes ?? dto.Reason, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPut("insurance-claims/{id:int}/approve")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Approve)]
        public async Task<IActionResult> ApproveClaim(int id, [FromBody] Dictionary<string, decimal?>? body)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                decimal? approvedAmount = body != null && body.TryGetValue("approvedAmount", out var amt) ? amt : null;
                return Ok(await _complianceService.ApproveClaimAsync(orgId, id, actor, approvedAmount, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpDelete("insurance-claims/{id:int}")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteClaim(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _complianceService.DeleteClaimAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        // ================= SAFETY VIOLATIONS =================
        [HttpGet("safety-violations")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.View)]
        public async Task<IActionResult> GetViolations()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _complianceService.GetViolationsAsync(orgId));
        }

        [HttpPost("safety-violations")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Add)]
        public async Task<IActionResult> CreateViolation([FromBody] SaveSafetyViolationDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _complianceService.CreateViolationAsync(orgId, actor, dto, User));
        }

        [HttpPut("safety-violations/{id:int}")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateViolation(int id, [FromBody] SaveSafetyViolationDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _complianceService.UpdateViolationAsync(orgId, id, actor, dto, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPatch("safety-violations/{id:int}/status")]
        public async Task<IActionResult> UpdateViolationStatus(int id, [FromBody] LogisticsStatusUpdateDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var action = string.Equals(dto.Status?.Trim(), "CLOSED", StringComparison.OrdinalIgnoreCase)
                ? PermissionAction.Close
                : PermissionAction.Edit;
            if (!await _permissionService.HasPermission(User, ModuleIds.ComplianceAndSafety, action.ToString()))
                return Forbid();

            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _complianceService.UpdateViolationStatusAsync(orgId, id, actor, dto.Status!, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpPut("safety-violations/{id:int}/close")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Close)]
        public async Task<IActionResult> CloseViolation(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _complianceService.CloseViolationAsync(orgId, id, actor, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        [HttpDelete("safety-violations/{id:int}")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteViolation(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                await _complianceService.DeleteViolationAsync(orgId, id, actor, User);
                return NoContent();
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }

        // ================= EXPIRY ALERTS (STAGE 8) =================
        [HttpGet("expiry-alerts")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.View)]
        public async Task<IActionResult> GetExpiryAlerts([FromQuery] string? entityType = null, [FromQuery] bool unacknowledgedOnly = false)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            return Ok(await _expiryAlertService.GetAlertsAsync(orgId, entityType, unacknowledgedOnly));
        }

        [HttpPost("expiry-alerts/scan")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Edit)]
        public async Task<IActionResult> ScanExpiryAlerts(CancellationToken cancellationToken)
        {
            var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var createdCount = await _expiryAlertService.ScanOrganizationAlertsAsync(orgId, actor, cancellationToken);
            return Ok(new { scanned = true, newAlertsCreated = createdCount });
        }

        [HttpPatch("expiry-alerts/{id:int}/resolve")]
        [HttpPut("expiry-alerts/{id:int}/acknowledge")]
        [Permission(ModuleIds.ComplianceAndSafety, PermissionAction.Edit)]
        public async Task<IActionResult> AcknowledgeAlert(int id)
        {
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                return Ok(await _expiryAlertService.AcknowledgeAlertAsync(orgId, id, actor, User));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        }
    }
}
