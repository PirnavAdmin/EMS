using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ApiController]
    [Route("api/logistics/bookings")]
    public sealed class LogisticsBookingsController : LogisticsControllerBase
    {
        private readonly IBookingService _bookingService;
        private readonly IBulkBookingImportService _bulkImportService;
        private readonly IAuditLogService _auditLogService;

        public LogisticsBookingsController(
            IBookingService bookingService,
            IBulkBookingImportService bulkImportService,
            IAuditLogService auditLogService)
        {
            _bookingService = bookingService;
            _bulkImportService = bulkImportService;
            _auditLogService = auditLogService;
        }

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.View)]
        [HttpGet]
        public Task<IActionResult> GetAll(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? search = null,
            [FromQuery] string? status = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _bookingService.GetAllAsync(page, pageSize, search, status, cancellationToken)));

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.View)]
        [HttpGet("{id:int}")]
        public Task<IActionResult> GetById(int id, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var item = await _bookingService.GetByIdAsync(id, cancellationToken);
                return item == null ? NotFound(new { message = "Booking not found." }) : Ok(item);
            });

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.Add)]
        [HttpPost]
        public Task<IActionResult> Create([FromBody] CreateBookingDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var created = await _bookingService.CreateAsync(dto, cancellationToken);
                await _auditLogService.LogCreateAsync("Logistics", "Booking", created.Id.ToString(), $"Created booking '{created.BookingNumber}'", created, user: User);
                return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
            });

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.Edit)]
        [HttpPut("{id:int}")]
        public Task<IActionResult> Update(int id, [FromBody] UpdateBookingDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var updated = await _bookingService.UpdateAsync(id, dto, cancellationToken);
                if (updated == null) return NotFound(new { message = "Booking not found." });
                await _auditLogService.LogUpdateAsync("Logistics", "Booking", id.ToString(), $"Updated booking '{updated.BookingNumber}'", newValues: updated, user: User);
                return Ok(updated);
            });

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.Delete)]
        [HttpPost("{id:int}/cancel")]
        public Task<IActionResult> Cancel(int id, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var cancelled = await _bookingService.CancelAsync(id, cancellationToken);
                if (!cancelled) return NotFound(new { message = "Booking not found." });
                await _auditLogService.LogActionAsync("Cancel", "Logistics", "Booking", id.ToString(), $"Cancelled booking ID {id}", user: User);
                return NoContent();
            });

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.Add)]
        [HttpPost("bulk-import")]
        [RequestSizeLimit(5 * 1024 * 1024)]
        public Task<IActionResult> BulkImportFile(
            [FromForm] string clientBatchId,
            IFormFile file,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var batch = await _bulkImportService.ImportFileAsync(clientBatchId, file, cancellationToken);
                await _auditLogService.LogActionAsync("BulkImport", "Logistics", "BulkImportBatch", batch.Id.ToString(), $"Processed bulk import batch '{batch.ClientBatchId}' ({batch.Status})", user: User);
                return Ok(batch);
            });

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.Add)]
        [HttpPost("bulk-import/json")]
        public Task<IActionResult> BulkImportJson(
            [FromBody] BulkImportJsonRequestDto request,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var batch = await _bulkImportService.ImportRowsAsync(request, cancellationToken);
                await _auditLogService.LogActionAsync("BulkImport", "Logistics", "BulkImportBatch", batch.Id.ToString(), $"Processed JSON bulk import batch '{batch.ClientBatchId}' ({batch.Status})", user: User);
                return Ok(batch);
            });

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.View)]
        [HttpGet("bulk-import/batches")]
        public Task<IActionResult> GetImportBatches(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _bulkImportService.GetBatchesAsync(page, pageSize, cancellationToken)));

        [Permission(ModuleIds.LogisticsOrders, PermissionAction.View)]
        [HttpGet("bulk-import/batches/{batchId:int}")]
        public Task<IActionResult> GetImportBatchById(int batchId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var batch = await _bulkImportService.GetBatchByIdAsync(batchId, cancellationToken);
                return batch == null ? NotFound(new { message = "Bulk import batch not found." }) : Ok(batch);
            });
    }
}
