using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface IGeofenceService
    {
        Task<GeofenceCheckResponseDto> CheckGeofenceAsync(int organizationId, int locationId, decimal latitude, decimal longitude);
    }
}
