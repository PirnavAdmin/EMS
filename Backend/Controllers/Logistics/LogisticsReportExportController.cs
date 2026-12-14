using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ApiController]
    [Route("api/logistics/reports/export")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public class LogisticsReportExportController : ControllerBase
    {
        private readonly ILogisticsReportExportService _exportService;
        private readonly ILogger<LogisticsReportExportController> _logger;

        public LogisticsReportExportController(
            ILogisticsReportExportService exportService,
            ILogger<LogisticsReportExportController> logger)
        {
            _exportService = exportService;
            _logger = logger;
        }

        [HttpGet("excel")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.Export)]
        [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "application/json")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
        public Task<IActionResult> ExportExcel(
            [FromQuery] string? reportType,
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteExportAsync(() => _exportService.ExportExcelAsync(User, reportType ?? string.Empty, filter, cancellationToken));

        [HttpGet("pdf")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.Export)]
        [Produces("application/pdf", "application/json")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
        public Task<IActionResult> ExportPdf(
            [FromQuery] string? reportType,
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteExportAsync(() => _exportService.ExportPdfAsync(User, reportType ?? string.Empty, filter, cancellationToken));

        private async Task<IActionResult> ExecuteExportAsync(Func<Task<LogisticsReportExportResult>> exportFunc)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Invalid query parameter." : e.ErrorMessage)
                    .ToList();

                return BadRequest(new
                {
                    success = false,
                    message = string.Join(" ", errors),
                    errors
                });
            }

            try
            {
                var result = await exportFunc();
                return File(result.Content, result.ContentType, result.FileName);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (LogisticsReportForbiddenException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = ex.Message });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Unauthorized(new { success = false, message = ex.Message });
            }
            catch (OperationCanceledException)
            {
                return StatusCode(499, new { success = false, message = "Export request was cancelled." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error while exporting logistics report.");
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = "An error occurred while exporting the logistics report."
                });
            }
        }
    }
}
