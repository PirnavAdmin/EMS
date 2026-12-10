using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface ILogisticsExpiryAlertService
    {
        Task<List<ExpiryAlertDto>> GetAlertsAsync(int organizationId, string? entityType = null, bool unacknowledgedOnly = false);
        Task<int> ScanOrganizationAlertsAsync(int organizationId, string actor = "system", CancellationToken cancellationToken = default);
        Task<ExpiryAlertDto> AcknowledgeAlertAsync(int organizationId, int alertId, string actor, ClaimsPrincipal? user = null);
    }
}
