using System.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Repositories.Logistics
{
    public partial class LogisticsDashboardRepository
    {
        private IQueryable<LogisticsTrip> BuildTripsQuery(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter)
        {
            var query = _context.LogisticsTrips.AsNoTracking()
                .Where(t => t.OrganizationId == organizationId && !t.IsDeleted);

            if (effectiveBranchId.HasValue)
                query = query.Where(t => t.BranchId == effectiveBranchId.Value);
            if (filter.FromDate.HasValue)
                query = query.Where(t => t.TripDate >= filter.FromDate.Value.Date);
            if (filter.ToDate.HasValue)
                query = query.Where(t => t.TripDate < filter.ToDate.Value.Date.AddDays(1));
            if (!string.IsNullOrWhiteSpace(filter.TripStatus))
            {
                var ts = filter.TripStatus.Trim().ToUpperInvariant();
                query = query.Where(t => t.TripStatus == ts);
            }
            if (filter.DriverId.HasValue)
                query = query.Where(t => t.DriverProfileId == filter.DriverId.Value);
            if (filter.VehicleId.HasValue)
                query = query.Where(t => t.VehicleId == filter.VehicleId.Value);
            if (filter.CustomerId.HasValue)
                query = query.Where(t => t.Booking != null && t.Booking.CustomerId == filter.CustomerId.Value);

            return query;
        }

        private IQueryable<LogisticsShipment> BuildShipmentsQuery(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            bool applyDeliveryFilter)
        {
            var query = _context.LogisticsShipments.AsNoTracking()
                .Where(s => s.OrganizationId == organizationId && !s.IsDeleted);

            if (effectiveBranchId.HasValue)
                query = query.Where(s => s.BranchId == effectiveBranchId.Value);
            if (filter.FromDate.HasValue)
                query = query.Where(s => s.BookingDate >= filter.FromDate.Value.Date);
            if (filter.ToDate.HasValue)
                query = query.Where(s => s.BookingDate < filter.ToDate.Value.Date.AddDays(1));
            if (!string.IsNullOrWhiteSpace(filter.DispatchStatus))
            {
                var ds = filter.DispatchStatus.Trim().ToUpperInvariant();
                query = query.Where(s => s.ShipmentStatus == ds);
            }
            if (applyDeliveryFilter && !string.IsNullOrWhiteSpace(filter.DeliveryStatus))
            {
                var del = filter.DeliveryStatus.Trim().ToUpperInvariant();
                query = query.Where(s => s.DeliveryStatus == del);
            }
            if (filter.DriverId.HasValue)
                query = query.Where(s => s.DriverProfileId == filter.DriverId.Value);
            if (filter.VehicleId.HasValue)
                query = query.Where(s => s.VehicleId == filter.VehicleId.Value);
            if (filter.CustomerId.HasValue)
                query = query.Where(s => s.CustomerId == filter.CustomerId.Value);

            return query;
        }

        private async Task<TripCounts> ComputeTripCountsAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            DateTime todayStart,
            DateTime tomorrowStart,
            DateTime nowUtc,
            CancellationToken ct)
        {
            var rows = await BuildTripsQuery(organizationId, effectiveBranchId, filter)
                .Select(t => new { t.Id, t.TripStatus, t.CreatedAt, t.ExpectedArrivalDate, t.ActualArrivalDate })
                .ToListAsync(ct);

            var inProgressIds = rows.Where(t => InProgressTripStatuses.Contains(t.TripStatus)).Select(t => t.Id).ToList();
            var tripsWithOpenShipments = inProgressIds.Count == 0
                ? new HashSet<int>()
                : (await _context.LogisticsShipments.AsNoTracking()
                    .Where(s => s.OrganizationId == organizationId && !s.IsDeleted &&
                                s.TripId.HasValue && inProgressIds.Contains(s.TripId.Value) &&
                                s.ShipmentStatus != "CANCELLED" && !CompletedDispatchStatuses.Contains(s.ShipmentStatus))
                    .Select(s => s.TripId!.Value)
                    .Distinct()
                    .ToListAsync(ct))
                    .ToHashSet();

            int total = rows.Count;
            int createdToday = rows.Count(t => t.CreatedAt >= todayStart && t.CreatedAt < tomorrowStart);
            int pending = rows.Count(t => t.TripStatus == "PLANNED");
            int inProgress = rows.Count(t => InProgressTripStatuses.Contains(t.TripStatus));
            int completed = rows.Count(t => t.TripStatus == "COMPLETED");
            int cancelled = rows.Count(t => t.TripStatus == "CANCELLED");
            int active = pending + inProgress;
            int delayed = rows.Count(t => t.TripStatus != "CANCELLED" &&
                                          (t.TripStatus == "DELAYED" ||
                                           (t.ExpectedArrivalDate.HasValue &&
                                            ((t.ActualArrivalDate.HasValue && t.ActualArrivalDate.Value > t.ExpectedArrivalDate.Value) ||
                                             (!t.ActualArrivalDate.HasValue && t.TripStatus != "COMPLETED" && t.ExpectedArrivalDate.Value < nowUtc)))));
            int awaitingDelivery = rows.Count(t => InProgressTripStatuses.Contains(t.TripStatus) &&
                                                   (!t.ActualArrivalDate.HasValue || tripsWithOpenShipments.Contains(t.Id)));

            return new TripCounts(total, createdToday, active, inProgress, pending, completed, cancelled, delayed, awaitingDelivery);
        }

        private async Task<DispatchCounts> ComputeDispatchCountsAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            DateTime todayStart,
            DateTime tomorrowStart,
            DateTime nowUtc,
            CancellationToken ct)
        {
            var rows = await BuildShipmentsQuery(organizationId, effectiveBranchId, filter, applyDeliveryFilter: false)
                .Select(s => new { s.Id, s.ShipmentStatus, s.DeliveryStatus, s.DispatchedAt, s.ExpectedDeliveryDate, s.ActualDeliveryDate, s.VehicleId, s.DriverProfileId })
                .ToListAsync(ct);

            int total = rows.Count;
            int pending = rows.Count(s => PendingDispatchStatuses.Contains(s.ShipmentStatus));
            int dispatchedToday = rows.Count(s => s.ShipmentStatus != "CANCELLED" && s.DispatchedAt.HasValue && s.DispatchedAt.Value >= todayStart && s.DispatchedAt.Value < tomorrowStart);
            int active = rows.Count(s => ActiveDispatchStatuses.Contains(s.ShipmentStatus));
            int completed = rows.Count(s => CompletedDispatchStatuses.Contains(s.ShipmentStatus));
            int cancelled = rows.Count(s => s.ShipmentStatus == "CANCELLED");
            int delayed = rows.Count(s => s.ShipmentStatus != "CANCELLED" &&
                                          (s.DeliveryStatus == "DELAYED" ||
                                           (s.ExpectedDeliveryDate.HasValue &&
                                            ((s.ActualDeliveryDate.HasValue && s.ActualDeliveryDate.Value > s.ExpectedDeliveryDate.Value) ||
                                             (!s.ActualDeliveryDate.HasValue && !CompletedDispatchStatuses.Contains(s.ShipmentStatus) && s.ExpectedDeliveryDate.Value < nowUtc)))));
            int awaitingAssign = rows.Count(s => (s.ShipmentStatus == "PENDING" || s.ShipmentStatus == "BOOKED") && (!s.VehicleId.HasValue || !s.DriverProfileId.HasValue));

            return new DispatchCounts(total, pending, dispatchedToday, active, completed, cancelled, delayed, awaitingAssign);
        }

        private async Task<DeliveryCounts> ComputeDeliveryCountsAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsDashboardFilterDto filter,
            DateTime nowUtc,
            CancellationToken ct)
        {
            var ships = await BuildShipmentsQuery(organizationId, effectiveBranchId, filter, applyDeliveryFilter: true)
                .Where(s => s.ShipmentStatus != "CANCELLED")
                .Select(s => new { s.Id, s.ShipmentStatus, s.DeliveryStatus, s.ExpectedDeliveryDate, s.ActualDeliveryDate })
                .ToListAsync(ct);

            var shipIds = ships.Select(s => s.Id).ToList();
            var recordsByShip = shipIds.Count == 0
                ? new Dictionary<int, (string Outcome, int? DelayMinutes, bool IsOnTime, DateTime? DeliveredAt)>()
                : (await _context.LogisticsDeliveryRecords.AsNoTracking()
                    .Where(dr => dr.OrganizationId == organizationId && !dr.IsDeleted && shipIds.Contains(dr.ShipmentId))
                    .OrderByDescending(dr => dr.DeliveredAt)
                    .Select(dr => new { dr.ShipmentId, dr.DeliveryOutcome, dr.DelayMinutes, dr.IsOnTime, dr.DeliveredAt })
                    .ToListAsync(ct))
                    .GroupBy(x => x.ShipmentId)
                    .ToDictionary(g => g.Key, g =>
                    {
                        var f = g.First();
                        return (Outcome: f.DeliveryOutcome, f.DelayMinutes, f.IsOnTime, f.DeliveredAt);
                    });

            int total = ships.Count;
            int pending = 0, inTransit = 0, delivered = 0, delayed = 0, failed = 0, onTimeCount = 0, eligibleDeadlineCount = 0;
            var delaySamples = new List<decimal>();

            foreach (var s in ships)
            {
                bool hasRec = recordsByShip.TryGetValue(s.Id, out var rec);
                bool isFailed = s.DeliveryStatus == "FAILED" || (hasRec && FailedDeliveryOutcomes.Contains(rec.Outcome));
                bool isDelivered = !isFailed && (s.DeliveryStatus == "DELIVERED" || CompletedDispatchStatuses.Contains(s.ShipmentStatus) || (hasRec && rec.Outcome == "DELIVERED"));

                if (isFailed) failed++;
                else if (isDelivered) delivered++;
                else if (s.DeliveryStatus == "IN_TRANSIT" || ActiveDispatchStatuses.Contains(s.ShipmentStatus)) inTransit++;
                else pending++;

                DateTime? actualDel = hasRec ? (rec.DeliveredAt ?? s.ActualDeliveryDate) : s.ActualDeliveryDate;
                bool isDelayed = s.DeliveryStatus == "DELAYED" ||
                                 (s.ExpectedDeliveryDate.HasValue &&
                                  ((actualDel.HasValue && actualDel.Value > s.ExpectedDeliveryDate.Value) ||
                                   (!actualDel.HasValue && !isDelivered && !isFailed && s.ExpectedDeliveryDate.Value < nowUtc)));
                if (isDelayed)
                {
                    delayed++;
                    if (hasRec && rec.DelayMinutes.HasValue && rec.DelayMinutes.Value > 0)
                    {
                        delaySamples.Add(rec.DelayMinutes.Value);
                    }
                    else if (s.ExpectedDeliveryDate.HasValue && actualDel.HasValue && actualDel.Value > s.ExpectedDeliveryDate.Value)
                    {
                        delaySamples.Add((decimal)(actualDel.Value - s.ExpectedDeliveryDate.Value).TotalMinutes);
                    }
                }

                if (isDelivered && s.ExpectedDeliveryDate.HasValue && (hasRec || actualDel.HasValue))
                {
                    eligibleDeadlineCount++;
                    bool onTime = hasRec ? rec.IsOnTime : actualDel!.Value <= s.ExpectedDeliveryDate.Value;
                    if (onTime) onTimeCount++;
                }
            }

            return new DeliveryCounts(total, pending, inTransit, delivered, delayed, failed, onTimeCount, eligibleDeadlineCount, delaySamples);
        }

        private async Task<DashboardSchemaCompatibility> GetSchemaCompatibilityAsync(CancellationToken ct)
        {
            if (!_context.Database.IsMySql())
                return new DashboardSchemaCompatibility(false, false, false);

            var conn = _context.Database.GetDbConnection();
            var key = $"{conn.DataSource}|{conn.Database}";
            if (SchemaCache.TryGetValue(key, out var cached))
                return cached;

            bool shouldClose = conn.State != ConnectionState.Open;
            if (shouldClose) await conn.OpenAsync(ct);

            var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
SELECT TABLE_NAME, COLUMN_NAME
FROM information_schema.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND (
    (TABLE_NAME = 'logistics_vehicle_types' AND COLUMN_NAME IN ('Name', 'TypeName'))
    OR (TABLE_NAME = 'logistics_driver_vehicle_assignments' AND COLUMN_NAME IN ('Status', 'AssignmentStatus'))
    OR (TABLE_NAME = 'logistics_expiry_alerts' AND COLUMN_NAME IN ('DueDate', 'ExpiryDate'))
  );";
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    cols.Add($"{reader.GetString(0)}.{reader.GetString(1)}");
                }
            }
            finally
            {
                if (shouldClose && conn.State == ConnectionState.Open) await conn.CloseAsync();
            }

            var resolved = new DashboardSchemaCompatibility(
                VehicleTypeUsesTypeName: !cols.Contains("logistics_vehicle_types.Name") && cols.Contains("logistics_vehicle_types.TypeName"),
                AssignmentUsesLegacyColumns: !cols.Contains("logistics_driver_vehicle_assignments.Status") && cols.Contains("logistics_driver_vehicle_assignments.AssignmentStatus"),
                ExpiryAlertUsesLegacyColumns: !cols.Contains("logistics_expiry_alerts.DueDate") && cols.Contains("logistics_expiry_alerts.ExpiryDate"));

            SchemaCache[key] = resolved;
            return resolved;
        }

        private async Task<List<ActiveAssignmentRow>> LoadActiveAssignmentsAsync(int organizationId, CancellationToken ct)
        {
            var compat = await GetSchemaCompatibilityAsync(ct);
            if (!compat.AssignmentUsesLegacyColumns)
            {
                return await _context.LogisticsDriverVehicleAssignments.AsNoTracking()
                    .Where(a => a.OrganizationId == organizationId && a.Status == "ACTIVE" && a.AssignedTo == null)
                    .Select(a => new ActiveAssignmentRow(a.DriverProfileId, a.VehicleId))
                    .ToListAsync(ct);
            }

            var rows = new List<ActiveAssignmentRow>();
            var conn = _context.Database.GetDbConnection();
            bool shouldClose = conn.State != ConnectionState.Open;
            if (shouldClose) await conn.OpenAsync(ct);

            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
SELECT `DriverProfileId`, `VehicleId`
FROM `logistics_driver_vehicle_assignments`
WHERE `OrganizationId` = @orgId
  AND `IsDeleted` = 0
  AND `AssignmentStatus` = 'ACTIVE'
  AND `AssignedTo` IS NULL;";
                var p = cmd.CreateParameter();
                p.ParameterName = "@orgId";
                p.Value = organizationId;
                cmd.Parameters.Add(p);

                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    rows.Add(new ActiveAssignmentRow(Convert.ToInt32(reader.GetValue(0)), Convert.ToInt32(reader.GetValue(1))));
                }
            }
            finally
            {
                if (shouldClose && conn.State == ConnectionState.Open) await conn.CloseAsync();
            }
            return rows;
        }

        private async Task<List<ExpiryAlertRow>> LoadExpiryAlertsAsync(int organizationId, CancellationToken ct)
        {
            var compat = await GetSchemaCompatibilityAsync(ct);
            if (!compat.ExpiryAlertUsesLegacyColumns)
            {
                return await _context.LogisticsExpiryAlerts.AsNoTracking()
                    .Where(a => a.OrganizationId == organizationId && !a.IsAcknowledged)
                    .OrderBy(a => a.DueDate)
                    .Take(20)
                    .Select(a => new ExpiryAlertRow(a.Id, a.EntityType, a.EntityId, a.VehicleId, a.DriverProfileId, a.Title, a.DueDate, a.DaysRemaining, a.AlertLevel, a.CreatedAt))
                    .ToListAsync(ct);
            }

            var rows = new List<ExpiryAlertRow>();
            var conn = _context.Database.GetDbConnection();
            bool shouldClose = conn.State != ConnectionState.Open;
            if (shouldClose) await conn.OpenAsync(ct);

            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
SELECT `Id`, `EntityType`, `EntityId`, `VehicleId`, `DriverProfileId`, `Title`, `ExpiryDate`, `DaysRemaining`, `AlertLevel`, `CreatedAt`
FROM `logistics_expiry_alerts`
WHERE `OrganizationId` = @orgId
  AND `IsAcknowledged` = 0
  AND `IsResolved` = 0
ORDER BY `ExpiryDate` ASC
LIMIT 20;";
                var p = cmd.CreateParameter();
                p.ParameterName = "@orgId";
                p.Value = organizationId;
                cmd.Parameters.Add(p);

                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    rows.Add(new ExpiryAlertRow(
                        Convert.ToInt32(reader.GetValue(0)),
                        Convert.ToString(reader.GetValue(1)) ?? string.Empty,
                        Convert.ToInt32(reader.GetValue(2)),
                        reader.IsDBNull(3) ? null : Convert.ToInt32(reader.GetValue(3)),
                        reader.IsDBNull(4) ? null : Convert.ToInt32(reader.GetValue(4)),
                        Convert.ToString(reader.GetValue(5)) ?? string.Empty,
                        Convert.ToDateTime(reader.GetValue(6)),
                        Convert.ToInt32(reader.GetValue(7)),
                        Convert.ToString(reader.GetValue(8)) ?? "WARNING",
                        Convert.ToDateTime(reader.GetValue(9))));
                }
            }
            finally
            {
                if (shouldClose && conn.State == ConnectionState.Open) await conn.CloseAsync();
            }
            return rows;
        }

        private async Task<Dictionary<int, string>> LoadVehicleTypeNamesMapAsync(int organizationId, CancellationToken ct)
        {
            var compat = await GetSchemaCompatibilityAsync(ct);
            if (!compat.VehicleTypeUsesTypeName)
            {
                return await _context.LogisticsVehicleTypes.AsNoTracking()
                    .Where(vt => vt.OrganizationId == organizationId && !vt.IsDeleted)
                    .Select(vt => new { vt.Id, vt.Name })
                    .ToDictionaryAsync(vt => vt.Id, vt => vt.Name, ct);
            }

            var map = new Dictionary<int, string>();
            var conn = _context.Database.GetDbConnection();
            bool shouldClose = conn.State != ConnectionState.Open;
            if (shouldClose) await conn.OpenAsync(ct);

            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = @"SELECT `Id`, COALESCE(`TypeName`, '') FROM `logistics_vehicle_types` WHERE `OrganizationId` = @orgId AND `IsDeleted` = 0;";
                var p = cmd.CreateParameter();
                p.ParameterName = "@orgId";
                p.Value = organizationId;
                cmd.Parameters.Add(p);

                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    map[Convert.ToInt32(reader.GetValue(0))] = reader.IsDBNull(1) ? string.Empty : Convert.ToString(reader.GetValue(1)) ?? string.Empty;
                }
            }
            finally
            {
                if (shouldClose && conn.State == ConnectionState.Open) await conn.CloseAsync();
            }
            return map;
        }

        private async Task<List<int>> GetBranchLocationIdsAsync(int organizationId, int? effectiveBranchId, CancellationToken ct)
        {
            if (!effectiveBranchId.HasValue) return new List<int>();
            return await _context.LogisticsLocations.AsNoTracking()
                .Where(l => l.OrganizationId == organizationId && !l.IsDeleted && l.BranchId == effectiveBranchId.Value)
                .Select(l => l.Id)
                .ToListAsync(ct);
        }

        private async Task<Dictionary<int, BranchLookupRow>> LoadBranchesMapAsync(int organizationId, CancellationToken ct) =>
            await _context.Branches.AsNoTracking()
                .Where(b => b.OrganizationId == organizationId)
                .Select(b => new BranchLookupRow(b.Id, b.BranchName, b.Branch_Id))
                .ToDictionaryAsync(b => b.Id, ct);

        private async Task<Dictionary<int, LocationLookupRow>> LoadLocationsMapAsync(int organizationId, CancellationToken ct) =>
            await _context.LogisticsLocations.AsNoTracking()
                .Where(l => l.OrganizationId == organizationId && !l.IsDeleted)
                .Select(l => new LocationLookupRow(l.Id, l.LocationName, l.BranchId))
                .ToDictionaryAsync(l => l.Id, ct);

        private async Task<Dictionary<int, string>> LoadVehicleNumbersMapAsync(int organizationId, CancellationToken ct) =>
            await _context.LogisticsVehicles.AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted)
                .Select(v => new { v.Id, v.RegistrationNumber })
                .ToDictionaryAsync(v => v.Id, v => v.RegistrationNumber, ct);

        private async Task<Dictionary<int, string>> LoadDriverNamesMapAsync(int organizationId, CancellationToken ct)
        {
            var profiles = await _context.LogisticsDriverProfiles.AsNoTracking()
                .Where(d => d.OrganizationId == organizationId && !d.IsDeleted)
                .Select(d => new { d.Id, d.EmployeeId, d.DriverCode })
                .ToListAsync(ct);

            var empIds = profiles.Select(p => p.EmployeeId).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
            var empNames = empIds.Count == 0
                ? new Dictionary<string, string>()
                : await _context.Employees.AsNoTracking()
                    .Where(e => e.OrganizationId == organizationId && empIds.Contains(e.Employee_Id))
                    .Select(e => new { e.Employee_Id, e.Name })
                    .ToDictionaryAsync(e => e.Employee_Id, e => e.Name, ct);

            return profiles.ToDictionary(
                p => p.Id,
                p => empNames.TryGetValue(p.EmployeeId, out var name) && !string.IsNullOrWhiteSpace(name) ? name : p.DriverCode);
        }

        private static DashboardKpiMetricDto CountMetric(int current, int? previous, string formula)
        {
            decimal? change = null;
            if (previous.HasValue && previous.Value > 0)
                change = Math.Round((decimal)(current - previous.Value) / previous.Value * 100m, 2);

            return new DashboardKpiMetricDto
            {
                Value = current,
                PreviousValue = previous,
                ChangePercentage = change,
                Unit = "count",
                IsAvailable = true,
                Formula = formula
            };
        }

        private static DashboardKpiMetricDto PercentageMetric(int numerator, int denominator, string formula, string unavailableReason)
        {
            if (denominator <= 0)
            {
                return new DashboardKpiMetricDto
                {
                    Value = null,
                    Numerator = numerator,
                    Denominator = denominator,
                    Unit = "%",
                    IsAvailable = false,
                    UnavailableReason = unavailableReason,
                    Formula = formula
                };
            }

            return new DashboardKpiMetricDto
            {
                Value = Math.Round((decimal)numerator / denominator * 100m, 2),
                Numerator = numerator,
                Denominator = denominator,
                Unit = "%",
                IsAvailable = true,
                Formula = formula
            };
        }

        private static DashboardAppliedFiltersDto BuildAppliedFilters(int orgId, int? effectiveBranchId, LogisticsDashboardFilterDto f) => new()
        {
            OrganizationId = orgId,
            BranchId = effectiveBranchId ?? f.BranchId,
            FromDate = f.FromDate?.Date,
            ToDate = f.ToDate?.Date,
            TripStatus = f.TripStatus?.Trim().ToUpperInvariant(),
            DispatchStatus = f.DispatchStatus?.Trim().ToUpperInvariant(),
            DeliveryStatus = f.DeliveryStatus?.Trim().ToUpperInvariant(),
            DriverId = f.DriverId,
            VehicleId = f.VehicleId,
            CustomerId = f.CustomerId,
            Search = f.Search?.Trim()
        };

        private static DashboardPagedResponseDto<T> BuildPagedResponse<T>(string message, List<T> data, int totalRecords, LogisticsDashboardFilterDto filter)
        {
            int totalPages = totalRecords == 0 ? 0 : (int)Math.Ceiling(totalRecords / (double)filter.PageSize);
            return new DashboardPagedResponseDto<T>
            {
                Success = true,
                Message = message,
                Data = data,
                Pagination = new ReportPaginationDto
                {
                    PageNumber = filter.PageNumber,
                    PageSize = filter.PageSize,
                    TotalRecords = totalRecords,
                    TotalPages = totalPages
                },
                GeneratedAt = DateTime.UtcNow
            };
        }

        private static LogisticsDashboardFilterDto ClonePagedFilter(LogisticsDashboardFilterDto source, int page, int pageSize) => new()
        {
            FromDate = source.FromDate,
            ToDate = source.ToDate,
            BranchId = source.BranchId,
            TripStatus = source.TripStatus,
            DispatchStatus = source.DispatchStatus,
            DeliveryStatus = source.DeliveryStatus,
            DriverId = source.DriverId,
            VehicleId = source.VehicleId,
            CustomerId = source.CustomerId,
            Search = source.Search,
            PageNumber = page,
            PageSize = pageSize,
            SortBy = source.SortBy,
            SortDirection = source.SortDirection
        };

        private static LogisticsDashboardFilterDto CloneDateRange(LogisticsDashboardFilterDto source, DateTime from, DateTime to) => new()
        {
            FromDate = from,
            ToDate = to,
            BranchId = source.BranchId,
            TripStatus = source.TripStatus,
            DispatchStatus = source.DispatchStatus,
            DeliveryStatus = source.DeliveryStatus,
            DriverId = source.DriverId,
            VehicleId = source.VehicleId,
            CustomerId = source.CustomerId,
            Search = source.Search,
            PageNumber = 1,
            PageSize = source.PageSize,
            SortBy = source.SortBy,
            SortDirection = source.SortDirection
        };

        private static bool TryGetPreviousPeriod(LogisticsDashboardFilterDto filter, out DateTime prevFrom, out DateTime prevTo)
        {
            if (filter.FromDate.HasValue && filter.ToDate.HasValue)
            {
                var from = filter.FromDate.Value.Date;
                var to = filter.ToDate.Value.Date;
                int days = (to - from).Days + 1;
                prevTo = from.AddDays(-1);
                prevFrom = prevTo.AddDays(-(days - 1));
                return true;
            }
            prevFrom = default;
            prevTo = default;
            return false;
        }
    }
}
