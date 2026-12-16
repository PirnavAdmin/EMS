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
    [Route("api/logistics/vehicles")]
    public sealed class LogisticsVehiclesController : LogisticsControllerBase
    {
        private readonly ILogisticsVehicleService _service;
        private readonly IAuditLogService _auditLogService;

        public LogisticsVehiclesController(
            ILogisticsVehicleService service,
            IAuditLogService auditLogService)
        {
            _service = service;
            _auditLogService = auditLogService;
        }

        [Permission(ModuleIds.LogisticsFleet, PermissionAction.View)]
        [HttpGet]
        public Task<IActionResult> GetAll(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? search = null,
            [FromQuery] string? status = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetAllAsync(page, pageSize, search, status, cancellationToken)));

        [Permission(ModuleIds.LogisticsFleet, PermissionAction.View)]
        [HttpGet("{id:int}")]
        public Task<IActionResult> GetById(int id, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var item = await _service.GetByIdAsync(id, cancellationToken);
                return item == null ? NotFound(new { message = "Vehicle not found." }) : Ok(item);
            });

        [Permission(ModuleIds.LogisticsFleet, PermissionAction.Add)]
        [HttpPost]
        public Task<IActionResult> Create([FromBody] CreateLogisticsVehicleDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var created = await _service.CreateAsync(dto, cancellationToken);
                await _auditLogService.LogCreateAsync("Logistics", "LogisticsVehicle", created.Id.ToString(), $"Created vehicle '{created.RegistrationNumber}'", created, user: User);
                return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
            });

        [Permission(ModuleIds.LogisticsFleet, PermissionAction.Edit)]
        [HttpPut("{id:int}")]
        public Task<IActionResult> Update(int id, [FromBody] UpdateLogisticsVehicleDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var updated = await _service.UpdateAsync(id, dto, cancellationToken);
                if (updated == null) return NotFound(new { message = "Vehicle not found." });
                await _auditLogService.LogUpdateAsync("Logistics", "LogisticsVehicle", id.ToString(), $"Updated vehicle '{updated.RegistrationNumber}'", newValues: updated, user: User);
                return Ok(updated);
            });

        [Permission(ModuleIds.LogisticsFleet, PermissionAction.Delete)]
        [HttpDelete("{id:int}")]
        public Task<IActionResult> Delete(int id, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var deleted = await _service.SoftDeleteAsync(id, cancellationToken);
                if (!deleted) return NotFound(new { message = "Vehicle not found." });
                await _auditLogService.LogDeleteAsync("Logistics", "LogisticsVehicle", id.ToString(), $"Soft-deleted vehicle ID {id}", user: User);
                return NoContent();
            });
    }
}
