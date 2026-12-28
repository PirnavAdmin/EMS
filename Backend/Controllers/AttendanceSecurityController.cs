using System;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.DTOs.AttendanceSecurity;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace EmployeeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class AttendanceSecurityController : ControllerBase
    {
        private readonly IAttendanceSecurityService _securityService;
        private readonly IPermissionService _permissionService;
        private readonly ILogger<AttendanceSecurityController> _logger;

        public AttendanceSecurityController(
            IAttendanceSecurityService securityService,
            IPermissionService permissionService,
            ILogger<AttendanceSecurityController> logger)
        {
            _securityService = securityService;
            _permissionService = permissionService;
            _logger = logger;
        }

        private async Task<bool> HasAttendanceAdminAccessAsync(PermissionAction action)
        {
            if (FaceRecognitionContextHelper.IsHrOrAdmin(User))
                return true;

            return await _permissionService.HasPermission(User, ModuleIds.Attendance, action.ToString());
        }

        [HttpPost("challenge")]
        public async Task<IActionResult> CreateChallenge(
            [FromBody] CreateAttendanceChallengeRequestDto? request,
            CancellationToken cancellationToken)
        {
            if (request == null || !ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    errorCode = "INVALID_REQUEST",
                    message = "AttendanceType and Platform are required."
                });
            }

            return await ExecuteSafeAsync(async () =>
            {
                var result = await _securityService.CreateChallengeAsync(User, request, cancellationToken);
                return Ok(result);
            });
        }

        [HttpPost("verify")]
        public async Task<IActionResult> VerifySecurity(
            [FromBody] VerifyAttendanceSecurityRequestDto? request,
            CancellationToken cancellationToken)
        {
            if (request == null || !ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    errorCode = "INVALID_REQUEST",
                    message = "Invalid attendance security verification request."
                });
            }

            return await ExecuteSafeAsync(async () =>
            {
                var result = await _securityService.VerifySecurityAsync(User, request, cancellationToken);
                if (result.Authorized)
                {
                    return Ok(result);
                }

                var statusCode = result.ErrorCode == "INTEGRITY_UNAVAILABLE"
                    ? StatusCodes.Status503ServiceUnavailable
                    : result.ErrorCode is "INVALID_LOCATION" or "GPS_ACCURACY_EXCEEDED" or "STALE_LOCATION_FIX" or "INTEGRITY_TOKEN_MISSING" or "MISSING_OFFICE_GEOFENCE"
                        ? StatusCodes.Status400BadRequest
                        : StatusCodes.Status403Forbidden;

                return StatusCode(statusCode, result);
            });
        }

        [HttpGet("readiness")]
        public async Task<IActionResult> GetReadiness(CancellationToken cancellationToken)
        {
            if (!await HasAttendanceAdminAccessAsync(PermissionAction.View))
                return Forbid();

            return await ExecuteSafeAsync(async () =>
            {
                var status = await _securityService.GetReadinessStatusAsync(User, cancellationToken);
                return Ok(status);
            });
        }

        [HttpGet("audit-logs")]
        public async Task<IActionResult> GetAuditLogs(
            [FromQuery] AttendanceSecurityAuditQueryDto? query,
            CancellationToken cancellationToken)
        {
            if (!await HasAttendanceAdminAccessAsync(PermissionAction.View))
                return Forbid();

            return await ExecuteSafeAsync(async () =>
            {
                var events = await _securityService.GetAuditEventsAsync(
                    User,
                    query ?? new AttendanceSecurityAuditQueryDto(),
                    cancellationToken);
                return Ok(events);
            });
        }

        [HttpGet("geofences")]
        public async Task<IActionResult> GetGeofences(CancellationToken cancellationToken)
        {
            if (!await HasAttendanceAdminAccessAsync(PermissionAction.View))
                return Forbid();

            return await ExecuteSafeAsync(async () =>
            {
                var items = await _securityService.GetGeofencesAsync(User, cancellationToken);
                return Ok(items);
            });
        }

        [HttpPost("geofences")]
        public async Task<IActionResult> CreateGeofence(
            [FromBody] UpsertAttendanceGeofenceDto? dto,
            CancellationToken cancellationToken)
        {
            if (!await HasAttendanceAdminAccessAsync(PermissionAction.Add))
                return Forbid();

            if (dto == null || !ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    errorCode = "INVALID_REQUEST",
                    message = "Valid geofence fields are required."
                });
            }

            return await ExecuteSafeAsync(async () =>
            {
                var created = await _securityService.CreateGeofenceAsync(User, dto, cancellationToken);
                return Ok(created);
            });
        }

        [HttpDelete("geofences/{id:int}")]
        public async Task<IActionResult> DeactivateGeofence(int id, CancellationToken cancellationToken)
        {
            if (!await HasAttendanceAdminAccessAsync(PermissionAction.Delete))
                return Forbid();

            return await ExecuteSafeAsync(async () =>
            {
                var removed = await _securityService.DeactivateGeofenceAsync(User, id, cancellationToken);
                if (!removed)
                    return NotFound(new { success = false, errorCode = "GEOFENCE_NOT_FOUND", message = "Geofence not found." });

                return Ok(new { success = true, message = "Geofence deactivated." });
            });
        }

        [HttpGet("policies")]
        public async Task<IActionResult> GetPolicies(
            [FromQuery] string? employeeId = null,
            CancellationToken cancellationToken = default)
        {
            if (!await HasAttendanceAdminAccessAsync(PermissionAction.View))
                return Forbid();

            return await ExecuteSafeAsync(async () =>
            {
                var policies = await _securityService.GetPoliciesAsync(User, employeeId, cancellationToken);
                return Ok(policies);
            });
        }

        [HttpPost("policies")]
        public async Task<IActionResult> UpsertPolicy(
            [FromBody] UpsertEmployeeAttendancePolicyDto? dto,
            CancellationToken cancellationToken)
        {
            if (!await HasAttendanceAdminAccessAsync(PermissionAction.Edit))
                return Forbid();

            if (dto == null || !ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    errorCode = "INVALID_REQUEST",
                    message = "Valid attendance policy fields are required."
                });
            }

            return await ExecuteSafeAsync(async () =>
            {
                var saved = await _securityService.UpsertPolicyAsync(User, dto, cancellationToken);
                return Ok(saved);
            });
        }

        private async Task<IActionResult> ExecuteSafeAsync(Func<Task<IActionResult>> action)
        {
            try
            {
                return await action();
            }
            catch (AttendanceSecurityException ex)
            {
                return StatusCode(ex.StatusCode, new
                {
                    success = false,
                    errorCode = ex.ErrorCode,
                    message = ex.Message
                });
            }
            catch (FaceVerificationException ex)
            {
                return StatusCode(ex.StatusCode, new
                {
                    success = false,
                    errorCode = ex.ErrorCode,
                    message = ex.Message
                });
            }
            catch (OperationCanceledException)
            {
                return StatusCode(StatusCodes.Status408RequestTimeout, new
                {
                    success = false,
                    errorCode = "REQUEST_TIMEOUT",
                    message = "Attendance security request timed out. Please try again."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled error in AttendanceSecurityController.");
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    errorCode = "ATTENDANCE_SECURITY_ERROR",
                    message = "An unexpected error occurred while processing attendance security."
                });
            }
        }
    }
}
