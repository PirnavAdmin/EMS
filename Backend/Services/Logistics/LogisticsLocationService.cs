using System;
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
    public sealed class LogisticsLocationService : LogisticsServiceBase, ILogisticsLocationService
    {
        private static readonly string[] AllowedLocationTypes = { "Pickup", "Delivery", "Warehouse", "Hub", "Branch" };

        private readonly LogisticsOpsDbContext _logisticsDb;

        public LogisticsLocationService(
            LogisticsOpsDbContext logisticsDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
        }

        public async Task<LogisticsPagedResult<LogisticsLocation>> GetAllAsync(
            int page = 1,
            int pageSize = 20,
            string? search = null,
            string? locationType = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query = _logisticsDb.Locations
                .AsNoTracking()
                .Where(l => l.OrganizationId == tenant.OrganizationId && !l.IsDeleted);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(l =>
                    l.LocationCode.ToLower().Contains(term) ||
                    l.LocationName.ToLower().Contains(term) ||
                    l.City.ToLower().Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(locationType))
            {
                var t = locationType.Trim().ToLower();
                query = query.Where(l => l.LocationType.ToLower() == t);
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderBy(l => l.LocationName)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<LogisticsLocation>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        public async Task<LogisticsLocation?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await _logisticsDb.Locations
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.OrganizationId == tenant.OrganizationId && l.Id == id && !l.IsDeleted, cancellationToken);
        }

        public async Task<LogisticsLocation> CreateAsync(CreateLogisticsLocationDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var code = dto.LocationCode.Trim().ToUpperInvariant();

            if (string.IsNullOrWhiteSpace(code))
            {
                throw new ArgumentException("LocationCode is required.");
            }

            ValidateCoordinates(dto.Latitude, dto.Longitude, dto.GeofenceRadiusMeters);

            var exists = await _logisticsDb.Locations
                .AnyAsync(l => l.OrganizationId == tenant.OrganizationId && l.LocationCode == code, cancellationToken);
            if (exists)
            {
                throw new InvalidOperationException($"LocationCode '{code}' already exists in this organization.");
            }

            var entity = new LogisticsLocation
            {
                OrganizationId = tenant.OrganizationId,
                LocationCode = code,
                LocationName = dto.LocationName.Trim(),
                LocationType = NormalizeLocationType(dto.LocationType),
                Address = dto.Address.Trim(),
                City = dto.City.Trim(),
                State = string.IsNullOrWhiteSpace(dto.State) ? null : dto.State.Trim(),
                Country = string.IsNullOrWhiteSpace(dto.Country) ? null : dto.Country.Trim(),
                PostalCode = string.IsNullOrWhiteSpace(dto.PostalCode) ? null : dto.PostalCode.Trim(),
                Latitude = dto.Latitude,
                Longitude = dto.Longitude,
                GeofenceRadiusMeters = dto.GeofenceRadiusMeters ?? 250,
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier()
            };

            _logisticsDb.Locations.Add(entity);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return entity;
        }

        public async Task<LogisticsLocation?> UpdateAsync(int id, UpdateLogisticsLocationDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var entity = await _logisticsDb.Locations
                .FirstOrDefaultAsync(l => l.OrganizationId == tenant.OrganizationId && l.Id == id && !l.IsDeleted, cancellationToken);

            if (entity == null)
            {
                return null;
            }

            ValidateCoordinates(dto.Latitude, dto.Longitude, dto.GeofenceRadiusMeters);

            entity.LocationName = dto.LocationName.Trim();
            entity.LocationType = NormalizeLocationType(dto.LocationType);
            entity.Address = dto.Address.Trim();
            entity.City = dto.City.Trim();
            entity.State = string.IsNullOrWhiteSpace(dto.State) ? null : dto.State.Trim();
            entity.Country = string.IsNullOrWhiteSpace(dto.Country) ? null : dto.Country.Trim();
            entity.PostalCode = string.IsNullOrWhiteSpace(dto.PostalCode) ? null : dto.PostalCode.Trim();
            entity.Latitude = dto.Latitude;
            entity.Longitude = dto.Longitude;
            entity.GeofenceRadiusMeters = dto.GeofenceRadiusMeters ?? entity.GeofenceRadiusMeters;
            entity.IsActive = dto.IsActive;
            entity.UpdatedAtUtc = DateTime.UtcNow;
            entity.UpdatedBy = GetCurrentActorIdentifier();

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return entity;
        }

        public async Task<bool> SoftDeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var entity = await _logisticsDb.Locations
                .FirstOrDefaultAsync(l => l.OrganizationId == tenant.OrganizationId && l.Id == id && !l.IsDeleted, cancellationToken);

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

        private static string NormalizeLocationType(string? locationType)
        {
            var t = (locationType ?? "Hub").Trim();
            var match = AllowedLocationTypes.FirstOrDefault(x => string.Equals(x, t, StringComparison.OrdinalIgnoreCase));
            if (match == null)
            {
                throw new ArgumentException($"Invalid LocationType '{locationType}'. Allowed: {string.Join(", ", AllowedLocationTypes)}.");
            }

            return match;
        }

        private static void ValidateCoordinates(decimal? latitude, decimal? longitude, int? geofenceRadiusMeters)
        {
            if (latitude.HasValue != longitude.HasValue)
            {
                throw new ArgumentException("Latitude and Longitude must both be provided together.");
            }

            if (latitude.HasValue && (latitude.Value < -90m || latitude.Value > 90m))
            {
                throw new ArgumentOutOfRangeException(nameof(latitude), "Latitude must be between -90 and 90.");
            }

            if (longitude.HasValue && (longitude.Value < -180m || longitude.Value > 180m))
            {
                throw new ArgumentOutOfRangeException(nameof(longitude), "Longitude must be between -180 and 180.");
            }

            if (geofenceRadiusMeters.HasValue && geofenceRadiusMeters.Value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(geofenceRadiusMeters), "GeofenceRadiusMeters must be positive.");
            }
        }
    }
}
