
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ApiController]
    [Route("api/logistics/driver-app")]
    public sealed class LogisticsDriverAppController : LogisticsControllerBase
    {
        private readonly ILogisticsDriverAppService _driverAppService;

        public LogisticsDriverAppController(
            ILogisticsDriverAppService driverAppService)
        {
            _driverAppService = driverAppService;
        }

        [HttpGet("activity")]
        [Permission(ModuleIds.DriverMobileApp, PermissionAction.View)]
        public Task<IActionResult> GetActivity(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? status = null,
            [FromQuery] string? search = null,
            CancellationToken cancellationToken = default)
        {
            return ExecuteAsync(async () =>
            {
                var result = await _driverAppService.GetDriverActivityAsync(
                    page,
                    pageSize,
                    status,
                    search,
                    cancellationToken);

                return Ok(result);
            });
        }

        [HttpGet("pod")]
        [Permission(ModuleIds.DriverMobileApp, PermissionAction.View)]
        public Task<IActionResult> GetPods(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken cancellationToken = default)
        {
            return ExecuteAsync(async () =>
            {
                var result = await _driverAppService.GetPodsAsync(
                    page,
                    pageSize,
                    cancellationToken);

                return Ok(result);
            });
        }

        [HttpGet("offline-queue")]
        [Permission(ModuleIds.DriverMobileApp, PermissionAction.View)]
        public Task<IActionResult> GetOfflineQueue(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            CancellationToken cancellationToken = default)
        {
            return ExecuteAsync(async () =>
            {
                var result = await _driverAppService.GetOfflineQueueAsync(
                    page,
                    pageSize,
                    cancellationToken);

                return Ok(result);
            });
        }
    }
}
