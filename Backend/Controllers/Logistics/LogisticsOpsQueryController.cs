using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ApiController]
    [Route("api/logistics/query")]
    public sealed class LogisticsOpsQueryController : LogisticsControllerBase
    {
        private readonly IOpsQueryService _service;

        public LogisticsOpsQueryController(IOpsQueryService service)
        {
            _service = service;
        }

        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [HttpGet("shipments")]
        public Task<IActionResult> GetShipments(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? status = null,
            [FromQuery] string? search = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetShipmentSummariesAsync(page, pageSize, status, search, cancellationToken)));

        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [HttpGet("warehouses")]
        public Task<IActionResult> GetWarehouses(CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetWarehouseSummariesAsync(cancellationToken)));

        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [HttpGet("stock-balances")]
        public Task<IActionResult> GetStockBalances(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] int? warehouseId = null,
            [FromQuery] int? itemId = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetStockBalancesAsync(page, pageSize, warehouseId, itemId, cancellationToken)));

        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [HttpGet("stock-ledger")]
        public Task<IActionResult> GetStockLedger(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] int? warehouseId = null,
            [FromQuery] int? itemId = null,
            [FromQuery] string? movementType = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetStockLedgerAsync(page, pageSize, warehouseId, itemId, movementType, cancellationToken)));
    }
}
