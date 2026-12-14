using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Repositories.Logistics
{
    public partial class LogisticsReportRepository
    {
        private const string VehicleUtilizationFormulaDescription =
            "ActiveDays / PeriodDays * 100, where ActiveDays is distinct calendar days in the period with active/completed trips or duty logs.";

        // ================= SHARED CORE AGGREGATORS =================

        private async Task<List<VehicleReportDtoWithIdle>> BuildVehicleUtilizationCoreAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken)
        {
            var vehiclesQuery = _context.LogisticsVehicles
                .AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted);

            if (effectiveBranchId.HasValue)
            {
                var branchId = effectiveBranchId.Value;
                vehiclesQuery = vehiclesQuery.Where(v =>
                    (v.HomeLocationId != null && _context.LogisticsLocations.Any(l =>
                        l.OrganizationId == organizationId && !l.IsDeleted && l.Id == v.HomeLocationId && l.BranchId == branchId))
                    || _context.LogisticsTrips.Any(t =>
                        t.OrganizationId == organizationId && !t.IsDeleted && t.VehicleId == v.Id && t.BranchId == branchId));
            }

            if (filter.VehicleId.HasValue)
            {
                vehiclesQuery = vehiclesQuery.Where(v => v.Id == filter.VehicleId.Value);
            }

            if (filter.LocationId.HasValue)
            {
                var locId = filter.LocationId.Value;
                vehiclesQuery = vehiclesQuery.Where(v =>
                    v.HomeLocationId == locId ||
                    _context.LogisticsTrips.Any(t => t.OrganizationId == organizationId && !t.IsDeleted && t.VehicleId == v.Id && (t.OriginLocationId == locId || t.DestinationLocationId == locId)));
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                vehiclesQuery = vehiclesQuery.Where(v =>
                    v.RegistrationNumber.ToLower().Contains(term) ||
                    v.VehicleCode.ToLower().Contains(term) ||
                    v.CurrentStatus.ToLower().Contains(term));
            }

            var vehicles = await vehiclesQuery
                .Select(v => new
                {
                    v.Id,
                    v.VehicleCode,
                    v.RegistrationNumber,
                    v.VehicleTypeId,
                    v.CurrentStatus
                })
                .ToListAsync(cancellationToken);

            if (!vehicles.Any())
            {
                return new List<VehicleReportDtoWithIdle>();
            }

            var vehicleIds = vehicles.Select(v => v.Id).ToList();
            var vehicleTypes = await LoadVehicleTypeNamesAsync(organizationId, cancellationToken);

            var tripsQuery = BuildFilteredTripsQuery(organizationId, effectiveBranchId, filter)
                .Where(t => t.VehicleId != null && vehicleIds.Contains(t.VehicleId.Value));

            var trips = await tripsQuery
                .Select(t => new
                {
                    VehicleId = t.VehicleId!.Value,
                    t.TripStatus,
                    t.TripDate,
                    t.ScheduledStartDate,
                    t.ActualStartDate,
                    t.ExpectedArrivalDate,
                    t.ActualArrivalDate,
                    Distance = t.ActualDistanceKm ?? t.PlannedDistanceKm
                })
                .ToListAsync(cancellationToken);

            var dutyLogs = await LoadDriverDutyLogsAsync(organizationId, vehicleIds, filter, cancellationToken);

            DateTime? windowStart = filter.FromDate?.Date;
            DateTime? windowEnd = filter.ToDate?.Date;
            if (!windowStart.HasValue && (trips.Any() || dutyLogs.Any()))
            {
                var minDates = new List<DateTime>();
                if (trips.Any()) minDates.Add(trips.Min(t => (t.ActualStartDate ?? t.ScheduledStartDate ?? t.TripDate).Date));
                if (dutyLogs.Any()) minDates.Add(dutyLogs.Min(d => d.DutyStartAt.Date));
                windowStart = minDates.Min();
            }
            if (!windowEnd.HasValue && windowStart.HasValue)
            {
                var maxDates = new List<DateTime> { DateTime.UtcNow.Date };
                if (trips.Any()) maxDates.Add(trips.Max(t => (t.ActualArrivalDate ?? t.ExpectedArrivalDate ?? t.TripDate).Date));
                if (dutyLogs.Any()) maxDates.Add(dutyLogs.Max(d => (d.DutyEndAt ?? d.DutyStartAt).Date));
                windowEnd = maxDates.Max();
            }

            int periodDays = (windowStart.HasValue && windowEnd.HasValue && windowEnd.Value >= windowStart.Value)
                ? (windowEnd.Value - windowStart.Value).Days + 1
                : 0;

            var results = new List<VehicleReportDtoWithIdle>(vehicles.Count);
            foreach (var v in vehicles)
            {
                var vTrips = trips.Where(t => t.VehicleId == v.Id).ToList();
                var vDuties = dutyLogs.Where(d => d.VehicleId == v.Id).ToList();

                var activeDates = new HashSet<DateTime>();
                foreach (var t in vTrips.Where(t => t.TripStatus != "CANCELLED"))
                {
                    var start = (t.ActualStartDate ?? t.ScheduledStartDate ?? t.TripDate).Date;
                    var end = (t.ActualArrivalDate ?? t.ExpectedArrivalDate ?? start).Date;
                    if (end < start) end = start;
                    if (windowStart.HasValue && start < windowStart.Value) start = windowStart.Value;
                    if (windowEnd.HasValue && end > windowEnd.Value) end = windowEnd.Value;
                    for (var d = start; d <= end; d = d.AddDays(1))
                    {
                        activeDates.Add(d);
                    }
                }

                foreach (var dl in vDuties)
                {
                    var start = dl.DutyStartAt.Date;
                    var end = (dl.DutyEndAt ?? dl.DutyStartAt).Date;
                    if (end < start) end = start;
                    if (windowStart.HasValue && start < windowStart.Value) start = windowStart.Value;
                    if (windowEnd.HasValue && end > windowEnd.Value) end = windowEnd.Value;
                    for (var d = start; d <= end; d = d.AddDays(1))
                    {
                        activeDates.Add(d);
                    }
                }

                int activeDays = activeDates.Count;
                int idleDays = periodDays > 0 ? Math.Max(0, periodDays - activeDays) : 0;
                decimal? utilization = periodDays > 0
                    ? Math.Round((decimal)activeDays / periodDays * 100m, 2)
                    : null;

                var typeName = v.VehicleTypeId.HasValue && vehicleTypes.TryGetValue(v.VehicleTypeId.Value, out var vtName)
                    ? vtName
                    : string.Empty;

                results.Add(new VehicleReportDtoWithIdle
                {
                    VehicleId = v.Id,
                    VehicleNumber = v.RegistrationNumber,
                    RegistrationNumber = v.RegistrationNumber,
                    VehicleType = typeName,
                    TotalTrips = vTrips.Count,
                    TotalDistance = Math.Round(vTrips.Where(t => t.TripStatus != "CANCELLED").Sum(t => t.Distance), 2),
                    ActiveDays = activeDays,
                    IdleDays = idleDays,
                    UtilizationPercentage = utilization,
                    UtilizationFormula = utilization.HasValue ? VehicleUtilizationFormulaDescription : null,
                    VehicleStatus = v.CurrentStatus
                });
            }

            return results;
        }

        private sealed class VehicleReportDtoWithIdle
        {
            public int VehicleId { get; set; }
            public string VehicleNumber { get; set; } = string.Empty;
            public string RegistrationNumber { get; set; } = string.Empty;
            public string VehicleType { get; set; } = string.Empty;
            public int TotalTrips { get; set; }
            public decimal TotalDistance { get; set; }
            public int ActiveDays { get; set; }
            public int IdleDays { get; set; }
            public decimal? UtilizationPercentage { get; set; }
            public string? UtilizationFormula { get; set; }
            public string VehicleStatus { get; set; } = string.Empty;
        }

        private async Task<List<DriverPerformanceDto>> BuildDriverPerformanceCoreAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken)
        {
            var driversQuery = _context.LogisticsDriverProfiles
                .AsNoTracking()
                .Where(d => d.OrganizationId == organizationId && !d.IsDeleted);

            if (effectiveBranchId.HasValue)
            {
                var branchId = effectiveBranchId.Value;
                driversQuery = driversQuery.Where(d =>
                    (d.HomeLocationId != null && _context.LogisticsLocations.Any(l =>
                        l.OrganizationId == organizationId && !l.IsDeleted && l.Id == d.HomeLocationId && l.BranchId == branchId))
                    || _context.LogisticsTrips.Any(t =>
                        t.OrganizationId == organizationId && !t.IsDeleted && t.DriverProfileId == d.Id && t.BranchId == branchId));
            }

            if (filter.DriverId.HasValue)
            {
                driversQuery = driversQuery.Where(d => d.Id == filter.DriverId.Value);
            }

            var drivers = await (
                from d in driversQuery
                join e in _context.Employees.AsNoTracking().Where(e => e.OrganizationId == organizationId)
                    on d.EmployeeId equals e.Employee_Id into empJoin
                from e in empJoin.DefaultIfEmpty()
                select new
                {
                    d.Id,
                    d.DriverCode,
                    DriverName = e != null ? e.Name : d.DriverCode
                })
                .ToListAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLowerInvariant();
                drivers = drivers.Where(d =>
                    d.DriverName.ToLowerInvariant().Contains(term) ||
                    d.DriverCode.ToLowerInvariant().Contains(term))
                    .ToList();
            }

            if (!drivers.Any())
            {
                return new List<DriverPerformanceDto>();
            }

            var driverIds = drivers.Select(d => d.Id).ToList();
            var now = DateTime.UtcNow;

            var trips = await BuildFilteredTripsQuery(organizationId, effectiveBranchId, filter)
                .Where(t => t.DriverProfileId != null && driverIds.Contains(t.DriverProfileId.Value))
                .Select(t => new
                {
                    DriverId = t.DriverProfileId!.Value,
                    t.TripStatus,
                    t.ExpectedArrivalDate,
                    t.ActualArrivalDate,
                    Distance = t.ActualDistanceKm ?? t.PlannedDistanceKm
                })
                .ToListAsync(cancellationToken);

            var shipments = await BuildFilteredShipmentsQuery(organizationId, effectiveBranchId, filter)
                .Where(s => s.DriverProfileId != null &&
                            driverIds.Contains(s.DriverProfileId.Value) &&
                            CompletedShipmentStatuses.Contains(s.ShipmentStatus) &&
                            s.ExpectedDeliveryDate != null &&
                            s.ActualDeliveryDate != null)
                .Select(s => new
                {
                    DriverId = s.DriverProfileId!.Value,
                    IsOnTime = s.ActualDeliveryDate <= s.ExpectedDeliveryDate
                })
                .ToListAsync(cancellationToken);

            return drivers.Select(d =>
            {
                var dTrips = trips.Where(t => t.DriverId == d.Id).ToList();
                var dShipments = shipments.Where(s => s.DriverId == d.Id).ToList();

                int completed = dTrips.Count(t => t.TripStatus == "COMPLETED");
                int cancelled = dTrips.Count(t => t.TripStatus == "CANCELLED");
                int delayed = dTrips.Count(t =>
                    t.TripStatus == "DELAYED" ||
                    (t.ExpectedArrivalDate.HasValue && t.ActualArrivalDate.HasValue && t.ActualArrivalDate > t.ExpectedArrivalDate) ||
                    (t.ExpectedArrivalDate.HasValue && !t.ActualArrivalDate.HasValue && t.ExpectedArrivalDate < now && t.TripStatus != "COMPLETED" && t.TripStatus != "CANCELLED"));

                int onTimeDeliveries = dShipments.Count(s => s.IsOnTime);
                int eligibleDeliveries = dShipments.Count;

                return new DriverPerformanceDto
                {
                    DriverId = d.Id,
                    DriverName = d.DriverName,
                    TotalTrips = dTrips.Count,
                    CompletedTrips = completed,
                    DelayedTrips = delayed,
                    CancelledTrips = cancelled,
                    TotalDistance = Math.Round(dTrips.Where(t => t.TripStatus != "CANCELLED").Sum(t => t.Distance), 2),
                    OnTimeDeliveries = onTimeDeliveries,
                    OnTimeDeliveryPercentage = eligibleDeliveries > 0
                        ? Math.Round((decimal)onTimeDeliveries / eligibleDeliveries * 100m, 2)
                        : 0m
                };
            }).ToList();
        }

        private async Task<List<CustomerReportDto>> BuildCustomerReportCoreAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken)
        {
            var customersQuery = _context.LogisticsCustomers
                .AsNoTracking()
                .Where(c => c.OrganizationId == organizationId && !c.IsDeleted);

            if (filter.CustomerId.HasValue)
            {
                customersQuery = customersQuery.Where(c => c.Id == filter.CustomerId.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                customersQuery = customersQuery.Where(c =>
                    c.CustomerName.ToLower().Contains(term) ||
                    c.CustomerCode.ToLower().Contains(term));
            }

            var customers = await customersQuery
                .Select(c => new { c.Id, c.CustomerName })
                .ToListAsync(cancellationToken);

            if (!customers.Any())
            {
                return new List<CustomerReportDto>();
            }

            var custIds = customers.Select(c => c.Id).ToList();

            var shipmentAgg = await BuildFilteredShipmentsQuery(organizationId, effectiveBranchId, filter)
                .Where(s => custIds.Contains(s.CustomerId))
                .GroupBy(s => s.CustomerId)
                .Select(g => new
                {
                    CustomerId = g.Key,
                    Total = g.Count(),
                    Completed = g.Count(s => CompletedShipmentStatuses.Contains(s.ShipmentStatus)),
                    Pending = g.Count(s => PendingShipmentStatuses.Contains(s.ShipmentStatus)),
                    Cancelled = g.Count(s => CancelledShipmentStatuses.Contains(s.ShipmentStatus))
                })
                .ToListAsync(cancellationToken);

            var invoiceRows = await BuildInvoiceFinancialProjection(organizationId, effectiveBranchId, filter, applyPaymentStatusFilter: true)
                .Where(i => custIds.Contains(i.CustomerId))
                .ToListAsync(cancellationToken);

            return customers.Select(c =>
            {
                var sAgg = shipmentAgg.FirstOrDefault(x => x.CustomerId == c.Id);
                var cInv = invoiceRows.Where(i => i.CustomerId == c.Id).ToList();
                var revenue = Math.Round(cInv.Sum(i => i.NetAmount), 2);
                var payments = Math.Round(cInv.Sum(i => i.PaidAmount), 2);
                var outstanding = Math.Round(cInv.Sum(i => Math.Max(0m, i.NetAmount - i.PaidAmount)), 2);

                return new CustomerReportDto
                {
                    CustomerId = c.Id,
                    CustomerName = c.CustomerName,
                    TotalShipments = sAgg?.Total ?? 0,
                    CompletedShipments = sAgg?.Completed ?? 0,
                    PendingShipments = sAgg?.Pending ?? 0,
                    CancelledShipments = sAgg?.Cancelled ?? 0,
                    TotalRevenue = revenue,
                    TotalPayments = payments,
                    OutstandingAmount = outstanding
                };
            }).ToList();
        }

        private async Task<List<TransporterPerformanceDto>> BuildTransporterPerformanceCoreAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken)
        {
            var transportersQuery = _context.LogisticsTransporters
                .AsNoTracking()
                .Where(t => t.OrganizationId == organizationId && !t.IsDeleted);

            if (filter.TransporterId.HasValue)
            {
                transportersQuery = transportersQuery.Where(t => t.Id == filter.TransporterId.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                transportersQuery = transportersQuery.Where(t =>
                    t.TransporterName.ToLower().Contains(term) ||
                    t.TransporterCode.ToLower().Contains(term));
            }

            var transporters = await transportersQuery
                .Select(t => new { t.Id, t.TransporterName })
                .ToListAsync(cancellationToken);

            if (!transporters.Any())
            {
                return new List<TransporterPerformanceDto>();
            }

            var transporterIds = transporters.Select(t => t.Id).ToList();
            var now = DateTime.UtcNow;

            var trips = await BuildFilteredTripsQuery(organizationId, effectiveBranchId, filter)
                .Where(t => t.TransporterId != null && transporterIds.Contains(t.TransporterId.Value))
                .Select(t => new
                {
                    t.Id,
                    TransporterId = t.TransporterId!.Value,
                    t.TripStatus,
                    t.ExpectedArrivalDate,
                    t.ActualArrivalDate,
                    t.TransporterFreightAmount
                })
                .ToListAsync(cancellationToken);

            var settlements = await BuildEligibleSettlementsQuery(organizationId, effectiveBranchId, filter)
                .Where(s => transporterIds.Contains(s.TransporterId))
                .Select(s => new
                {
                    s.TransporterId,
                    s.TripId,
                    NetFreight = s.TotalPayable > 0m ? s.TotalPayable : (s.FreightAmount + s.AdditionalCharges - s.DeductionAmount + s.TaxAmount),
                    s.PaidAmount
                })
                .ToListAsync(cancellationToken);

            return transporters.Select(tr =>
            {
                var tList = trips.Where(x => x.TransporterId == tr.Id).ToList();
                var sList = settlements.Where(x => x.TransporterId == tr.Id).ToList();
                var settledTripIds = sList.Where(s => s.TripId.HasValue).Select(s => s.TripId!.Value).ToHashSet();

                decimal freightFromSettlements = sList.Sum(s => s.NetFreight);
                decimal unlinkedFreight = tList
                    .Where(t => t.TripStatus != "CANCELLED" && !settledTripIds.Contains(t.Id))
                    .Sum(t => t.TransporterFreightAmount);

                decimal totalFreight = Math.Round(freightFromSettlements + unlinkedFreight, 2);
                decimal totalPaid = Math.Round(sList.Sum(s => s.PaidAmount), 2);
                decimal outstanding = Math.Round(Math.Max(0m, totalFreight - totalPaid), 2);

                int completed = tList.Count(t => t.TripStatus == "COMPLETED");
                int pending = tList.Count(t => t.TripStatus == "PLANNED" || t.TripStatus == "DISPATCHED" || t.TripStatus == "IN_TRANSIT");
                int delayed = tList.Count(t =>
                    t.TripStatus == "DELAYED" ||
                    (t.ExpectedArrivalDate.HasValue && t.ActualArrivalDate.HasValue && t.ActualArrivalDate > t.ExpectedArrivalDate) ||
                    (t.ExpectedArrivalDate.HasValue && !t.ActualArrivalDate.HasValue && t.ExpectedArrivalDate < now && t.TripStatus != "COMPLETED" && t.TripStatus != "CANCELLED"));

                return new TransporterPerformanceDto
                {
                    TransporterId = tr.Id,
                    TransporterName = tr.TransporterName,
                    TotalTrips = tList.Count,
                    CompletedTrips = completed,
                    PendingTrips = pending,
                    DelayedTrips = delayed,
                    TotalFreight = totalFreight,
                    TotalPaid = totalPaid,
                    OutstandingAmount = outstanding
                };
            }).ToList();
        }

        // ================= 12 DETAILED PAGINATED REPORTS =================

        public async Task<(List<ShipmentReportDto> Items, int TotalRecords)> GetShipmentReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default)
        {
            var baseQuery = BuildFilteredShipmentsQuery(organizationId, effectiveBranchId, filter);

            var query =
                from s in baseQuery
                join c in _context.LogisticsCustomers.AsNoTracking() on s.CustomerId equals c.Id into cj
                from c in cj.DefaultIfEmpty()
                join v in _context.LogisticsVehicles.AsNoTracking() on s.VehicleId equals v.Id into vj
                from v in vj.DefaultIfEmpty()
                join d in _context.LogisticsDriverProfiles.AsNoTracking() on s.DriverProfileId equals d.Id into dj
                from d in dj.DefaultIfEmpty()
                join emp in _context.Employees.AsNoTracking().Where(e => e.OrganizationId == organizationId) on d.EmployeeId equals emp.Employee_Id into ej
                from emp in ej.DefaultIfEmpty()
                join tr in _context.LogisticsTransporters.AsNoTracking() on s.TransporterId equals tr.Id into trj
                from tr in trj.DefaultIfEmpty()
                join ol in _context.LogisticsLocations.AsNoTracking() on s.OriginLocationId equals ol.Id into olj
                from ol in olj.DefaultIfEmpty()
                join dl in _context.LogisticsLocations.AsNoTracking() on s.DestinationLocationId equals dl.Id into dlj
                from dl in dlj.DefaultIfEmpty()
                select new
                {
                    s.Id,
                    s.ShipmentNumber,
                    s.BookingDate,
                    CustomerName = c != null ? c.CustomerName : string.Empty,
                    Origin = s.OriginName ?? (ol != null ? ol.LocationName : string.Empty),
                    Destination = s.DestinationName ?? (dl != null ? dl.LocationName : string.Empty),
                    VehicleNumber = v != null ? v.RegistrationNumber : null,
                    DriverName = emp != null ? emp.Name : (d != null ? d.DriverCode : null),
                    TransporterName = tr != null ? tr.TransporterName : null,
                    s.ShipmentStatus,
                    s.DeliveryStatus,
                    s.ExpectedDeliveryDate,
                    s.ActualDeliveryDate
                };

            var sortKey = (filter.SortBy ?? "bookingDate").Trim().ToLowerInvariant();
            bool desc = filter.IsDescending;

            query = sortKey switch
            {
                "shipmentid" or "id" => desc ? query.OrderByDescending(x => x.Id) : query.OrderBy(x => x.Id),
                "shipmentnumber" => desc ? query.OrderByDescending(x => x.ShipmentNumber).ThenByDescending(x => x.Id) : query.OrderBy(x => x.ShipmentNumber).ThenBy(x => x.Id),
                "bookingdate" => desc ? query.OrderByDescending(x => x.BookingDate).ThenByDescending(x => x.Id) : query.OrderBy(x => x.BookingDate).ThenBy(x => x.Id),
                "customername" => desc ? query.OrderByDescending(x => x.CustomerName).ThenByDescending(x => x.Id) : query.OrderBy(x => x.CustomerName).ThenBy(x => x.Id),
                "shipmentstatus" => desc ? query.OrderByDescending(x => x.ShipmentStatus).ThenByDescending(x => x.Id) : query.OrderBy(x => x.ShipmentStatus).ThenBy(x => x.Id),
                "expecteddeliverydate" => desc ? query.OrderByDescending(x => x.ExpectedDeliveryDate).ThenByDescending(x => x.Id) : query.OrderBy(x => x.ExpectedDeliveryDate).ThenBy(x => x.Id),
                "actualdeliverydate" => desc ? query.OrderByDescending(x => x.ActualDeliveryDate).ThenByDescending(x => x.Id) : query.OrderBy(x => x.ActualDeliveryDate).ThenBy(x => x.Id),
                _ => throw new ArgumentException($"Invalid SortBy '{filter.SortBy}' for shipments report.")
            };

            var total = await query.CountAsync(cancellationToken);
            if (applyPagination)
            {
                query = query.Skip((filter.PageNumber - 1) * filter.PageSize).Take(filter.PageSize);
            }
            else if (exportLimit.HasValue)
            {
                query = query.Take(exportLimit.Value);
            }

            var now = DateTime.UtcNow;
            var rows = await query.ToListAsync(cancellationToken);

            var items = rows.Select(x =>
            {
                string perf;
                if (CancelledShipmentStatuses.Contains(x.ShipmentStatus))
                {
                    perf = "CANCELLED";
                }
                else if (CompletedShipmentStatuses.Contains(x.ShipmentStatus) && x.ActualDeliveryDate.HasValue && x.ExpectedDeliveryDate.HasValue)
                {
                    perf = x.ActualDeliveryDate.Value <= x.ExpectedDeliveryDate.Value ? "ON_TIME" : "DELAYED";
                }
                else if (x.ExpectedDeliveryDate.HasValue && x.ExpectedDeliveryDate.Value < now)
                {
                    perf = "OVERDUE";
                }
                else
                {
                    perf = x.DeliveryStatus;
                }

                return new ShipmentReportDto
                {
                    ShipmentId = x.Id,
                    ShipmentNumber = x.ShipmentNumber,
                    BookingDate = x.BookingDate,
                    CustomerName = x.CustomerName,
                    Origin = x.Origin,
                    Destination = x.Destination,
                    VehicleNumber = x.VehicleNumber,
                    DriverName = x.DriverName,
                    TransporterName = x.TransporterName,
                    ShipmentStatus = x.ShipmentStatus,
                    ExpectedDeliveryDate = x.ExpectedDeliveryDate,
                    ActualDeliveryDate = x.ActualDeliveryDate,
                    DeliveryPerformance = perf
                };
            }).ToList();

            return (items, total);
        }

        public async Task<(List<TripExpenseReportDto> Items, int TotalRecords)> GetTripExpenseReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default)
        {
            var tripsQuery = BuildFilteredTripsQuery(organizationId, effectiveBranchId, filter);
            var expensesQuery = BuildDeduplicatedEligibleTripExpensesQuery(organizationId, effectiveBranchId, filter);

            var groupedExpenses =
                from t in tripsQuery
                join v in _context.LogisticsVehicles.AsNoTracking() on t.VehicleId equals v.Id into vj
                from v in vj.DefaultIfEmpty()
                join d in _context.LogisticsDriverProfiles.AsNoTracking() on t.DriverProfileId equals d.Id into dj
                from d in dj.DefaultIfEmpty()
                join emp in _context.Employees.AsNoTracking().Where(e => e.OrganizationId == organizationId) on d.EmployeeId equals emp.Employee_Id into ej
                from emp in ej.DefaultIfEmpty()
                select new TripExpenseReportDto
                {
                    TripId = t.Id,
                    TripNumber = t.TripNumber,
                    TripDate = t.TripDate,
                    VehicleNumber = v != null ? v.RegistrationNumber : null,
                    DriverName = emp != null ? emp.Name : (d != null ? d.DriverCode : null),
                    FuelExpense = expensesQuery.Where(e => e.TripId == t.Id && e.ExpenseCategory == "FUEL").Sum(e => e.Amount),
                    TollExpense = expensesQuery.Where(e => e.TripId == t.Id && e.ExpenseCategory == "TOLL").Sum(e => e.Amount),
                    FoodExpense = expensesQuery.Where(e => e.TripId == t.Id && e.ExpenseCategory == "FOOD").Sum(e => e.Amount),
                    MaintenanceExpense = expensesQuery.Where(e => e.TripId == t.Id && e.ExpenseCategory == "MAINTENANCE").Sum(e => e.Amount),
                    OtherExpenses = expensesQuery.Where(e => e.TripId == t.Id && e.ExpenseCategory != "FUEL" && e.ExpenseCategory != "TOLL" && e.ExpenseCategory != "FOOD" && e.ExpenseCategory != "MAINTENANCE").Sum(e => e.Amount),
                    TotalExpense = expensesQuery.Where(e => e.TripId == t.Id).Sum(e => e.Amount)
                };

            var sortKey = (filter.SortBy ?? "tripDate").Trim().ToLowerInvariant();
            bool desc = filter.IsDescending;

            groupedExpenses = sortKey switch
            {
                "tripid" => desc ? groupedExpenses.OrderByDescending(x => x.TripId) : groupedExpenses.OrderBy(x => x.TripId),
                "tripnumber" => desc ? groupedExpenses.OrderByDescending(x => x.TripNumber).ThenByDescending(x => x.TripId) : groupedExpenses.OrderBy(x => x.TripNumber).ThenBy(x => x.TripId),
                "tripdate" => desc ? groupedExpenses.OrderByDescending(x => x.TripDate).ThenByDescending(x => x.TripId) : groupedExpenses.OrderBy(x => x.TripDate).ThenBy(x => x.TripId),
                "vehiclenumber" => desc ? groupedExpenses.OrderByDescending(x => x.VehicleNumber).ThenByDescending(x => x.TripId) : groupedExpenses.OrderBy(x => x.VehicleNumber).ThenBy(x => x.TripId),
                "drivername" => desc ? groupedExpenses.OrderByDescending(x => x.DriverName).ThenByDescending(x => x.TripId) : groupedExpenses.OrderBy(x => x.DriverName).ThenBy(x => x.TripId),
                "totalexpense" => desc ? groupedExpenses.OrderByDescending(x => x.TotalExpense).ThenByDescending(x => x.TripId) : groupedExpenses.OrderBy(x => x.TotalExpense).ThenBy(x => x.TripId),
                _ => throw new ArgumentException($"Invalid SortBy '{filter.SortBy}' for trip-expenses report.")
            };

            var total = await groupedExpenses.CountAsync(cancellationToken);
            if (applyPagination)
            {
                groupedExpenses = groupedExpenses.Skip((filter.PageNumber - 1) * filter.PageSize).Take(filter.PageSize);
            }
            else if (exportLimit.HasValue)
            {
                groupedExpenses = groupedExpenses.Take(exportLimit.Value);
            }

            var items = await groupedExpenses.ToListAsync(cancellationToken);
            return (items, total);
        }

        public async Task<(List<DriverPerformanceDto> Items, int TotalRecords)> GetDriversReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default)
        {
            var list = await BuildDriverPerformanceCoreAsync(organizationId, effectiveBranchId, filter, cancellationToken);

            var sortKey = (filter.SortBy ?? "totalTrips").Trim().ToLowerInvariant();
            bool desc = filter.IsDescending;

            IEnumerable<DriverPerformanceDto> sorted = sortKey switch
            {
                "driverid" => desc ? list.OrderByDescending(x => x.DriverId) : list.OrderBy(x => x.DriverId),
                "drivername" => desc ? list.OrderByDescending(x => x.DriverName).ThenBy(x => x.DriverId) : list.OrderBy(x => x.DriverName).ThenBy(x => x.DriverId),
                "totaltrips" => desc ? list.OrderByDescending(x => x.TotalTrips).ThenBy(x => x.DriverId) : list.OrderBy(x => x.TotalTrips).ThenBy(x => x.DriverId),
                "completedtrips" => desc ? list.OrderByDescending(x => x.CompletedTrips).ThenBy(x => x.DriverId) : list.OrderBy(x => x.CompletedTrips).ThenBy(x => x.DriverId),
                "delayedtrips" => desc ? list.OrderByDescending(x => x.DelayedTrips).ThenBy(x => x.DriverId) : list.OrderBy(x => x.DelayedTrips).ThenBy(x => x.DriverId),
                "totaldistance" => desc ? list.OrderByDescending(x => x.TotalDistance).ThenBy(x => x.DriverId) : list.OrderBy(x => x.TotalDistance).ThenBy(x => x.DriverId),
                "ontimedeliverypercentage" => desc ? list.OrderByDescending(x => x.OnTimeDeliveryPercentage).ThenBy(x => x.DriverId) : list.OrderBy(x => x.OnTimeDeliveryPercentage).ThenBy(x => x.DriverId),
                _ => throw new ArgumentException($"Invalid SortBy '{filter.SortBy}' for drivers report.")
            };

            return ApplyMemoryPagination(sorted.ToList(), filter, applyPagination, exportLimit);
        }

        public async Task<(List<VehicleReportDto> Items, int TotalRecords)> GetVehiclesReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default)
        {
            var raw = await BuildVehicleUtilizationCoreAsync(organizationId, effectiveBranchId, filter, cancellationToken);
            var list = raw.Select(v => new VehicleReportDto
            {
                VehicleId = v.VehicleId,
                VehicleNumber = v.VehicleNumber,
                VehicleType = v.VehicleType,
                RegistrationNumber = v.RegistrationNumber,
                TotalTrips = v.TotalTrips,
                TotalDistance = v.TotalDistance,
                ActiveDays = v.ActiveDays,
                UtilizationPercentage = v.UtilizationPercentage,
                VehicleStatus = v.VehicleStatus
            }).ToList();

            var sortKey = (filter.SortBy ?? "totalTrips").Trim().ToLowerInvariant();
            bool desc = filter.IsDescending;

            IEnumerable<VehicleReportDto> sorted = sortKey switch
            {
                "vehicleid" => desc ? list.OrderByDescending(x => x.VehicleId) : list.OrderBy(x => x.VehicleId),
                "vehiclenumber" => desc ? list.OrderByDescending(x => x.VehicleNumber).ThenBy(x => x.VehicleId) : list.OrderBy(x => x.VehicleNumber).ThenBy(x => x.VehicleId),
                "vehicletype" => desc ? list.OrderByDescending(x => x.VehicleType).ThenBy(x => x.VehicleId) : list.OrderBy(x => x.VehicleType).ThenBy(x => x.VehicleId),
                "totaltrips" => desc ? list.OrderByDescending(x => x.TotalTrips).ThenBy(x => x.VehicleId) : list.OrderBy(x => x.TotalTrips).ThenBy(x => x.VehicleId),
                "totaldistance" => desc ? list.OrderByDescending(x => x.TotalDistance).ThenBy(x => x.VehicleId) : list.OrderBy(x => x.TotalDistance).ThenBy(x => x.VehicleId),
                "activedays" => desc ? list.OrderByDescending(x => x.ActiveDays).ThenBy(x => x.VehicleId) : list.OrderBy(x => x.ActiveDays).ThenBy(x => x.VehicleId),
                "utilizationpercentage" => desc ? list.OrderByDescending(x => x.UtilizationPercentage ?? -1m).ThenBy(x => x.VehicleId) : list.OrderBy(x => x.UtilizationPercentage ?? decimal.MaxValue).ThenBy(x => x.VehicleId),
                _ => throw new ArgumentException($"Invalid SortBy '{filter.SortBy}' for vehicles report.")
            };

            return ApplyMemoryPagination(sorted.ToList(), filter, applyPagination, exportLimit);
        }

        public async Task<(List<CustomerReportDto> Items, int TotalRecords)> GetCustomersReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default)
        {
            var list = await BuildCustomerReportCoreAsync(organizationId, effectiveBranchId, filter, cancellationToken);

            var sortKey = (filter.SortBy ?? "totalRevenue").Trim().ToLowerInvariant();
            bool desc = filter.IsDescending;

            IEnumerable<CustomerReportDto> sorted = sortKey switch
            {
                "customerid" => desc ? list.OrderByDescending(x => x.CustomerId) : list.OrderBy(x => x.CustomerId),
                "customername" => desc ? list.OrderByDescending(x => x.CustomerName).ThenBy(x => x.CustomerId) : list.OrderBy(x => x.CustomerName).ThenBy(x => x.CustomerId),
                "totalshipments" => desc ? list.OrderByDescending(x => x.TotalShipments).ThenBy(x => x.CustomerId) : list.OrderBy(x => x.TotalShipments).ThenBy(x => x.CustomerId),
                "totalrevenue" => desc ? list.OrderByDescending(x => x.TotalRevenue).ThenBy(x => x.CustomerId) : list.OrderBy(x => x.TotalRevenue).ThenBy(x => x.CustomerId),
                "totalpayments" => desc ? list.OrderByDescending(x => x.TotalPayments).ThenBy(x => x.CustomerId) : list.OrderBy(x => x.TotalPayments).ThenBy(x => x.CustomerId),
                "outstandingamount" => desc ? list.OrderByDescending(x => x.OutstandingAmount).ThenBy(x => x.CustomerId) : list.OrderBy(x => x.OutstandingAmount).ThenBy(x => x.CustomerId),
                _ => throw new ArgumentException($"Invalid SortBy '{filter.SortBy}' for customers report.")
            };

            return ApplyMemoryPagination(sorted.ToList(), filter, applyPagination, exportLimit);
        }

        public async Task<(List<TransporterPerformanceDto> Items, int TotalRecords)> GetTransportersReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default)
        {
            var list = await BuildTransporterPerformanceCoreAsync(organizationId, effectiveBranchId, filter, cancellationToken);

            var sortKey = (filter.SortBy ?? "totalFreight").Trim().ToLowerInvariant();
            bool desc = filter.IsDescending;

            IEnumerable<TransporterPerformanceDto> sorted = sortKey switch
            {
                "transporterid" => desc ? list.OrderByDescending(x => x.TransporterId) : list.OrderBy(x => x.TransporterId),
                "transportername" => desc ? list.OrderByDescending(x => x.TransporterName).ThenBy(x => x.TransporterId) : list.OrderBy(x => x.TransporterName).ThenBy(x => x.TransporterId),
                "totaltrips" => desc ? list.OrderByDescending(x => x.TotalTrips).ThenBy(x => x.TransporterId) : list.OrderBy(x => x.TotalTrips).ThenBy(x => x.TransporterId),
                "totalfreight" => desc ? list.OrderByDescending(x => x.TotalFreight).ThenBy(x => x.TransporterId) : list.OrderBy(x => x.TotalFreight).ThenBy(x => x.TransporterId),
                "totalpaid" => desc ? list.OrderByDescending(x => x.TotalPaid).ThenBy(x => x.TransporterId) : list.OrderBy(x => x.TotalPaid).ThenBy(x => x.TransporterId),
                "outstandingamount" => desc ? list.OrderByDescending(x => x.OutstandingAmount).ThenBy(x => x.TransporterId) : list.OrderBy(x => x.OutstandingAmount).ThenBy(x => x.TransporterId),
                _ => throw new ArgumentException($"Invalid SortBy '{filter.SortBy}' for transporters report.")
            };

            return ApplyMemoryPagination(sorted.ToList(), filter, applyPagination, exportLimit);
        }

        public async Task<(List<ProfitabilityReportDto> Items, int TotalRecords)> GetProfitabilityReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default)
        {
            var list = await BuildMonthlyProfitabilityInternalAsync(organizationId, effectiveBranchId, filter, cancellationToken);

            var sortKey = (filter.SortBy ?? "period").Trim().ToLowerInvariant();
            bool desc = filter.IsDescending;

            IEnumerable<ProfitabilityReportDto> sorted = sortKey switch
            {
                "period" => desc ? list.OrderByDescending(x => x.Period) : list.OrderBy(x => x.Period),
                "totalshipments" => desc ? list.OrderByDescending(x => x.TotalShipments).ThenBy(x => x.Period) : list.OrderBy(x => x.TotalShipments).ThenBy(x => x.Period),
                "totalrevenue" => desc ? list.OrderByDescending(x => x.TotalRevenue).ThenBy(x => x.Period) : list.OrderBy(x => x.TotalRevenue).ThenBy(x => x.Period),
                "totalexpenses" => desc ? list.OrderByDescending(x => x.TotalExpenses).ThenBy(x => x.Period) : list.OrderBy(x => x.TotalExpenses).ThenBy(x => x.Period),
                "grossprofit" => desc ? list.OrderByDescending(x => x.GrossProfit).ThenBy(x => x.Period) : list.OrderBy(x => x.GrossProfit).ThenBy(x => x.Period),
                "profitmarginpercentage" => desc ? list.OrderByDescending(x => x.ProfitMarginPercentage).ThenBy(x => x.Period) : list.OrderBy(x => x.ProfitMarginPercentage).ThenBy(x => x.Period),
                _ => throw new ArgumentException($"Invalid SortBy '{filter.SortBy}' for profitability report.")
            };

            return ApplyMemoryPagination(sorted.ToList(), filter, applyPagination, exportLimit);
        }

        public async Task<(List<PendingDeliveryReportDto> Items, int TotalRecords)> GetPendingDeliveriesReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default)
        {
            var baseQuery = BuildFilteredShipmentsQuery(organizationId, effectiveBranchId, filter)
                .Where(s => !CompletedShipmentStatuses.Contains(s.ShipmentStatus) &&
                            !CancelledShipmentStatuses.Contains(s.ShipmentStatus));

            var query =
                from s in baseQuery
                join c in _context.LogisticsCustomers.AsNoTracking() on s.CustomerId equals c.Id into cj
                from c in cj.DefaultIfEmpty()
                join v in _context.LogisticsVehicles.AsNoTracking() on s.VehicleId equals v.Id into vj
                from v in vj.DefaultIfEmpty()
                join d in _context.LogisticsDriverProfiles.AsNoTracking() on s.DriverProfileId equals d.Id into dj
                from d in dj.DefaultIfEmpty()
                join emp in _context.Employees.AsNoTracking().Where(e => e.OrganizationId == organizationId) on d.EmployeeId equals emp.Employee_Id into ej
                from emp in ej.DefaultIfEmpty()
                join ol in _context.LogisticsLocations.AsNoTracking() on s.OriginLocationId equals ol.Id into olj
                from ol in olj.DefaultIfEmpty()
                join dl in _context.LogisticsLocations.AsNoTracking() on s.DestinationLocationId equals dl.Id into dlj
                from dl in dlj.DefaultIfEmpty()
                select new
                {
                    s.Id,
                    s.ShipmentNumber,
                    CustomerName = c != null ? c.CustomerName : string.Empty,
                    Origin = s.OriginName ?? (ol != null ? ol.LocationName : string.Empty),
                    Destination = s.DestinationName ?? (dl != null ? dl.LocationName : string.Empty),
                    VehicleNumber = v != null ? v.RegistrationNumber : null,
                    DriverName = emp != null ? emp.Name : (d != null ? d.DriverCode : null),
                    s.ExpectedDeliveryDate,
                    s.ShipmentStatus,
                    s.LastStatusUpdatedAt
                };

            var sortKey = (filter.SortBy ?? "expectedDelivery").Trim().ToLowerInvariant();
            bool desc = filter.IsDescending;

            query = sortKey switch
            {
                "shipmentid" => desc ? query.OrderByDescending(x => x.Id) : query.OrderBy(x => x.Id),
                "customername" => desc ? query.OrderByDescending(x => x.CustomerName).ThenByDescending(x => x.Id) : query.OrderBy(x => x.CustomerName).ThenBy(x => x.Id),
                "expecteddelivery" or "expecteddeliverydate" => desc ? query.OrderByDescending(x => x.ExpectedDeliveryDate).ThenByDescending(x => x.Id) : query.OrderBy(x => x.ExpectedDeliveryDate).ThenBy(x => x.Id),
                "currentstatus" => desc ? query.OrderByDescending(x => x.ShipmentStatus).ThenByDescending(x => x.Id) : query.OrderBy(x => x.ShipmentStatus).ThenBy(x => x.Id),
                "lastupdated" => desc ? query.OrderByDescending(x => x.LastStatusUpdatedAt).ThenByDescending(x => x.Id) : query.OrderBy(x => x.LastStatusUpdatedAt).ThenBy(x => x.Id),
                _ => throw new ArgumentException($"Invalid SortBy '{filter.SortBy}' for pending-deliveries report.")
            };

            var total = await query.CountAsync(cancellationToken);
            if (applyPagination)
            {
                query = query.Skip((filter.PageNumber - 1) * filter.PageSize).Take(filter.PageSize);
            }
            else if (exportLimit.HasValue)
            {
                query = query.Take(exportLimit.Value);
            }

            var now = DateTime.UtcNow;
            var rows = await query.ToListAsync(cancellationToken);

            var items = rows.Select(x => new PendingDeliveryReportDto
            {
                ShipmentId = x.Id,
                ShipmentNumber = x.ShipmentNumber,
                CustomerName = x.CustomerName,
                Origin = x.Origin,
                Destination = x.Destination,
                VehicleNumber = x.VehicleNumber,
                DriverName = x.DriverName,
                ExpectedDelivery = x.ExpectedDeliveryDate,
                CurrentStatus = x.ShipmentStatus,
                DelayDuration = x.ExpectedDeliveryDate.HasValue && x.ExpectedDeliveryDate.Value < now
                    ? Math.Round((decimal)(now - x.ExpectedDeliveryDate.Value).TotalHours, 2)
                    : null,
                LastUpdated = x.LastStatusUpdatedAt
            }).ToList();

            return (items, total);
        }

        public async Task<(List<PaymentReportDto> Items, int TotalRecords)> GetPaymentsReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default)
        {
            var query = BuildInvoiceFinancialProjection(organizationId, effectiveBranchId, filter, applyPaymentStatusFilter: true);

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                query = query.Where(x =>
                    x.InvoiceNumber.ToLower().Contains(term) ||
                    x.CustomerName.ToLower().Contains(term) ||
                    (x.ShipmentNumber != null && x.ShipmentNumber.ToLower().Contains(term)));
            }

            var sortKey = (filter.SortBy ?? "invoiceDate").Trim().ToLowerInvariant();
            bool desc = filter.IsDescending;

            query = sortKey switch
            {
                "invoiceid" => desc ? query.OrderByDescending(x => x.InvoiceId) : query.OrderBy(x => x.InvoiceId),
                "invoicenumber" => desc ? query.OrderByDescending(x => x.InvoiceNumber).ThenByDescending(x => x.InvoiceId) : query.OrderBy(x => x.InvoiceNumber).ThenBy(x => x.InvoiceId),
                "invoicedate" => desc ? query.OrderByDescending(x => x.InvoiceDate).ThenByDescending(x => x.InvoiceId) : query.OrderBy(x => x.InvoiceDate).ThenBy(x => x.InvoiceId),
                "customername" => desc ? query.OrderByDescending(x => x.CustomerName).ThenByDescending(x => x.InvoiceId) : query.OrderBy(x => x.CustomerName).ThenBy(x => x.InvoiceId),
                "invoiceamount" => desc ? query.OrderByDescending(x => x.NetAmount).ThenByDescending(x => x.InvoiceId) : query.OrderBy(x => x.NetAmount).ThenBy(x => x.InvoiceId),
                "paidamount" => desc ? query.OrderByDescending(x => x.PaidAmount).ThenByDescending(x => x.InvoiceId) : query.OrderBy(x => x.PaidAmount).ThenBy(x => x.InvoiceId),
                "outstandingamount" => desc ? query.OrderByDescending(x => x.NetAmount - x.PaidAmount).ThenByDescending(x => x.InvoiceId) : query.OrderBy(x => x.NetAmount - x.PaidAmount).ThenBy(x => x.InvoiceId),
                "paymentduedate" => desc ? query.OrderByDescending(x => x.DueDate).ThenByDescending(x => x.InvoiceId) : query.OrderBy(x => x.DueDate).ThenBy(x => x.InvoiceId),
                _ => throw new ArgumentException($"Invalid SortBy '{filter.SortBy}' for payments report.")
            };

            var total = await query.CountAsync(cancellationToken);
            if (applyPagination)
            {
                query = query.Skip((filter.PageNumber - 1) * filter.PageSize).Take(filter.PageSize);
            }
            else if (exportLimit.HasValue)
            {
                query = query.Take(exportLimit.Value);
            }

            var today = DateTime.UtcNow.Date;
            var rows = await query.ToListAsync(cancellationToken);

            var items = rows.Select(x =>
            {
                var net = Math.Round(x.NetAmount, 2);
                var paid = Math.Round(x.PaidAmount, 2);
                var outstanding = Math.Round(Math.Max(0m, net - paid), 2);
                var status = outstanding <= 0m
                    ? "PAID"
                    : (paid > 0m
                        ? "PARTIAL"
                        : (x.DueDate.HasValue && x.DueDate.Value.Date < today ? "OVERDUE" : "UNPAID"));

                return new PaymentReportDto
                {
                    InvoiceId = x.InvoiceId,
                    InvoiceNumber = x.InvoiceNumber,
                    InvoiceDate = x.InvoiceDate,
                    CustomerName = x.CustomerName,
                    ShipmentId = x.ShipmentId,
                    ShipmentNumber = x.ShipmentNumber,
                    InvoiceAmount = net,
                    PaidAmount = paid,
                    OutstandingAmount = outstanding,
                    PaymentDueDate = x.DueDate,
                    PaymentStatus = status
                };
            }).ToList();

            return (items, total);
        }

        public async Task<(List<FuelConsumptionReportDto> Items, int TotalRecords)> GetFuelConsumptionReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default)
        {
            var compat = await GetSchemaCompatibilityAsync(cancellationToken);
            if (compat.FuelUsesLegacyLiters)
            {
                return await GetLegacyFuelConsumptionReportAsync(
                    organizationId,
                    effectiveBranchId,
                    filter,
                    applyPagination,
                    exportLimit,
                    cancellationToken);
            }

            var fuelQuery = _context.LogisticsFuelLogs
                .AsNoTracking()
                .Where(f => f.OrganizationId == organizationId && !f.IsDeleted);

            if (effectiveBranchId.HasValue)
            {
                var branchId = effectiveBranchId.Value;
                fuelQuery = fuelQuery.Where(f =>
                    (f.Vehicle != null && f.Vehicle.HomeLocationId != null && _context.LogisticsLocations.Any(l =>
                        l.OrganizationId == organizationId && !l.IsDeleted && l.Id == f.Vehicle.HomeLocationId && l.BranchId == branchId))
                    || _context.LogisticsTripExpenses.Any(e =>
                        e.OrganizationId == organizationId && !e.IsDeleted && !e.IsVoid && e.FuelLogId == f.Id &&
                        (e.BranchId == branchId || (e.Trip != null && e.Trip.BranchId == branchId))));
            }

            if (filter.EffectiveFromUtc.HasValue)
            {
                var from = filter.EffectiveFromUtc.Value;
                fuelQuery = fuelQuery.Where(f => f.FuelDate >= from);
            }

            if (filter.EffectiveToExclusiveUtc.HasValue)
            {
                var toExcl = filter.EffectiveToExclusiveUtc.Value;
                fuelQuery = fuelQuery.Where(f => f.FuelDate < toExcl);
            }

            if (filter.VehicleId.HasValue)
            {
                fuelQuery = fuelQuery.Where(f => f.VehicleId == filter.VehicleId.Value);
            }

            if (filter.LocationId.HasValue)
            {
                var locId = filter.LocationId.Value;
                fuelQuery = fuelQuery.Where(f => f.Vehicle != null && f.Vehicle.HomeLocationId == locId);
            }

            if (filter.DriverId.HasValue)
            {
                var drvId = filter.DriverId.Value;
                fuelQuery = fuelQuery.Where(f =>
                    _context.LogisticsTripExpenses.Any(e => e.OrganizationId == organizationId && !e.IsDeleted && e.FuelLogId == f.Id && e.DriverProfileId == drvId)
                    || _context.LogisticsDriverVehicleAssignments.Any(a =>
                        a.OrganizationId == organizationId && a.DriverProfileId == drvId && a.VehicleId == f.VehicleId &&
                        a.AssignedFrom <= f.FuelDate && (a.AssignedTo == null || a.AssignedTo >= f.FuelDate)));
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                fuelQuery = fuelQuery.Where(f =>
                    (f.Vehicle != null && f.Vehicle.RegistrationNumber.ToLower().Contains(term)) ||
                    (f.FuelStation != null && f.FuelStation.ToLower().Contains(term)) ||
                    (f.ReceiptReference != null && f.ReceiptReference.ToLower().Contains(term)));
            }

            var query =
                from f in fuelQuery
                join v in _context.LogisticsVehicles.AsNoTracking() on f.VehicleId equals v.Id
                select new
                {
                    f.Id,
                    f.VehicleId,
                    VehicleNumber = v.RegistrationNumber,
                    LinkedTrip = _context.LogisticsTripExpenses
                        .Where(e => e.OrganizationId == organizationId && !e.IsDeleted && !e.IsVoid && e.FuelLogId == f.Id)
                        .Select(e => new { TripId = (int?)e.TripId, TripNumber = e.Trip != null ? e.Trip.TripNumber : null })
                        .FirstOrDefault(),
                    f.FuelDate,
                    f.QuantityLiters,
                    f.TotalCost,
                    f.DistanceCoveredKm,
                    f.CalculatedMileageKmPerL
                };

            var sortKey = (filter.SortBy ?? "fuelDate").Trim().ToLowerInvariant();
            bool desc = filter.IsDescending;

            query = sortKey switch
            {
                "vehicleid" => desc ? query.OrderByDescending(x => x.VehicleId).ThenByDescending(x => x.Id) : query.OrderBy(x => x.VehicleId).ThenBy(x => x.Id),
                "vehiclenumber" => desc ? query.OrderByDescending(x => x.VehicleNumber).ThenByDescending(x => x.Id) : query.OrderBy(x => x.VehicleNumber).ThenBy(x => x.Id),
                "fueldate" => desc ? query.OrderByDescending(x => x.FuelDate).ThenByDescending(x => x.Id) : query.OrderBy(x => x.FuelDate).ThenBy(x => x.Id),
                "fuelquantity" => desc ? query.OrderByDescending(x => x.QuantityLiters).ThenByDescending(x => x.Id) : query.OrderBy(x => x.QuantityLiters).ThenBy(x => x.Id),
                "fuelamount" => desc ? query.OrderByDescending(x => x.TotalCost).ThenByDescending(x => x.Id) : query.OrderBy(x => x.TotalCost).ThenBy(x => x.Id),
                "distancetravelled" => desc ? query.OrderByDescending(x => x.DistanceCoveredKm).ThenByDescending(x => x.Id) : query.OrderBy(x => x.DistanceCoveredKm).ThenBy(x => x.Id),
                _ => throw new ArgumentException($"Invalid SortBy '{filter.SortBy}' for fuel-consumption report.")
            };

            var total = await query.CountAsync(cancellationToken);
            if (applyPagination)
            {
                query = query.Skip((filter.PageNumber - 1) * filter.PageSize).Take(filter.PageSize);
            }
            else if (exportLimit.HasValue)
            {
                query = query.Take(exportLimit.Value);
            }

            var rows = await query.ToListAsync(cancellationToken);

            var items = rows.Select(x =>
            {
                decimal? efficiency = x.QuantityLiters > 0m && x.DistanceCoveredKm > 0m
                    ? Math.Round(x.DistanceCoveredKm / x.QuantityLiters, 2)
                    : (x.CalculatedMileageKmPerL.HasValue && x.CalculatedMileageKmPerL.Value > 0m ? x.CalculatedMileageKmPerL : null);

                return new FuelConsumptionReportDto
                {
                    VehicleId = x.VehicleId,
                    VehicleNumber = x.VehicleNumber,
                    TripId = x.LinkedTrip?.TripId,
                    TripNumber = x.LinkedTrip?.TripNumber,
                    FuelDate = x.FuelDate,
                    FuelQuantity = Math.Round(x.QuantityLiters, 3),
                    FuelAmount = Math.Round(x.TotalCost, 2),
                    DistanceTravelled = Math.Round(x.DistanceCoveredKm, 2),
                    FuelEfficiency = efficiency
                };
            }).ToList();

            return (items, total);
        }

        public async Task<(List<BranchPerformanceReportDto> Items, int TotalRecords)> GetBranchPerformanceReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default)
        {
            var branchesQuery = _context.Branches
                .AsNoTracking()
                .Where(b => b.OrganizationId == organizationId);

            if (effectiveBranchId.HasValue)
            {
                branchesQuery = branchesQuery.Where(b => b.Id == effectiveBranchId.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLower();
                branchesQuery = branchesQuery.Where(b =>
                    (b.BranchName != null && b.BranchName.ToLower().Contains(term)) ||
                    (b.Branch_Id != null && b.Branch_Id.ToLower().Contains(term)));
            }

            var branches = await branchesQuery
                .Select(b => new { b.Id, BranchName = b.BranchName ?? $"Branch #{b.Id}" })
                .ToListAsync(cancellationToken);

            if (!branches.Any())
            {
                return (new List<BranchPerformanceReportDto>(), 0);
            }

            var branchIds = branches.Select(b => b.Id).ToList();

            var shipmentsAgg = await BuildFilteredShipmentsQuery(organizationId, effectiveBranchId, filter)
                .Where(s => s.BranchId != null && branchIds.Contains(s.BranchId.Value))
                .GroupBy(s => s.BranchId!.Value)
                .Select(g => new
                {
                    BranchId = g.Key,
                    Total = g.Count(),
                    Completed = g.Count(s => CompletedShipmentStatuses.Contains(s.ShipmentStatus)),
                    Pending = g.Count(s => PendingShipmentStatuses.Contains(s.ShipmentStatus))
                })
                .ToListAsync(cancellationToken);

            var invoices = await BuildInvoiceFinancialProjection(organizationId, effectiveBranchId, filter, applyPaymentStatusFilter: true)
                .Where(i => i.BranchId != null && branchIds.Contains(i.BranchId.Value))
                .Select(i => new { BranchId = i.BranchId!.Value, i.NetAmount })
                .ToListAsync(cancellationToken);

            var tripExpenses = await BuildDeduplicatedEligibleTripExpensesQuery(organizationId, effectiveBranchId, filter)
                .Select(e => new { BranchId = e.BranchId ?? (e.Trip != null ? e.Trip.BranchId : null), e.Amount })
                .Where(x => x.BranchId != null && branchIds.Contains(x.BranchId.Value))
                .ToListAsync(cancellationToken);

            var settlements = await BuildEligibleSettlementsQuery(organizationId, effectiveBranchId, filter)
                .Select(s => new { BranchId = s.BranchId ?? (s.Trip != null ? s.Trip.BranchId : null), Net = s.TotalPayable > 0m ? s.TotalPayable : (s.FreightAmount + s.AdditionalCharges - s.DeductionAmount + s.TaxAmount) })
                .Where(x => x.BranchId != null && branchIds.Contains(x.BranchId.Value))
                .ToListAsync(cancellationToken);

            var unlinkedTripFreight = await BuildFilteredTripsQuery(organizationId, effectiveBranchId, filter)
                .Where(t => t.TripStatus != "CANCELLED" &&
                            t.TransporterId != null &&
                            t.BranchId != null &&
                            branchIds.Contains(t.BranchId.Value) &&
                            t.TransporterFreightAmount > 0m &&
                            !_context.LogisticsTransporterSettlements.Any(s =>
                                s.OrganizationId == organizationId &&
                                !s.IsDeleted &&
                                !ExcludedSettlementStatuses.Contains(s.Status) &&
                                s.TripId == t.Id))
                .Select(t => new { BranchId = t.BranchId!.Value, t.TransporterFreightAmount })
                .ToListAsync(cancellationToken);

            var standaloneFuel = await (
                from f in BuildStandaloneFuelLogsQuery(organizationId, effectiveBranchId, filter)
                join v in _context.LogisticsVehicles.AsNoTracking() on f.VehicleId equals v.Id
                join l in _context.LogisticsLocations.AsNoTracking() on v.HomeLocationId equals l.Id
                where l.BranchId != null && branchIds.Contains(l.BranchId.Value)
                select new { BranchId = l.BranchId!.Value, f.TotalCost })
                .ToListAsync(cancellationToken);

            var standaloneMaint = await (
                from m in BuildStandaloneMaintenanceQuery(organizationId, effectiveBranchId, filter)
                join v in _context.LogisticsVehicles.AsNoTracking() on m.VehicleId equals v.Id
                join l in _context.LogisticsLocations.AsNoTracking() on v.HomeLocationId equals l.Id
                where l.BranchId != null && branchIds.Contains(l.BranchId.Value)
                select new { BranchId = l.BranchId!.Value, Amount = m.ActualCost ?? 0m })
                .ToListAsync(cancellationToken);

            var list = branches.Select(b =>
            {
                var sh = shipmentsAgg.FirstOrDefault(x => x.BranchId == b.Id);
                var rev = Math.Round(invoices.Where(i => i.BranchId == b.Id).Sum(i => i.NetAmount), 2);
                var exp = Math.Round(
                    tripExpenses.Where(e => e.BranchId == b.Id).Sum(e => e.Amount)
                    + settlements.Where(s => s.BranchId == b.Id).Sum(s => s.Net)
                    + unlinkedTripFreight.Where(u => u.BranchId == b.Id).Sum(u => u.TransporterFreightAmount)
                    + standaloneFuel.Where(f => f.BranchId == b.Id).Sum(f => f.TotalCost)
                    + standaloneMaint.Where(m => m.BranchId == b.Id).Sum(m => m.Amount), 2);

                return new BranchPerformanceReportDto
                {
                    BranchId = b.Id,
                    BranchName = b.BranchName,
                    TotalShipments = sh?.Total ?? 0,
                    CompletedShipments = sh?.Completed ?? 0,
                    PendingShipments = sh?.Pending ?? 0,
                    Revenue = rev,
                    Expenses = exp,
                    Profit = Math.Round(rev - exp, 2)
                };
            }).ToList();

            var sortKey = (filter.SortBy ?? "revenue").Trim().ToLowerInvariant();
            bool desc = filter.IsDescending;

            IEnumerable<BranchPerformanceReportDto> sorted = sortKey switch
            {
                "branchid" => desc ? list.OrderByDescending(x => x.BranchId) : list.OrderBy(x => x.BranchId),
                "branchname" => desc ? list.OrderByDescending(x => x.BranchName).ThenBy(x => x.BranchId) : list.OrderBy(x => x.BranchName).ThenBy(x => x.BranchId),
                "totalshipments" => desc ? list.OrderByDescending(x => x.TotalShipments).ThenBy(x => x.BranchId) : list.OrderBy(x => x.TotalShipments).ThenBy(x => x.BranchId),
                "revenue" => desc ? list.OrderByDescending(x => x.Revenue).ThenBy(x => x.BranchId) : list.OrderBy(x => x.Revenue).ThenBy(x => x.BranchId),
                "expenses" => desc ? list.OrderByDescending(x => x.Expenses).ThenBy(x => x.BranchId) : list.OrderBy(x => x.Expenses).ThenBy(x => x.BranchId),
                "profit" => desc ? list.OrderByDescending(x => x.Profit).ThenBy(x => x.BranchId) : list.OrderBy(x => x.Profit).ThenBy(x => x.BranchId),
                _ => throw new ArgumentException($"Invalid SortBy '{filter.SortBy}' for branches report.")
            };

            return ApplyMemoryPagination(sorted.ToList(), filter, applyPagination, exportLimit);
        }

        public async Task<(List<DeliveryDelayReportDto> Items, int TotalRecords)> GetDeliveryDelaysReportAsync(
            int organizationId,
            int? effectiveBranchId,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit = null,
            CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;

            var delayedQuery = BuildFilteredShipmentsQuery(organizationId, effectiveBranchId, filter)
                .Where(s => !CancelledShipmentStatuses.Contains(s.ShipmentStatus) &&
                            (
                                (s.ExpectedDeliveryDate != null && s.ActualDeliveryDate != null && s.ActualDeliveryDate > s.ExpectedDeliveryDate) ||
                                (s.ExpectedDeliveryDate != null && s.ActualDeliveryDate == null && s.ExpectedDeliveryDate < now) ||
                                s.DeliveryStatus == "DELAYED"
                            ));

            var query =
                from s in delayedQuery
                join c in _context.LogisticsCustomers.AsNoTracking() on s.CustomerId equals c.Id into cj
                from c in cj.DefaultIfEmpty()
                join ol in _context.LogisticsLocations.AsNoTracking() on s.OriginLocationId equals ol.Id into olj
                from ol in olj.DefaultIfEmpty()
                join dl in _context.LogisticsLocations.AsNoTracking() on s.DestinationLocationId equals dl.Id into dlj
                from dl in dlj.DefaultIfEmpty()
                select new
                {
                    s.Id,
                    s.ShipmentNumber,
                    CustomerName = c != null ? c.CustomerName : string.Empty,
                    Origin = s.OriginName ?? (ol != null ? ol.LocationName : string.Empty),
                    Destination = s.DestinationName ?? (dl != null ? dl.LocationName : string.Empty),
                    s.ExpectedDeliveryDate,
                    s.ActualDeliveryDate,
                    s.DelayReason,
                    s.ShipmentStatus
                };

            var sortKey = (filter.SortBy ?? "expectedDeliveryDate").Trim().ToLowerInvariant();
            bool desc = filter.IsDescending;

            query = sortKey switch
            {
                "shipmentid" => desc ? query.OrderByDescending(x => x.Id) : query.OrderBy(x => x.Id),
                "customername" => desc ? query.OrderByDescending(x => x.CustomerName).ThenByDescending(x => x.Id) : query.OrderBy(x => x.CustomerName).ThenBy(x => x.Id),
                "expecteddeliverydate" => desc ? query.OrderByDescending(x => x.ExpectedDeliveryDate).ThenByDescending(x => x.Id) : query.OrderBy(x => x.ExpectedDeliveryDate).ThenBy(x => x.Id),
                "actualdeliverydate" => desc ? query.OrderByDescending(x => x.ActualDeliveryDate).ThenByDescending(x => x.Id) : query.OrderBy(x => x.ActualDeliveryDate).ThenBy(x => x.Id),
                "currentstatus" => desc ? query.OrderByDescending(x => x.ShipmentStatus).ThenByDescending(x => x.Id) : query.OrderBy(x => x.ShipmentStatus).ThenBy(x => x.Id),
                _ => throw new ArgumentException($"Invalid SortBy '{filter.SortBy}' for delivery-delays report.")
            };

            var total = await query.CountAsync(cancellationToken);
            if (applyPagination)
            {
                query = query.Skip((filter.PageNumber - 1) * filter.PageSize).Take(filter.PageSize);
            }
            else if (exportLimit.HasValue)
            {
                query = query.Take(exportLimit.Value);
            }

            var rows = await query.ToListAsync(cancellationToken);

            var items = rows.Select(x =>
            {
                decimal delayHours = 0m;
                if (x.ExpectedDeliveryDate.HasValue)
                {
                    var end = x.ActualDeliveryDate ?? now;
                    var diff = (end - x.ExpectedDeliveryDate.Value).TotalHours;
                    delayHours = diff > 0 ? Math.Round((decimal)diff, 2) : 0m;
                }

                return new DeliveryDelayReportDto
                {
                    ShipmentId = x.Id,
                    ShipmentNumber = x.ShipmentNumber,
                    CustomerName = x.CustomerName,
                    Origin = x.Origin,
                    Destination = x.Destination,
                    ExpectedDeliveryDate = x.ExpectedDeliveryDate,
                    ActualDeliveryDate = x.ActualDeliveryDate,
                    DelayDuration = delayHours,
                    DelayReason = x.DelayReason,
                    CurrentStatus = x.ShipmentStatus
                };
            }).ToList();

            return (items, total);
        }

        // ================= FILTER MASTER DATA (PHASE 7) =================

        public async Task<LogisticsReportFiltersMasterDto> GetFilterMasterDataAsync(
            int organizationId,
            int? restrictedBranchId,
            bool hasFinancialAccess,
            CancellationToken cancellationToken = default)
        {
            var branchesQuery = _context.Branches
                .AsNoTracking()
                .Where(b => b.OrganizationId == organizationId);

            if (restrictedBranchId.HasValue)
            {
                branchesQuery = branchesQuery.Where(b => b.Id == restrictedBranchId.Value);
            }

            var branches = await branchesQuery
                .OrderBy(b => b.BranchName)
                .Select(b => new FilterOptionDto
                {
                    Id = b.Id,
                    Code = b.Branch_Id ?? b.Id.ToString(),
                    Name = b.BranchName ?? $"Branch #{b.Id}",
                    BranchId = b.Id
                })
                .ToListAsync(cancellationToken);

            var locationsQuery = _context.LogisticsLocations
                .AsNoTracking()
                .Where(l => l.OrganizationId == organizationId && !l.IsDeleted && l.IsActive);

            if (restrictedBranchId.HasValue)
            {
                locationsQuery = locationsQuery.Where(l => l.BranchId == restrictedBranchId.Value);
            }

            var locations = await locationsQuery
                .OrderBy(l => l.LocationName)
                .Select(l => new FilterOptionDto
                {
                    Id = l.Id,
                    Code = l.LocationCode,
                    Name = l.LocationName,
                    BranchId = l.BranchId
                })
                .ToListAsync(cancellationToken);

            var transporters = await _context.LogisticsTransporters
                .AsNoTracking()
                .Where(t => t.OrganizationId == organizationId && !t.IsDeleted && t.IsActive)
                .OrderBy(t => t.TransporterName)
                .Select(t => new FilterOptionDto
                {
                    Id = t.Id,
                    Code = t.TransporterCode,
                    Name = t.TransporterName
                })
                .ToListAsync(cancellationToken);

            var vehiclesQuery = _context.LogisticsVehicles
                .AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted && v.IsActive);

            if (restrictedBranchId.HasValue)
            {
                var brId = restrictedBranchId.Value;
                vehiclesQuery = vehiclesQuery.Where(v =>
                    v.HomeLocationId != null &&
                    _context.LogisticsLocations.Any(l => l.OrganizationId == organizationId && !l.IsDeleted && l.Id == v.HomeLocationId && l.BranchId == brId));
            }

            var vehicles = await vehiclesQuery
                .OrderBy(v => v.RegistrationNumber)
                .Select(v => new FilterOptionDto
                {
                    Id = v.Id,
                    Code = v.VehicleCode,
                    Name = v.RegistrationNumber
                })
                .ToListAsync(cancellationToken);

            var driversQuery =
                from d in _context.LogisticsDriverProfiles.AsNoTracking()
                where d.OrganizationId == organizationId && !d.IsDeleted && d.IsActive
                join e in _context.Employees.AsNoTracking().Where(e => e.OrganizationId == organizationId)
                    on d.EmployeeId equals e.Employee_Id into ej
                from e in ej.DefaultIfEmpty()
                select new { d.Id, d.DriverCode, d.HomeLocationId, Name = e != null ? e.Name : d.DriverCode };

            if (restrictedBranchId.HasValue)
            {
                var brId = restrictedBranchId.Value;
                driversQuery = driversQuery.Where(d =>
                    d.HomeLocationId != null &&
                    _context.LogisticsLocations.Any(l => l.OrganizationId == organizationId && !l.IsDeleted && l.Id == d.HomeLocationId && l.BranchId == brId));
            }

            var drivers = await driversQuery
                .OrderBy(d => d.Name)
                .Select(d => new FilterOptionDto
                {
                    Id = d.Id,
                    Code = d.DriverCode,
                    Name = d.Name
                })
                .ToListAsync(cancellationToken);

            var customers = await _context.LogisticsCustomers
                .AsNoTracking()
                .Where(c => c.OrganizationId == organizationId && !c.IsDeleted && c.IsActive)
                .OrderBy(c => c.CustomerName)
                .Select(c => new FilterOptionDto
                {
                    Id = c.Id,
                    Code = c.CustomerCode,
                    Name = c.CustomerName
                })
                .ToListAsync(cancellationToken);

            return new LogisticsReportFiltersMasterDto
            {
                Branches = branches,
                Locations = locations,
                Transporters = transporters,
                Vehicles = vehicles,
                Drivers = drivers,
                Customers = customers,
                ShipmentStatuses = new List<string>
                {
                    "PENDING", "BOOKED", "ASSIGNED", "DISPATCHED", "IN_TRANSIT", "OUT_FOR_DELIVERY", "DELIVERED", "COMPLETED", "CANCELLED"
                },
                PaymentStatuses = hasFinancialAccess
                    ? new List<string> { "UNPAID", "PARTIAL", "PAID", "OVERDUE", "CANCELLED", "VOID" }
                    : new List<string>(),
                DeliveryStatuses = new List<string>
                {
                    "PENDING", "IN_TRANSIT", "ON_TIME", "DELAYED", "DELIVERED", "FAILED", "CANCELLED"
                },
                HasFinancialAccess = hasFinancialAccess,
                RestrictedBranchId = restrictedBranchId
            };
        }

        private static (List<T> Items, int TotalRecords) ApplyMemoryPagination<T>(
            List<T> source,
            LogisticsReportFilterDto filter,
            bool applyPagination,
            int? exportLimit)
        {
            var total = source.Count;
            if (applyPagination)
            {
                var paged = source
                    .Skip((filter.PageNumber - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .ToList();
                return (paged, total);
            }

            if (exportLimit.HasValue)
            {
                return (source.Take(exportLimit.Value).ToList(), total);
            }

            return (source, total);
        }
    }
}
