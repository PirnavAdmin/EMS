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
    [Route("api/logistics/trips")]
    public sealed class LogisticsTripsController : LogisticsControllerBase
    {
        private readonly ITripService _service;
        private readonly IAuditLogService _auditLogService;

        public LogisticsTripsController(
            ITripService service,
            IAuditLogService auditLogService)
        {
            _service = service;
            _auditLogService = auditLogService;
        }

        [Permission(ModuleIds.LogisticsDispatch, PermissionAction.View)]
        [HttpGet]
        public Task<IActionResult> GetAll(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? search = null,
            [FromQuery] string? status = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () => Ok(await _service.GetAllAsync(page, pageSize, search, status, cancellationToken)));

        [Permission(ModuleIds.LogisticsDispatch, PermissionAction.View)]
        [HttpGet("{id:int}")]
        public Task<IActionResult> GetById(int id, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var item = await _service.GetByIdAsync(id, cancellationToken);
                return item == null ? NotFound(new { message = "Trip not found." }) : Ok(item);
            });

        [Permission(ModuleIds.LogisticsDispatch, PermissionAction.Add)]
        [HttpPost]
        public Task<IActionResult> Create([FromBody] CreateTripDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var created = await _service.CreateAsync(dto, cancellationToken);
                await _auditLogService.LogCreateAsync("Logistics", "Trip", created.Id.ToString(), $"Created trip '{created.TripNumber}'", created, user: User);
                return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
            });

        [Permission(ModuleIds.LogisticsDispatch, PermissionAction.Assign)]
        [HttpPost("{id:int}/assign")]
        public Task<IActionResult> AssignResources(int id, [FromBody] AssignTripResourcesDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var updated = await _service.AssignResourcesAsync(id, dto, cancellationToken);
                await _auditLogService.LogActionAsync("AssignTripResources", "Logistics", "Trip", id.ToString(), $"Assigned vehicle {dto.VehicleId} and driver {dto.DriverProfileId} to trip '{updated.TripNumber}'", user: User);
                return Ok(updated);
            });

        [Permission(ModuleIds.LogisticsDispatch, PermissionAction.Assign)]
        [HttpPost("{id:int}/consignments")]
        public Task<IActionResult> AssignConsignments(int id, [FromBody] AssignTripConsignmentsDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var updated = await _service.AssignConsignmentsAsync(id, dto, cancellationToken);
                await _auditLogService.LogActionAsync("AssignTripConsignments", "Logistics", "Trip", id.ToString(), $"Assigned {dto.ConsignmentIds.Count} consignment(s) to trip '{updated.TripNumber}'", user: User);
                return Ok(updated);
            });

        [Permission(ModuleIds.LogisticsDispatch, PermissionAction.Delete)]
        [HttpPost("{id:int}/cancel")]
        public Task<IActionResult> Cancel(int id, [FromBody] CancelTripDto dto, CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                if (!ModelState.IsValid) return BadRequest(ModelState);
                var updated = await _service.CancelAsync(id, dto, cancellationToken);
                await _auditLogService.LogActionAsync("CancelTrip", "Logistics", "Trip", id.ToString(), $"Cancelled trip '{updated.TripNumber}': {dto.Reason}", user: User);
                return Ok(updated);
            });
    }
}
