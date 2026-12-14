using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Services.Logistics
{
    public interface ILogisticsDashboardExportService
    {
        Task<DashboardExportResult> ExportAsync(
            ClaimsPrincipal user,
            string reportType,
            LogisticsDashboardFilterDto filter,
            CancellationToken ct = default);
    }
}
