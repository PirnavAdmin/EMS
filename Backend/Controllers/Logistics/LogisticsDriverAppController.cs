using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ApiController]
    [Route("api/logistics/driver-app")]
    public sealed class LogisticsDriverAppController : LogisticsControllerBase
    {
        private readonly LogisticsOpsDbContext _logisticsDb;
        private readonly AppDbContext _appDb;
        private readonly ILogisticsConnectionResolver _connectionResolver;
        private readonly ILogisticsFeatureFlagService _featureFlagService;

        public LogisticsDriverAppController(
            LogisticsOpsDbContext logisticsDb,
            AppDbContext appDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService)
        {
            _logisticsDb = logisticsDb;
            _appDb = appDb;
            _connectionResolver = connectionResolver;
            _featureFlagService = featureFlagService;
        }

        [Permission(ModuleIds.DriverMobileApp, PermissionAction.View)]
        [HttpGet("activity")]
        public Task<IActionResult> GetActivity(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? status = null,
            [FromQuery] string? search = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var tenant = await EnsureTenantAsync(cancellationToken);
                var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

                var trips = await _logisticsDb.Trips
                    .AsNoTracking()
                    .Include(t => t.Route)
                    .Include(t => t.Vehicle)
                    .Include(t => t.DriverProfile)
                    .Include(t => t.PreTripInspections)
                    .Where(t => t.OrganizationId == tenant.OrganizationId && !t.IsDeleted)
                    .OrderByDescending(t => t.CreatedAtUtc)
                    .ToListAsync(cancellationToken);

                var driverProfiles = await _logisticsDb.DriverProfiles
                    .AsNoTracking()
                    .Where(d => d.OrganizationId == tenant.OrganizationId && !d.IsDeleted && d.IsActive)
                    .OrderBy(d => d.DriverCode)
                    .ToListAsync(cancellationToken);

                var employeeIds = driverProfiles
                    .Select(d => d.HrmsEmployeeId)
                    .Concat(trips.Select(t => t.DriverProfile?.HrmsEmployeeId))
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Select(id => id!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var employeeNames = employeeIds.Count == 0
                    ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    : await _appDb.Employees
                        .AsNoTracking()
                        .Where(e => employeeIds.Contains(e.Employee_Id))
                        .ToDictionaryAsync(e => e.Employee_Id, e => e.Name, StringComparer.OrdinalIgnoreCase, cancellationToken);

                var rows = trips.Select(t =>
                {
                    var empId = t.DriverProfile?.HrmsEmployeeId;
                    var driverName = !string.IsNullOrWhiteSpace(empId) && employeeNames.TryGetValue(empId, out var name)
                        ? name
                        : t.DriverProfile?.DriverCode ?? "Unassigned";
                    var latestInspection = t.PreTripInspections
                        .OrderByDescending(i => i.InspectedAtUtc)
                        .FirstOrDefault();

                    return new
                    {
                        id = t.Id,
                        activityId = t.Id,
                        tripId = t.Id,
                        tripNumber = t.TripNumber,
                        driverId = t.DriverProfileId,
                        driverProfileId = t.DriverProfileId,
                        driverName,
                        vehiclePlate = t.Vehicle?.RegistrationNumber ?? "—",
                        routeName = t.Route?.RouteName ?? (t.RouteId.HasValue ? $"Route #{t.RouteId}" : "—"),
                        status = MapActivityStatus(t.Status),
                        checkInTime = (t.ActualStartUtc ?? t.PlannedStartUtc ?? t.CreatedAtUtc).ToString("HH:mm"),
                        inspectionResult = latestInspection?.Outcome?.ToUpperInvariant() ?? "PENDING"
                    };
                });

                if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "ALL", StringComparison.OrdinalIgnoreCase))
                {
                    var statusFilter = status.Trim().ToUpperInvariant();
                    rows = rows.Where(r => r.status == statusFilter);
                }

                if (!string.IsNullOrWhiteSpace(search))
                {
                    var q = search.Trim().ToLowerInvariant();
                    rows = rows.Where(r =>
                        r.driverName.ToLowerInvariant().Contains(q) ||
                        r.tripNumber.ToLowerInvariant().Contains(q) ||
                        r.vehiclePlate.ToLowerInvariant().Contains(q) ||
                        r.routeName.ToLowerInvariant().Contains(q));
                }

                var filteredList = rows.ToList();
                var totalCount = filteredList.Count;
                var pagedItems = filteredList
                    .Skip((normalizedPage - 1) * normalizedSize)
                    .Take(normalizedSize)
                    .ToList();

                var drivers = driverProfiles.Select(d => new
                {
                    id = d.Id,
                    name = !string.IsNullOrWhiteSpace(d.HrmsEmployeeId) && employeeNames.TryGetValue(d.HrmsEmployeeId, out var name)
                        ? name
                        : d.DriverCode,
                    driverCode = d.DriverCode,
                    vehiclePlate = "—"
                }).ToList();

                return Ok(new
                {
                    items = pagedItems,
                    totalCount,
                    page = normalizedPage,
                    pageSize = normalizedSize,
                    drivers
                });
            });

        [Permission(ModuleIds.DriverMobileApp, PermissionAction.Assign)]
        [HttpPatch("activity/{tripId:int}/assign")]
        public Task<IActionResult> AssignDriver(
            int tripId,
            [FromBody] AssignDriverActivityDto dto,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var tenant = await EnsureTenantAsync(cancellationToken);

                var trip = await _logisticsDb.Trips
                    .FirstOrDefaultAsync(t => t.OrganizationId == tenant.OrganizationId && t.Id == tripId && !t.IsDeleted, cancellationToken);
                if (trip == null)
                    return NotFound(new { message = "Trip not found." });

                var driverExists = await _logisticsDb.DriverProfiles
                    .AsNoTracking()
                    .AnyAsync(d => d.OrganizationId == tenant.OrganizationId && d.Id == dto.DriverId && !d.IsDeleted, cancellationToken);
                if (!driverExists)
                    return BadRequest(new { message = "Driver profile not found." });

                trip.DriverProfileId = dto.DriverId;
                trip.UpdatedAtUtc = DateTime.UtcNow;
                await _logisticsDb.SaveChangesAsync(cancellationToken);

                return Ok(new { id = trip.Id, tripId = trip.Id, driverId = trip.DriverProfileId });
            });

        [Permission(ModuleIds.DriverMobileApp, PermissionAction.View)]
        [HttpGet("pod")]
        public Task<IActionResult> GetPods(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var tenant = await EnsureTenantAsync(cancellationToken);
                var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

                var query = _logisticsDb.ProofsOfDelivery
                    .AsNoTracking()
                    .Include(p => p.Trip)
                    .Include(p => p.TripStop).ThenInclude(s => s!.Location)
                    .Include(p => p.Items)
                    .Include(p => p.Media)
                    .Where(p => p.OrganizationId == tenant.OrganizationId && !p.IsDeleted);

                var totalCount = await query.CountAsync(cancellationToken);
                var items = await query
                    .OrderByDescending(p => p.DeliveredAtUtc)
                    .Skip((normalizedPage - 1) * normalizedSize)
                    .Take(normalizedSize)
                    .ToListAsync(cancellationToken);

                return Ok(new
                {
                    items,
                    totalCount,
                    page = normalizedPage,
                    pageSize = normalizedSize
                });
            });

        [Permission(ModuleIds.DriverMobileApp, PermissionAction.View)]
        [HttpGet("offline-queue")]
        public Task<IActionResult> GetOfflineQueue(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var tenant = await EnsureTenantAsync(cancellationToken);
                var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

                var query = _logisticsDb.OfflineSyncOperations
                    .AsNoTracking()
                    .Where(o => o.OrganizationId == tenant.OrganizationId);

                var totalCount = await query.CountAsync(cancellationToken);
                var ops = await query
                    .OrderByDescending(o => o.ProcessedAtUtc)
                    .Skip((normalizedPage - 1) * normalizedSize)
                    .Take(normalizedSize)
                    .ToListAsync(cancellationToken);

                var items = ops.Select(o => new
                {
                    id = o.Id,
                    idempotencyKey = o.ClientOperationId,
                    tripNumber = o.ResultEntityId.HasValue ? $"TRP-{o.ResultEntityId}" : "—",
                    stopName = o.OperationType,
                    consignee = "—",
                    proofSummary = o.OperationType,
                    proofTypes = new[] { o.OperationType },
                    deliveredItems = 0,
                    totalItems = 0,
                    status = string.Equals(o.Status, "Applied", StringComparison.OrdinalIgnoreCase) ? "SYNCED" : "FAILED",
                    attempts = 1,
                    lastError = o.ResultMessage ?? string.Empty,
                    processedAtUtc = o.ProcessedAtUtc
                }).ToList();

                return Ok(new
                {
                    items,
                    totalCount,
                    page = normalizedPage,
                    pageSize = normalizedSize
                });
            });

        [Permission(ModuleIds.DriverMobileApp, PermissionAction.View)]
        [HttpGet("exceptions")]
        public Task<IActionResult> GetExceptions(
            [FromQuery] int? tripId = null,
            [FromQuery] int? consignmentId = null,
            CancellationToken cancellationToken = default) =>
            ExecuteAsync(async () =>
            {
                var tenant = await EnsureTenantAsync(cancellationToken);

                var query = _logisticsDb.DeliveryExceptions
                    .AsNoTracking()
                    .Include(e => e.Trip)
                    .Where(e => e.OrganizationId == tenant.OrganizationId);

                if (tripId.HasValue)
                    query = query.Where(e => e.TripId == tripId.Value);

                if (consignmentId.HasValue)
                    query = query.Where(e => e.ConsignmentId == consignmentId.Value);

                var items = await query
                    .OrderByDescending(e => e.CreatedAtUtc)
                    .ToListAsync(cancellationToken);

                return Ok(new
                {
                    items,
                    totalCount = items.Count,
                    availableTickets = Array.Empty<object>()
                });
            });

        private async Task<LogisticsTenantContext> EnsureTenantAsync(CancellationToken cancellationToken)
        {
            var tenant = await _connectionResolver.ResolveCurrentTenantAsync(cancellationToken);
            await _featureFlagService.EnsureLogisticsEnabledAsync(tenant.OrganizationId, cancellationToken);
            return tenant;
        }

        private static (int Page, int PageSize) NormalizePaging(int page, int pageSize)
        {
            var normalizedPage = page < 1 ? 1 : page;
            var normalizedSize = pageSize < 1 ? 20 : (pageSize > 100 ? 100 : pageSize);
            return (normalizedPage, normalizedSize);
        }

        private static string MapActivityStatus(string? tripStatus)
        {
            return (tripStatus ?? string.Empty).Trim().ToUpperInvariant() switch
            {
                "INTRANSIT" or "IN_TRANSIT" => "ON_TRIP",
                "INSPECTIONPENDING" or "INSPECTION_PENDING" => "INSPECTION_PENDING",
                "CANCELLED" or "COMPLETED" => "OFF_DUTY",
                _ => "CHECKED_IN"
            };
        }

        public sealed class AssignDriverActivityDto
        {
            public int DriverId { get; set; }
        }
    }
}
