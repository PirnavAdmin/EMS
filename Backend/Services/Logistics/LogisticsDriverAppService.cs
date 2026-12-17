using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class LogisticsDriverAppService : LogisticsServiceBase, ILogisticsDriverAppService
    {
        private readonly LogisticsOpsDbContext _logisticsDb;
        private readonly AppDbContext _appDb;

        public LogisticsDriverAppService(
            LogisticsOpsDbContext logisticsDb,
            AppDbContext appDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
            _appDb = appDb;
        }

        public async Task<DriverActivityResponseDto> GetDriverActivityAsync(
            int page = 1,
            int pageSize = 20,
            string? status = null,
            string? search = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var employees = await _appDb.Employees
                .AsNoTracking()
                .Where(e => e.OrganizationId == tenant.OrganizationId)
                .Select(e => new { e.Employee_Id, e.Name })
                .ToListAsync(cancellationToken);

            var empNameById = employees
                .Where(e => !string.IsNullOrWhiteSpace(e.Employee_Id))
                .GroupBy(e => e.Employee_Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);

            var driverProfiles = await _logisticsDb.DriverProfiles
                .AsNoTracking()
                .Where(d => d.OrganizationId == tenant.OrganizationId && !d.IsDeleted && d.IsActive)
                .OrderBy(d => d.DriverCode)
                .ToListAsync(cancellationToken);

            var activeAssignments = await _appDb.LogisticsDriverVehicleAssignments
                .AsNoTracking()
                .Where(a => a.OrganizationId == tenant.OrganizationId && a.Status == "ACTIVE" && a.IsActive)
                .ToListAsync(cancellationToken);

            var vehiclePlatesById = await _logisticsDb.Vehicles
                .AsNoTracking()
                .Where(v => v.OrganizationId == tenant.OrganizationId && !v.IsDeleted)
                .ToDictionaryAsync(v => v.Id, v => v.RegistrationNumber, cancellationToken);

            var activeVehicleByDriver = activeAssignments
                .GroupBy(a => a.DriverProfileId)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderByDescending(a => a.IsPrimary).ThenByDescending(a => a.AssignedFrom).First().VehicleId);

            var driverRoster = driverProfiles.Select(d =>
            {
                var name = !string.IsNullOrWhiteSpace(d.HrmsEmployeeId) && empNameById.TryGetValue(d.HrmsEmployeeId, out var empName)
                    ? empName
                    : d.DriverCode;
                int? assignedVehicleId = activeVehicleByDriver.TryGetValue(d.Id, out var vid) ? vid : null;
                string? plate = assignedVehicleId.HasValue && vehiclePlatesById.TryGetValue(assignedVehicleId.Value, out var reg)
                    ? reg
                    : null;

                return new DriverRosterOptionDto
                {
                    Id = d.Id,
                    DriverId = d.Id,
                    DriverCode = d.DriverCode,
                    EmployeeId = d.HrmsEmployeeId,
                    DriverName = name,
                    AvailabilityStatus = d.OperationalStatus,
                    IsDispatchEligible = d.IsDispatchEligible,
                    VehicleId = assignedVehicleId,
                    VehiclePlate = plate
                };
            }).ToList();

            var tripsQuery = _logisticsDb.Trips
                .AsNoTracking()
                .Include(t => t.Route)
                .Include(t => t.Vehicle)
                .Include(t => t.DriverProfile)
                .Include(t => t.PreTripInspections)
                .Where(t => t.OrganizationId == tenant.OrganizationId && !t.IsDeleted);

            if (!string.IsNullOrWhiteSpace(status))
            {
                var statusNormalized = status.Trim().ToLowerInvariant();
                tripsQuery = tripsQuery.Where(t => t.Status.ToLower() == statusNormalized);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                var matchingEmployeeIds = employees
                    .Where(e => !string.IsNullOrWhiteSpace(e.Name) && e.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
                    .Select(e => e.Employee_Id)
                    .ToList();

                tripsQuery = tripsQuery.Where(t =>
                    t.TripNumber.Contains(term) ||
                    (t.Vehicle != null && t.Vehicle.RegistrationNumber.Contains(term)) ||
                    (t.Route != null && t.Route.RouteName.Contains(term)) ||
                    (t.DriverProfile != null && (
                        t.DriverProfile.DriverCode.Contains(term) ||
                        (t.DriverProfile.HrmsEmployeeId != null && matchingEmployeeIds.Contains(t.DriverProfile.HrmsEmployeeId)))));
            }

            var totalCount = await tripsQuery.CountAsync(cancellationToken);
            var pagedTrips = await tripsQuery
                .OrderByDescending(t => t.ActualStartUtc ?? t.PlannedStartUtc ?? t.CreatedAtUtc)
                .ThenByDescending(t => t.Id)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            var driverIdsOnPage = pagedTrips
                .Where(t => t.DriverProfileId.HasValue)
                .Select(t => t.DriverProfileId!.Value)
                .Distinct()
                .ToList();

            var recentDutyLogs = driverIdsOnPage.Count > 0
                ? await _appDb.LogisticsDriverDutyLogs
                    .AsNoTracking()
                    .Where(l => l.OrganizationId == tenant.OrganizationId && driverIdsOnPage.Contains(l.DriverProfileId))
                    .OrderByDescending(l => l.DutyStartAt)
                    .ToListAsync(cancellationToken)
                : new List<Models.Logistics.DriverDutyLog>();

            var latestDutyByDriver = recentDutyLogs
                .GroupBy(l => l.DriverProfileId)
                .ToDictionary(g => g.Key, g => g.First());

            var activityRows = pagedTrips.Select(t =>
            {
                var driverProfile = t.DriverProfile;
                string? driverName = null;
                if (driverProfile != null)
                {
                    driverName = !string.IsNullOrWhiteSpace(driverProfile.HrmsEmployeeId) && empNameById.TryGetValue(driverProfile.HrmsEmployeeId, out var empName)
                        ? empName
                        : driverProfile.DriverCode;
                }

                latestDutyByDriver.TryGetValue(t.DriverProfileId ?? -1, out var dutyLog);
                var latestInspection = t.PreTripInspections
                    .OrderByDescending(i => i.InspectedAtUtc)
                    .FirstOrDefault();

                return new DriverActivityRowDto
                {
                    Id = t.Id,
                    TripId = t.Id,
                    TripNumber = t.TripNumber,
                    DriverId = t.DriverProfileId,
                    DriverProfileId = t.DriverProfileId,
                    DriverCode = driverProfile?.DriverCode,
                    EmployeeId = driverProfile?.HrmsEmployeeId,
                    DriverName = driverName,
                    VehicleId = t.VehicleId,
                    VehiclePlate = t.Vehicle?.RegistrationNumber,
                    RouteId = t.RouteId,
                    RouteName = t.Route?.RouteName,
                    Status = t.Status,
                    CheckInTime = t.ActualStartUtc ?? dutyLog?.DutyStartAt ?? t.PlannedStartUtc ?? t.CreatedAtUtc,
                    InspectionResult = latestInspection?.Outcome,
                    DutyStatus = dutyLog?.Status,
                    ShiftType = dutyLog?.ShiftType,
                    PlannedStartUtc = t.PlannedStartUtc,
                    ActualStartUtc = t.ActualStartUtc,
                    CompletedAtUtc = t.CompletedAtUtc,
                    UpdatedAtUtc = t.UpdatedAtUtc ?? t.CreatedAtUtc
                };
            }).ToList();

            return new DriverActivityResponseDto
            {
                Activity = activityRows,
                Drivers = driverRoster,
                TotalCount = totalCount,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        public async Task<LogisticsPagedResult<DriverPodSummaryDto>> GetPodsAsync(
            int page = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var employees = await _appDb.Employees
                .AsNoTracking()
                .Where(e => e.OrganizationId == tenant.OrganizationId)
                .Select(e => new { e.Employee_Id, e.Name })
                .ToListAsync(cancellationToken);

            var empNameById = employees
                .Where(e => !string.IsNullOrWhiteSpace(e.Employee_Id))
                .GroupBy(e => e.Employee_Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);

            var query = _logisticsDb.ProofsOfDelivery
                .AsNoTracking()
                .Include(p => p.Trip)
                .Include(p => p.RecordedByDriverProfile)
                .Include(p => p.Items)
                .Include(p => p.Media)
                .Where(p => p.OrganizationId == tenant.OrganizationId && !p.IsDeleted);

            var totalCount = await query.CountAsync(cancellationToken);
            var pods = await query
                .OrderByDescending(p => p.DeliveredAtUtc)
                .ThenByDescending(p => p.Id)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            var items = pods.Select(p =>
            {
                var driver = p.RecordedByDriverProfile;
                string? driverName = null;
                if (driver != null)
                {
                    driverName = !string.IsNullOrWhiteSpace(driver.HrmsEmployeeId) && empNameById.TryGetValue(driver.HrmsEmployeeId, out var name)
                        ? name
                        : driver.DriverCode;
                }

                return new DriverPodSummaryDto
                {
                    Id = p.Id,
                    TripId = p.TripId,
                    TripNumber = p.Trip?.TripNumber,
                    ConsignmentId = p.ConsignmentId,
                    TripStopId = p.TripStopId,
                    RecordedByDriverProfileId = p.RecordedByDriverProfileId,
                    DriverName = driverName,
                    ClientOperationId = p.ClientOperationId,
                    DeliveryOutcome = p.DeliveryOutcome,
                    RecipientName = p.RecipientName,
                    RecipientPhone = p.RecipientPhone,
                    Remarks = p.Remarks,
                    OtpVerified = p.OtpVerified,
                    SignatureCaptured = p.SignatureCaptured,
                    DeliveredAtUtc = p.DeliveredAtUtc,
                    ItemCount = p.Items.Count,
                    MediaCount = p.Media.Count
                };
            }).ToList();

            return new LogisticsPagedResult<DriverPodSummaryDto>
            {
                Items = items,
                TotalCount = totalCount,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        public async Task<LogisticsPagedResult<OfflineQueueItemDto>> GetOfflineQueueAsync(
            int page = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var employees = await _appDb.Employees
                .AsNoTracking()
                .Where(e => e.OrganizationId == tenant.OrganizationId)
                .Select(e => new { e.Employee_Id, e.Name })
                .ToListAsync(cancellationToken);

            var empNameById = employees
                .Where(e => !string.IsNullOrWhiteSpace(e.Employee_Id))
                .GroupBy(e => e.Employee_Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);

            var query = _logisticsDb.OfflineSyncOperations
                .AsNoTracking()
                .Include(o => o.DriverProfile)
                .Where(o => o.OrganizationId == tenant.OrganizationId);

            var totalCount = await query.CountAsync(cancellationToken);
            var ops = await query
                .OrderByDescending(o => o.ProcessedAtUtc)
                .ThenByDescending(o => o.Id)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            var items = ops.Select(o =>
            {
                var driver = o.DriverProfile;
                string? driverName = null;
                if (driver != null)
                {
                    driverName = !string.IsNullOrWhiteSpace(driver.HrmsEmployeeId) && empNameById.TryGetValue(driver.HrmsEmployeeId, out var name)
                        ? name
                        : driver.DriverCode;
                }

                return new OfflineQueueItemDto
                {
                    Id = o.Id,
                    DriverProfileId = o.DriverProfileId,
                    DriverName = driverName,
                    DriverCode = driver?.DriverCode,
                    ClientOperationId = o.ClientOperationId,
                    OperationType = o.OperationType,
                    Status = o.Status,
                    ResultEntityId = o.ResultEntityId,
                    ResultMessage = o.ResultMessage,
                    ProcessedAtUtc = o.ProcessedAtUtc
                };
            }).ToList();

            return new LogisticsPagedResult<OfflineQueueItemDto>
            {
                Items = items,
                TotalCount = totalCount,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }
    }
}

