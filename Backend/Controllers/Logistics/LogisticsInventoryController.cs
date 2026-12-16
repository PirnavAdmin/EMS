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
    [Route("api/logistics/inventory")]
    public sealed class LogisticsInventoryController : LogisticsControllerBase
    {
        private readonly IInventoryControlService _service;
        private readonly IAuditLogService _auditLogService;

        public LogisticsInventoryController(
            IInventoryControlService service,
            IAuditLogService auditLogService)
        {
            _service = service;
            _auditLogService = auditLogService;
        }

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Add)]
        [HttpPost("adjustments")]
        public Task<IActionResult> CreateAdjustment([FromBody] CreateStockAdjustmentDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                return Ok(await _service.CreateAdjustmentDraftAsync(dto, cancellationToken));
            });

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Approve)]
        [HttpPost("adjustments/{adjustmentId:int}/post")]
        public Task<IActionResult> PostAdjustment(int adjustmentId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var posted = await _service.PostAdjustmentAsync(adjustmentId, cancellationToken);
                await _auditLogService.LogActionAsync("PostStockAdjustment", "Logistics", "StockAdjustment", adjustmentId.ToString(), $"Posted '{posted.AdjustmentNumber}'", user: User);
                return Ok(posted);
            });

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Edit)]
        [HttpPost("adjustments/{adjustmentId:int}/reverse")]
        public Task<IActionResult> ReverseAdjustment(int adjustmentId, [FromBody] ReverseDocumentDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var reversed = await _service.ReverseAdjustmentAsync(adjustmentId, dto, cancellationToken);
                await _auditLogService.LogActionAsync("ReverseStockAdjustment", "Logistics", "StockAdjustment", adjustmentId.ToString(), $"Reversed '{reversed.AdjustmentNumber}'", user: User);
                return Ok(reversed);
            });

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Add)]
        [HttpPost("transfers")]
        public Task<IActionResult> CreateTransfer([FromBody] CreateStockTransferDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                return Ok(await _service.CreateTransferDraftAsync(dto, cancellationToken));
            });

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Dispatch)]
        [HttpPost("transfers/{transferId:int}/dispatch")]
        public Task<IActionResult> DispatchTransfer(int transferId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.DispatchTransferAsync(transferId, cancellationToken)));

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Approve)]
        [HttpPost("transfers/{transferId:int}/receive")]
        public Task<IActionResult> ReceiveTransfer(int transferId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.ReceiveTransferAsync(transferId, cancellationToken)));

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Edit)]
        [HttpPost("transfers/{transferId:int}/cancel")]
        public Task<IActionResult> CancelTransfer(int transferId, [FromBody] ReverseDocumentDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                return Ok(await _service.CancelTransferAsync(transferId, dto, cancellationToken));
            });

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Add)]
        [HttpPost("pick-lists")]
        public Task<IActionResult> CreatePickList([FromBody] CreatePickListDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                return Ok(await _service.CreatePickListDraftAsync(dto, cancellationToken));
            });

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Edit)]
        [HttpPost("pick-lists/{pickListId:int}/complete")]
        public Task<IActionResult> CompletePickList(int pickListId, [FromBody] CompletePickListDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                return Ok(await _service.CompletePickListAsync(pickListId, dto, cancellationToken));
            });

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Add)]
        [HttpPost("packing")]
        public Task<IActionResult> CreatePacking([FromBody] CreatePackingDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                return Ok(await _service.CreatePackingAsync(dto, cancellationToken));
            });

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Dispatch)]
        [HttpPost("outwards")]
        public Task<IActionResult> PostOutward([FromBody] CreateOutwardDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var posted = await _service.PostOutwardAsync(dto, cancellationToken);
                await _auditLogService.LogActionAsync("PostOutward", "Logistics", "OutwardDispatch", posted.Id.ToString(), $"Posted '{posted.OutwardNumber}'", user: User);
                return Ok(posted);
            });

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Edit)]
        [HttpPost("outwards/{outwardId:int}/reverse")]
        public Task<IActionResult> ReverseOutward(int outwardId, [FromBody] ReverseDocumentDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var reversed = await _service.ReverseOutwardAsync(outwardId, dto, cancellationToken);
                await _auditLogService.LogActionAsync("ReverseOutward", "Logistics", "OutwardDispatch", outwardId.ToString(), $"Reversed '{reversed.OutwardNumber}'", user: User);
                return Ok(reversed);
            });

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Add)]
        [HttpPost("audits")]
        public Task<IActionResult> CreateStockAudit([FromBody] CreateStockAuditDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                return Ok(await _service.CreateStockAuditDraftAsync(dto, cancellationToken));
            });

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Approve)]
        [HttpPost("audits/{auditId:int}/post")]
        public Task<IActionResult> PostStockAudit(int auditId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var posted = await _service.PostStockAuditAsync(auditId, cancellationToken);
                await _auditLogService.LogActionAsync("PostStockAudit", "Logistics", "StockAudit", auditId.ToString(), $"Posted '{posted.AuditNumber}'", user: User);
                return Ok(posted);
            });
    }
}
