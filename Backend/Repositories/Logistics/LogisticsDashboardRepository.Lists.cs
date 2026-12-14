using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Repositories.Logistics
{
    public partial class LogisticsDashboardRepository
    {
        public async Task<DashboardActiveOperationsDto> GetActiveOperationsAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var topFilter = ClonePagedFilter(filter, 1, Math.Min(filter.PageSize, 25));

            var activeTrips = (await GetTripsListAsync(organizationId, effectiveBranchId, topFilter, "active", ct)).Data;
            var activeDispatches = (await GetDispatchesListAsync(organizationId, effectiveBranchId, topFilter, "active", ct)).Data;
            var pendingDispatches = (await GetDispatchesListAsync(organizationId, effectiveBranchId, topFilter, "pending", ct)).Data;
            var delayedTrips = (await GetTripsListAsync(organizationId, effectiveBranchId, topFilter, "delayed", ct)).Data;
            var pendingDeliveries = (await GetDeliveriesListAsync(organizationId, effectiveBranchId, topFilter, "pending", ct)).Data;
            var vehicleStatuses = (await GetFleetVehiclesListAsync(organizationId, effectiveBranchId, topFilter, "all", ct)).Data;
            var driverStatuses = (await GetDriversListAsync(organizationId, effectiveBranchId, topFilter, "all", ct)).Data;

            return new DashboardActiveOperationsDto
            {
                ActiveTrips = activeTrips,
                ActiveDispatches = activeDispatches,
                PendingDispatches = pendingDispatches,
                DelayedTrips = delayedTrips,
                PendingDeliveries = pendingDeliveries,
                VehicleStatuses = vehicleStatuses,
                DriverStatuses = driverStatuses,
                GeneratedAt = DateTime.UtcNow
            };
        }

        public async Task<DashboardPagedResponseDto<DashboardTripItemDto>> GetTripsListAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            string mode,
            CancellationToken ct = default)
        {
            var nowUtc = DateTime.UtcNow;
            var query = BuildTripsQuery(organizationId, effectiveBranchId, filter);

            query = mode switch
            {
                "active" => query.Where(t => ActiveTripStatuses.Contains(t.TripStatus)),
                "delayed" => query.Where(t => t.TripStatus != "CANCELLED" &&
                                              (t.TripStatus == "DELAYED" ||
                                               (t.ExpectedArrivalDate.HasValue &&
                                                ((t.ActualArrivalDate.HasValue && t.ActualArrivalDate.Value > t.ExpectedArrivalDate.Value) ||
                                                 (!t.ActualArrivalDate.HasValue && t.TripStatus != "COMPLETED" && t.ExpectedArrivalDate.Value < nowUtc))))),
                "completed" => query.Where(t => t.TripStatus == "COMPLETED"),
                _ => query
            };

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                query = query.Where(t =>
                    t.TripNumber.ToLower().Contains(term) ||
                    (t.DelayReason != null && t.DelayReason.ToLower().Contains(term)));
            }

            bool desc = !string.Equals(filter.SortDirection, "asc", StringComparison.OrdinalIgnoreCase);
            var sort = (filter.SortBy ?? "tripdate").Trim().ToLowerInvariant();
            query = sort switch
            {
                "tripdate" or "createdat" => desc ? query.OrderByDescending(t => t.TripDate).ThenByDescending(t => t.Id) : query.OrderBy(t => t.TripDate).ThenBy(t => t.Id),
                "tripnumber" => desc ? query.OrderByDescending(t => t.TripNumber) : query.OrderBy(t => t.TripNumber),
                "status" or "tripstatus" => desc ? query.OrderByDescending(t => t.TripStatus).ThenByDescending(t => t.Id) : query.OrderBy(t => t.TripStatus).ThenBy(t => t.Id),
                "expectedarrivaldate" => desc ? query.OrderByDescending(t => t.ExpectedArrivalDate).ThenByDescending(t => t.Id) : query.OrderBy(t => t.ExpectedArrivalDate).ThenBy(t => t.Id),
                _ => throw new ArgumentException($"Invalid SortBy field '{filter.SortBy}' for trips.")
            };

            var totalRecords = await query.CountAsync(ct);
            var pageRows = await query
                .Skip((filter.PageNumber - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .Select(t => new
                {
                    t.Id,
                    t.TripNumber,
                    t.TripDate,
                    t.BranchId,
                    t.OriginLocationId,
                    t.DestinationLocationId,
                    t.VehicleId,
                    t.DriverProfileId,
                    t.TripStatus,
                    t.ScheduledStartDate,
                    t.ActualStartDate,
                    t.ExpectedArrivalDate,
                    t.ActualArrivalDate,
                    t.DelayReason,
                    t.PlannedDistanceKm,
                    t.ActualDistanceKm
                })
                .ToListAsync(ct);

            var branchMap = await LoadBranchesMapAsync(organizationId, ct);
            var locMap = await LoadLocationsMapAsync(organizationId, ct);
            var vehMap = await LoadVehicleNumbersMapAsync(organizationId, ct);
            var drvMap = await LoadDriverNamesMapAsync(organizationId, ct);

            var tripIds = pageRows.Select(r => r.Id).ToList();
            var shipmentCounts = tripIds.Count == 0
                ? new Dictionary<int, int>()
                : await _context.LogisticsShipments.AsNoTracking()
                    .Where(s => s.OrganizationId == organizationId && !s.IsDeleted && s.TripId.HasValue && tripIds.Contains(s.TripId.Value))
                    .GroupBy(s => s.TripId!.Value)
                    .Select(g => new { TripId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.TripId, x => x.Count, ct);

            var items = pageRows.Select(r => new DashboardTripItemDto
            {
                TripId = r.Id,
                TripNumber = r.TripNumber,
                TripDate = r.TripDate,
                BranchId = r.BranchId,
                BranchName = r.BranchId.HasValue && branchMap.TryGetValue(r.BranchId.Value, out var bn) ? bn.Name : null,
                VehicleId = r.VehicleId,
                VehicleNumber = r.VehicleId.HasValue && vehMap.TryGetValue(r.VehicleId.Value, out var vn) ? vn : null,
                DriverId = r.DriverProfileId,
                DriverName = r.DriverProfileId.HasValue && drvMap.TryGetValue(r.DriverProfileId.Value, out var dn) ? dn : null,
                OriginName = r.OriginLocationId.HasValue && locMap.TryGetValue(r.OriginLocationId.Value, out var ol) ? ol.Name : null,
                DestinationName = r.DestinationLocationId.HasValue && locMap.TryGetValue(r.DestinationLocationId.Value, out var dl) ? dl.Name : null,
                TripStatus = r.TripStatus,
                ScheduledStartDate = r.ScheduledStartDate,
                ActualStartDate = r.ActualStartDate,
                ExpectedArrivalDate = r.ExpectedArrivalDate,
                ActualArrivalDate = r.ActualArrivalDate,
                IsDelayed = r.TripStatus == "DELAYED" ||
                            (r.TripStatus != "CANCELLED" && r.ExpectedArrivalDate.HasValue &&
                             ((r.ActualArrivalDate.HasValue && r.ActualArrivalDate.Value > r.ExpectedArrivalDate.Value) ||
                              (!r.ActualArrivalDate.HasValue && r.TripStatus != "COMPLETED" && r.ExpectedArrivalDate.Value < nowUtc))),
                DelayReason = r.DelayReason,
                PlannedDistanceKm = r.PlannedDistanceKm,
                ActualDistanceKm = r.ActualDistanceKm,
                LinkedShipmentCount = shipmentCounts.TryGetValue(r.Id, out var sc) ? sc : 0
            }).ToList();

            return BuildPagedResponse("Trips retrieved successfully", items, totalRecords, filter);
        }

        public async Task<DashboardTripOverviewDto?> GetTripOverviewAsync(
            int organizationId,
            int? effectiveBranchId,
            int tripId,
            CancellationToken ct = default)
        {
            var tripNo = await BuildTripsQuery(organizationId, effectiveBranchId, new LogisticsDashboardFilterDto())
                .Where(t => t.Id == tripId)
                .Select(t => t.TripNumber)
                .FirstOrDefaultAsync(ct);

            if (tripNo == null) return null;

            var tripDto = (await GetTripsListAsync(
                organizationId,
                effectiveBranchId,
                new LogisticsDashboardFilterDto { Search = tripNo, PageNumber = 1, PageSize = 20 },
                "all",
                ct)).Data.FirstOrDefault(x => x.TripId == tripId);

            if (tripDto == null) return null;

            var linkedShipments = (await GetDispatchesListAsync(
                organizationId,
                effectiveBranchId,
                new LogisticsDashboardFilterDto { Search = tripNo, PageNumber = 1, PageSize = 50 },
                "all",
                ct)).Data.Where(d => d.TripId == tripId).ToList();

            var shipIds = linkedShipments.Select(s => s.DispatchId).ToList();
            var timeline = shipIds.Count == 0
                ? new List<DashboardActivityDto>()
                : await _context.LogisticsShipmentStatusHistory.AsNoTracking()
                    .Where(h => h.OrganizationId == organizationId && shipIds.Contains(h.ShipmentId))
                    .OrderByDescending(h => h.ChangedAt)
                    .Take(30)
                    .Select(h => new DashboardActivityDto
                    {
                        EventType = "SHIPMENT_" + h.NewStatus,
                        ReferenceId = h.ShipmentId,
                        ReferenceNumber = h.LocationName ?? $"SHIP-{h.ShipmentId}",
                        Description = string.IsNullOrWhiteSpace(h.Remarks)
                            ? $"Shipment status changed from {h.PreviousStatus ?? "N/A"} to {h.NewStatus}"
                            : h.Remarks,
                        EventDateTime = h.ChangedAt,
                        Actor = h.ChangedBy,
                        BranchId = tripDto.BranchId,
                        BranchName = tripDto.BranchName,
                        Status = h.NewStatus
                    })
                    .ToListAsync(ct);

            return new DashboardTripOverviewDto
            {
                Trip = tripDto,
                LinkedDispatches = linkedShipments,
                TimelineEvents = timeline
            };
        }

        public async Task<DashboardPagedResponseDto<DashboardDispatchItemDto>> GetDispatchesListAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            string mode,
            CancellationToken ct = default)
        {
            var nowUtc = DateTime.UtcNow;
            var query = BuildShipmentsQuery(organizationId, effectiveBranchId, filter, applyDeliveryFilter: false);

            query = mode switch
            {
                "active" => query.Where(s => ActiveDispatchStatuses.Contains(s.ShipmentStatus)),
                "pending" => query.Where(s => PendingDispatchStatuses.Contains(s.ShipmentStatus)),
                _ => query
            };

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                query = query.Where(s =>
                    s.ShipmentNumber.ToLower().Contains(term) ||
                    (s.OriginName != null && s.OriginName.ToLower().Contains(term)) ||
                    (s.DestinationName != null && s.DestinationName.ToLower().Contains(term)) ||
                    (s.Trip != null && s.Trip.TripNumber.ToLower().Contains(term)) ||
                    (s.Customer != null && s.Customer.CustomerName.ToLower().Contains(term)));
            }

            bool desc = !string.Equals(filter.SortDirection, "asc", StringComparison.OrdinalIgnoreCase);
            var sort = (filter.SortBy ?? "lastupdated").Trim().ToLowerInvariant();
            query = sort switch
            {
                "lastupdated" or "bookingdate" => desc
                    ? query.OrderByDescending(s => s.LastStatusUpdatedAt).ThenByDescending(s => s.Id)
                    : query.OrderBy(s => s.LastStatusUpdatedAt).ThenBy(s => s.Id),
                "dispatchnumber" or "shipmentnumber" => desc ? query.OrderByDescending(s => s.ShipmentNumber) : query.OrderBy(s => s.ShipmentNumber),
                "dispatchedat" => desc ? query.OrderByDescending(s => s.DispatchedAt).ThenByDescending(s => s.Id) : query.OrderBy(s => s.DispatchedAt).ThenBy(s => s.Id),
                "status" or "dispatchstatus" => desc ? query.OrderByDescending(s => s.ShipmentStatus).ThenByDescending(s => s.Id) : query.OrderBy(s => s.ShipmentStatus).ThenBy(s => s.Id),
                _ => throw new ArgumentException($"Invalid SortBy field '{filter.SortBy}' for dispatches.")
            };

            var totalRecords = await query.CountAsync(ct);
            var rows = await query
                .Skip((filter.PageNumber - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .Select(s => new
                {
                    s.Id,
                    s.ShipmentNumber,
                    s.BookingId,
                    s.TripId,
                    TripNumber = s.Trip != null ? s.Trip.TripNumber : null,
                    s.CustomerId,
                    CustomerName = s.Customer != null ? s.Customer.CustomerName : null,
                    s.BranchId,
                    s.VehicleId,
                    s.DriverProfileId,
                    s.OriginName,
                    s.DestinationName,
                    s.BookingDate,
                    s.DispatchedAt,
                    s.ExpectedDeliveryDate,
                    s.ActualDeliveryDate,
                    s.ShipmentStatus,
                    s.DeliveryStatus,
                    s.DelayReason,
                    s.LastStatusUpdatedAt
                })
                .ToListAsync(ct);

            var branchMap = await LoadBranchesMapAsync(organizationId, ct);
            var vehMap = await LoadVehicleNumbersMapAsync(organizationId, ct);
            var drvMap = await LoadDriverNamesMapAsync(organizationId, ct);

            var items = rows.Select(r => new DashboardDispatchItemDto
            {
                DispatchId = r.Id,
                DispatchNumber = r.ShipmentNumber,
                BookingId = r.BookingId,
                TripId = r.TripId,
                TripNumber = r.TripNumber,
                CustomerId = r.CustomerId,
                CustomerName = r.CustomerName,
                BranchId = r.BranchId,
                BranchName = r.BranchId.HasValue && branchMap.TryGetValue(r.BranchId.Value, out var bn) ? bn.Name : null,
                VehicleId = r.VehicleId,
                VehicleNumber = r.VehicleId.HasValue && vehMap.TryGetValue(r.VehicleId.Value, out var vn) ? vn : null,
                DriverId = r.DriverProfileId,
                DriverName = r.DriverProfileId.HasValue && drvMap.TryGetValue(r.DriverProfileId.Value, out var dn) ? dn : null,
                Origin = r.OriginName,
                Destination = r.DestinationName,
                BookingDate = r.BookingDate,
                DispatchedAt = r.DispatchedAt,
                ExpectedDeliveryDate = r.ExpectedDeliveryDate,
                ActualDeliveryDate = r.ActualDeliveryDate,
                DispatchStatus = r.ShipmentStatus,
                DeliveryStatus = r.DeliveryStatus,
                IsDelayed = r.DeliveryStatus == "DELAYED" ||
                            (r.ShipmentStatus != "CANCELLED" && r.ExpectedDeliveryDate.HasValue &&
                             ((r.ActualDeliveryDate.HasValue && r.ActualDeliveryDate.Value > r.ExpectedDeliveryDate.Value) ||
                              (!r.ActualDeliveryDate.HasValue && !CompletedDispatchStatuses.Contains(r.ShipmentStatus) && r.ExpectedDeliveryDate.Value < nowUtc))),
                DelayReason = r.DelayReason,
                LastStatusUpdatedAt = r.LastStatusUpdatedAt
            }).ToList();

            return BuildPagedResponse("Dispatches retrieved successfully", items, totalRecords, filter);
        }

        public async Task<DashboardDispatchOverviewDto?> GetDispatchOverviewAsync(
            int organizationId,
            int? effectiveBranchId,
            int dispatchId,
            CancellationToken ct = default)
        {
            var shipNo = await BuildShipmentsQuery(organizationId, effectiveBranchId, new LogisticsDashboardFilterDto(), applyDeliveryFilter: false)
                .Where(s => s.Id == dispatchId)
                .Select(s => s.ShipmentNumber)
                .FirstOrDefaultAsync(ct);

            if (shipNo == null) return null;

            var item = (await GetDispatchesListAsync(
                organizationId,
                effectiveBranchId,
                new LogisticsDashboardFilterDto { Search = shipNo, PageNumber = 1, PageSize = 20 },
                "all",
                ct)).Data.FirstOrDefault(d => d.DispatchId == dispatchId);

            if (item == null) return null;

            var history = await _context.LogisticsShipmentStatusHistory.AsNoTracking()
                .Where(h => h.OrganizationId == organizationId && h.ShipmentId == dispatchId)
                .OrderByDescending(h => h.ChangedAt)
                .Take(30)
                .Select(h => new DashboardActivityDto
                {
                    EventType = "STATUS_CHANGE_" + h.NewStatus,
                    ReferenceId = h.ShipmentId,
                    ReferenceNumber = shipNo,
                    Description = string.IsNullOrWhiteSpace(h.Remarks)
                        ? $"Status changed from {h.PreviousStatus ?? "N/A"} to {h.NewStatus}"
                        : h.Remarks,
                    EventDateTime = h.ChangedAt,
                    Actor = h.ChangedBy,
                    BranchId = item.BranchId,
                    BranchName = item.BranchName,
                    Status = h.NewStatus
                })
                .ToListAsync(ct);

            var deliveryRows = await _context.LogisticsDeliveryRecords.AsNoTracking()
                .Where(dr => dr.OrganizationId == organizationId && !dr.IsDeleted && dr.ShipmentId == dispatchId)
                .OrderByDescending(dr => dr.DeliveredAt)
                .Select(dr => new DashboardDeliveryItemDto
                {
                    ShipmentId = item.DispatchId,
                    ShipmentNumber = item.DispatchNumber,
                    TripId = dr.TripId ?? item.TripId,
                    TripNumber = item.TripNumber,
                    CustomerId = item.CustomerId,
                    CustomerName = item.CustomerName,
                    BranchId = item.BranchId,
                    BranchName = item.BranchName,
                    Origin = item.Origin,
                    Destination = item.Destination,
                    DriverName = item.DriverName,
                    VehicleNumber = item.VehicleNumber,
                    ExpectedDeliveryDate = item.ExpectedDeliveryDate,
                    ActualDeliveryDate = dr.DeliveredAt ?? item.ActualDeliveryDate,
                    DeliveryStatus = item.DeliveryStatus,
                    ShipmentStatus = item.DispatchStatus,
                    DeliveryOutcome = dr.DeliveryOutcome,
                    DelayMinutes = dr.DelayMinutes,
                    DelayReason = dr.DelayReason ?? item.DelayReason,
                    IsOnTime = dr.IsOnTime
                })
                .ToListAsync(ct);

            return new DashboardDispatchOverviewDto
            {
                Dispatch = item,
                StatusHistory = history,
                DeliveryRecords = deliveryRows
            };
        }

        public async Task<DashboardPagedResponseDto<DashboardFleetVehicleItemDto>> GetFleetVehiclesListAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            string mode,
            CancellationToken ct = default)
        {
            var branchLocIds = await GetBranchLocationIdsAsync(organizationId, effectiveBranchId, ct);

            var query = _context.LogisticsVehicles.AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted);

            if (effectiveBranchId.HasValue)
                query = query.Where(v => v.HomeLocationId.HasValue && branchLocIds.Contains(v.HomeLocationId.Value));
            if (filter.VehicleId.HasValue)
                query = query.Where(v => v.Id == filter.VehicleId.Value);

            query = mode switch
            {
                "availability" => query.Where(v => v.IsActive && v.CurrentStatus == "AVAILABLE"),
                "in-transit" => query.Where(v => v.IsActive && v.CurrentStatus == "ON_TRIP"),
                _ => query
            };

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                query = query.Where(v =>
                    v.RegistrationNumber.ToLower().Contains(term) ||
                    v.VehicleCode.ToLower().Contains(term) ||
                    v.CurrentStatus.ToLower().Contains(term));
            }

            bool desc = !string.Equals(filter.SortDirection, "asc", StringComparison.OrdinalIgnoreCase);
            var sort = (filter.SortBy ?? "registrationnumber").Trim().ToLowerInvariant();
            query = sort switch
            {
                "registrationnumber" => desc ? query.OrderByDescending(v => v.RegistrationNumber) : query.OrderBy(v => v.RegistrationNumber),
                "status" or "currentstatus" => desc ? query.OrderByDescending(v => v.CurrentStatus).ThenBy(v => v.RegistrationNumber) : query.OrderBy(v => v.CurrentStatus).ThenBy(v => v.RegistrationNumber),
                "vehiclecode" => desc ? query.OrderByDescending(v => v.VehicleCode) : query.OrderBy(v => v.VehicleCode),
                _ => throw new ArgumentException($"Invalid SortBy field '{filter.SortBy}' for vehicles.")
            };

            var totalRecords = await query.CountAsync(ct);
            var rows = await query
                .Skip((filter.PageNumber - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .Select(v => new
                {
                    v.Id,
                    v.VehicleCode,
                    v.RegistrationNumber,
                    v.VehicleTypeId,
                    v.CurrentStatus,
                    v.StatusReason,
                    v.HomeLocationId,
                    v.IsActive
                })
                .ToListAsync(ct);

            var vtMap = await LoadVehicleTypeNamesMapAsync(organizationId, ct);
            var locMap = await LoadLocationsMapAsync(organizationId, ct);
            var branchMap = await LoadBranchesMapAsync(organizationId, ct);
            var assignments = await LoadActiveAssignmentsAsync(organizationId, ct);
            var drvMap = await LoadDriverNamesMapAsync(organizationId, ct);

            var pageVehicleIds = rows.Select(r => r.Id).ToList();
            var activeTripsByVehicle = pageVehicleIds.Count == 0
                ? new Dictionary<int, (int Count, string FirstTrip)>()
                : (await _context.LogisticsTrips.AsNoTracking()
                    .Where(t => t.OrganizationId == organizationId && !t.IsDeleted &&
                                t.VehicleId.HasValue && pageVehicleIds.Contains(t.VehicleId.Value) &&
                                ActiveTripStatuses.Contains(t.TripStatus))
                    .Select(t => new { VehicleId = t.VehicleId!.Value, t.TripNumber })
                    .ToListAsync(ct))
                    .GroupBy(x => x.VehicleId)
                    .ToDictionary(g => g.Key, g => (Count: g.Count(), FirstTrip: g.First().TripNumber));

            var assignByVehicle = assignments
                .GroupBy(a => a.VehicleId)
                .ToDictionary(g => g.Key, g => g.First().DriverProfileId);

            var items = rows.Select(r =>
            {
                LocationLookupRow? loc = r.HomeLocationId.HasValue && locMap.TryGetValue(r.HomeLocationId.Value, out var l) ? l : null;
                int? branchId = loc?.BranchId;
                bool hasAssign = assignByVehicle.TryGetValue(r.Id, out var drvId);
                bool hasActiveTrip = activeTripsByVehicle.TryGetValue(r.Id, out var tripInfo);

                return new DashboardFleetVehicleItemDto
                {
                    VehicleId = r.Id,
                    VehicleCode = r.VehicleCode,
                    RegistrationNumber = r.RegistrationNumber,
                    VehicleTypeName = r.VehicleTypeId.HasValue && vtMap.TryGetValue(r.VehicleTypeId.Value, out var vtn) ? vtn : null,
                    CurrentStatus = r.CurrentStatus,
                    StatusReason = r.StatusReason,
                    HomeLocationId = r.HomeLocationId,
                    HomeLocationName = loc?.Name,
                    BranchId = branchId,
                    BranchName = branchId.HasValue && branchMap.TryGetValue(branchId.Value, out var bn) ? bn.Name : null,
                    IsActive = r.IsActive,
                    IsAssignedToDriver = hasAssign,
                    AssignedDriverName = hasAssign && drvMap.TryGetValue(drvId, out var dn) ? dn : null,
                    ActiveTripCount = hasActiveTrip ? tripInfo.Count : 0,
                    ActiveTripNumber = hasActiveTrip ? tripInfo.FirstTrip : null
                };
            }).ToList();

            return BuildPagedResponse("Fleet vehicles retrieved successfully", items, totalRecords, filter);
        }

        public async Task<DashboardPagedResponseDto<FleetUtilizationItemDto>> GetFleetUtilizationAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var branchLocIds = await GetBranchLocationIdsAsync(organizationId, effectiveBranchId, ct);

            var vehQuery = _context.LogisticsVehicles.AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted);

            if (effectiveBranchId.HasValue)
                vehQuery = vehQuery.Where(v => v.HomeLocationId.HasValue && branchLocIds.Contains(v.HomeLocationId.Value));
            if (filter.VehicleId.HasValue)
                vehQuery = vehQuery.Where(v => v.Id == filter.VehicleId.Value);
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                vehQuery = vehQuery.Where(v => v.RegistrationNumber.ToLower().Contains(term));
            }

            var totalRecords = await vehQuery.CountAsync(ct);
            var vehRows = await vehQuery
                .OrderBy(v => v.RegistrationNumber)
                .Skip((filter.PageNumber - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .Select(v => new { v.Id, v.RegistrationNumber, v.VehicleTypeId, v.CurrentStatus })
                .ToListAsync(ct);

            var vtMap = await LoadVehicleTypeNamesMapAsync(organizationId, ct);
            var assignments = await LoadActiveAssignmentsAsync(organizationId, ct);
            var assignedIds = assignments.Select(a => a.VehicleId).ToHashSet();

            var vehIds = vehRows.Select(v => v.Id).ToList();
            var tripAgg = vehIds.Count == 0
                ? new Dictionary<int, (int Total, int Completed, decimal Distance)>()
                : (await BuildTripsQuery(organizationId, effectiveBranchId, filter)
                    .Where(t => t.VehicleId.HasValue && vehIds.Contains(t.VehicleId.Value) && t.TripStatus != "CANCELLED")
                    .GroupBy(t => t.VehicleId!.Value)
                    .Select(g => new
                    {
                        VehicleId = g.Key,
                        Total = g.Count(),
                        Completed = g.Count(t => t.TripStatus == "COMPLETED"),
                        Distance = g.Sum(t => t.ActualDistanceKm ?? t.PlannedDistanceKm)
                    })
                    .ToListAsync(ct))
                    .ToDictionary(x => x.VehicleId, x => (x.Total, x.Completed, x.Distance));

            var items = vehRows.Select(v =>
            {
                tripAgg.TryGetValue(v.Id, out var ta);
                return new FleetUtilizationItemDto
                {
                    VehicleId = v.Id,
                    RegistrationNumber = v.RegistrationNumber,
                    VehicleTypeName = v.VehicleTypeId.HasValue && vtMap.TryGetValue(v.VehicleTypeId.Value, out var vtn) ? vtn : null,
                    CurrentStatus = v.CurrentStatus,
                    TotalTripsInPeriod = ta.Total,
                    CompletedTripsInPeriod = ta.Completed,
                    TotalDistanceKm = Math.Round(ta.Distance, 2),
                    IsCurrentlyUtilized = v.CurrentStatus == "ON_TRIP" || assignedIds.Contains(v.Id)
                };
            }).ToList();

            return BuildPagedResponse("Fleet utilization retrieved successfully", items, totalRecords, filter);
        }

        public async Task<DashboardPagedResponseDto<FleetMaintenanceItemDto>> GetFleetMaintenanceAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default)
        {
            var branchLocIds = await GetBranchLocationIdsAsync(organizationId, effectiveBranchId, ct);

            var query = from m in _context.LogisticsVehicleMaintenance.AsNoTracking()
                        join v in _context.LogisticsVehicles.AsNoTracking() on m.VehicleId equals v.Id
                        where m.OrganizationId == organizationId && !m.IsDeleted
                              && v.OrganizationId == organizationId && !v.IsDeleted
                        select new { m.Id, m.MaintenanceCode, m.VehicleId, v.RegistrationNumber, v.HomeLocationId, VehicleStatus = v.CurrentStatus, m.MaintenanceType, m.ScheduledDate, m.CompletedDate, m.Status };

            if (effectiveBranchId.HasValue)
                query = query.Where(x => x.HomeLocationId.HasValue && branchLocIds.Contains(x.HomeLocationId.Value));
            if (filter.VehicleId.HasValue)
                query = query.Where(x => x.VehicleId == filter.VehicleId.Value);
            if (filter.FromDate.HasValue)
                query = query.Where(x => x.ScheduledDate >= filter.FromDate.Value.Date);
            if (filter.ToDate.HasValue)
                query = query.Where(x => x.ScheduledDate < filter.ToDate.Value.Date.AddDays(1));
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                query = query.Where(x => x.RegistrationNumber.ToLower().Contains(term) || x.MaintenanceCode.ToLower().Contains(term));
            }

            var totalRecords = await query.CountAsync(ct);
            var rows = await query
                .OrderByDescending(x => x.ScheduledDate)
                .ThenByDescending(x => x.Id)
                .Skip((filter.PageNumber - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .Select(x => new FleetMaintenanceItemDto
                {
                    MaintenanceId = x.Id,
                    MaintenanceCode = x.MaintenanceCode,
                    VehicleId = x.VehicleId,
                    RegistrationNumber = x.RegistrationNumber,
                    MaintenanceType = x.MaintenanceType,
                    ScheduledDate = x.ScheduledDate,
                    CompletedDate = x.CompletedDate,
                    Status = x.Status,
                    VehicleCurrentStatus = x.VehicleStatus
                })
                .ToListAsync(ct);

            return BuildPagedResponse("Fleet maintenance records retrieved successfully", rows, totalRecords, filter);
        }

        public async Task<DashboardPagedResponseDto<DashboardDriverItemDto>> GetDriversListAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            string mode,
            CancellationToken ct = default)
        {
            var branchLocIds = await GetBranchLocationIdsAsync(organizationId, effectiveBranchId, ct);
            var assignments = await LoadActiveAssignmentsAsync(organizationId, ct);
            var assignedDriverIds = assignments.Select(a => a.DriverProfileId).ToHashSet();

            var query = _context.LogisticsDriverProfiles.AsNoTracking()
                .Where(d => d.OrganizationId == organizationId && !d.IsDeleted);

            if (effectiveBranchId.HasValue)
                query = query.Where(d => d.HomeLocationId.HasValue && branchLocIds.Contains(d.HomeLocationId.Value));
            if (filter.DriverId.HasValue)
                query = query.Where(d => d.Id == filter.DriverId.Value);

            query = mode switch
            {
                "availability" => query.Where(d => d.IsActive && (d.AvailabilityStatus == "AVAILABLE" || d.AvailabilityStatus == "ON_DUTY")),
                "assigned" => query.Where(d => assignedDriverIds.Contains(d.Id)),
                "on-trip" => query.Where(d => d.IsActive && d.AvailabilityStatus == "ON_TRIP"),
                _ => query
            };

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                query = query.Where(d =>
                    d.DriverCode.ToLower().Contains(term) ||
                    d.EmployeeId.ToLower().Contains(term) ||
                    d.AvailabilityStatus.ToLower().Contains(term));
            }

            var totalRecords = await query.CountAsync(ct);
            var rows = await query
                .OrderBy(d => d.DriverCode)
                .Skip((filter.PageNumber - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .Select(d => new { d.Id, d.DriverCode, d.EmployeeId, d.HomeLocationId, d.AvailabilityStatus, d.IsActive })
                .ToListAsync(ct);

            var drvNames = await LoadDriverNamesMapAsync(organizationId, ct);
            var locMap = await LoadLocationsMapAsync(organizationId, ct);
            var branchMap = await LoadBranchesMapAsync(organizationId, ct);
            var vehMap = await LoadVehicleNumbersMapAsync(organizationId, ct);

            var driverIds = rows.Select(r => r.Id).ToList();
            var activeTripsByDriver = driverIds.Count == 0
                ? new Dictionary<int, string>()
                : (await _context.LogisticsTrips.AsNoTracking()
                    .Where(t => t.OrganizationId == organizationId && !t.IsDeleted &&
                                t.DriverProfileId.HasValue && driverIds.Contains(t.DriverProfileId.Value) &&
                                ActiveTripStatuses.Contains(t.TripStatus))
                    .Select(t => new { DriverId = t.DriverProfileId!.Value, t.TripNumber })
                    .ToListAsync(ct))
                    .GroupBy(x => x.DriverId)
                    .ToDictionary(g => g.Key, g => g.First().TripNumber);

            var assignByDriver = assignments
                .GroupBy(a => a.DriverProfileId)
                .ToDictionary(g => g.Key, g => g.First().VehicleId);

            var items = rows.Select(r =>
            {
                LocationLookupRow? loc = r.HomeLocationId.HasValue && locMap.TryGetValue(r.HomeLocationId.Value, out var l) ? l : null;
                int? branchId = loc?.BranchId;
                bool hasAssign = assignByDriver.TryGetValue(r.Id, out var vid);

                return new DashboardDriverItemDto
                {
                    DriverId = r.Id,
                    DriverCode = r.DriverCode,
                    EmployeeId = r.EmployeeId,
                    DriverName = drvNames.TryGetValue(r.Id, out var dn) ? dn : r.DriverCode,
                    AvailabilityStatus = r.AvailabilityStatus,
                    HomeLocationId = r.HomeLocationId,
                    HomeLocationName = loc?.Name,
                    BranchId = branchId,
                    BranchName = branchId.HasValue && branchMap.TryGetValue(branchId.Value, out var bn) ? bn.Name : null,
                    IsActive = r.IsActive,
                    HasActiveVehicleAssignment = hasAssign,
                    AssignedVehicleNumber = hasAssign && vehMap.TryGetValue(vid, out var vn) ? vn : null,
                    ActiveTripNumber = activeTripsByDriver.TryGetValue(r.Id, out var tn) ? tn : null
                };
            }).ToList();

            return BuildPagedResponse("Drivers retrieved successfully", items, totalRecords, filter);
        }

        public async Task<DashboardPagedResponseDto<DashboardDeliveryItemDto>> GetDeliveriesListAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            string mode,
            CancellationToken ct = default)
        {
            var nowUtc = DateTime.UtcNow;
            var query = BuildShipmentsQuery(organizationId, effectiveBranchId, filter, applyDeliveryFilter: true)
                .Where(s => s.ShipmentStatus != "CANCELLED");

            query = mode switch
            {
                "pending" => query.Where(s => s.DeliveryStatus != "FAILED" &&
                                              s.DeliveryStatus != "DELIVERED" &&
                                              s.DeliveryStatus != "IN_TRANSIT" &&
                                              !CompletedDispatchStatuses.Contains(s.ShipmentStatus) &&
                                              !ActiveDispatchStatuses.Contains(s.ShipmentStatus)),
                "delayed" => query.Where(s => s.DeliveryStatus == "DELAYED" ||
                                              (s.ExpectedDeliveryDate.HasValue &&
                                               ((s.ActualDeliveryDate.HasValue && s.ActualDeliveryDate.Value > s.ExpectedDeliveryDate.Value) ||
                                                (!s.ActualDeliveryDate.HasValue && !CompletedDispatchStatuses.Contains(s.ShipmentStatus) && s.DeliveryStatus != "FAILED" && s.ExpectedDeliveryDate.Value < nowUtc)))),
                "completed" => query.Where(s => s.DeliveryStatus != "FAILED" && (s.DeliveryStatus == "DELIVERED" || CompletedDispatchStatuses.Contains(s.ShipmentStatus))),
                _ => query
            };

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                query = query.Where(s =>
                    s.ShipmentNumber.ToLower().Contains(term) ||
                    (s.Customer != null && s.Customer.CustomerName.ToLower().Contains(term)) ||
                    (s.DestinationName != null && s.DestinationName.ToLower().Contains(term)));
            }

            var totalRecords = await query.CountAsync(ct);
            var rows = await query
                .OrderByDescending(s => s.ExpectedDeliveryDate ?? s.LastStatusUpdatedAt)
                .ThenByDescending(s => s.Id)
                .Skip((filter.PageNumber - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .Select(s => new
                {
                    s.Id,
                    s.ShipmentNumber,
                    s.TripId,
                    TripNumber = s.Trip != null ? s.Trip.TripNumber : null,
                    s.CustomerId,
                    CustomerName = s.Customer != null ? s.Customer.CustomerName : null,
                    s.BranchId,
                    s.OriginName,
                    s.DestinationName,
                    s.VehicleId,
                    s.DriverProfileId,
                    s.ExpectedDeliveryDate,
                    s.ActualDeliveryDate,
                    s.DeliveryStatus,
                    s.ShipmentStatus,
                    s.DelayReason
                })
                .ToListAsync(ct);

            var shipIds = rows.Select(r => r.Id).ToList();
            var recMap = shipIds.Count == 0
                ? new Dictionary<int, (string Outcome, int? DelayMinutes, bool IsOnTime, DateTime? DeliveredAt, string? DelayReason)>()
                : (await _context.LogisticsDeliveryRecords.AsNoTracking()
                    .Where(dr => dr.OrganizationId == organizationId && !dr.IsDeleted && shipIds.Contains(dr.ShipmentId))
                    .OrderByDescending(dr => dr.DeliveredAt)
                    .Select(dr => new { dr.ShipmentId, dr.DeliveryOutcome, dr.DelayMinutes, dr.IsOnTime, dr.DeliveredAt, dr.DelayReason })
                    .ToListAsync(ct))
                    .GroupBy(x => x.ShipmentId)
                    .ToDictionary(g => g.Key, g =>
                    {
                        var first = g.First();
                        return (Outcome: first.DeliveryOutcome, first.DelayMinutes, first.IsOnTime, first.DeliveredAt, first.DelayReason);
                    });

            var branchMap = await LoadBranchesMapAsync(organizationId, ct);
            var vehMap = await LoadVehicleNumbersMapAsync(organizationId, ct);
            var drvMap = await LoadDriverNamesMapAsync(organizationId, ct);

            var items = rows.Select(r =>
            {
                bool hasRec = recMap.TryGetValue(r.Id, out var rec);
                DateTime? actualDel = hasRec ? (rec.DeliveredAt ?? r.ActualDeliveryDate) : r.ActualDeliveryDate;
                int? delayMins = hasRec && rec.DelayMinutes.HasValue
                    ? rec.DelayMinutes
                    : (r.ExpectedDeliveryDate.HasValue && actualDel.HasValue && actualDel.Value > r.ExpectedDeliveryDate.Value
                        ? (int)Math.Round((actualDel.Value - r.ExpectedDeliveryDate.Value).TotalMinutes)
                        : (r.ExpectedDeliveryDate.HasValue && !actualDel.HasValue && nowUtc > r.ExpectedDeliveryDate.Value
                            ? (int)Math.Round((nowUtc - r.ExpectedDeliveryDate.Value).TotalMinutes)
                            : null));

                bool? isOnTime = hasRec
                    ? rec.IsOnTime
                    : (r.ExpectedDeliveryDate.HasValue && actualDel.HasValue
                        ? actualDel.Value <= r.ExpectedDeliveryDate.Value
                        : null);

                return new DashboardDeliveryItemDto
                {
                    ShipmentId = r.Id,
                    ShipmentNumber = r.ShipmentNumber,
                    TripId = r.TripId,
                    TripNumber = r.TripNumber,
                    CustomerId = r.CustomerId,
                    CustomerName = r.CustomerName,
                    BranchId = r.BranchId,
                    BranchName = r.BranchId.HasValue && branchMap.TryGetValue(r.BranchId.Value, out var bn) ? bn.Name : null,
                    Origin = r.OriginName,
                    Destination = r.DestinationName,
                    DriverName = r.DriverProfileId.HasValue && drvMap.TryGetValue(r.DriverProfileId.Value, out var dn) ? dn : null,
                    VehicleNumber = r.VehicleId.HasValue && vehMap.TryGetValue(r.VehicleId.Value, out var vn) ? vn : null,
                    ExpectedDeliveryDate = r.ExpectedDeliveryDate,
                    ActualDeliveryDate = actualDel,
                    DeliveryStatus = r.DeliveryStatus,
                    ShipmentStatus = r.ShipmentStatus,
                    DeliveryOutcome = hasRec ? rec.Outcome : null,
                    DelayMinutes = delayMins,
                    DelayReason = hasRec ? (rec.DelayReason ?? r.DelayReason) : r.DelayReason,
                    IsOnTime = isOnTime
                };
            }).ToList();

            return BuildPagedResponse("Deliveries retrieved successfully", items, totalRecords, filter);
        }
    }
}
