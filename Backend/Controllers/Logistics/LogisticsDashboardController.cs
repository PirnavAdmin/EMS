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
    [Produces("application/json")]
    [Route("api/LogisticsDashboard")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public class LogisticsDashboardController : ControllerBase
    {
        private readonly ILogisticsDashboardService _dashboardService;
        private readonly ILogisticsDashboardExportService _exportService;
        private readonly ILogger<LogisticsDashboardController> _logger;

        public LogisticsDashboardController(
            ILogisticsDashboardService dashboardService,
            ILogisticsDashboardExportService exportService,
            ILogger<LogisticsDashboardController> logger)
        {
            _dashboardService = dashboardService;
            _exportService = exportService;
            _logger = logger;
        }

        // ================= A. MAIN DASHBOARD =================

        [HttpGet]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<LogisticsDashboardResponseDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetMainDashboard([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetMainDashboardAsync(User, filter, ct), "Logistics dashboard retrieved successfully");

        // ================= B. KPI APIs =================

        [HttpGet("kpis")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<DashboardAllKpisDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetAllKpis([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetAllKpisAsync(User, filter, ct), "Logistics KPIs retrieved successfully");

        [HttpGet("kpis/trips")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<TripKpiSummaryDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetTripKpis([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetTripKpisAsync(User, filter, ct), "Trip KPIs retrieved successfully");

        [HttpGet("kpis/dispatches")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<DispatchKpiSummaryDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDispatchKpis([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetDispatchKpisAsync(User, filter, ct), "Dispatch KPIs retrieved successfully");

        [HttpGet("kpis/fleet")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<FleetKpiSummaryDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetFleetKpis([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetFleetKpisAsync(User, filter, ct), "Fleet KPIs retrieved successfully");

        [HttpGet("kpis/drivers")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<DriverKpiSummaryDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDriverKpis([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetDriverKpisAsync(User, filter, ct), "Driver KPIs retrieved successfully");

        [HttpGet("kpis/deliveries")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<DeliveryKpiSummaryDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDeliveryKpis([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetDeliveryKpisAsync(User, filter, ct), "Delivery KPIs retrieved successfully");

        [HttpGet("kpis/performance")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<OperationalPerformanceKpiDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetPerformanceKpis([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetPerformanceKpisAsync(User, filter, ct), "Performance KPIs retrieved successfully");

        // ================= C. ACTIVE OPERATIONS =================

        [HttpGet("operations/active")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<DashboardActiveOperationsDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetActiveOperations([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetActiveOperationsAsync(User, filter, ct), "Active operations retrieved successfully");

        [HttpGet("operations/active-trips")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardTripItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetActiveTrips([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetTripsListAsync(User, filter, "active", ct));

        [HttpGet("operations/active-dispatches")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardDispatchItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetActiveDispatchesOp([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetDispatchesListAsync(User, filter, "active", ct));

        [HttpGet("operations/pending-dispatches")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardDispatchItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetPendingDispatchesOp([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetDispatchesListAsync(User, filter, "pending", ct));

        [HttpGet("operations/delayed-trips")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardTripItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDelayedTripsOp([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetTripsListAsync(User, filter, "delayed", ct));

        [HttpGet("operations/pending-deliveries")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardDeliveryItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetPendingDeliveriesOp([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetDeliveriesListAsync(User, filter, "pending", ct));

        [HttpGet("operations/vehicle-status")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardFleetVehicleItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetVehicleStatusOp([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetFleetVehiclesListAsync(User, filter, "all", ct));

        [HttpGet("operations/driver-status")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardDriverItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDriverStatusOp([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetDriversListAsync(User, filter, "all", ct));

        // ================= D. TRIP MONITORING =================

        [HttpGet("trips/summary")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<TripKpiSummaryDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetTripsSummary([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetTripKpisAsync(User, filter, ct), "Trip summary retrieved successfully");

        [HttpGet("trips/recent")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardTripItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetRecentTrips([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetTripsListAsync(User, filter, "recent", ct));

        [HttpGet("trips/delayed")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardTripItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDelayedTrips([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetTripsListAsync(User, filter, "delayed", ct));

        [HttpGet("trips/completed")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardTripItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetCompletedTrips([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetTripsListAsync(User, filter, "completed", ct));

        [HttpGet("trips/{id:int}/overview")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<DashboardTripOverviewDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetTripOverview(int id, CancellationToken ct)
        {
            try
            {
                var data = await _dashboardService.GetTripOverviewAsync(User, id, ct);
                if (data == null)
                    return NotFound(new { success = false, message = $"Trip #{id} not found or not accessible." });

                return Ok(new DashboardApiResponseDto<DashboardTripOverviewDto>
                {
                    Success = true,
                    Message = "Trip overview retrieved successfully",
                    Data = data,
                    GeneratedAt = DateTime.UtcNow
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        // ================= E. DISPATCH MONITORING =================

        [HttpGet("dispatches/summary")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<DispatchKpiSummaryDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDispatchesSummary([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetDispatchKpisAsync(User, filter, ct), "Dispatch summary retrieved successfully");

        [HttpGet("dispatches/active")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardDispatchItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetActiveDispatches([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetDispatchesListAsync(User, filter, "active", ct));

        [HttpGet("dispatches/pending")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardDispatchItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetPendingDispatches([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetDispatchesListAsync(User, filter, "pending", ct));

        [HttpGet("dispatches/recent")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardDispatchItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetRecentDispatches([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetDispatchesListAsync(User, filter, "recent", ct));

        [HttpGet("dispatches/{id:int}/overview")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<DashboardDispatchOverviewDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetDispatchOverview(int id, CancellationToken ct)
        {
            try
            {
                var data = await _dashboardService.GetDispatchOverviewAsync(User, id, ct);
                if (data == null)
                    return NotFound(new { success = false, message = $"Dispatch #{id} not found or not accessible." });

                return Ok(new DashboardApiResponseDto<DashboardDispatchOverviewDto>
                {
                    Success = true,
                    Message = "Dispatch overview retrieved successfully",
                    Data = data,
                    GeneratedAt = DateTime.UtcNow
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        // ================= F. FLEET MONITORING =================

        [HttpGet("fleet/summary")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<FleetKpiSummaryDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetFleetSummary([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetFleetKpisAsync(User, filter, ct), "Fleet summary retrieved successfully");

        [HttpGet("fleet/availability")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardFleetVehicleItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetFleetAvailability([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetFleetVehiclesListAsync(User, filter, "availability", ct));

        [HttpGet("fleet/utilization")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<FleetUtilizationItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetFleetUtilization([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetFleetUtilizationAsync(User, filter, ct));

        [HttpGet("fleet/in-transit")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardFleetVehicleItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetFleetInTransit([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetFleetVehiclesListAsync(User, filter, "in-transit", ct));

        [HttpGet("fleet/maintenance")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<FleetMaintenanceItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetFleetMaintenance([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetFleetMaintenanceAsync(User, filter, ct));

        // ================= G. DRIVER MONITORING =================

        [HttpGet("drivers/summary")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<DriverKpiSummaryDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDriversSummary([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetDriverKpisAsync(User, filter, ct), "Driver summary retrieved successfully");

        [HttpGet("drivers/availability")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardDriverItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDriversAvailability([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetDriversListAsync(User, filter, "availability", ct));

        [HttpGet("drivers/assigned")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardDriverItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDriversAssigned([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetDriversListAsync(User, filter, "assigned", ct));

        [HttpGet("drivers/on-trip")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardDriverItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDriversOnTrip([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetDriversListAsync(User, filter, "on-trip", ct));

        // ================= H. DELIVERY MONITORING =================

        [HttpGet("deliveries/summary")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<DeliveryKpiSummaryDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDeliveriesSummary([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetDeliveryKpisAsync(User, filter, ct), "Delivery summary retrieved successfully");

        [HttpGet("deliveries/pending")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardDeliveryItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDeliveriesPending([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetDeliveriesListAsync(User, filter, "pending", ct));

        [HttpGet("deliveries/delayed")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardDeliveryItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDeliveriesDelayed([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetDeliveriesListAsync(User, filter, "delayed", ct));

        [HttpGet("deliveries/completed")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardDeliveryItemDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDeliveriesCompleted([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetDeliveriesListAsync(User, filter, "completed", ct));

        [HttpGet("deliveries/performance")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<OperationalPerformanceKpiDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDeliveriesPerformance([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetPerformanceKpisAsync(User, filter, ct), "Delivery performance retrieved successfully");

        // ================= I. BRANCH PERFORMANCE =================

        [HttpGet("branches/performance")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<List<DashboardBranchPerformanceDto>>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetBranchPerformance([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetBranchPerformanceAsync(User, filter, ct), "Branch performance retrieved successfully");

        [HttpGet("branches/operations-summary")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<List<DashboardBranchPerformanceDto>>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetBranchOperationsSummary([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetBranchPerformanceAsync(User, filter, ct), "Branch operations summary retrieved successfully");

        // ================= J & K. ACTIVITIES & ALERTS =================

        [HttpGet("activities/recent")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardActivityDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetRecentActivities([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetRecentActivitiesAsync(User, filter, ct));

        [HttpGet("alerts")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardPagedResponseDto<DashboardAlertDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetAlerts([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecutePagedAsync(() => _dashboardService.GetOperationalAlertsAsync(User, filter, ct));

        [HttpGet("alerts/summary")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.View)]
        [ProducesResponseType(typeof(DashboardApiResponseDto<DashboardAlertSummaryDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetAlertSummary([FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteOkAsync(() => _dashboardService.GetAlertSummaryAsync(User, filter, ct), "Alert summary retrieved successfully");

        // ================= EXPORTS & DOWNLOADS =================

        [HttpGet("exports/{reportType}")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.Export)]
        [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "text/csv", "application/pdf", "application/json")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
        public Task<IActionResult> ExportDashboardReport(string reportType, [FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteExportAsync(() => _exportService.ExportAsync(User, reportType, filter, ct));

        [HttpGet("downloads/{reportType}")]
        [Permission(ModuleIds.LogisticsDashboard, PermissionAction.Download)]
        [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "text/csv", "application/pdf", "application/json")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
        public Task<IActionResult> DownloadDashboardReport(string reportType, [FromQuery] LogisticsDashboardFilterDto filter, CancellationToken ct) =>
            ExecuteExportAsync(() => _exportService.ExportAsync(User, reportType, filter, ct));

        // ================= EXECUTION HELPERS =================

        private async Task<IActionResult> ExecuteOkAsync<T>(Func<Task<T>> action, string message)
        {
            if (!ModelState.IsValid) return BadRequestValidation();
            try
            {
                var data = await action();
                return Ok(new DashboardApiResponseDto<T>
                {
                    Success = true,
                    Message = message,
                    Data = data,
                    GeneratedAt = DateTime.UtcNow
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        private async Task<IActionResult> ExecutePagedAsync<T>(Func<Task<DashboardPagedResponseDto<T>>> action)
        {
            if (!ModelState.IsValid) return BadRequestValidation();
            try
            {
                return Ok(await action());
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        private async Task<IActionResult> ExecuteExportAsync(Func<Task<DashboardExportResult>> action)
        {
            if (!ModelState.IsValid) return BadRequestValidation();
            try
            {
                var result = await action();
                return File(result.Content, result.ContentType, result.FileName);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        private IActionResult BadRequestValidation()
        {
            var errors = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Invalid query parameter." : e.ErrorMessage)
                .ToList();

            return BadRequest(new { success = false, message = string.Join(" ", errors), errors });
        }

        private IActionResult HandleException(Exception ex)
        {
            switch (ex)
            {
                case ArgumentException:
                    return BadRequest(new { success = false, message = ex.Message });
                case UnauthorizedAccessException:
                    return Unauthorized(new { success = false, message = ex.Message });
                case LogisticsReportForbiddenException:
                    return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = ex.Message });
                case KeyNotFoundException:
                    return NotFound(new { success = false, message = ex.Message });
                default:
                    _logger.LogError(ex, "Unhandled error executing Logistics Dashboard endpoint.");
                    return StatusCode(StatusCodes.Status500InternalServerError, new
                    {
                        success = false,
                        message = "An error occurred while generating the logistics dashboard data."
                    });
            }
        }
    }
}
