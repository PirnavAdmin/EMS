using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Helpers.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class LocationRouteService : ILocationRouteService
    {
        private readonly AppDbContext _context;
        private readonly INumberSequenceService _sequenceService;
        private readonly IAuditLogService _auditLogService;

        public LocationRouteService(
            AppDbContext context,
            INumberSequenceService sequenceService,
            IAuditLogService auditLogService)
        {
            _context = context;
            _sequenceService = sequenceService;
            _auditLogService = auditLogService;
        }

        public async Task<object> GetBranchesLookupAsync(int organizationId)
        {
            return await _context.Branches
                .AsNoTracking()
                .Where(b => b.OrganizationId == organizationId)
                .OrderBy(b => b.BranchName)
                .Select(b => new
                {
                    b.Id,
                    b.Branch_Id,
                    b.BranchName,
                    b.Email,
                    b.PhoneNumber
                })
                .ToListAsync();
        }

        public async Task<List<LocationDto>> GetLocationsAsync(int organizationId)
        {
            var locations = await _context.LogisticsLocations
                .AsNoTracking()
                .Where(l => l.OrganizationId == organizationId && !l.IsDeleted)
                .OrderBy(l => l.LocationName)
                .ToListAsync();

            var branchNames = await _context.Branches
                .AsNoTracking()
                .Where(b => b.OrganizationId == organizationId)
                .ToDictionaryAsync(b => b.Id, b => b.BranchName);

            return locations.Select(l => new LocationDto
            {
                Id = l.Id,
                LocationCode = l.LocationCode,
                LocationName = l.LocationName,
                LocationType = l.LocationType,
                BranchId = l.BranchId,
                BranchName = l.BranchId.HasValue && branchNames.TryGetValue(l.BranchId.Value, out var bn) ? bn : null,
                AddressLine1 = l.AddressLine1,
                City = l.City,
                State = l.State,
                PostalCode = l.PostalCode,
                Country = l.Country,
                Latitude = l.Latitude,
                Longitude = l.Longitude,
                GeofenceRadiusMeters = l.GeofenceRadiusMeters,
                ContactPerson = l.ContactPerson,
                ContactPhone = l.ContactPhone,
                IsActive = l.IsActive
            }).ToList();
        }

        public async Task<LocationDto?> GetLocationByIdAsync(int organizationId, int id)
        {
            var list = await GetLocationsAsync(organizationId);
            return list.FirstOrDefault(l => l.Id == id);
        }

        public async Task<LocationDto> CreateLocationAsync(int organizationId, string actor, SaveLocationDto dto, ClaimsPrincipal? user = null)
        {
            var branchName = await ValidateBranchAsync(organizationId, dto.BranchId);

            var code = string.IsNullOrWhiteSpace(dto.LocationCode)
                ? await _sequenceService.GenerateNextCodeAsync(organizationId, "LOC", actor, "LOC-")
                : LogisticsTenantHelper.NormalizeCode(dto.LocationCode);

            if (await _context.LogisticsLocations.AnyAsync(l => l.OrganizationId == organizationId && !l.IsDeleted && l.LocationCode == code))
                throw new InvalidOperationException($"Location code '{code}' already exists.");

            var entity = new LogisticsLocation
            {
                OrganizationId = organizationId,
                LocationCode = code,
                LocationName = dto.LocationName.Trim(),
                LocationType = string.IsNullOrWhiteSpace(dto.LocationType) ? "HUB" : dto.LocationType.Trim().ToUpperInvariant(),
                BranchId = dto.BranchId,
                AddressLine1 = LogisticsTenantHelper.TrimOrNull(dto.AddressLine1),
                City = LogisticsTenantHelper.TrimOrNull(dto.City),
                State = LogisticsTenantHelper.TrimOrNull(dto.State),
                PostalCode = LogisticsTenantHelper.TrimOrNull(dto.PostalCode),
                Country = string.IsNullOrWhiteSpace(dto.Country) ? "India" : dto.Country.Trim(),
                Latitude = dto.Latitude,
                Longitude = dto.Longitude,
                GeofenceRadiusMeters = dto.GeofenceRadiusMeters <= 0 ? 250 : (int)dto.GeofenceRadiusMeters,
                ContactPerson = LogisticsTenantHelper.TrimOrNull(dto.ContactPerson),
                ContactPhone = LogisticsTenantHelper.TrimOrNull(dto.ContactPhone),
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsLocations.Add(entity);
            await _context.SaveChangesAsync();

            var result = MapLocation(entity, branchName);
            await _auditLogService.LogCreateAsync("LogisticsMasters", nameof(LogisticsLocation), entity.Id.ToString(),
                $"Created location {entity.LocationCode}", result, user: user);
            return result;
        }

        public async Task<LocationDto> UpdateLocationAsync(int organizationId, int id, string actor, SaveLocationDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsLocations
                .FirstOrDefaultAsync(l => l.OrganizationId == organizationId && l.Id == id && !l.IsDeleted)
                ?? throw new KeyNotFoundException("Location not found.");

            var branchName = await ValidateBranchAsync(organizationId, dto.BranchId);

            var code = string.IsNullOrWhiteSpace(dto.LocationCode)
                ? entity.LocationCode
                : LogisticsTenantHelper.NormalizeCode(dto.LocationCode);

            if (await _context.LogisticsLocations.AnyAsync(l => l.OrganizationId == organizationId && !l.IsDeleted && l.Id != id && l.LocationCode == code))
                throw new InvalidOperationException($"Location code '{code}' already exists.");

            var oldDto = MapLocation(entity, null);

            entity.LocationCode = code;
            entity.LocationName = dto.LocationName.Trim();
            entity.LocationType = string.IsNullOrWhiteSpace(dto.LocationType) ? "HUB" : dto.LocationType.Trim().ToUpperInvariant();
            entity.BranchId = dto.BranchId;
            entity.AddressLine1 = LogisticsTenantHelper.TrimOrNull(dto.AddressLine1);
            entity.City = LogisticsTenantHelper.TrimOrNull(dto.City);
            entity.State = LogisticsTenantHelper.TrimOrNull(dto.State);
            entity.PostalCode = LogisticsTenantHelper.TrimOrNull(dto.PostalCode);
            entity.Country = string.IsNullOrWhiteSpace(dto.Country) ? "India" : dto.Country.Trim();
            entity.Latitude = dto.Latitude;
            entity.Longitude = dto.Longitude;
            entity.GeofenceRadiusMeters = dto.GeofenceRadiusMeters <= 0 ? 250 : (int)dto.GeofenceRadiusMeters;
            entity.ContactPerson = LogisticsTenantHelper.TrimOrNull(dto.ContactPerson);
            entity.ContactPhone = LogisticsTenantHelper.TrimOrNull(dto.ContactPhone);
            entity.IsActive = dto.IsActive;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            var newDto = MapLocation(entity, branchName);
            await _auditLogService.LogUpdateAsync("LogisticsMasters", nameof(LogisticsLocation), entity.Id.ToString(),
                $"Updated location {entity.LocationCode}", oldDto, newDto, user: user);
            return newDto;
        }

        public async Task DeleteLocationAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsLocations
                .FirstOrDefaultAsync(l => l.OrganizationId == organizationId && l.Id == id && !l.IsDeleted)
                ?? throw new KeyNotFoundException("Location not found.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("LogisticsMasters", nameof(LogisticsLocation), entity.Id.ToString(),
                $"Deleted location {entity.LocationCode}", MapLocation(entity, null), user: user);
        }

        public async Task<List<RouteDto>> GetRoutesAsync(int organizationId)
        {
            var routes = await _context.LogisticsRoutes
                .AsNoTracking()
                .Include(r => r.Stops)
                .Where(r => r.OrganizationId == organizationId && !r.IsDeleted)
                .OrderBy(r => r.RouteName)
                .ToListAsync();

            var locations = await _context.LogisticsLocations
                .AsNoTracking()
                .Where(l => l.OrganizationId == organizationId && !l.IsDeleted)
                .ToDictionaryAsync(l => l.Id);

            return routes.Select(r => MapRoute(r, locations)).ToList();
        }

        public async Task<RouteDto?> GetRouteByIdAsync(int organizationId, int id)
        {
            var route = await _context.LogisticsRoutes
                .AsNoTracking()
                .Include(r => r.Stops)
                .FirstOrDefaultAsync(r => r.OrganizationId == organizationId && r.Id == id && !r.IsDeleted);
            if (route == null) return null;

            var locations = await _context.LogisticsLocations
                .AsNoTracking()
                .Where(l => l.OrganizationId == organizationId && !l.IsDeleted)
                .ToDictionaryAsync(l => l.Id);

            return MapRoute(route, locations);
        }

        public async Task<RouteDto> CreateRouteAsync(int organizationId, string actor, SaveRouteDto dto, ClaimsPrincipal? user = null)
        {
            var locations = await ValidateRouteAndStopsAsync(organizationId, dto);

            var code = string.IsNullOrWhiteSpace(dto.RouteCode)
                ? await _sequenceService.GenerateNextCodeAsync(organizationId, "RTE", actor, "RTE-")
                : LogisticsTenantHelper.NormalizeCode(dto.RouteCode);

            if (await _context.LogisticsRoutes.AnyAsync(r => r.OrganizationId == organizationId && !r.IsDeleted && r.RouteCode == code))
                throw new InvalidOperationException($"Route code '{code}' already exists.");

            var orderedStops = (dto.Stops ?? new List<SaveRouteStopDto>())
                .OrderBy(s => s.StopOrder)
                .ToList();

            var totalDist = orderedStops.Count > 0
                ? orderedStops.Sum(s => s.DistanceFromPreviousKm)
                : dto.TotalDistanceKm;
            var totalMins = orderedStops.Count > 0
                ? orderedStops.Sum(s => s.EstimatedMinutesFromPrevious + s.DwellMinutes)
                : dto.EstimatedDurationMinutes;

            var entity = new LogisticsRoute
            {
                OrganizationId = organizationId,
                RouteCode = code,
                RouteName = dto.RouteName.Trim(),
                OriginLocationId = dto.OriginLocationId,
                DestinationLocationId = dto.DestinationLocationId,
                TotalDistanceKm = totalDist,
                EstimatedDurationMinutes = totalMins,
                RouteType = string.IsNullOrWhiteSpace(dto.RouteType) ? "STANDARD" : dto.RouteType.Trim().ToUpperInvariant(),
                Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes),
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                Stops = orderedStops.Select(s => new LogisticsRouteStop
                {
                    OrganizationId = organizationId,
                    LocationId = s.LocationId,
                    StopOrder = s.StopOrder,
                    DistanceFromPreviousKm = s.DistanceFromPreviousKm,
                    EstimatedMinutesFromPrevious = s.EstimatedMinutesFromPrevious,
                    StopType = string.IsNullOrWhiteSpace(s.StopType) ? "TRANSIT" : s.StopType.Trim().ToUpperInvariant(),
                    DwellMinutes = s.DwellMinutes,
                    Notes = LogisticsTenantHelper.TrimOrNull(s.Notes),
                    CreatedBy = actor,
                    UpdatedBy = actor,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                }).ToList()
            };

            _context.LogisticsRoutes.Add(entity);
            await _context.SaveChangesAsync();

            var result = MapRoute(entity, locations);
            await _auditLogService.LogCreateAsync("LogisticsMasters", nameof(LogisticsRoute), entity.Id.ToString(),
                $"Created route {entity.RouteCode}", result, user: user);
            return result;
        }

        public async Task<RouteDto> UpdateRouteAsync(int organizationId, int id, string actor, SaveRouteDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsRoutes
                .Include(r => r.Stops)
                .FirstOrDefaultAsync(r => r.OrganizationId == organizationId && r.Id == id && !r.IsDeleted)
                ?? throw new KeyNotFoundException("Route not found.");

            var locations = await ValidateRouteAndStopsAsync(organizationId, dto);

            var code = string.IsNullOrWhiteSpace(dto.RouteCode)
                ? entity.RouteCode
                : LogisticsTenantHelper.NormalizeCode(dto.RouteCode);

            if (await _context.LogisticsRoutes.AnyAsync(r => r.OrganizationId == organizationId && !r.IsDeleted && r.Id != id && r.RouteCode == code))
                throw new InvalidOperationException($"Route code '{code}' already exists.");

            var oldDto = MapRoute(entity, locations);

            var orderedStops = (dto.Stops ?? new List<SaveRouteStopDto>())
                .OrderBy(s => s.StopOrder)
                .ToList();

            entity.RouteCode = code;
            entity.RouteName = dto.RouteName.Trim();
            entity.OriginLocationId = dto.OriginLocationId;
            entity.DestinationLocationId = dto.DestinationLocationId;
            entity.TotalDistanceKm = orderedStops.Count > 0 ? orderedStops.Sum(s => s.DistanceFromPreviousKm) : dto.TotalDistanceKm;
            entity.EstimatedDurationMinutes = orderedStops.Count > 0 ? orderedStops.Sum(s => s.EstimatedMinutesFromPrevious + s.DwellMinutes) : dto.EstimatedDurationMinutes;
            entity.RouteType = string.IsNullOrWhiteSpace(dto.RouteType) ? "STANDARD" : dto.RouteType.Trim().ToUpperInvariant();
            entity.Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes);
            entity.IsActive = dto.IsActive;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            _context.LogisticsRouteStops.RemoveRange(entity.Stops);
            entity.Stops = orderedStops.Select(s => new LogisticsRouteStop
            {
                OrganizationId = organizationId,
                RouteId = entity.Id,
                LocationId = s.LocationId,
                StopOrder = s.StopOrder,
                DistanceFromPreviousKm = s.DistanceFromPreviousKm,
                EstimatedMinutesFromPrevious = s.EstimatedMinutesFromPrevious,
                StopType = string.IsNullOrWhiteSpace(s.StopType) ? "TRANSIT" : s.StopType.Trim().ToUpperInvariant(),
                DwellMinutes = s.DwellMinutes,
                Notes = LogisticsTenantHelper.TrimOrNull(s.Notes),
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            }).ToList();

            await _context.SaveChangesAsync();

            var newDto = MapRoute(entity, locations);
            await _auditLogService.LogUpdateAsync("LogisticsMasters", nameof(LogisticsRoute), entity.Id.ToString(),
                $"Updated route {entity.RouteCode}", oldDto, newDto, user: user);
            return newDto;
        }

        public async Task DeleteRouteAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsRoutes
                .FirstOrDefaultAsync(r => r.OrganizationId == organizationId && r.Id == id && !r.IsDeleted)
                ?? throw new KeyNotFoundException("Route not found.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("LogisticsMasters", nameof(LogisticsRoute), entity.Id.ToString(),
                $"Deleted route {entity.RouteCode}", new { entity.Id, entity.RouteCode, entity.RouteName }, user: user);
        }

        private async Task<string?> ValidateBranchAsync(int organizationId, int? branchId)
        {
            if (!branchId.HasValue || branchId.Value <= 0) return null;

            var branch = await _context.Branches
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.Id == branchId.Value && b.OrganizationId == organizationId);

            if (branch == null)
                throw new InvalidOperationException("Selected BranchId does not belong to your organization.");

            return branch.BranchName;
        }

        private async Task<Dictionary<int, LogisticsLocation>> ValidateRouteAndStopsAsync(int organizationId, SaveRouteDto dto)
        {
            if (dto.OriginLocationId == dto.DestinationLocationId)
                throw new InvalidOperationException("Origin and Destination locations must be different.");

            var requiredIds = new HashSet<int> { dto.OriginLocationId, dto.DestinationLocationId };
            if (dto.Stops != null)
            {
                var seenOrders = new HashSet<int>();
                foreach (var stop in dto.Stops)
                {
                    if (!seenOrders.Add(stop.StopOrder))
                        throw new InvalidOperationException($"Duplicate StopOrder '{stop.StopOrder}' is not allowed on a route.");
                    requiredIds.Add(stop.LocationId);
                }
            }

            var locations = await _context.LogisticsLocations
                .AsNoTracking()
                .Where(l => l.OrganizationId == organizationId && !l.IsDeleted && requiredIds.Contains(l.Id))
                .ToDictionaryAsync(l => l.Id);

            foreach (var locId in requiredIds)
            {
                if (!locations.ContainsKey(locId))
                    throw new InvalidOperationException($"Location #{locId} was not found in your organization.");
            }

            return locations;
        }

        private static LocationDto MapLocation(LogisticsLocation l, string? branchName) => new()
        {
            Id = l.Id,
            LocationCode = l.LocationCode,
            LocationName = l.LocationName,
            LocationType = l.LocationType,
            BranchId = l.BranchId,
            BranchName = branchName,
            AddressLine1 = l.AddressLine1,
            City = l.City,
            State = l.State,
            PostalCode = l.PostalCode,
            Country = l.Country,
            Latitude = l.Latitude,
            Longitude = l.Longitude,
            GeofenceRadiusMeters = l.GeofenceRadiusMeters,
            ContactPerson = l.ContactPerson,
            ContactPhone = l.ContactPhone,
            IsActive = l.IsActive
        };

        private static RouteDto MapRoute(LogisticsRoute r, Dictionary<int, LogisticsLocation> locations) => new()
        {
            Id = r.Id,
            RouteCode = r.RouteCode,
            RouteName = r.RouteName,
            OriginLocationId = r.OriginLocationId,
            OriginLocationName = locations.TryGetValue(r.OriginLocationId, out var orig) ? orig.LocationName : null,
            DestinationLocationId = r.DestinationLocationId,
            DestinationLocationName = locations.TryGetValue(r.DestinationLocationId, out var dest) ? dest.LocationName : null,
            TotalDistanceKm = r.TotalDistanceKm,
            EstimatedDurationMinutes = r.EstimatedDurationMinutes,
            RouteType = r.RouteType,
            Notes = r.Notes,
            IsActive = r.IsActive,
            Stops = (r.Stops ?? Array.Empty<LogisticsRouteStop>())
                .OrderBy(s => s.StopOrder)
                .Select(s =>
                {
                    locations.TryGetValue(s.LocationId, out var stopLoc);
                    return new RouteStopDto
                    {
                        Id = s.Id,
                        LocationId = s.LocationId,
                        LocationCode = stopLoc?.LocationCode,
                        LocationName = stopLoc?.LocationName,
                        StopOrder = s.StopOrder,
                        DistanceFromPreviousKm = s.DistanceFromPreviousKm,
                        EstimatedMinutesFromPrevious = s.EstimatedMinutesFromPrevious,
                        StopType = s.StopType,
                        DwellMinutes = s.DwellMinutes,
                        Notes = s.Notes
                    };
                }).ToList()
        };
    }
}
