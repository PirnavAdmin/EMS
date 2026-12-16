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
    [Route("api/logistics/customers")]
    public sealed class LogisticsCustomersController : LogisticsControllerBase
    {
        private readonly ILogisticsCustomerService _service;
        private readonly IAuditLogService _auditLogService;

        public LogisticsCustomersController(
            ILogisticsCustomerService service,
            IAuditLogService auditLogService)
        {
            _service = service;
            _auditLogService = auditLogService;
        }

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.View)]
        [HttpGet]
        public Task<IActionResult> GetAll(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? search = null,
            [FromQuery] bool? isActive = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetAllAsync(page, pageSize, search, isActive, cancellationToken)));

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.View)]
        [HttpGet("{id:int}")]
        public Task<IActionResult> GetById(int id, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var item = await _service.GetByIdAsync(id, cancellationToken);
                return item == null ? NotFound(new { message = "Customer not found." }) : Ok(item);
            });

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.Add)]
        [HttpPost]
        public Task<IActionResult> Create([FromBody] CreateLogisticsCustomerDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var created = await _service.CreateAsync(dto, cancellationToken);
                await _auditLogService.LogCreateAsync("Logistics", "LogisticsCustomer", created.Id.ToString(), $"Created customer '{created.CustomerCode}'", created, user: User);
                return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
            });

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.Edit)]
        [HttpPut("{id:int}")]
        public Task<IActionResult> Update(int id, [FromBody] UpdateLogisticsCustomerDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var updated = await _service.UpdateAsync(id, dto, cancellationToken);
                if (updated == null) return NotFound(new { message = "Customer not found." });
                await _auditLogService.LogUpdateAsync("Logistics", "LogisticsCustomer", id.ToString(), $"Updated customer '{updated.CustomerCode}'", newValues: updated, user: User);
                return Ok(updated);
            });

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.Delete)]
        [HttpDelete("{id:int}")]
        public Task<IActionResult> Delete(int id, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var deleted = await _service.SoftDeleteAsync(id, cancellationToken);
                if (!deleted) return NotFound(new { message = "Customer not found." });
                await _auditLogService.LogDeleteAsync("Logistics", "LogisticsCustomer", id.ToString(), $"Soft-deleted customer ID {id}", user: User);
                return NoContent();
            });
    }
}
