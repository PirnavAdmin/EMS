using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Text;
using EmployeeManagementSystem.DTOs.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Repositories.Logistics
{
    public partial class LogisticsReportRepository
    {
        private sealed record LogisticsSchemaCompatibility(
            bool FuelUsesLegacyLiters,
            bool VehicleTypeUsesTypeName,
            bool DutyLogUsesUtcColumns);

        private static readonly ConcurrentDictionary<string, LogisticsSchemaCompatibility> SchemaCompatCache = new();

        private async Task<LogisticsSchemaCompatibility> GetSchemaCompatibilityAsync(CancellationToken cancellationToken)
        {
            if (!_context.Database.IsMySql())
            {
                return new LogisticsSchemaCompatibility(false, false, false);
            }

            var conn = _context.Database.GetDbConnection();
            var dbKey = $"{conn.DataSource}|{conn.Database}";
            if (SchemaCompatCache.TryGetValue(dbKey, out var cached))
            {
                return cached;
            }

            bool fuelLegacy = false;
            bool vtTypeName = false;
            bool dutyUtc = false;

            bool shouldClose = conn.State != ConnectionState.Open;
            if (shouldClose)
            {
                await conn.OpenAsync(cancellationToken);
            }

            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
SELECT TABLE_NAME, COLUMN_NAME
FROM information_schema.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND (
    (TABLE_NAME = 'logistics_fuel_logs' AND COLUMN_NAME IN ('QuantityLiters', 'Liters'))
    OR (TABLE_NAME = 'logistics_vehicle_types' AND COLUMN_NAME IN ('Name', 'TypeName'))
    OR (TABLE_NAME = 'logistics_driver_duty_logs' AND COLUMN_NAME IN ('DutyStartAt', 'DutyStartUtc'))
  );";

                var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    cols.Add($"{reader.GetString(0)}.{reader.GetString(1)}");
                }

                fuelLegacy = !cols.Contains("logistics_fuel_logs.QuantityLiters") && cols.Contains("logistics_fuel_logs.Liters");
                vtTypeName = !cols.Contains("logistics_vehicle_types.Name") && cols.Contains("logistics_vehicle_types.TypeName");
                dutyUtc = !cols.Contains("logistics_driver_duty_logs.DutyStartAt") && cols.Contains("logistics_driver_duty_logs.DutyStartUtc");
            }
            finally
            {
                if (shouldClose && conn.State == ConnectionState.Open)
                {
                    await conn.CloseAsync();
                }
            }

            var result = new LogisticsSchemaCompatibility(fuelLegacy, vtTypeName, dutyUtc);
            SchemaCompatCache[dbKey] = result;
            return result;
        }

        private async Task<Dictionary<int, string>> LoadVehicleTypeNamesAsync(
            int organizationId,
            CancellationToken cancellationToken)
        {
            var compat = await GetSchemaCompatibilityAsync(cancellationToken);
            if (!compat.VehicleTypeUsesTypeName)
            {
                return await _context.LogisticsVehicleTypes
                    .AsNoTracking()
                    .Where(vt => vt.OrganizationId == organizationId && !vt.IsDeleted)
                    .ToDictionaryAsync(vt => vt.Id, vt => vt.Name, cancellationToken);
            }

            var map = new Dictionary<int, string>();
            var conn = _context.Database.GetDbConnection();
            bool shouldClose = conn.State != ConnectionState.Open;
            if (shouldClose) await conn.OpenAsync(cancellationToken);

            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
SELECT Id, TypeName
FROM logistics_vehicle_types
WHERE OrganizationId = @orgId AND IsDeleted = 0;";
                AddParam(cmd, "@orgId", organizationId);

                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    map[reader.GetInt32(0)] = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                }
            }
            finally
            {
                if (shouldClose && conn.State == ConnectionState.Open) await conn.CloseAsync();
            }

            return map;
        }

        private sealed class DutyLogWindowRow
        {
            public int VehicleId { get; init; }
            public DateTime DutyStartAt { get; init; }
            public DateTime? DutyEndAt { get; init; }
        }

        private async Task<List<DutyLogWindowRow>> LoadDriverDutyLogsAsync(
            int organizationId,
            List<int> vehicleIds,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken)
        {
            if (vehicleIds.Count == 0) return new List<DutyLogWindowRow>();

            var compat = await GetSchemaCompatibilityAsync(cancellationToken);
            if (!compat.DutyLogUsesUtcColumns)
            {
                var dutyQuery = _context.LogisticsDriverDutyLogs
                    .AsNoTracking()
                    .Where(d => d.OrganizationId == organizationId && d.VehicleId != null && vehicleIds.Contains(d.VehicleId.Value));

                if (filter.EffectiveFromUtc.HasValue)
                {
                    var from = filter.EffectiveFromUtc.Value;
                    dutyQuery = dutyQuery.Where(d => (d.DutyEndAt ?? d.DutyStartAt) >= from);
                }

                if (filter.EffectiveToExclusiveUtc.HasValue)
                {
                    var toExcl = filter.EffectiveToExclusiveUtc.Value;
                    dutyQuery = dutyQuery.Where(d => d.DutyStartAt < toExcl);
                }

                return await dutyQuery
                    .Select(d => new DutyLogWindowRow
                    {
                        VehicleId = d.VehicleId!.Value,
                        DutyStartAt = d.DutyStartAt,
                        DutyEndAt = d.DutyEndAt
                    })
                    .ToListAsync(cancellationToken);
            }

            var rows = new List<DutyLogWindowRow>();
            var conn = _context.Database.GetDbConnection();
            bool shouldClose = conn.State != ConnectionState.Open;
            if (shouldClose) await conn.OpenAsync(cancellationToken);

            try
            {
                await using var cmd = conn.CreateCommand();
                var sb = new StringBuilder(@"
SELECT VehicleId, DutyStartUtc, DutyEndUtc
FROM logistics_driver_duty_logs
WHERE OrganizationId = @orgId
  AND VehicleId IS NOT NULL");

                AddParam(cmd, "@orgId", organizationId);

                sb.Append(" AND VehicleId IN (");
                for (int i = 0; i < vehicleIds.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    var pName = $"@vid{i}";
                    sb.Append(pName);
                    AddParam(cmd, pName, vehicleIds[i]);
                }
                sb.Append(')');

                if (filter.EffectiveFromUtc.HasValue)
                {
                    sb.Append(" AND COALESCE(DutyEndUtc, DutyStartUtc) >= @fromDate");
                    AddParam(cmd, "@fromDate", filter.EffectiveFromUtc.Value);
                }

                if (filter.EffectiveToExclusiveUtc.HasValue)
                {
                    sb.Append(" AND DutyStartUtc < @toExcl");
                    AddParam(cmd, "@toExcl", filter.EffectiveToExclusiveUtc.Value);
                }

                cmd.CommandText = sb.ToString();
                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    rows.Add(new DutyLogWindowRow
                    {
                        VehicleId = reader.GetInt32(0),
                        DutyStartAt = reader.GetDateTime(1),
                        DutyEndAt = reader.IsDBNull(2) ? null : reader.GetDateTime(2)
                    });
                }
            }
            finally
            {
                if (shouldClose && conn.State == ConnectionState.Open) await conn.CloseAsync();
            }

            return rows;
        }

        private async Task<(List<FuelConsumptionReportDto> Items, int TotalRecords)> GetLegacyFuelConsumptionReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit,
            CancellationToken cancellationToken)
        {
            var sortKey = (filter.SortBy ?? "fuelDate").Trim().ToLowerInvariant();
            var dir = filter.IsDescending ? "DESC" : "ASC";

            string orderClause = sortKey switch
            {
                "vehicleid" => $"f.VehicleId {dir}, f.Id {dir}",
                "vehiclenumber" => $"v.RegistrationNumber {dir}, f.Id {dir}",
                "fueldate" => $"f.FuelDate {dir}, f.Id {dir}",
                "fuelquantity" => $"f.Liters {dir}, f.Id {dir}",
                "fuelamount" => $"f.TotalCost {dir}, f.Id {dir}",
                "distancetravelled" => $"COALESCE(f.DistanceCoveredKm, 0) {dir}, f.Id {dir}",
                _ => throw new ArgumentException($"Invalid SortBy '{filter.SortBy}' for fuel-consumption report.")
            };

            var conn = _context.Database.GetDbConnection();
            bool shouldClose = conn.State != ConnectionState.Open;
            if (shouldClose) await conn.OpenAsync(cancellationToken);

            try
            {
                var whereSql = new StringBuilder(@"
WHERE f.OrganizationId = @orgId
  AND f.IsDeleted = 0
  AND v.OrganizationId = @orgId
  AND v.IsDeleted = 0");

                var parameters = new List<(string Name, object Value)>
                {
                    ("@orgId", organizationId)
                };

                if (effectiveBranchId.HasValue)
                {
                    whereSql.Append(@"
  AND (
    (v.HomeLocationId IS NOT NULL AND EXISTS (
      SELECT 1 FROM logistics_locations l
      WHERE l.OrganizationId = @orgId AND l.IsDeleted = 0 AND l.Id = v.HomeLocationId AND l.BranchId = @branchId
    ))
    OR EXISTS (
      SELECT 1 FROM logistics_trip_expenses e
      LEFT JOIN logistics_trips tr ON tr.Id = e.TripId
      WHERE e.OrganizationId = @orgId AND e.IsDeleted = 0 AND e.IsVoid = 0 AND e.FuelLogId = f.Id
        AND (e.BranchId = @branchId OR tr.BranchId = @branchId)
    )
  )");
                    parameters.Add(("@branchId", effectiveBranchId.Value));
                }

                if (filter.EffectiveFromUtc.HasValue)
                {
                    whereSql.Append(" AND f.FuelDate >= @fromDate");
                    parameters.Add(("@fromDate", filter.EffectiveFromUtc.Value));
                }

                if (filter.EffectiveToExclusiveUtc.HasValue)
                {
                    whereSql.Append(" AND f.FuelDate < @toExcl");
                    parameters.Add(("@toExcl", filter.EffectiveToExclusiveUtc.Value));
                }

                if (filter.VehicleId.HasValue)
                {
                    whereSql.Append(" AND f.VehicleId = @vehicleId");
                    parameters.Add(("@vehicleId", filter.VehicleId.Value));
                }

                if (filter.LocationId.HasValue)
                {
                    whereSql.Append(" AND v.HomeLocationId = @locationId");
                    parameters.Add(("@locationId", filter.LocationId.Value));
                }

                if (filter.DriverId.HasValue)
                {
                    whereSql.Append(@"
  AND (
    EXISTS (
      SELECT 1 FROM logistics_trip_expenses e
      WHERE e.OrganizationId = @orgId AND e.IsDeleted = 0 AND e.FuelLogId = f.Id AND e.DriverProfileId = @driverId
    )
    OR EXISTS (
      SELECT 1 FROM logistics_driver_vehicle_assignments a
      WHERE a.OrganizationId = @orgId AND a.DriverProfileId = @driverId AND a.VehicleId = f.VehicleId
        AND a.AssignedFrom <= f.FuelDate AND (a.AssignedTo IS NULL OR a.AssignedTo >= f.FuelDate)
    )
  )");
                    parameters.Add(("@driverId", filter.DriverId.Value));
                }

                if (!string.IsNullOrWhiteSpace(filter.Search))
                {
                    whereSql.Append(@"
  AND (
    LOWER(v.RegistrationNumber) LIKE @search
    OR LOWER(COALESCE(f.FuelStationName, '')) LIKE @search
    OR LOWER(COALESCE(f.ReceiptNumber, '')) LIKE @search
  )");
                    parameters.Add(("@search", $"%{filter.Search.Trim().ToLowerInvariant()}%"));
                }

                int totalRecords;
                await using (var countCmd = conn.CreateCommand())
                {
                    countCmd.CommandText = $@"
SELECT COUNT(*)
FROM logistics_fuel_logs f
INNER JOIN logistics_vehicles v ON v.Id = f.VehicleId
{whereSql};";
                    foreach (var (name, value) in parameters) AddParam(countCmd, name, value);
                    totalRecords = Convert.ToInt32(await countCmd.ExecuteScalarAsync(cancellationToken));
                }

                var items = new List<FuelConsumptionReportDto>();
                if (totalRecords == 0)
                {
                    return (items, 0);
                }

                var limitSql = new StringBuilder();
                if (applyPagination)
                {
                    limitSql.Append(" LIMIT @take OFFSET @skip");
                    parameters.Add(("@take", filter.PageSize));
                    parameters.Add(("@skip", (filter.PageNumber - 1) * filter.PageSize));
                }
                else if (exportLimit.HasValue)
                {
                    limitSql.Append(" LIMIT @take");
                    parameters.Add(("@take", exportLimit.Value));
                }

                await using var dataCmd = conn.CreateCommand();
                dataCmd.CommandText = $@"
SELECT
  f.VehicleId,
  v.RegistrationNumber,
  (SELECT e.TripId FROM logistics_trip_expenses e
   WHERE e.OrganizationId = @orgId AND e.IsDeleted = 0 AND e.IsVoid = 0 AND e.FuelLogId = f.Id
   ORDER BY e.Id LIMIT 1) AS TripId,
  (SELECT tr.TripNumber FROM logistics_trip_expenses e
   LEFT JOIN logistics_trips tr ON tr.Id = e.TripId
   WHERE e.OrganizationId = @orgId AND e.IsDeleted = 0 AND e.IsVoid = 0 AND e.FuelLogId = f.Id
   ORDER BY e.Id LIMIT 1) AS TripNumber,
  f.FuelDate,
  f.Liters,
  f.TotalCost,
  COALESCE(f.DistanceCoveredKm, 0) AS DistanceCoveredKm,
  f.CalculatedMileageKmPerL
FROM logistics_fuel_logs f
INNER JOIN logistics_vehicles v ON v.Id = f.VehicleId
{whereSql}
ORDER BY {orderClause}{limitSql};";

                foreach (var (name, value) in parameters) AddParam(dataCmd, name, value);

                await using var reader = await dataCmd.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    decimal liters = reader.IsDBNull(5) ? 0m : reader.GetDecimal(5);
                    decimal totalCost = reader.IsDBNull(6) ? 0m : reader.GetDecimal(6);
                    decimal distance = reader.IsDBNull(7) ? 0m : reader.GetDecimal(7);
                    decimal? storedMileage = reader.IsDBNull(8) ? null : reader.GetDecimal(8);

                    decimal? efficiency = liters > 0m && distance > 0m
                        ? Math.Round(distance / liters, 2)
                        : (storedMileage.HasValue && storedMileage.Value > 0m ? storedMileage : null);

                    items.Add(new FuelConsumptionReportDto
                    {
                        VehicleId = reader.GetInt32(0),
                        VehicleNumber = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                        TripId = reader.IsDBNull(2) ? null : reader.GetInt32(2),
                        TripNumber = reader.IsDBNull(3) ? null : reader.GetString(3),
                        FuelDate = reader.GetDateTime(4),
                        FuelQuantity = Math.Round(liters, 3),
                        FuelAmount = Math.Round(totalCost, 2),
                        DistanceTravelled = Math.Round(distance, 2),
                        FuelEfficiency = efficiency
                    });
                }

                return (items, totalRecords);
            }
            finally
            {
                if (shouldClose && conn.State == ConnectionState.Open) await conn.CloseAsync();
            }
        }

        private static void AddParam(DbCommand cmd, string name, object value)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = name;
            p.Value = value;
            cmd.Parameters.Add(p);
        }
    }
}
