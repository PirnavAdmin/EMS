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
    [Route("api/logistics/rate-cards")]
    public sealed class LogisticsRateCardsController : LogisticsControllerBase
    {
        private readonly ILogisticsRateCardService _service;
        private readonly IAuditLogService _auditLogService;

        public LogisticsRateCardsController(
            ILogisticsRateCardService service,
            IAuditLogService auditLogService)
        {
            _service = service;
            _auditLogService = auditLogService;
        }

        [Permission(ModuleIds.LogisticsBilling, PermissionAction.View)]
        [HttpGet]
        public Task<IActionResult> GetAll(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? search = null,
            [FromQuery] bool? isActive = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetAllAsync(page, pageSize, search, isActive, cancellationToken)));

        [Permission(ModuleIds.LogisticsBilling, PermissionAction.View)]
        [HttpGet("{id:int}")]
        public Task<IActionResult> GetById(int id, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var item = await _service.GetByIdAsync(id, cancellationToken);
                return item == null ? NotFound(new { message = "Rate card not found." }) : Ok(item);
            });

        [Permission(ModuleIds.LogisticsBilling, PermissionAction.Add)]
        [HttpPost]
        public Task<IActionResult> Create([FromBody] CreateLogisticsRateCardDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var created = await _service.CreateAsync(dto, cancellationToken);
                await _auditLogService.LogCreateAsync("Logistics", "LogisticsRateCard", created.Id.ToString(), $"Created rate card '{created.RateCardCode}'", created, user: User);
                return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
            });

        [Permission(ModuleIds.LogisticsBilling, PermissionAction.Edit)]
        [HttpPut("{id:int}")]
        public Task<IActionResult> Update(int id, [FromBody] UpdateLogisticsRateCardDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var updated = await _service.UpdateAsync(id, dto, cancellationToken);
                if (updated == null) return NotFound(new { message = "Rate card not found." });
                await _auditLogService.LogUpdateAsync("Logistics", "LogisticsRateCard", id.ToString(), $"Updated rate card '{updated.RateCardCode}'", newValues: updated, user: User);
                return Ok(updated);
            });

        [Permission(ModuleIds.LogisticsBilling, PermissionAction.Delete)]
        [HttpDelete("{id:int}")]
        public Task<IActionResult> Delete(int id, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var deleted = await _service.SoftDeleteAsync(id, cancellationToken);
                if (!deleted) return NotFound(new { message = "Rate card not found." });
                await _auditLogService.LogDeleteAsync("Logistics", "LogisticsRateCard", id.ToString(), $"Soft-deleted rate card ID {id}", user: User);
                return NoContent();
            });

        [Permission(ModuleIds.LogisticsBilling, PermissionAction.View)]
        [HttpPost("calculate-quote")]
        public Task<IActionResult> CalculateQuote([FromBody] CalculateRateQuoteRequestDto request, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var quote = await _service.CalculateQuoteAsync(request, cancellationToken);
                return Ok(quote);
            });
    }
}
