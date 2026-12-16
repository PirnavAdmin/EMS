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
    [Route("api/logistics/driver-mobile")]
    public sealed class LogisticsDriverMobileController : LogisticsControllerBase
    {
        private readonly IDriverMobileService _service;
        private readonly ILiveTrackingService _trackingService;
        private readonly IPodAndSyncService _podAndSyncService;
        private readonly IAuditLogService _auditLogService;

        public LogisticsDriverMobileController(
            IDriverMobileService service,
            ILiveTrackingService trackingService,
            IPodAndSyncService podAndSyncService,
            IAuditLogService auditLogService)
        {
            _service = service;
            _trackingService = trackingService;
            _podAndSyncService = podAndSyncService;
            _auditLogService = auditLogService;
        }

        [Permission(ModuleIds.LogisticsDrivers, PermissionAction.View)]
        [HttpGet("trips")]
        public Task<IActionResult> GetMyTrips(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? status = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetMyTripsAsync(page, pageSize, status, cancellationToken)));

        [Permission(ModuleIds.LogisticsDrivers, PermissionAction.View)]
        [HttpGet("trips/{tripId:int}")]
        public Task<IActionResult> GetMyTripById(int tripId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var trip = await _service.GetMyTripByIdAsync(tripId, cancellationToken);
                return trip == null ? NotFound(new { message = "Trip not found." }) : Ok(trip);
            });

        [Permission(ModuleIds.LogisticsDrivers, PermissionAction.View)]
        [HttpPost("trips/{tripId:int}/pre-trip-inspection")]
        public Task<IActionResult> SubmitPreTripInspection(
            int tripId,
            [FromBody] SubmitPreTripInspectionDto dto,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var inspection = await _service.SubmitPreTripInspectionAsync(tripId, dto, cancellationToken);
                await _auditLogService.LogActionAsync("PreTripInspection", "Logistics", "Trip", tripId.ToString(), $"Submitted pre-trip inspection ({inspection.Outcome})", user: User);
                return Ok(inspection);
            });

        [Permission(ModuleIds.LogisticsDrivers, PermissionAction.View)]
        [HttpPost("trips/{tripId:int}/start")]
        public Task<IActionResult> StartTrip(int tripId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var trip = await _service.StartTripAsync(tripId, cancellationToken);
                await _auditLogService.LogActionAsync("StartTrip", "Logistics", "Trip", tripId.ToString(), $"Driver started trip '{trip.TripNumber}'", user: User);
                return Ok(trip);
            });

        [Permission(ModuleIds.LogisticsDrivers, PermissionAction.View)]
        [HttpPost("trips/{tripId:int}/stops/{stopId:int}/arrive")]
        public Task<IActionResult> MarkStopArrived(
            int tripId,
            int stopId,
            [FromBody] StopArrivalDto? dto = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var stop = await _service.MarkStopArrivedAsync(tripId, stopId, dto, cancellationToken);
                await _auditLogService.LogActionAsync("StopArrived", "Logistics", "TripStop", stopId.ToString(), $"Driver arrived at stop {stopId} for trip {tripId}", user: User);
                return Ok(stop);
            });

        [Permission(ModuleIds.LogisticsDrivers, PermissionAction.View)]
        [HttpPost("trips/{tripId:int}/stops/{stopId:int}/confirm-pickup")]
        public Task<IActionResult> ConfirmStopPickup(
            int tripId,
            int stopId,
            [FromBody] ConfirmStopPickupDto? dto = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var stop = await _service.ConfirmStopPickupAsync(tripId, stopId, dto, cancellationToken);
                await _auditLogService.LogActionAsync("ConfirmPickup", "Logistics", "TripStop", stopId.ToString(), $"Driver confirmed pickup at stop {stopId} for trip {tripId}", user: User);
                return Ok(stop);
            });

        [Permission(ModuleIds.LogisticsDrivers, PermissionAction.View)]
        [HttpPost("trips/{tripId:int}/gps")]
        public Task<IActionResult> IngestGpsPoint(
            int tripId,
            [FromBody] GpsPointInputDto dto,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var point = await _trackingService.IngestDriverGpsPointAsync(tripId, dto, cancellationToken);
                return Ok(point);
            });

        [Permission(ModuleIds.LogisticsDrivers, PermissionAction.View)]
        [HttpPost("trips/{tripId:int}/gps/batch")]
        public Task<IActionResult> IngestGpsBatch(
            int tripId,
            [FromBody] BatchGpsIngestionDto dto,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var result = await _trackingService.IngestDriverGpsBatchAsync(tripId, dto, cancellationToken);
                return Ok(result);
            });

        [Permission(ModuleIds.LogisticsDrivers, PermissionAction.View)]
        [HttpPost("trips/{tripId:int}/pod/otp/issue")]
        public Task<IActionResult> IssuePodOtp(
            int tripId,
            [FromBody] IssuePodOtpDto dto,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var issued = await _podAndSyncService.IssuePodOtpAsync(tripId, dto, cancellationToken);
                return Ok(issued);
            });

        [Permission(ModuleIds.LogisticsDrivers, PermissionAction.View)]
        [HttpPost("trips/{tripId:int}/pod/otp/verify")]
        public Task<IActionResult> VerifyPodOtp(
            int tripId,
            [FromBody] VerifyPodOtpDto dto,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var verified = await _podAndSyncService.VerifyPodOtpAsync(tripId, dto, cancellationToken);
                return Ok(verified);
            });

        [Permission(ModuleIds.LogisticsDrivers, PermissionAction.View)]
        [HttpPost("trips/{tripId:int}/pod")]
        public Task<IActionResult> SubmitPod(
            int tripId,
            [FromBody] SubmitPodDto dto,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var pod = await _podAndSyncService.SubmitDriverPodAsync(tripId, dto, cancellationToken);
                await _auditLogService.LogActionAsync("SubmitPod", "Logistics", "ProofOfDelivery", pod.Id.ToString(), $"Submitted POD ({pod.DeliveryOutcome}) for consignment {pod.ConsignmentId}", user: User);
                return Ok(pod);
            });

        [Permission(ModuleIds.LogisticsDrivers, PermissionAction.View)]
        [HttpPost("offline-sync")]
        public Task<IActionResult> SyncOfflineBatch(
            [FromBody] OfflineSyncBatchDto dto,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var result = await _podAndSyncService.SyncDriverOfflineBatchAsync(dto, cancellationToken);
                return Ok(result);
            });
    }
}
