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
    [Route("api/logistics/reports")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public class LogisticsReportsController : ControllerBase
    {
        private readonly ILogisticsReportService _reportService;
        private readonly ILogger<LogisticsReportsController> _logger;

        public LogisticsReportsController(
            ILogisticsReportService reportService,
            ILogger<LogisticsReportsController> logger)
        {
            _reportService = reportService;
            _logger = logger;
        }

        [HttpGet("dashboard")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportApiResponseDto<LogisticsReportDashboardDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDashboard(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () =>
            {
                var data = await _reportService.GetDashboardAsync(User, filter, cancellationToken);
                return Ok(new LogisticsReportApiResponseDto<LogisticsReportDashboardDto>
                {
                    Success = true,
                    Message = "Dashboard KPIs retrieved successfully",
                    Data = data
                });
            });

        [HttpGet("shipment-trends")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportApiResponseDto<List<ShipmentTrendDto>>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetShipmentTrends(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () =>
            {
                var data = await _reportService.GetShipmentTrendsAsync(User, filter, cancellationToken);
                return Ok(new LogisticsReportApiResponseDto<List<ShipmentTrendDto>>
                {
                    Success = true,
                    Message = "Shipment trends retrieved successfully",
                    Data = data
                });
            });

        [HttpGet("revenue-expenses")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportApiResponseDto<List<RevenueExpenseDto>>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetRevenueExpenses(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () =>
            {
                var data = await _reportService.GetRevenueExpensesAsync(User, filter, cancellationToken);
                return Ok(new LogisticsReportApiResponseDto<List<RevenueExpenseDto>>
                {
                    Success = true,
                    Message = "Revenue vs expenses retrieved successfully",
                    Data = data
                });
            });

        [HttpGet("shipment-status")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportApiResponseDto<List<ShipmentStatusDto>>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetShipmentStatus(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () =>
            {
                var data = await _reportService.GetShipmentStatusDistributionAsync(User, filter, cancellationToken);
                return Ok(new LogisticsReportApiResponseDto<List<ShipmentStatusDto>>
                {
                    Success = true,
                    Message = "Shipment status distribution retrieved successfully",
                    Data = data
                });
            });

        [HttpGet("vehicle-utilization")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportApiResponseDto<List<VehicleUtilizationDto>>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetVehicleUtilization(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () =>
            {
                var data = await _reportService.GetVehicleUtilizationAsync(User, filter, cancellationToken);
                return Ok(new LogisticsReportApiResponseDto<List<VehicleUtilizationDto>>
                {
                    Success = true,
                    Message = "Vehicle utilization retrieved successfully",
                    Data = data
                });
            });

        [HttpGet("driver-performance")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportApiResponseDto<List<DriverPerformanceDto>>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDriverPerformance(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () =>
            {
                var data = await _reportService.GetDriverPerformanceAsync(User, filter, cancellationToken);
                return Ok(new LogisticsReportApiResponseDto<List<DriverPerformanceDto>>
                {
                    Success = true,
                    Message = "Driver performance retrieved successfully",
                    Data = data
                });
            });

        [HttpGet("delivery-performance")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportApiResponseDto<List<DeliveryPerformanceDto>>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDeliveryPerformance(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () =>
            {
                var data = await _reportService.GetDeliveryPerformanceAsync(User, filter, cancellationToken);
                return Ok(new LogisticsReportApiResponseDto<List<DeliveryPerformanceDto>>
                {
                    Success = true,
                    Message = "Delivery performance retrieved successfully",
                    Data = data
                });
            });

        [HttpGet("customer-performance")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportApiResponseDto<List<CustomerPerformanceDto>>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetCustomerPerformance(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () =>
            {
                var data = await _reportService.GetCustomerPerformanceAsync(User, filter, cancellationToken);
                return Ok(new LogisticsReportApiResponseDto<List<CustomerPerformanceDto>>
                {
                    Success = true,
                    Message = "Customer performance retrieved successfully",
                    Data = data
                });
            });

        [HttpGet("transporter-performance")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportApiResponseDto<List<TransporterPerformanceDto>>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetTransporterPerformance(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () =>
            {
                var data = await _reportService.GetTransporterPerformanceAsync(User, filter, cancellationToken);
                return Ok(new LogisticsReportApiResponseDto<List<TransporterPerformanceDto>>
                {
                    Success = true,
                    Message = "Transporter performance retrieved successfully",
                    Data = data
                });
            });

        [HttpGet("shipments")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportPagedResponseDto<ShipmentReportDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetShipments(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () => Ok(await _reportService.GetShipmentsReportAsync(User, filter, cancellationToken)));

        [HttpGet("trip-expenses")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportPagedResponseDto<TripExpenseReportDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetTripExpenses(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () => Ok(await _reportService.GetTripExpensesReportAsync(User, filter, cancellationToken)));

        [HttpGet("drivers")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportPagedResponseDto<DriverPerformanceDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDrivers(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () => Ok(await _reportService.GetDriversReportAsync(User, filter, cancellationToken)));

        [HttpGet("vehicles")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportPagedResponseDto<VehicleReportDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetVehicles(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () => Ok(await _reportService.GetVehiclesReportAsync(User, filter, cancellationToken)));

        [HttpGet("customers")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportPagedResponseDto<CustomerReportDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetCustomers(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () => Ok(await _reportService.GetCustomersReportAsync(User, filter, cancellationToken)));

        [HttpGet("transporters")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportPagedResponseDto<TransporterPerformanceDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetTransporters(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () => Ok(await _reportService.GetTransportersReportAsync(User, filter, cancellationToken)));

        [HttpGet("profitability")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportPagedResponseDto<ProfitabilityReportDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetProfitability(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () => Ok(await _reportService.GetProfitabilityReportAsync(User, filter, cancellationToken)));

        [HttpGet("pending-deliveries")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportPagedResponseDto<PendingDeliveryReportDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetPendingDeliveries(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () => Ok(await _reportService.GetPendingDeliveriesReportAsync(User, filter, cancellationToken)));

        [HttpGet("payments")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportPagedResponseDto<PaymentReportDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetPayments(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () => Ok(await _reportService.GetPaymentsReportAsync(User, filter, cancellationToken)));

        [HttpGet("fuel-consumption")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportPagedResponseDto<FuelConsumptionReportDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetFuelConsumption(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () => Ok(await _reportService.GetFuelConsumptionReportAsync(User, filter, cancellationToken)));

        [HttpGet("branches")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportPagedResponseDto<BranchPerformanceReportDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetBranches(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () => Ok(await _reportService.GetBranchPerformanceReportAsync(User, filter, cancellationToken)));

        [HttpGet("delivery-delays")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportPagedResponseDto<DeliveryDelayReportDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetDeliveryDelays(
            [FromQuery] LogisticsReportFilterDto filter,
            CancellationToken cancellationToken) =>
            ExecuteAsync(async () => Ok(await _reportService.GetDeliveryDelaysReportAsync(User, filter, cancellationToken)));

        [HttpGet("filters")]
        [Permission(ModuleIds.LogisticsReports, PermissionAction.View)]
        [ProducesResponseType(typeof(LogisticsReportApiResponseDto<LogisticsReportFiltersMasterDto>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetFilterMasterData(CancellationToken cancellationToken) =>
            ExecuteAsync(async () =>
            {
                var data = await _reportService.GetFilterMasterDataAsync(User, cancellationToken);
                return Ok(new LogisticsReportApiResponseDto<LogisticsReportFiltersMasterDto>
                {
                    Success = true,
                    Message = "Filter master data retrieved successfully",
                    Data = data
                });
            }, skipModelState: true);

        private async Task<IActionResult> ExecuteAsync(
            Func<Task<IActionResult>> action,
            bool skipModelState = false)
        {
            if (!skipModelState && !ModelState.IsValid)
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
                return await action();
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
                return StatusCode(499, new { success = false, message = "Request was cancelled." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error while executing logistics report request.");
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = "An error occurred while generating the logistics report."
                });
            }
        }
    }
}
