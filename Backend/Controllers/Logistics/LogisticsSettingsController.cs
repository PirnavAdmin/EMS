using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Helpers.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ApiController]
    [Route("api/logistics")]
    public class LogisticsSettingsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ILogisticsSettingsService _settingsService;
        private readonly INumberSequenceService _sequenceService;

        public LogisticsSettingsController(
            AppDbContext context,
            ILogisticsSettingsService settingsService,
            INumberSequenceService sequenceService)
        {
            _context = context;
            _settingsService = settingsService;
            _sequenceService = sequenceService;
        }

        [HttpGet("settings")]
        [Permission(ModuleIds.LogisticsSettings, PermissionAction.View)]
        public async Task<IActionResult> GetSettings()
        {
            var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var settings = await _settingsService.GetSettingsAsync(orgId, actor);
            return Ok(settings);
        }

        [HttpPut("settings")]
        [Permission(ModuleIds.LogisticsSettings, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateSettings([FromBody] UpdateLogisticsSettingsDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var updated = await _settingsService.UpdateSettingsAsync(orgId, actor, dto, User);
            return Ok(updated);
        }

        [HttpGet("number-sequences")]
        [Permission(ModuleIds.LogisticsSettings, PermissionAction.View)]
        public async Task<IActionResult> GetNumberSequences()
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var list = await _sequenceService.GetAllAsync(orgId);
            return Ok(list);
        }

        [HttpPost("number-sequences")]
        [Permission(ModuleIds.LogisticsSettings, PermissionAction.Add)]
        public async Task<IActionResult> CreateNumberSequence([FromBody] SaveNumberSequenceDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                var created = await _sequenceService.CreateAsync(orgId, actor, dto, User);
                return Ok(created);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpPut("number-sequences/{id:int}")]
        [Permission(ModuleIds.LogisticsSettings, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateNumberSequence(int id, [FromBody] SaveNumberSequenceDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            try
            {
                var (orgId, actor) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
                var updated = await _sequenceService.UpdateAsync(orgId, id, actor, dto, User);
                return Ok(updated);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpGet("number-sequences/{key}/preview")]
        [HttpPost("number-sequences/{key}/preview")]
        [Permission(ModuleIds.LogisticsSettings, PermissionAction.View)]
        public async Task<IActionResult> PreviewNumberSequence(string key)
        {
            var (orgId, _) = await LogisticsTenantHelper.RequireTenantContextAsync(_context, User);
            var preview = await _sequenceService.PreviewNextCodeAsync(orgId, key);
            return Ok(new { sequenceKey = key.Trim().ToUpperInvariant(), previewCode = preview });
        }
    }
}
