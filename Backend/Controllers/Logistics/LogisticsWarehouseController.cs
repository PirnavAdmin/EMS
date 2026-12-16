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
    [Route("api/logistics/warehouses")]
    public sealed class LogisticsWarehouseController : LogisticsControllerBase
    {
        private readonly IWarehouseInboundService _service;
        private readonly IAuditLogService _auditLogService;

        public LogisticsWarehouseController(
            IWarehouseInboundService service,
            IAuditLogService auditLogService)
        {
            _service = service;
            _auditLogService = auditLogService;
        }

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.View)]
        [HttpGet]
        public Task<IActionResult> GetWarehouses(CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetWarehousesAsync(cancellationToken)));

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.Add)]
        [HttpPost]
        public Task<IActionResult> CreateWarehouse([FromBody] CreateWarehouseDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var created = await _service.CreateWarehouseAsync(dto, cancellationToken);
                await _auditLogService.LogCreateAsync("Logistics", "Warehouse", created.Id.ToString(), $"Created warehouse '{created.WarehouseCode}'", created, user: User);
                return Ok(created);
            });

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.Edit)]
        [HttpPost("{warehouseId:int}/status")]
        public Task<IActionResult> SetWarehouseActive(int warehouseId, [FromQuery] bool isActive, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.SetWarehouseActiveAsync(warehouseId, isActive, cancellationToken)));

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.Add)]
        [HttpPost("{warehouseId:int}/zones")]
        public Task<IActionResult> CreateZone(int warehouseId, [FromBody] CreateWarehouseZoneDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                return Ok(await _service.CreateZoneAsync(warehouseId, dto, cancellationToken));
            });

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.Add)]
        [HttpPost("zones/{zoneId:int}/racks")]
        public Task<IActionResult> CreateRack(int zoneId, [FromBody] CreateWarehouseRackDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                return Ok(await _service.CreateRackAsync(zoneId, dto, cancellationToken));
            });

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.Add)]
        [HttpPost("racks/{rackId:int}/bins")]
        public Task<IActionResult> CreateBin(int rackId, [FromBody] CreateWarehouseBinDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                return Ok(await _service.CreateBinAsync(rackId, dto, cancellationToken));
            });

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.View)]
        [HttpGet("items")]
        public Task<IActionResult> GetItems(CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetItemsAsync(cancellationToken)));

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.Add)]
        [HttpPost("items")]
        public Task<IActionResult> CreateItem([FromBody] CreateLogisticsItemDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                return Ok(await _service.CreateItemAsync(dto, cancellationToken));
            });

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.View)]
        [HttpGet("grns")]
        public Task<IActionResult> GetGrns(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? status = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetGrnsAsync(page, pageSize, status, cancellationToken)));

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.View)]
        [HttpGet("grns/{grnId:int}")]
        public Task<IActionResult> GetGrnById(int grnId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var grn = await _service.GetGrnByIdAsync(grnId, cancellationToken);
                return grn == null ? NotFound(new { message = "GRN not found." }) : Ok(grn);
            });

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.Add)]
        [HttpPost("grns")]
        public Task<IActionResult> CreateGrnDraft([FromBody] CreateGrnDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var created = await _service.CreateGrnDraftAsync(dto, cancellationToken);
                await _auditLogService.LogCreateAsync("Logistics", "GRN", created.Id.ToString(), $"Created GRN '{created.GrnNumber}'", created, user: User);
                return Ok(created);
            });

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.Edit)]
        [HttpPut("grns/{grnId:int}")]
        public Task<IActionResult> UpdateGrnDraft(int grnId, [FromBody] UpdateGrnDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                return Ok(await _service.UpdateGrnDraftAsync(grnId, dto, cancellationToken));
            });

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.Approve)]
        [HttpPost("grns/{grnId:int}/post")]
        public Task<IActionResult> PostGrn(int grnId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var posted = await _service.PostGrnAsync(grnId, cancellationToken);
                await _auditLogService.LogActionAsync("PostGrn", "Logistics", "GRN", grnId.ToString(), $"Posted GRN '{posted.GrnNumber}'", user: User);
                return Ok(posted);
            });

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.Edit)]
        [HttpPost("grns/{grnId:int}/reverse")]
        public Task<IActionResult> ReverseGrn(int grnId, [FromBody] ReverseDocumentDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var reversed = await _service.ReverseGrnAsync(grnId, dto, cancellationToken);
                await _auditLogService.LogActionAsync("ReverseGrn", "Logistics", "GRN", grnId.ToString(), $"Reversed GRN '{reversed.GrnNumber}'", user: User);
                return Ok(reversed);
            });
    }
}
