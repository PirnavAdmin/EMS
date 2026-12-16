using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class LogisticsRouteService : LogisticsServiceBase, ILogisticsRouteService
    {
        private static readonly string[] AllowedStopTypes = { "Origin", "Waypoint", "Destination" };

        private readonly LogisticsOpsDbContext _logisticsDb;

        public LogisticsRouteService(
            LogisticsOpsDbContext logisticsDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
        }

        public async Task<LogisticsPagedResult<LogisticsRoute>> GetAllAsync(
            int page = 1,
            int pageSize = 20,
            string? search = null,
            bool? isActive = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query = _logisticsDb.Routes
                .AsNoTracking()
                .Include(r => r.Stops.OrderBy(s => s.StopOrder))
                .Where(r => r.OrganizationId == tenant.OrganizationId && !r.IsDeleted);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(r =>
                    r.RouteCode.ToLower().Contains(term) ||
                    r.RouteName.ToLower().Contains(term));
            }

            if (isActive.HasValue)
            {
                query = query.Where(r => r.IsActive == isActive.Value);
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderBy(r => r.RouteName)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<LogisticsRoute>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        public async Task<LogisticsRoute?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await _logisticsDb.Routes
                .AsNoTracking()
                .Include(r => r.Stops.OrderBy(s => s.StopOrder))
                .FirstOrDefaultAsync(r => r.OrganizationId == tenant.OrganizationId && r.Id == id && !r.IsDeleted, cancellationToken);
        }

        public async Task<LogisticsRoute> CreateAsync(CreateLogisticsRouteDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var code = dto.RouteCode.Trim().ToUpperInvariant();

            if (string.IsNullOrWhiteSpace(code))
            {
                throw new ArgumentException("RouteCode is required.");
            }

            var exists = await _logisticsDb.Routes
                .AnyAsync(r => r.OrganizationId == tenant.OrganizationId && r.RouteCode == code, cancellationToken);
            if (exists)
            {
                throw new InvalidOperationException($"RouteCode '{code}' already exists in this organization.");
            }

            await ValidateLocationsAndStopsAsync(
                tenant.OrganizationId,
                dto.OriginLocationId,
                dto.DestinationLocationId,
                dto.Stops,
                cancellationToken);

            var entity = new LogisticsRoute
            {
                OrganizationId = tenant.OrganizationId,
                RouteCode = code,
                RouteName = dto.RouteName.Trim(),
                OriginLocationId = dto.OriginLocationId,
                DestinationLocationId = dto.DestinationLocationId,
                EstimatedDistanceKm = dto.EstimatedDistanceKm,
                EstimatedDurationMinutes = dto.EstimatedDurationMinutes ?? 0,
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier(),
                Stops = BuildStops(tenant.OrganizationId, dto.Stops)
            };

            _logisticsDb.Routes.Add(entity);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return entity;
        }

        public async Task<LogisticsRoute?> UpdateAsync(int id, UpdateLogisticsRouteDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var entity = await _logisticsDb.Routes
                .Include(r => r.Stops)
                .FirstOrDefaultAsync(r => r.OrganizationId == tenant.OrganizationId && r.Id == id && !r.IsDeleted, cancellationToken);

            if (entity == null)
            {
                return null;
            }

            await ValidateLocationsAndStopsAsync(
                tenant.OrganizationId,
                dto.OriginLocationId,
                dto.DestinationLocationId,
                dto.Stops,
                cancellationToken);

            entity.RouteName = dto.RouteName.Trim();
            entity.OriginLocationId = dto.OriginLocationId;
            entity.DestinationLocationId = dto.DestinationLocationId;
            entity.EstimatedDistanceKm = dto.EstimatedDistanceKm;
            entity.EstimatedDurationMinutes = dto.EstimatedDurationMinutes ?? 0;
            entity.IsActive = dto.IsActive;
            entity.UpdatedAtUtc = DateTime.UtcNow;
            entity.UpdatedBy = GetCurrentActorIdentifier();

            _logisticsDb.RouteStops.RemoveRange(entity.Stops);
            entity.Stops = BuildStops(tenant.OrganizationId, dto.Stops);

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return entity;
        }

        public async Task<bool> SoftDeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var entity = await _logisticsDb.Routes
                .FirstOrDefaultAsync(r => r.OrganizationId == tenant.OrganizationId && r.Id == id && !r.IsDeleted, cancellationToken);

            if (entity == null)
            {
                return false;
            }

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedAtUtc = DateTime.UtcNow;
            entity.UpdatedBy = GetCurrentActorIdentifier();

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return true;
        }

        private async Task ValidateLocationsAndStopsAsync(
            int organizationId,
            int originLocationId,
            int destinationLocationId,
            List<LogisticsRouteStopDto> stops,
            CancellationToken cancellationToken)
        {
            if (originLocationId == destinationLocationId)
            {
                throw new ArgumentException("OriginLocationId and DestinationLocationId must be different.");
            }

            var stopOrders = new HashSet<int>();
            var referencedLocationIds = new HashSet<int> { originLocationId, destinationLocationId };

            foreach (var stop in stops)
            {
                if (stop.StopOrder <= 0)
                {
                    throw new ArgumentException("StopOrder must be greater than zero.");
                }

                if (!stopOrders.Add(stop.StopOrder))
                {
                    throw new ArgumentException($"Duplicate StopOrder '{stop.StopOrder}' in route stops.");
                }

                var normalizedType = AllowedStopTypes.FirstOrDefault(t =>
                    string.Equals(t, stop.StopType?.Trim(), StringComparison.OrdinalIgnoreCase));
                if (normalizedType == null)
                {
                    throw new ArgumentException($"Invalid StopType '{stop.StopType}'. Allowed: {string.Join(", ", AllowedStopTypes)}.");
                }

                referencedLocationIds.Add(stop.LocationId);
            }

            var validLocationIds = await _logisticsDb.Locations
                .AsNoTracking()
                .Where(l =>
                    l.OrganizationId == organizationId &&
                    !l.IsDeleted &&
                    referencedLocationIds.Contains(l.Id))
                .Select(l => l.Id)
                .ToListAsync(cancellationToken);

            if (validLocationIds.Count != referencedLocationIds.Count)
            {
                throw new InvalidOperationException("One or more referenced locations do not exist in this organization.");
            }
        }

        private static List<LogisticsRouteStop> BuildStops(int organizationId, List<LogisticsRouteStopDto> stops)
        {
            return stops
                .OrderBy(s => s.StopOrder)
                .Select(s => new LogisticsRouteStop
                {
                    OrganizationId = organizationId,
                    LocationId = s.LocationId,
                    StopOrder = s.StopOrder,
                    StopType = AllowedStopTypes.First(t =>
                        string.Equals(t, s.StopType.Trim(), StringComparison.OrdinalIgnoreCase)),
                    EstimatedArrivalOffsetMinutes = s.EstimatedArrivalOffsetMinutes
                })
                .ToList();
        }
    }
}
