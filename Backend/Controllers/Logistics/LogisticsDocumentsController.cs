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
    [Route("api/logistics/documents")]
    public sealed class LogisticsDocumentsController : LogisticsControllerBase
    {
        private readonly ILogisticsDocumentService _service;

        public LogisticsDocumentsController(ILogisticsDocumentService service)
        {
            _service = service;
        }

        [Permission(ModuleIds.LogisticsShipments, PermissionAction.Download)]
        [HttpGet("lr/{consignmentId:int}")]
        public Task<IActionResult> DownloadLr(int consignmentId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var doc = await _service.GenerateLrPdfAsync(consignmentId, cancellationToken);
                return File(doc.Content, "application/pdf", doc.FileName);
            });

        [Permission(ModuleIds.LogisticsDispatch, PermissionAction.Download)]
        [HttpGet("trip-sheet/{tripId:int}")]
        public Task<IActionResult> DownloadTripSheet(int tripId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var doc = await _service.GenerateTripSheetPdfAsync(tripId, cancellationToken);
                return File(doc.Content, "application/pdf", doc.FileName);
            });

        [Permission(ModuleIds.LogisticsWarehouse, PermissionAction.Download)]
        [HttpGet("grn/{grnId:int}")]
        public Task<IActionResult> DownloadGrn(int grnId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var doc = await _service.GenerateGrnPdfAsync(grnId, cancellationToken);
                return File(doc.Content, "application/pdf", doc.FileName);
            });

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Download)]
        [HttpGet("packing-label/{packingId:int}")]
        public Task<IActionResult> DownloadPackingLabel(int packingId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var doc = await _service.GeneratePackingLabelPdfAsync(packingId, cancellationToken);
                return File(doc.Content, "application/pdf", doc.FileName);
            });

        [Permission(ModuleIds.LogisticsInventory, PermissionAction.Download)]
        [HttpGet("gate-pass/{outwardId:int}")]
        public Task<IActionResult> DownloadGatePass(int outwardId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var doc = await _service.GenerateGatePassPdfAsync(outwardId, cancellationToken);
                return File(doc.Content, "application/pdf", doc.FileName);
            });
    }
}
