using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface ILogisticsSettingsService
    {
        Task<LogisticsSettingsDto> GetSettingsAsync(int organizationId, string actor);
        Task<LogisticsSettingsDto> UpdateSettingsAsync(int organizationId, string actor, UpdateLogisticsSettingsDto dto, ClaimsPrincipal? user = null);
    }
}
