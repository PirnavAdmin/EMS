using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class LiveTrackingService : LogisticsServiceBase, ILiveTrackingService
    {
        public const int MaxBatchSize = 100;
        private readonly LogisticsOpsDbContext _logisticsDb;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public LiveTrackingService(
            LogisticsOpsDbContext logisticsDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
            _httpContextAccessor = httpContextAccessor;
        }

        public async Task<TripGpsPoint> IngestDriverGpsPointAsync(
            int tripId,
            GpsPointInputDto dto,
            CancellationToken cancellationToken = default)
        {
            var batchResult = await IngestDriverGpsBatchAsync(
                tripId,
                new BatchGpsIngestionDto { Points = new List<GpsPointInputDto> { dto } },
                cancellationToken);

            var item = batchResult.Results.First();
            if (item.Outcome == "Rejected")
            {
                throw new ArgumentException(item.Error ?? "Invalid GPS point.");
            }

            return await _logisticsDb.TripGpsPoints
                .AsNoTracking()
                .FirstAsync(p => p.Id == item.GpsPointId!.Value, cancellationToken);
        }

        public async Task<BatchGpsIngestionResultDto> IngestDriverGpsBatchAsync(
            int tripId,
            BatchGpsIngestionDto dto,
            CancellationToken cancellationToken = default)
        {
            if (dto.Points == null || dto.Points.Count == 0)
            {
                throw new ArgumentException("At least one GPS point is required.");
            }

            if (dto.Points.Count > MaxBatchSize)
            {
                throw new ArgumentException($"GPS batch size cannot exceed {MaxBatchSize} points.");
            }

            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var driver = await ResolveAuthenticatedDriverAsync(tenant.OrganizationId, cancellationToken);

            var trip = await _logisticsDb.Trips
                .AsNoTracking()
                .FirstOrDefaultAsync(t =>
                    t.OrganizationId == tenant.OrganizationId &&
                    t.Id == tripId &&
                    !t.IsDeleted,
                    cancellationToken)
                ?? throw new InvalidOperationException("Trip was not found in this organization.");

            if (trip.DriverProfileId != driver.Id)
            {
                throw new UnauthorizedAccessException("Driver is not assigned to this trip.");
            }

            if (!string.Equals(trip.Status, TripStatusWorkflow.Statuses.InTransit, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"GPS ingestion requires trip status 'InTransit' (current: '{trip.Status}').");
            }

            if (!trip.VehicleId.HasValue)
            {
                throw new InvalidOperationException("Trip does not have an assigned vehicle.");
            }

            var vehicleId = trip.VehicleId.Value;
            var result = new BatchGpsIngestionResultDto { TripId = tripId };

            // Pre-validate and normalize each point; reject invalid coordinates/timestamps without failing valid points in the batch
            var validCandidates = new List<(int Index, string OpId, GpsPointInputDto Dto)>();
            var seenOpIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < dto.Points.Count; i++)
            {
                var p = dto.Points[i];
                var opId = string.IsNullOrWhiteSpace(p.ClientOperationId)
                    ? Guid.NewGuid().ToString("N")
                    : p.ClientOperationId.Trim();

                if (!seenOpIds.Add(opId))
                {
                    result.DuplicateCount++;
                    result.Results.Add(new BatchGpsPointResultDto
                    {
                        ClientOperationId = opId,
                        Outcome = "Duplicate"
                    });
                    continue;
                }

                var validationError = ValidateGpsPoint(p);
                if (validationError != null)
                {
                    result.RejectedCount++;
                    result.Results.Add(new BatchGpsPointResultDto
                    {
                        ClientOperationId = opId,
                        Outcome = "Rejected",
                        Error = validationError
                    });
                    continue;
                }

                validCandidates.Add((i, opId, p));
            }

            if (validCandidates.Count == 0)
            {
                return result;
            }

            // Process valid points in chronological RecordedAtUtc order
            var orderedCandidates = validCandidates
                .OrderBy(c => NormalizeUtc(c.Dto.RecordedAtUtc))
                .ToList();

            var activeGeofences = await _logisticsDb.Geofences
                .AsNoTracking()
                .Where(g => g.OrganizationId == tenant.OrganizationId && g.IsActive && !g.IsDeleted)
                .ToListAsync(cancellationToken);

            var isRelational = _logisticsDb.Database.IsRelational();
            if (isRelational)
            {
                var strategy = _logisticsDb.Database.CreateExecutionStrategy();
                await strategy.ExecuteAsync(async () =>
                {
                    await using var tx = await _logisticsDb.Database.BeginTransactionAsync(cancellationToken);
                    try
                    {
                        await ProcessOrderedPointsInScopeAsync(
                            tenant.OrganizationId,
                            tripId,
                            driver.Id,
                            vehicleId,
                            orderedCandidates,
                            activeGeofences,
                            result,
                            isRelational: true,
                            cancellationToken);

                        await tx.CommitAsync(cancellationToken);
                    }
                    catch
                    {
                        try { await tx.RollbackAsync(CancellationToken.None); } catch { }
                        throw;
                    }
                });
            }
            else
            {
                await ProcessOrderedPointsInScopeAsync(
                    tenant.OrganizationId,
                    tripId,
                    driver.Id,
                    vehicleId,
                    orderedCandidates,
                    activeGeofences,
                    result,
                    isRelational: false,
                    cancellationToken);
            }

            return result;
        }

        private async Task ProcessOrderedPointsInScopeAsync(
            int organizationId,
            int tripId,
            int driverId,
            int vehicleId,
            List<(int Index, string OpId, GpsPointInputDto Dto)> orderedCandidates,
            List<Geofence> activeGeofences,
            BatchGpsIngestionResultDto result,
            bool isRelational,
            CancellationToken cancellationToken)
        {
            var candidateOpIds = orderedCandidates.Select(c => c.OpId).ToList();
            var existingOpMap = await _logisticsDb.TripGpsPoints
                .AsNoTracking()
                .Where(p => p.OrganizationId == organizationId && candidateOpIds.Contains(p.ClientOperationId))
                .ToDictionaryAsync(p => p.ClientOperationId, p => p.Id, StringComparer.OrdinalIgnoreCase, cancellationToken);

            // Lock or initialize TripLiveTrackingState so concurrent batches serialize latest-location updates
            TripLiveTrackingState? state;
            if (isRelational)
            {
                state = await _logisticsDb.TripLiveTrackingStates
                    .FromSqlInterpolated($"SELECT * FROM logistics_trip_tracking_states WHERE OrganizationId = {organizationId} AND TripId = {tripId} FOR UPDATE")
                    .FirstOrDefaultAsync(cancellationToken);
            }
            else
            {
                state = await _logisticsDb.TripLiveTrackingStates
                    .FirstOrDefaultAsync(s => s.OrganizationId == organizationId && s.TripId == tripId, cancellationToken);
            }

            if (state == null)
            {
                state = new TripLiveTrackingState
                {
                    OrganizationId = organizationId,
                    TripId = tripId,
                    TrackingStatus = "Unknown",
                    RowVersion = 1
                };
                _logisticsDb.TripLiveTrackingStates.Add(state);
                try
                {
                    await _logisticsDb.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException)
                {
                    _logisticsDb.Entry(state).State = EntityState.Detached;
                    state = isRelational
                        ? await _logisticsDb.TripLiveTrackingStates
                            .FromSqlInterpolated($"SELECT * FROM logistics_trip_tracking_states WHERE OrganizationId = {organizationId} AND TripId = {tripId} FOR UPDATE")
                            .FirstAsync(cancellationToken)
                        : await _logisticsDb.TripLiveTrackingStates
                            .FirstAsync(s => s.OrganizationId == organizationId && s.TripId == tripId, cancellationToken);
                }
            }

            // Track latest known inside/outside state per geofence for this trip
            var lastEventByGeofence = new Dictionary<int, string>();
            if (activeGeofences.Count > 0)
            {
                var recentEvents = await _logisticsDb.GeofenceEvents
                    .AsNoTracking()
                    .Where(e => e.OrganizationId == organizationId && e.TripId == tripId)
                    .OrderByDescending(e => e.OccurredAtUtc)
                    .ThenByDescending(e => e.Id)
                    .ToListAsync(cancellationToken);

                foreach (var ev in recentEvents)
                {
                    if (!lastEventByGeofence.ContainsKey(ev.GeofenceId))
                    {
                        lastEventByGeofence[ev.GeofenceId] = ev.EventType;
                    }
                }
            }

            var now = DateTime.UtcNow;

            foreach (var (_, opId, pointDto) in orderedCandidates)
            {
                if (existingOpMap.TryGetValue(opId, out var existingId))
                {
                    result.DuplicateCount++;
                    result.Results.Add(new BatchGpsPointResultDto
                    {
                        ClientOperationId = opId,
                        Outcome = "Duplicate",
                        GpsPointId = existingId
                    });
                    continue;
                }

                var recordedAt = NormalizeUtc(pointDto.RecordedAtUtc);
                var isOutOfOrder = state.LatestRecordedAtUtc.HasValue && recordedAt < state.LatestRecordedAtUtc.Value;

                var point = new TripGpsPoint
                {
                    OrganizationId = organizationId,
                    TripId = tripId,
                    DriverProfileId = driverId,
                    VehicleId = vehicleId,
                    ClientOperationId = opId,
                    Latitude = decimal.Round(pointDto.Latitude, 6),
                    Longitude = decimal.Round(pointDto.Longitude, 6),
                    SpeedKmh = pointDto.SpeedKmh.HasValue ? decimal.Round(pointDto.SpeedKmh.Value, 2) : null,
                    HeadingDegrees = pointDto.HeadingDegrees.HasValue ? decimal.Round(pointDto.HeadingDegrees.Value, 2) : null,
                    AccuracyMeters = pointDto.AccuracyMeters.HasValue ? decimal.Round(pointDto.AccuracyMeters.Value, 2) : null,
                    RecordedAtUtc = recordedAt,
                    ReceivedAtUtc = now,
                    IsOutOfOrder = isOutOfOrder
                };

                _logisticsDb.TripGpsPoints.Add(point);
                try
                {
                    await _logisticsDb.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException)
                {
                    _logisticsDb.Entry(point).State = EntityState.Detached;
                    var racedId = await _logisticsDb.TripGpsPoints
                        .AsNoTracking()
                        .Where(p => p.OrganizationId == organizationId && p.ClientOperationId == opId)
                        .Select(p => (int?)p.Id)
                        .FirstOrDefaultAsync(cancellationToken);

                    if (racedId.HasValue)
                    {
                        result.DuplicateCount++;
                        result.Results.Add(new BatchGpsPointResultDto
                        {
                            ClientOperationId = opId,
                            Outcome = "Duplicate",
                            GpsPointId = racedId.Value
                        });
                        continue;
                    }

                    throw;
                }

                existingOpMap[opId] = point.Id;

                if (!isOutOfOrder)
                {
                    state.LatestGpsPointId = point.Id;
                    state.LatestLatitude = point.Latitude;
                    state.LatestLongitude = point.Longitude;
                    state.LatestSpeedKmh = point.SpeedKmh;
                    state.LatestRecordedAtUtc = point.RecordedAtUtc;
                    state.LastReceivedAtUtc = now;
                    state.TrackingStatus = "Active";
                    state.MarkedStaleAtUtc = null;
                    state.RowVersion += 1;

                    // Evaluate geofences only for in-order progression
                    foreach (var gf in activeGeofences)
                    {
                        var distance = ComputeHaversineMeters(
                            (double)point.Latitude,
                            (double)point.Longitude,
                            (double)gf.CenterLatitude,
                            (double)gf.CenterLongitude);

                        var isInside = distance <= (double)gf.RadiusMeters;
                        var wasInside = lastEventByGeofence.TryGetValue(gf.Id, out var lastType) &&
                                        string.Equals(lastType, "Enter", StringComparison.OrdinalIgnoreCase);

                        if (isInside && !wasInside)
                        {
                            _logisticsDb.GeofenceEvents.Add(new GeofenceEvent
                            {
                                OrganizationId = organizationId,
                                TripId = tripId,
                                GeofenceId = gf.Id,
                                GpsPointId = point.Id,
                                EventType = "Enter",
                                DistanceMeters = decimal.Round((decimal)distance, 2),
                                OccurredAtUtc = point.RecordedAtUtc,
                                CreatedAtUtc = now
                            });
                            lastEventByGeofence[gf.Id] = "Enter";
                        }
                        else if (!isInside && wasInside)
                        {
                            _logisticsDb.GeofenceEvents.Add(new GeofenceEvent
                            {
                                OrganizationId = organizationId,
                                TripId = tripId,
                                GeofenceId = gf.Id,
                                GpsPointId = point.Id,
                                EventType = "Exit",
                                DistanceMeters = decimal.Round((decimal)distance, 2),
                                OccurredAtUtc = point.RecordedAtUtc,
                                CreatedAtUtc = now
                            });
                            lastEventByGeofence[gf.Id] = "Exit";
                        }
                    }

                    result.AcceptedCount++;
                    result.Results.Add(new BatchGpsPointResultDto
                    {
                        ClientOperationId = opId,
                        Outcome = "Applied",
                        GpsPointId = point.Id
                    });
                }
                else
                {
                    result.OutOfOrderCount++;
                    result.Results.Add(new BatchGpsPointResultDto
                    {
                        ClientOperationId = opId,
                        Outcome = "OutOfOrder",
                        GpsPointId = point.Id
                    });
                }

                await _logisticsDb.SaveChangesAsync(cancellationToken);
            }
        }

        public async Task<TripLiveTrackingDto?> GetTripLiveTrackingAsync(
            int tripId,
            int staleThresholdMinutes = 15,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            if (staleThresholdMinutes <= 0) staleThresholdMinutes = 15;

            var trip = await _logisticsDb.Trips
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.OrganizationId == tenant.OrganizationId && t.Id == tripId && !t.IsDeleted, cancellationToken);

            if (trip == null)
            {
                return null;
            }

            var state = await _logisticsDb.TripLiveTrackingStates
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.OrganizationId == tenant.OrganizationId && s.TripId == tripId, cancellationToken);

            if (state == null || !state.LatestRecordedAtUtc.HasValue)
            {
                return new TripLiveTrackingDto
                {
                    TripId = trip.Id,
                    TripNumber = trip.TripNumber,
                    TripStatus = trip.Status,
                    TrackingStatus = "Unknown"
                };
            }

            var isStale = string.Equals(state.TrackingStatus, "Stale", StringComparison.OrdinalIgnoreCase) ||
                          (DateTime.UtcNow - state.LatestRecordedAtUtc.Value) > TimeSpan.FromMinutes(staleThresholdMinutes);

            return new TripLiveTrackingDto
            {
                TripId = trip.Id,
                TripNumber = trip.TripNumber,
                TripStatus = trip.Status,
                TrackingStatus = isStale ? "Stale" : "Active",
                LatestLatitude = state.LatestLatitude,
                LatestLongitude = state.LatestLongitude,
                LatestSpeedKmh = state.LatestSpeedKmh,
                LatestRecordedAtUtc = state.LatestRecordedAtUtc,
                LastReceivedAtUtc = state.LastReceivedAtUtc,
                MarkedStaleAtUtc = state.MarkedStaleAtUtc
            };
        }

        public async Task<List<TripGpsPoint>> GetTripGpsTrailAsync(
            int tripId,
            int limit = 200,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var bounded = Math.Clamp(limit, 1, 1000);

            return await _logisticsDb.TripGpsPoints
                .AsNoTracking()
                .Where(p => p.OrganizationId == tenant.OrganizationId && p.TripId == tripId)
                .OrderByDescending(p => p.RecordedAtUtc)
                .Take(bounded)
                .ToListAsync(cancellationToken);
        }

        public async Task<List<GeofenceEvent>> GetTripGeofenceEventsAsync(
            int tripId,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            return await _logisticsDb.GeofenceEvents
                .AsNoTracking()
                .Where(e => e.OrganizationId == tenant.OrganizationId && e.TripId == tripId)
                .OrderByDescending(e => e.OccurredAtUtc)
                .ToListAsync(cancellationToken);
        }

        public async Task<Geofence> CreateGeofenceAsync(CreateGeofenceDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            if (dto.CenterLatitude < -90m || dto.CenterLatitude > 90m ||
                dto.CenterLongitude < -180m || dto.CenterLongitude > 180m)
            {
                throw new ArgumentException("Geofence coordinates are out of valid range.");
            }

            if (dto.RadiusMeters <= 0m || dto.RadiusMeters > 100000m)
            {
                throw new ArgumentException("Geofence radius must be between 1 and 100000 meters.");
            }

            if (dto.LocationId.HasValue)
            {
                var locExists = await _logisticsDb.Locations
                    .AsNoTracking()
                    .AnyAsync(l => l.OrganizationId == tenant.OrganizationId && l.Id == dto.LocationId.Value && !l.IsDeleted, cancellationToken);
                if (!locExists)
                {
                    throw new InvalidOperationException("Referenced LocationId was not found in this organization.");
                }
            }

            var gf = new Geofence
            {
                OrganizationId = tenant.OrganizationId,
                LocationId = dto.LocationId,
                Name = dto.Name.Trim(),
                CenterLatitude = decimal.Round(dto.CenterLatitude, 6),
                CenterLongitude = decimal.Round(dto.CenterLongitude, 6),
                RadiusMeters = decimal.Round(dto.RadiusMeters, 2),
                IsActive = true,
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier()
            };

            _logisticsDb.Geofences.Add(gf);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return gf;
        }

        public async Task<List<Geofence>> GetGeofencesAsync(CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            return await _logisticsDb.Geofences
                .AsNoTracking()
                .Where(g => g.OrganizationId == tenant.OrganizationId && !g.IsDeleted)
                .OrderBy(g => g.Name)
                .ToListAsync(cancellationToken);
        }

        public async Task<int> DetectAndMarkStaleTripsForOrganizationAsync(
            int organizationId,
            int staleThresholdMinutes = 15,
            CancellationToken cancellationToken = default)
        {
            if (organizationId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(organizationId));
            }

            if (staleThresholdMinutes <= 0) staleThresholdMinutes = 15;
            var cutoff = DateTime.UtcNow.AddMinutes(-staleThresholdMinutes);
            var now = DateTime.UtcNow;

            var staleCandidates = await (
                from state in _logisticsDb.TripLiveTrackingStates
                join trip in _logisticsDb.Trips on new { state.OrganizationId, state.TripId } equals new { trip.OrganizationId, TripId = trip.Id }
                where state.OrganizationId == organizationId
                      && trip.OrganizationId == organizationId
                      && !trip.IsDeleted
                      && trip.Status == TripStatusWorkflow.Statuses.InTransit
                      && state.TrackingStatus == "Active"
                      && state.LatestRecordedAtUtc != null
                      && state.LatestRecordedAtUtc < cutoff
                select state)
                .ToListAsync(cancellationToken);

            foreach (var state in staleCandidates)
            {
                state.TrackingStatus = "Stale";
                state.MarkedStaleAtUtc = now;
                state.RowVersion += 1;
            }

            if (staleCandidates.Count > 0)
            {
                await _logisticsDb.SaveChangesAsync(cancellationToken);
            }

            return staleCandidates.Count;
        }

        private async Task<LogisticsDriverProfile> ResolveAuthenticatedDriverAsync(int organizationId, CancellationToken cancellationToken)
        {
            var principal = _httpContextAccessor.HttpContext?.User
                ?? throw new UnauthorizedAccessException("Authenticated driver context is required.");

            var employeeId = CurrentUserHelper.GetEmployeeId(principal);
            if (string.IsNullOrWhiteSpace(employeeId))
            {
                throw new UnauthorizedAccessException("Authenticated EmployeeId claim is required for driver operations.");
            }

            var driver = await _logisticsDb.DriverProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(d =>
                    d.OrganizationId == organizationId &&
                    !d.IsDeleted &&
                    d.IsActive &&
                    d.HrmsEmployeeId == employeeId,
                    cancellationToken)
                ?? throw new UnauthorizedAccessException("No active Logistics driver profile is linked to this employee.");

            if (!string.Equals(driver.OperationalStatus, "Active", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(driver.OperationalStatus, "AVAILABLE", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(driver.OperationalStatus, "ON_DUTY", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(driver.OperationalStatus, "ON_TRIP", StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException("Driver profile is not Active.");
            }

            return driver;
        }

        private static string? ValidateGpsPoint(GpsPointInputDto p)
        {
            if (p.Latitude < -90m || p.Latitude > 90m)
                return "Latitude must be between -90 and 90.";
            if (p.Longitude < -180m || p.Longitude > 180m)
                return "Longitude must be between -180 and 180.";
            if (p.Latitude == 0m && p.Longitude == 0m)
                return "Coordinates (0, 0) are not valid.";
            if (p.SpeedKmh.HasValue && (p.SpeedKmh.Value < 0m || p.SpeedKmh.Value > 300m))
                return "SpeedKmh must be between 0 and 300.";
            if (p.HeadingDegrees.HasValue && (p.HeadingDegrees.Value < 0m || p.HeadingDegrees.Value > 360m))
                return "HeadingDegrees must be between 0 and 360.";
            if (p.AccuracyMeters.HasValue && p.AccuracyMeters.Value < 0m)
                return "AccuracyMeters cannot be negative.";

            var utc = NormalizeUtc(p.RecordedAtUtc);
            if (utc < new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc) || utc > DateTime.UtcNow.AddMinutes(5))
                return "RecordedAtUtc is outside the allowed time window.";

            return null;
        }

        private static DateTime NormalizeUtc(DateTime dt) =>
            dt.Kind == DateTimeKind.Utc ? dt : dt.ToUniversalTime();

        public static double ComputeHaversineMeters(double lat1, double lon1, double lat2, double lon2)
        {
            const double earthRadiusMeters = 6371000.0;
            var dLat = (lat2 - lat1) * Math.PI / 180.0;
            var dLon = (lon2 - lon1) * Math.PI / 180.0;
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                    Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                    Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return earthRadiusMeters * c;
        }
    }
}
