using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class LogisticsReportExportResult
    {
        public byte[] Content { get; init; } = Array.Empty<byte>();
        public string ContentType { get; init; } = string.Empty;
        public string FileName { get; init; } = string.Empty;
    }

    public interface ILogisticsReportExportService
    {
        Task<LogisticsReportExportResult> ExportExcelAsync(
            ClaimsPrincipal user,
            string reportType,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<LogisticsReportExportResult> ExportPdfAsync(
            ClaimsPrincipal user,
            string reportType,
            LogisticsReportFilterDto filter,
            CancellationToken cancellationToken = default);
    }
}
