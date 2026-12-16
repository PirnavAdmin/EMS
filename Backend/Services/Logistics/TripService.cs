using System;
using System.Collections.Generic;
using System.Linq;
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
    public sealed class TripService : LogisticsServiceBase, ITripService
    {
        private static readonly string[] ActiveTripStatuses =
        {
            TripStatusWorkflow.Statuses.Assigned,
            TripStatusWorkflow.Statuses.InspectionPending,
            TripStatusWorkflow.Statuses.InTransit
        };

        private static readonly string[] AllowedStopTypes = { "Origin", "Waypoint", "Destination" };

        private readonly LogisticsOpsDbContext _logisticsDb;
        private readonly ITripStatusWorkflow _workflow;

        public TripService(
            LogisticsOpsDbContext logisticsDb,
            ITripStatusWorkflow workflow,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
            _workflow = workflow;
        }

        public async Task<LogisticsPagedResult<Trip>> GetAllAsync(
            int page = 1,
            int pageSize = 20,
            string? search = null,
            string? status = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query = _logisticsDb.Trips
                .AsNoTracking()
                .Include(t => t.Stops.OrderBy(s => s.StopOrder))
                .Include(t => t.Consignments.Where(c => c.IsActive))
                .Where(t => t.OrganizationId == tenant.OrganizationId && !t.IsDeleted);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(t => t.TripNumber.ToLower().Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim().ToLower();
                query = query.Where(t => t.Status.ToLower() == s);
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(t => t.CreatedAtUtc)
                .ThenByDescending(t => t.Id)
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

        public async Task<Trip?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await _logisticsDb.Trips
                .AsNoTracking()
                .Include(t => t.Stops.OrderBy(s => s.StopOrder))
                .Include(t => t.Consignments.Where(c => c.IsActive))
                .Include(t => t.StatusHistory.OrderBy(h => h.ChangedAtUtc))
                .Include(t => t.PreTripInspections.OrderByDescending(i => i.InspectedAtUtc))
                .FirstOrDefaultAsync(t => t.OrganizationId == tenant.OrganizationId && t.Id == id && !t.IsDeleted, cancellationToken);
        }

        public async Task<Trip> CreateAsync(CreateTripDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            if (dto.RouteId.HasValue)
            {
                var routeOk = await _logisticsDb.Routes
                    .AsNoTracking()
                    .AnyAsync(r => r.OrganizationId == tenant.OrganizationId && r.Id == dto.RouteId.Value && !r.IsDeleted && r.IsActive, cancellationToken);
                if (!routeOk)
                {
                    throw new InvalidOperationException("Referenced RouteId does not exist or is inactive in this organization.");
                }
            }

            var stops = await ValidateAndBuildStopsAsync(tenant.OrganizationId, dto.Stops, cancellationToken);
            var actor = GetCurrentActorIdentifier();

            var trip = new Trip
            {
                OrganizationId = tenant.OrganizationId,
                TripNumber = $"TRP-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
                RouteId = dto.RouteId,
                Status = TripStatusWorkflow.Statuses.Planned,
                PlannedStartUtc = dto.PlannedStartUtc,
                RowVersion = 1,
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = actor,
                Stops = stops
            };

            trip.StatusHistory.Add(new TripStatusHistory
            {
                OrganizationId = tenant.OrganizationId,
                FromStatus = null,
                ToStatus = TripStatusWorkflow.Statuses.Planned,
                ChangedAtUtc = DateTime.UtcNow,
                ChangedBy = actor,
                ActorRole = "Dispatcher",
                Reason = "Trip created"
            });

            _logisticsDb.Trips.Add(trip);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return trip;
        }

        public async Task<Trip> AssignResourcesAsync(int tripId, AssignTripResourcesDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var isRelational = _logisticsDb.Database.IsRelational();

            if (isRelational)
            {
                var strategy = _logisticsDb.Database.CreateExecutionStrategy();
                return await strategy.ExecuteAsync(async () =>
                {
                    var preExistingHistories = _logisticsDb.ChangeTracker
                        .Entries<TripStatusHistory>()
                        .Where(e => e.State == EntityState.Added)
                        .Select(e => e.Entity)
                        .ToHashSet();

                    await using var tx = await _logisticsDb.Database.BeginTransactionAsync(cancellationToken);
                    Trip? trip = null;

                    try
                    {
                        // Deterministic lock ordering (Vehicle -> DriverProfile -> Trip) to prevent deadlocks
                        var vehicleLocked = await _logisticsDb.Vehicles
                            .FromSqlInterpolated($"SELECT * FROM logistics_vehicles WHERE OrganizationId = {tenant.OrganizationId} AND Id = {dto.VehicleId} AND IsDeleted = 0 FOR UPDATE")
                            .AsNoTracking()
                            .FirstOrDefaultAsync(cancellationToken);
                        if (vehicleLocked == null || !vehicleLocked.IsActive ||
                            (!string.Equals(vehicleLocked.OperationalStatus, "Active", StringComparison.OrdinalIgnoreCase) &&
                             !string.Equals(vehicleLocked.OperationalStatus, "AVAILABLE", StringComparison.OrdinalIgnoreCase)))
                        {
                            throw new InvalidOperationException("Referenced VehicleId does not exist or is not Active in this organization.");
                        }

                        var driverLocked = await _logisticsDb.DriverProfiles
                            .FromSqlInterpolated($"SELECT * FROM logistics_driver_profiles WHERE OrganizationId = {tenant.OrganizationId} AND Id = {dto.DriverProfileId} AND IsDeleted = 0 FOR UPDATE")
                            .AsNoTracking()
                            .FirstOrDefaultAsync(cancellationToken);
                        if (driverLocked == null || !driverLocked.IsActive ||
                            (!string.Equals(driverLocked.OperationalStatus, "Active", StringComparison.OrdinalIgnoreCase) &&
                             !string.Equals(driverLocked.OperationalStatus, "AVAILABLE", StringComparison.OrdinalIgnoreCase) &&
                             !string.Equals(driverLocked.OperationalStatus, "ON_DUTY", StringComparison.OrdinalIgnoreCase)))
                        {
                            throw new InvalidOperationException("Referenced DriverProfileId does not exist or is not Active in this organization.");
                        }

                        trip = await _logisticsDb.Trips
                            .FromSqlInterpolated($"SELECT * FROM logistics_trips WHERE OrganizationId = {tenant.OrganizationId} AND Id = {tripId} AND IsDeleted = 0 FOR UPDATE")
                            .FirstOrDefaultAsync(cancellationToken)
                            ?? throw new InvalidOperationException("Trip was not found in this organization.");

                        await ValidateAndApplyResourceAssignmentAsync(tenant.OrganizationId, trip, dto, skipMasterExistenceChecks: true, cancellationToken);

                        await _logisticsDb.SaveChangesAsync(cancellationToken);
                        await tx.CommitAsync(cancellationToken);
                        return trip;
                    }
                    catch (DbUpdateConcurrencyException)
                    {
                        DetachResourceAssignmentAttemptEntities(trip, preExistingHistories);
                        await SafeRollbackAsync(tx);
                        throw new InvalidOperationException("Concurrent trip modification detected. Refresh and retry.");
                    }
                    catch
                    {
                        DetachResourceAssignmentAttemptEntities(trip, preExistingHistories);
                        await SafeRollbackAsync(tx);
                        throw;
                    }
                });
            }
            else
            {
                var trip = await _logisticsDb.Trips
                    .FirstOrDefaultAsync(t => t.OrganizationId == tenant.OrganizationId && t.Id == tripId && !t.IsDeleted, cancellationToken)
                    ?? throw new InvalidOperationException("Trip was not found in this organization.");

                await ValidateAndApplyResourceAssignmentAsync(tenant.OrganizationId, trip, dto, skipMasterExistenceChecks: false, cancellationToken);

                try
                {
                    await _logisticsDb.SaveChangesAsync(cancellationToken);
                    return trip;
                }
                catch (DbUpdateConcurrencyException)
                {
                    throw new InvalidOperationException("Concurrent trip modification detected. Refresh and retry.");
                }
            }
        }

        private async Task ValidateAndApplyResourceAssignmentAsync(
            int organizationId,
            Trip trip,
            AssignTripResourcesDto dto,
            bool skipMasterExistenceChecks,
            CancellationToken cancellationToken)
        {
            if (!string.Equals(trip.Status, TripStatusWorkflow.Statuses.Planned, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Trip '{trip.TripNumber}' cannot be assigned in status '{trip.Status}'.");
            }

            if (!skipMasterExistenceChecks)
            {
                var vehicleOk = await _logisticsDb.Vehicles
                    .AsNoTracking()
                    .AnyAsync(v =>
                        v.OrganizationId == organizationId &&
                        v.Id == dto.VehicleId &&
                        !v.IsDeleted &&
                        v.IsActive &&
                        (v.OperationalStatus == "Active" || v.OperationalStatus == "AVAILABLE"),
                        cancellationToken);
                if (!vehicleOk)
                {
                    throw new InvalidOperationException("Referenced VehicleId does not exist or is not Active in this organization.");
                }

                var driverOk = await _logisticsDb.DriverProfiles
                    .AsNoTracking()
                    .AnyAsync(d =>
                        d.OrganizationId == organizationId &&
                        d.Id == dto.DriverProfileId &&
                        !d.IsDeleted &&
                        d.IsActive &&
                        (d.OperationalStatus == "Active" || d.OperationalStatus == "AVAILABLE" || d.OperationalStatus == "ON_DUTY"),
                        cancellationToken);
                if (!driverOk)
                {
                    throw new InvalidOperationException("Referenced DriverProfileId does not exist or is not Active in this organization.");
                }
            }

            var vehicleConflict = await _logisticsDb.Trips
                .AsNoTracking()
                .AnyAsync(t =>
                    t.OrganizationId == organizationId &&
                    !t.IsDeleted &&
                    t.Id != trip.Id &&
                    t.VehicleId == dto.VehicleId &&
                    ActiveTripStatuses.Contains(t.Status),
                    cancellationToken);
            if (vehicleConflict)
            {
                throw new InvalidOperationException("Vehicle is already assigned to another active trip.");
            }

            var driverConflict = await _logisticsDb.Trips
                .AsNoTracking()
                .AnyAsync(t =>
                    t.OrganizationId == organizationId &&
                    !t.IsDeleted &&
                    t.Id != trip.Id &&
                    t.DriverProfileId == dto.DriverProfileId &&
                    ActiveTripStatuses.Contains(t.Status),
                    cancellationToken);
            if (driverConflict)
            {
                throw new InvalidOperationException("Driver is already assigned to another active trip.");
            }

            trip.VehicleId = dto.VehicleId;
            trip.DriverProfileId = dto.DriverProfileId;

            await _workflow.TransitionAsync(
                organizationId,
                trip,
                TripStatusWorkflow.Statuses.Assigned,
                GetCurrentActorIdentifier(),
                "Dispatcher",
                "Vehicle and driver assigned",
                dto.ExpectedRowVersion,
                cancellationToken);
        }

        public async Task<Trip> AssignConsignmentsAsync(int tripId, AssignTripConsignmentsDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var requestedIds = dto.ConsignmentIds.Distinct().OrderBy(id => id).ToList();
            var isRelational = _logisticsDb.Database.IsRelational();

            if (isRelational)
            {
                var strategy = _logisticsDb.Database.CreateExecutionStrategy();
                return await strategy.ExecuteAsync(async () =>
                {
                    var preExistingAssignments = _logisticsDb.ChangeTracker
                        .Entries<TripConsignment>()
                        .Where(e => e.State == EntityState.Added)
                        .Select(e => e.Entity)
                        .ToHashSet();

                    await using var tx = await _logisticsDb.Database.BeginTransactionAsync(cancellationToken);
                    Trip? trip = null;
                    var consignments = new List<Consignment>(requestedIds.Count);

                    try
                    {
                        trip = await _logisticsDb.Trips
                            .FromSqlInterpolated($"SELECT * FROM logistics_trips WHERE OrganizationId = {tenant.OrganizationId} AND Id = {tripId} AND IsDeleted = 0 FOR UPDATE")
                            .Include(t => t.Consignments)
                            .FirstOrDefaultAsync(cancellationToken)
                            ?? throw new InvalidOperationException("Trip was not found in this organization.");

                        // Lock each consignment row in deterministic Id order to prevent concurrent double-assignment
                        foreach (var cid in requestedIds)
                        {
                            var locked = await _logisticsDb.Consignments
                                .FromSqlInterpolated($"SELECT * FROM logistics_consignments WHERE OrganizationId = {tenant.OrganizationId} AND Id = {cid} AND IsDeleted = 0 FOR UPDATE")
                                .FirstOrDefaultAsync(cancellationToken);
                            if (locked != null)
                            {
                                consignments.Add(locked);
                            }
                        }

                        await ApplyConsignmentAssignmentsAsync(tenant.OrganizationId, trip, requestedIds, consignments, cancellationToken);
                        await _logisticsDb.SaveChangesAsync(cancellationToken);
                        await tx.CommitAsync(cancellationToken);
                        return trip;
                    }
                    catch
                    {
                        DetachConsignmentAssignmentAttemptEntities(trip, consignments, preExistingAssignments);
                        await SafeRollbackAsync(tx);
                        throw;
                    }
                });
            }
            else
            {
                var trip = await _logisticsDb.Trips
                    .Include(t => t.Consignments)
                    .FirstOrDefaultAsync(t => t.OrganizationId == tenant.OrganizationId && t.Id == tripId && !t.IsDeleted, cancellationToken)
                    ?? throw new InvalidOperationException("Trip was not found in this organization.");

                var consignments = await _logisticsDb.Consignments
                    .Where(c =>
                        c.OrganizationId == tenant.OrganizationId &&
                        !c.IsDeleted &&
                        requestedIds.Contains(c.Id))
                    .ToListAsync(cancellationToken);

                await ApplyConsignmentAssignmentsAsync(tenant.OrganizationId, trip, requestedIds, consignments, cancellationToken);
                await _logisticsDb.SaveChangesAsync(cancellationToken);
                return trip;
            }
        }

        private async Task ApplyConsignmentAssignmentsAsync(
            int organizationId,
            Trip trip,
            List<int> requestedIds,
            List<Consignment> consignments,
            CancellationToken cancellationToken)
        {
            if (string.Equals(trip.Status, TripStatusWorkflow.Statuses.Completed, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trip.Status, TripStatusWorkflow.Statuses.Cancelled, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Cannot assign consignments to a trip in status '{trip.Status}'.");
            }

            if (consignments.Count != requestedIds.Count)
            {
                throw new InvalidOperationException("One or more referenced consignments do not exist in this organization.");
            }

            var alreadyAssignedElsewhere = await _logisticsDb.TripConsignments
                .AsNoTracking()
                .AnyAsync(tc =>
                    tc.OrganizationId == organizationId &&
                    tc.IsActive &&
                    tc.TripId != trip.Id &&
                    requestedIds.Contains(tc.ConsignmentId),
                    cancellationToken);

            if (alreadyAssignedElsewhere)
            {
                throw new InvalidOperationException("One or more consignments are already actively assigned to another trip.");
            }

            foreach (var c in consignments)
            {
                if (trip.Consignments.Any(x => x.ConsignmentId == c.Id && x.IsActive))
                {
                    continue;
                }

                if (!string.Equals(c.Status, "Created", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Consignment '{c.LrNumber}' is in status '{c.Status}' and cannot be assigned.");
                }

                c.Status = "Assigned";
                c.UpdatedAtUtc = DateTime.UtcNow;
                c.UpdatedBy = GetCurrentActorIdentifier();

                trip.Consignments.Add(new TripConsignment
                {
                    OrganizationId = organizationId,
                    TripId = trip.Id,
                    ConsignmentId = c.Id,
                    AssignedAtUtc = DateTime.UtcNow,
                    IsActive = true
                });
            }
        }

        public async Task<Trip> CancelAsync(int tripId, CancelTripDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            var trip = await _logisticsDb.Trips
                .Include(t => t.Consignments)
                .FirstOrDefaultAsync(t => t.OrganizationId == tenant.OrganizationId && t.Id == tripId && !t.IsDeleted, cancellationToken)
                ?? throw new InvalidOperationException("Trip was not found in this organization.");

            await _workflow.TransitionAsync(
                tenant.OrganizationId,
                trip,
                TripStatusWorkflow.Statuses.Cancelled,
                GetCurrentActorIdentifier(),
                "Dispatcher",
                dto.Reason,
                dto.ExpectedRowVersion,
                cancellationToken);

            var activeLinks = trip.Consignments.Where(tc => tc.IsActive).ToList();
            if (activeLinks.Count > 0)
            {
                var consignmentIds = activeLinks.Select(x => x.ConsignmentId).ToList();
                var consignments = await _logisticsDb.Consignments
                    .Where(c => c.OrganizationId == tenant.OrganizationId && consignmentIds.Contains(c.Id))
                    .ToListAsync(cancellationToken);

                foreach (var link in activeLinks)
                {
                    link.IsActive = false;
                }

                foreach (var c in consignments)
                {
                    if (string.Equals(c.Status, "Assigned", StringComparison.OrdinalIgnoreCase))
                    {
                        c.Status = "Created";
                        c.UpdatedAtUtc = DateTime.UtcNow;
                        c.UpdatedBy = GetCurrentActorIdentifier();
                    }
                }
            }

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return trip;
        }

        private async Task<List<TripStop>> ValidateAndBuildStopsAsync(
            int organizationId,
            List<TripStopInputDto> stopDtos,
            CancellationToken cancellationToken)
        {
            if (stopDtos == null || stopDtos.Count == 0)
            {
                return new List<TripStop>();
            }

            var orders = new HashSet<int>();
            var locationIds = new HashSet<int>();
            foreach (var s in stopDtos)
            {
                if (s.StopOrder <= 0)
                {
                    throw new ArgumentException("StopOrder must be positive.");
                }

                if (!orders.Add(s.StopOrder))
                {
                    throw new ArgumentException($"Duplicate StopOrder '{s.StopOrder}'.");
                }

                if (!AllowedStopTypes.Any(t => string.Equals(t, s.StopType?.Trim(), StringComparison.OrdinalIgnoreCase)))
                {
                    throw new ArgumentException($"Invalid StopType '{s.StopType}'.");
                }

                locationIds.Add(s.LocationId);
            }

            var validLocationsCount = await _logisticsDb.Locations
                .AsNoTracking()
                .CountAsync(l =>
                    l.OrganizationId == organizationId &&
                    !l.IsDeleted &&
                    l.IsActive &&
                    locationIds.Contains(l.Id),
                    cancellationToken);

            if (validLocationsCount != locationIds.Count)
            {
                throw new InvalidOperationException("One or more trip stop locations do not exist or are inactive in this organization.");
            }

            return stopDtos
                .OrderBy(s => s.StopOrder)
                .Select(s => new TripStop
                {
                    OrganizationId = organizationId,
                    LocationId = s.LocationId,
                    StopOrder = s.StopOrder,
                    StopType = AllowedStopTypes.First(t => string.Equals(t, s.StopType.Trim(), StringComparison.OrdinalIgnoreCase)),
                    Status = "Pending",
                    PlannedArrivalUtc = s.PlannedArrivalUtc
                })
                .ToList();
        }

        private void DetachResourceAssignmentAttemptEntities(Trip? trip, HashSet<TripStatusHistory> preExistingHistories)
        {
            foreach (var entry in _logisticsDb.ChangeTracker.Entries<TripStatusHistory>()
                .Where(e => e.State == EntityState.Added && !preExistingHistories.Contains(e.Entity))
                .ToList())
            {
                entry.State = EntityState.Detached;
            }

            if (trip != null)
            {
                _logisticsDb.Entry(trip).State = EntityState.Detached;
            }
        }

        private void DetachConsignmentAssignmentAttemptEntities(
            Trip? trip,
            List<Consignment> consignments,
            HashSet<TripConsignment> preExistingAssignments)
        {
            foreach (var entry in _logisticsDb.ChangeTracker.Entries<TripConsignment>()
                .Where(e => e.State == EntityState.Added && !preExistingAssignments.Contains(e.Entity))
                .ToList())
            {
                entry.State = EntityState.Detached;
            }

            foreach (var consignment in consignments)
            {
                _logisticsDb.Entry(consignment).State = EntityState.Detached;
            }

            if (trip != null)
            {
                _logisticsDb.Entry(trip).State = EntityState.Detached;
            }
        }

        private static async Task SafeRollbackAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx)
        {
            try
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            catch
            {
                // Transaction may already be rolled back or disposed on connection failure
            }
        }
    }
}
