using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ApiController]
    [Route("api/logistics/locations")]
    public sealed class LogisticsLocationsController : LogisticsControllerBase
    {
        private readonly ILogisticsLocationService _service;
        private readonly IAuditLogService _auditLogService;

        public LogisticsLocationsController(
            ILogisticsLocationService service,
            IAuditLogService auditLogService)
        {
            _service = service;
            _auditLogService = auditLogService;
        }

        [Permission(ModuleIds.LogisticsRoutes, PermissionAction.View)]
        [HttpGet]
        public Task<IActionResult> GetAll(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? search = null,
            [FromQuery] string? locationType = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetAllAsync(page, pageSize, search, locationType, cancellationToken)));

        [Permission(ModuleIds.LogisticsRoutes, PermissionAction.View)]
        [HttpGet("{id:int}")]
        public Task<IActionResult> GetById(int id, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var item = await _service.GetByIdAsync(id, cancellationToken);
                return item == null ? NotFound(new { message = "Location not found." }) : Ok(item);
            });

        [Permission(ModuleIds.LogisticsRoutes, PermissionAction.Add)]
        [HttpPost]
        public Task<IActionResult> Create([FromBody] CreateLogisticsLocationDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var created = await _service.CreateAsync(dto, cancellationToken);
                await _auditLogService.LogCreateAsync("Logistics", "LogisticsLocation", created.Id.ToString(), $"Created location '{created.LocationCode}'", created, user: User);
                return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
            });

        [Permission(ModuleIds.LogisticsRoutes, PermissionAction.Edit)]
        [HttpPut("{id:int}")]
        public Task<IActionResult> Update(int id, [FromBody] UpdateLogisticsLocationDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var updated = await _service.UpdateAsync(id, dto, cancellationToken);
                if (updated == null) return NotFound(new { message = "Location not found." });
                await _auditLogService.LogUpdateAsync("Logistics", "LogisticsLocation", id.ToString(), $"Updated location '{updated.LocationCode}'", newValues: updated, user: User);
                return Ok(updated);
            });

        [Permission(ModuleIds.LogisticsRoutes, PermissionAction.Delete)]
        [HttpDelete("{id:int}")]
        public Task<IActionResult> Delete(int id, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var deleted = await _service.SoftDeleteAsync(id, cancellationToken);
                if (!deleted) return NotFound(new { message = "Location not found." });
                await _auditLogService.LogDeleteAsync("Logistics", "LogisticsLocation", id.ToString(), $"Soft-deleted location ID {id}", user: User);
                return NoContent();
            });
    }
}
