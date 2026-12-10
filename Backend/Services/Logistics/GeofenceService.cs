using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Helpers.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class GeofenceService : IGeofenceService
    {
        private readonly AppDbContext _context;

        public GeofenceService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<GeofenceCheckResponseDto> CheckGeofenceAsync(
            int organizationId,
            int locationId,
            decimal latitude,
            decimal longitude)
        {
            var location = await _context.LogisticsLocations
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.OrganizationId == organizationId && l.Id == locationId && !l.IsDeleted)
                ?? throw new KeyNotFoundException("Logistics location not found.");

            if (!location.Latitude.HasValue || !location.Longitude.HasValue)
            {
                throw new InvalidOperationException("Location does not have latitude and longitude configured.");
            }

            var distance = GeofenceHelper.CalculateDistanceMeters(
                location.Latitude.Value,
                location.Longitude.Value,
                latitude,
                longitude);

            return new GeofenceCheckResponseDto
            {
                LocationId = location.Id,
                LocationName = location.LocationName,
                DistanceMeters = distance,
                GeofenceRadiusMeters = location.GeofenceRadiusMeters,
                IsWithinGeofence = distance <= (double)location.GeofenceRadiusMeters
            };
        }
    }
}
