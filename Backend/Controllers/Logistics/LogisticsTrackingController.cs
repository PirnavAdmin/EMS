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
    [Route("api/logistics/tracking")]
    public sealed class LogisticsTrackingController : LogisticsControllerBase
    {
        private readonly ILiveTrackingService _service;
        private readonly IAuditLogService _auditLogService;

        public LogisticsTrackingController(
            ILiveTrackingService service,
            IAuditLogService auditLogService)
        {
            _service = service;
            _auditLogService = auditLogService;
        }

        [Permission(ModuleIds.LogisticsTracking, PermissionAction.View)]
        [HttpGet("trips/{tripId:int}")]
        public Task<IActionResult> GetTripLiveTracking(
            int tripId,
            [FromQuery] int staleThresholdMinutes = 15,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var state = await _service.GetTripLiveTrackingAsync(tripId, staleThresholdMinutes, cancellationToken);
                return state == null ? NotFound(new { message = "Trip not found." }) : Ok(state);
            });

        [Permission(ModuleIds.LogisticsTracking, PermissionAction.View)]
        [HttpGet("trips/{tripId:int}/trail")]
        public Task<IActionResult> GetTripTrail(
            int tripId,
            [FromQuery] int limit = 200,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetTripGpsTrailAsync(tripId, limit, cancellationToken)));

        [Permission(ModuleIds.LogisticsTracking, PermissionAction.View)]
        [HttpGet("trips/{tripId:int}/geofence-events")]
        public Task<IActionResult> GetTripGeofenceEvents(int tripId, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetTripGeofenceEventsAsync(tripId, cancellationToken)));

        [Permission(ModuleIds.LogisticsTracking, PermissionAction.View)]
        [HttpGet("geofences")]
        public Task<IActionResult> GetGeofences(CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetGeofencesAsync(cancellationToken)));

        [Permission(ModuleIds.LogisticsTracking, PermissionAction.Add)]
        [HttpPost("geofences")]
        public Task<IActionResult> CreateGeofence([FromBody] CreateGeofenceDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var created = await _service.CreateGeofenceAsync(dto, cancellationToken);
                await _auditLogService.LogCreateAsync("Logistics", "Geofence", created.Id.ToString(), $"Created geofence '{created.Name}'", created, user: User);
                return Ok(created);
            });
    }
}
