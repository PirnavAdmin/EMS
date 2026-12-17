using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class DriverMobileService : LogisticsServiceBase, IDriverMobileService
    {
        private readonly LogisticsOpsDbContext _logisticsDb;
        private readonly ITripStatusWorkflow _workflow;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public DriverMobileService(
            LogisticsOpsDbContext logisticsDb,
            ITripStatusWorkflow workflow,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
            _workflow = workflow;
            _httpContextAccessor = httpContextAccessor;
        }

        public async Task<LogisticsPagedResult<Trip>> GetMyTripsAsync(
            int page = 1,
            int pageSize = 20,
            string? status = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            bool isAdminViewer = IsAdminViewer();
            LogisticsDriverProfile? driver = isAdminViewer
                ? null
                : await ResolveAuthenticatedDriverAsync(tenant.OrganizationId, cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query = _logisticsDb.Trips
                .AsNoTracking()
                .Include(t => t.Stops.OrderBy(s => s.StopOrder))
                .Where(t =>
                    t.OrganizationId == tenant.OrganizationId &&
                    !t.IsDeleted &&
                    (isAdminViewer ? t.DriverProfileId != null : t.DriverProfileId == driver!.Id));

            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim().ToLower();
                query = query.Where(t => t.Status.ToLower() == s);
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(t => t.CreatedAtUtc)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<Trip>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        public async Task<Trip?> GetMyTripByIdAsync(int tripId, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            bool isAdminViewer = IsAdminViewer();
            LogisticsDriverProfile? driver = isAdminViewer
                ? null
                : await ResolveAuthenticatedDriverAsync(tenant.OrganizationId, cancellationToken);

            var trip = await _logisticsDb.Trips
                .AsNoTracking()
                .Include(t => t.Stops.OrderBy(s => s.StopOrder))
                .Include(t => t.Consignments.Where(c => c.IsActive))
                .Include(t => t.PreTripInspections.OrderByDescending(i => i.InspectedAtUtc))
                .FirstOrDefaultAsync(t =>
                    t.OrganizationId == tenant.OrganizationId &&
                    t.Id == tripId &&
                    !t.IsDeleted,
                    cancellationToken);

            if (trip == null)
            {
                return null;
            }

            if (!isAdminViewer && trip.DriverProfileId != driver!.Id)
            {
                throw new UnauthorizedAccessException("You are not assigned to this trip.");
            }

            return trip;
        }

        public async Task<PreTripInspection> SubmitPreTripInspectionAsync(
            int tripId,
            SubmitPreTripInspectionDto dto,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var driver = await ResolveAuthenticatedDriverAsync(tenant.OrganizationId, cancellationToken);

            var trip = await GetAssignedTripForMutationAsync(tenant.OrganizationId, driver.Id, tripId, cancellationToken);

            if (!string.Equals(trip.Status, TripStatusWorkflow.Statuses.Assigned, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(trip.Status, TripStatusWorkflow.Statuses.InspectionPending, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Pre-trip inspection cannot be submitted when trip is in status '{trip.Status}'.");
            }

            if (!trip.VehicleId.HasValue)
            {
                throw new InvalidOperationException("Trip does not have an assigned vehicle.");
            }

            if (string.Equals(trip.Status, TripStatusWorkflow.Statuses.Assigned, StringComparison.OrdinalIgnoreCase))
            {
                await _workflow.TransitionAsync(
                    tenant.OrganizationId,
                    trip,
                    TripStatusWorkflow.Statuses.InspectionPending,
                    driver.DriverCode,
                    "Driver",
                    "Pre-trip inspection initiated",
                    cancellationToken: cancellationToken);
            }

            var passed = dto.TiresOk && dto.BrakesOk && dto.LightsOk && dto.DocumentsOk;
            var inspection = new PreTripInspection
            {
                OrganizationId = tenant.OrganizationId,
                TripId = trip.Id,
                DriverProfileId = driver.Id,
                VehicleId = trip.VehicleId.Value,
                Outcome = passed ? "Passed" : "Failed",
                TiresOk = dto.TiresOk,
                BrakesOk = dto.BrakesOk,
                LightsOk = dto.LightsOk,
                DocumentsOk = dto.DocumentsOk,
                OdometerReadingKm = dto.OdometerReadingKm,
                Remarks = string.IsNullOrWhiteSpace(dto.Remarks) ? null : dto.Remarks.Trim(),
                InspectedAtUtc = DateTime.UtcNow,
                InspectedBy = driver.DriverCode
            };

            _logisticsDb.PreTripInspections.Add(inspection);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return inspection;
        }

        public async Task<Trip> StartTripAsync(int tripId, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var driver = await ResolveAuthenticatedDriverAsync(tenant.OrganizationId, cancellationToken);

            var trip = await GetAssignedTripForMutationAsync(tenant.OrganizationId, driver.Id, tripId, cancellationToken);

            await _workflow.TransitionAsync(
                tenant.OrganizationId,
                trip,
                TripStatusWorkflow.Statuses.InTransit,
                driver.DriverCode,
                "Driver",
                "Driver started trip",
                cancellationToken: cancellationToken);

            var activeConsignmentIds = await _logisticsDb.TripConsignments
                .AsNoTracking()
                .Where(tc => tc.OrganizationId == tenant.OrganizationId && tc.TripId == trip.Id && tc.IsActive)
                .Select(tc => tc.ConsignmentId)
                .ToListAsync(cancellationToken);

            if (activeConsignmentIds.Count > 0)
            {
                var consignments = await _logisticsDb.Consignments
                    .Where(c => c.OrganizationId == tenant.OrganizationId && activeConsignmentIds.Contains(c.Id))
                    .ToListAsync(cancellationToken);

                foreach (var c in consignments)
                {
                    if (string.Equals(c.Status, "Assigned", StringComparison.OrdinalIgnoreCase))
                    {
                        c.Status = "InTransit";
                        c.UpdatedAtUtc = DateTime.UtcNow;
                        c.UpdatedBy = driver.DriverCode;
                    }
                }
            }

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return trip;
        }

        public async Task<TripStop> MarkStopArrivedAsync(
            int tripId,
            int stopId,
            StopArrivalDto? dto = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var driver = await ResolveAuthenticatedDriverAsync(tenant.OrganizationId, cancellationToken);

            var trip = await GetAssignedTripForMutationAsync(tenant.OrganizationId, driver.Id, tripId, cancellationToken);

            if (!string.Equals(trip.Status, TripStatusWorkflow.Statuses.InTransit, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Stop arrival requires trip status 'InTransit', current status is '{trip.Status}'.");
            }

            var stops = await _logisticsDb.TripStops
                .Where(s => s.OrganizationId == tenant.OrganizationId && s.TripId == trip.Id)
                .OrderBy(s => s.StopOrder)
                .ToListAsync(cancellationToken);

            var stop = stops.FirstOrDefault(s => s.Id == stopId)
                ?? throw new InvalidOperationException("Trip stop was not found.");

            // Idempotent retry if already arrived or beyond
            if (string.Equals(stop.Status, "Arrived", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(stop.Status, "PickedUp", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(stop.Status, "Departed", StringComparison.OrdinalIgnoreCase))
            {
                return stop;
            }

            var hasPendingEarlierStop = stops.Any(s =>
                s.StopOrder < stop.StopOrder &&
                string.Equals(s.Status, "Pending", StringComparison.OrdinalIgnoreCase));

            if (hasPendingEarlierStop)
            {
                throw new InvalidOperationException("Cannot arrive at this stop before completing earlier stops in sequence.");
            }

            stop.Status = "Arrived";
            stop.ActualArrivalUtc = dto?.ArrivedAtUtc ?? DateTime.UtcNow;
            stop.RowVersion += 1;
            try
            {
                await _logisticsDb.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new InvalidOperationException("Concurrent stop update detected. Refresh and retry.");
            }
            return stop;
        }

        public async Task<TripStop> ConfirmStopPickupAsync(
            int tripId,
            int stopId,
            ConfirmStopPickupDto? dto = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var driver = await ResolveAuthenticatedDriverAsync(tenant.OrganizationId, cancellationToken);

            var trip = await GetAssignedTripForMutationAsync(tenant.OrganizationId, driver.Id, tripId, cancellationToken);

            if (!string.Equals(trip.Status, TripStatusWorkflow.Statuses.InTransit, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Pickup confirmation requires trip status 'InTransit', current status is '{trip.Status}'.");
            }

            var stop = await _logisticsDb.TripStops
                .FirstOrDefaultAsync(s =>
                    s.OrganizationId == tenant.OrganizationId &&
                    s.TripId == trip.Id &&
                    s.Id == stopId,
                    cancellationToken)
                ?? throw new InvalidOperationException("Trip stop was not found.");

            // Idempotent retry
            if (string.Equals(stop.Status, "PickedUp", StringComparison.OrdinalIgnoreCase))
            {
                return stop;
            }

            if (!string.Equals(stop.Status, "Arrived", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Stop must be in 'Arrived' status before confirming pickup (current: '{stop.Status}').");
            }

            stop.Status = "PickedUp";
            stop.PickupConfirmedAtUtc = DateTime.UtcNow;
            stop.PickupNotes = string.IsNullOrWhiteSpace(dto?.PickupNotes) ? null : dto.PickupNotes.Trim();
            stop.RowVersion += 1;
            try
            {
                await _logisticsDb.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new InvalidOperationException("Concurrent stop update detected. Refresh and retry.");
            }
            return stop;
        }

        private bool IsAdminViewer()
        {
            var user = _httpContextAccessor.HttpContext?.User;
            if (user == null)
                return false;

            var employeeId = user.FindFirst("EmployeeId")?.Value?.Trim();
            if (!string.IsNullOrWhiteSpace(employeeId))
                return false;

            var role = user.FindFirst(ClaimTypes.Role)?.Value
                       ?? user.FindFirst("role")?.Value;

            return string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "SuperAdmin", StringComparison.OrdinalIgnoreCase);
        }

        private async Task<LogisticsDriverProfile> ResolveAuthenticatedDriverAsync(int organizationId, CancellationToken cancellationToken)
        {
            var user = _httpContextAccessor.HttpContext?.User;
            var employeeId = user?.FindFirst("EmployeeId")?.Value?.Trim();

            if (string.IsNullOrWhiteSpace(employeeId))
            {
                // External driver auth is intentionally not enabled until an approved auth design is implemented.
                throw new UnauthorizedAccessException("Authenticated HRMS employee driver identity is required.");
            }

            var driver = await _logisticsDb.DriverProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(d =>
                    d.OrganizationId == organizationId &&
                    !d.IsDeleted &&
                    d.IsActive &&
                    d.HrmsEmployeeId == employeeId &&
                    (d.OperationalStatus == "Active" || d.OperationalStatus == "AVAILABLE" || d.OperationalStatus == "ON_DUTY"),
                    cancellationToken);

            if (driver == null)
            {
                throw new UnauthorizedAccessException("No active Logistics driver profile is linked to this employee.");
            }

            return driver;
        }

        private async Task<Trip> GetAssignedTripForMutationAsync(
            int organizationId,
            int driverProfileId,
            int tripId,
            CancellationToken cancellationToken)
        {
            var trip = await _logisticsDb.Trips
                .FirstOrDefaultAsync(t =>
                    t.OrganizationId == organizationId &&
                    t.Id == tripId &&
                    !t.IsDeleted,
                    cancellationToken)
                ?? throw new InvalidOperationException("Trip was not found in this organization.");

            if (trip.DriverProfileId != driverProfileId)
            {
                throw new UnauthorizedAccessException("You are not assigned to this trip.");
            }

            return trip;
        }
    }
}
