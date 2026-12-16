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
    [Route("api/logistics/pod")]
    public sealed class LogisticsPodController : LogisticsControllerBase
    {
        private readonly IPodAndSyncService _service;
        private readonly IAuditLogService _auditLogService;

        public LogisticsPodController(
            IPodAndSyncService service,
            IAuditLogService auditLogService)
        {
            _service = service;
            _auditLogService = auditLogService;
        }

        [Permission(ModuleIds.LogisticsDeliveryProof, PermissionAction.View)]
        [HttpGet("{podId:int}")]
        public Task<IActionResult> GetById(int podId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var pod = await _service.GetPodByIdAsync(podId, cancellationToken);
                return pod == null ? NotFound(new { message = "Proof of Delivery not found." }) : Ok(pod);
            });

        [Permission(ModuleIds.LogisticsDeliveryProof, PermissionAction.Add)]
        [HttpPost("{podId:int}/media")]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public Task<IActionResult> UploadMedia(
            int podId,
            [FromQuery] string mediaType,
            IFormFile file,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var uploaded = await _service.UploadPodMediaAsync(podId, mediaType, file, cancellationToken);
                await _auditLogService.LogActionAsync("UploadPodMedia", "Logistics", "ProofOfDelivery", podId.ToString(), $"Uploaded {uploaded.MediaType} media #{uploaded.Id}", user: User);
                return Ok(uploaded);
            });

        [Permission(ModuleIds.LogisticsDeliveryProof, PermissionAction.View)]
        [HttpGet("{podId:int}/media/{mediaId:int}")]
        public Task<IActionResult> DownloadMedia(int podId, int mediaId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var result = await _service.DownloadPodMediaAsync(podId, mediaId, cancellationToken);
                if (result == null) return NotFound(new { message = "POD media not found." });
                return File(result.Value.Content, result.Value.Media.ContentType, result.Value.Media.OriginalFileName);
            });

        [Permission(ModuleIds.LogisticsDeliveryProof, PermissionAction.View)]
        [HttpGet("exceptions")]
        public Task<IActionResult> GetExceptions(
            [FromQuery] int? tripId = null,
            [FromQuery] int? consignmentId = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetDeliveryExceptionsAsync(tripId, consignmentId, cancellationToken)));

        [Permission(ModuleIds.LogisticsDeliveryProof, PermissionAction.Add)]
        [HttpPost("exceptions")]
        public Task<IActionResult> CreateException([FromBody] CreateDeliveryExceptionDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var created = await _service.CreateDeliveryExceptionAsync(dto, User, cancellationToken);
                await _auditLogService.LogCreateAsync("Logistics", "DeliveryException", created.Id.ToString(), $"Recorded exception '{created.ExceptionType}'", created, user: User);
                return Ok(created);
            });

        [Permission(ModuleIds.LogisticsDeliveryProof, PermissionAction.Edit)]
        [HttpPost("exceptions/{exceptionId:int}/retry-ticket")]
        public Task<IActionResult> RetryExceptionTicket(int exceptionId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var updated = await _service.RetryExceptionTicketAsync(exceptionId, User, cancellationToken);
                await _auditLogService.LogActionAsync("RetryExceptionTicket", "Logistics", "DeliveryException", exceptionId.ToString(), $"Ticket integration status: {updated.TicketIntegrationStatus}", user: User);
                return Ok(updated);
            });
    }
}
