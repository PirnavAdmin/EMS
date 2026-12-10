using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface ILocationRouteService
    {
        Task<object> GetBranchesLookupAsync(int organizationId);
        Task<List<LocationDto>> GetLocationsAsync(int organizationId);
        Task<LocationDto?> GetLocationByIdAsync(int organizationId, int id);
        Task<LocationDto> CreateLocationAsync(int organizationId, string actor, SaveLocationDto dto, ClaimsPrincipal? user = null);
        Task<LocationDto> UpdateLocationAsync(int organizationId, int id, string actor, SaveLocationDto dto, ClaimsPrincipal? user = null);
        Task DeleteLocationAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);

        Task<List<RouteDto>> GetRoutesAsync(int organizationId);
        Task<RouteDto?> GetRouteByIdAsync(int organizationId, int id);
        Task<RouteDto> CreateRouteAsync(int organizationId, string actor, SaveRouteDto dto, ClaimsPrincipal? user = null);
        Task<RouteDto> UpdateRouteAsync(int organizationId, int id, string actor, SaveRouteDto dto, ClaimsPrincipal? user = null);
        Task DeleteRouteAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);
    }
}
