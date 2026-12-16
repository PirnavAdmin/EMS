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
    [Route("api/logistics/consignments")]
    public sealed class LogisticsConsignmentsController : LogisticsControllerBase
    {
        private readonly IConsignmentService _service;
        private readonly IAuditLogService _auditLogService;

        public LogisticsConsignmentsController(
            IConsignmentService service,
            IAuditLogService auditLogService)
        {
            _service = service;
            _auditLogService = auditLogService;
        }

        [Permission(ModuleIds.LogisticsShipments, PermissionAction.View)]
        [HttpGet]
        public Task<IActionResult> GetAll(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? search = null,
            [FromQuery] string? status = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetAllAsync(page, pageSize, search, status, cancellationToken)));

        [Permission(ModuleIds.LogisticsShipments, PermissionAction.View)]
        [HttpGet("{id:int}")]
        public Task<IActionResult> GetById(int id, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var item = await _service.GetByIdAsync(id, cancellationToken);
                return item == null ? NotFound(new { message = "Consignment not found." }) : Ok(item);
            });

        [Permission(ModuleIds.LogisticsShipments, PermissionAction.Add)]
        [HttpPost]
        public Task<IActionResult> CreateFromBooking([FromBody] CreateConsignmentDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var created = await _service.CreateFromBookingAsync(dto, cancellationToken);
                await _auditLogService.LogCreateAsync("Logistics", "Consignment", created.Id.ToString(), $"Created consignment LR '{created.LrNumber}' from booking {created.BookingId}", created, user: User);
                return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
            });

        [Permission(ModuleIds.LogisticsShipments, PermissionAction.Download)]
        [HttpGet("{id:int}/lr-pdf")]
        public Task<IActionResult> DownloadLrPdf(int id, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var result = await _service.GenerateLrPdfAsync(id, cancellationToken);
                await _auditLogService.LogActionAsync("DownloadLrPdf", "Logistics", "Consignment", id.ToString(), $"Generated LR PDF '{result.LrNumber}'", user: User);
                return File(result.Content, "application/pdf", result.FileName);
            });
    }
}
