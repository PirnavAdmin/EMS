using System;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace EmployeeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class FaceRecognitionController : ControllerBase
    {
        private readonly IFaceRegistrationService _registrationService;
        private readonly IFaceLivenessService _livenessService;
        private readonly IFaceVerificationService _verificationService;
        private readonly IFaceAuditService _faceAuditService;
        private readonly ILogger<FaceRecognitionController> _logger;

        public FaceRecognitionController(
            IFaceRegistrationService registrationService,
            IFaceLivenessService livenessService,
            IFaceVerificationService verificationService,
            IFaceAuditService faceAuditService,
            ILogger<FaceRecognitionController> logger)
        {
            _registrationService = registrationService;
            _livenessService = livenessService;
            _verificationService = verificationService;
            _faceAuditService = faceAuditService;
            _logger = logger;
        }

        [HttpGet("status")]
        public async Task<IActionResult> GetStatus(CancellationToken cancellationToken)
        {
            return await ExecuteSafeAsync(async () =>
            {
                var status = await _registrationService.GetStatusAsync(User, cancellationToken);
                return Ok(status);
            });
        }

        [HttpPost("create-session")]
        public async Task<IActionResult> CreateSession(
            [FromBody] CreateFaceSessionRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null || !ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    errorCode = "INVALID_REQUEST",
                    message = "Invalid session request."
                });
            }

            return await ExecuteSafeAsync(async () =>
            {
                var session = await _livenessService.CreateSessionAsync(User, request, cancellationToken);
                return Ok(session);
            });
        }

        [HttpPost("complete-liveness")]
        public async Task<IActionResult> CompleteLiveness(
            [FromBody] CompleteLivenessRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null || !ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    errorCode = "INVALID_REQUEST",
                    message = "Invalid liveness completion request."
                });
            }

            return await ExecuteSafeAsync(async () =>
            {
                var result = await _livenessService.CompleteLivenessAsync(User, request, cancellationToken);
                return result.Passed
                    ? Ok(result)
                    : UnprocessableEntity(new
                    {
                        success = false,
                        errorCode = "LIVENESS_FAILED",
                        result.SessionId,
                        result.AwsSessionId,
                        result.LivenessStatus,
                        result.LivenessConfidence,
                        result.Passed,
                        message = result.Message
                    });
            });
        }

        [HttpPost("register")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> Register(
            [FromForm] FaceRegistrationRequest? formRequest,
            CancellationToken cancellationToken)
        {
            var request = formRequest;
            var hasSession = request?.SessionId.HasValue == true && request.SessionId.Value != Guid.Empty;
            var hasApprovedImage = request?.ApprovedImage != null && request.ApprovedImage.Length > 0;
            if (request == null || (!hasSession && !hasApprovedImage))
            {
                return BadRequest(new
                {
                    success = false,
                    errorCode = "INVALID_REQUEST",
                    message = "A captured face image and consent are required for face registration."
                });
            }

            return await ExecuteSafeAsync(async () =>
            {
                var result = await _registrationService.RegisterAsync(User, request, cancellationToken);
                return Ok(result);
            });
        }

        [HttpPost("verify")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> Verify(
            [FromForm] AttendanceVerificationRequest? request,
            CancellationToken cancellationToken)
        {
            var hasSession = request?.SessionId.HasValue == true && request.SessionId.Value != Guid.Empty;
            var hasCapturedImage = request?.CapturedImage != null && request.CapturedImage.Length > 0;
            if (request == null || (!hasSession && !hasCapturedImage))
            {
                return BadRequest(new
                {
                    success = false,
                    errorCode = "INVALID_REQUEST",
                    message = "Captured face image is required for verification."
                });
            }

            return await ExecuteSafeAsync(async () =>
            {
                var result = await _verificationService.VerifyAsync(User, request, cancellationToken);
                return result.Verified
                    ? Ok(result)
                    : UnprocessableEntity(new
                    {
                        success = false,
                        errorCode = result.MatchStatus == "Mismatch" ? "FACE_MISMATCH" : "VERIFICATION_FAILED",
                        result.VerificationId,
                        result.SessionId,
                        result.AttendanceType,
                        result.LivenessStatus,
                        result.MatchStatus,
                        result.MatchScore,
                        result.MatchThreshold,
                        result.Verified,
                        message = result.Message
                    });
            });
        }

        [HttpGet("history")]
        public async Task<IActionResult> GetHistory(
            [FromQuery] int limit = 50,
            CancellationToken cancellationToken = default)
        {
            return await ExecuteSafeAsync(async () =>
            {
                var logs = await _faceAuditService.GetEmployeeHistoryAsync(User, limit, cancellationToken);
                return Ok(logs);
            });
        }

        [HttpPost("re-register")]
        public async Task<IActionResult> ReRegister(
            [FromBody] AdminReRegisterFaceRequest? request,
            CancellationToken cancellationToken)
        {
            return await ExecuteSafeAsync(async () =>
            {
                var result = await _registrationService.RequestReRegistrationAsync(User, request, cancellationToken);
                return Ok(result);
            });
        }

        [HttpPost("revoke")]
        public async Task<IActionResult> Revoke(
            [FromBody] AdminRevokeFaceRequest? request,
            CancellationToken cancellationToken)
        {
            return await ExecuteSafeAsync(async () =>
            {
                var result = await _registrationService.RevokeAsync(User, request, cancellationToken);
                return Ok(result);
            });
        }

        [HttpGet("admin/profiles")]
        public async Task<IActionResult> GetAdminProfiles(
            [FromQuery] string? search = null,
            [FromQuery] string? status = null,
            CancellationToken cancellationToken = default)
        {
            return await ExecuteSafeAsync(async () =>
            {
                var profiles = await _registrationService.GetOrganizationProfilesAsync(User, search, status, cancellationToken);
                return Ok(profiles);
            });
        }

        [HttpGet("admin/attendance-overview")]
        public async Task<IActionResult> GetAttendanceFaceOverview(
            [FromQuery] AttendanceFaceOverviewQueryDto query,
            CancellationToken cancellationToken = default)
        {
            return await ExecuteSafeAsync(async () =>
            {
                var result = await _registrationService.GetAttendanceFaceOverviewAsync(User, query, cancellationToken);
                return Ok(result);
            });
        }

        [HttpGet("admin/logs")]
        public async Task<IActionResult> GetAdminLogs(
            [FromQuery] string? employeeId = null,
            [FromQuery] int limit = 100,
            CancellationToken cancellationToken = default)
        {
            return await ExecuteSafeAsync(async () =>
            {
                var logs = await _faceAuditService.GetAdminLogsAsync(User, employeeId, limit, cancellationToken);
                return Ok(logs);
            });
        }

        [HttpPost("admin/alternative-attendance")]
        public async Task<IActionResult> SetAlternativeAttendance(
            [FromBody] AdminAlternativeAttendanceRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.EmployeeId))
            {
                return BadRequest(new
                {
                    success = false,
                    errorCode = "INVALID_REQUEST",
                    message = "EmployeeId is required."
                });
            }

            return await ExecuteSafeAsync(async () =>
            {
                var result = await _registrationService.SetAlternativeAttendanceAsync(User, request, cancellationToken);
                return Ok(result);
            });
        }

        [HttpGet("summary")]
        public async Task<IActionResult> GetSummary(CancellationToken cancellationToken)
        {
            return await ExecuteSafeAsync(async () =>
            {
                var summary = await _registrationService.GetFaceIdentitySummaryAsync(User, cancellationToken);
                return Ok(summary);
            });
        }

        [HttpGet("registrations")]
        public async Task<IActionResult> GetRegistrations(
            [FromQuery] FaceIdentityQueryDto query,
            CancellationToken cancellationToken)
        {
            return await ExecuteSafeAsync(async () =>
            {
                var result = await _registrationService.GetFaceIdentityRegistrationsAsync(User, query, cancellationToken);
                return Ok(result);
            });
        }

        [HttpGet("registrations/{employeeId}")]
        public async Task<IActionResult> GetRegistrationDetail(
            string employeeId,
            CancellationToken cancellationToken)
        {
            return await ExecuteSafeAsync(async () =>
            {
                var detail = await _registrationService.GetFaceIdentityDetailAsync(User, employeeId, cancellationToken);
                return Ok(detail);
            });
        }

        [HttpGet("registrations/{employeeId}/image")]
        public async Task<IActionResult> GetRegisteredFaceImage(
            string employeeId,
            CancellationToken cancellationToken)
        {
            return await ExecuteSafeAsync(async () =>
            {
                var image = await _registrationService.GetRegisteredFaceImageAsync(User, employeeId, cancellationToken);
                return Ok(image);
            });
        }

        [HttpPost("registrations/{employeeId}/register")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> RegisterEmployeeFace(
            string employeeId,
            [FromForm] ReRegisterEmployeeFaceRequest? request,
            CancellationToken cancellationToken)
        {
            if (request == null ||
                ((request.ApprovedImage == null || request.ApprovedImage.Length == 0) &&
                 (!request.SessionId.HasValue || request.SessionId.Value == Guid.Empty)))
            {
                return BadRequest(new
                {
                    success = false,
                    errorCode = "FACE_IMAGE_REQUIRED",
                    message = "A captured face image is required for face registration."
                });
            }

            return await ExecuteSafeAsync(async () =>
            {
                var detail = await _registrationService.RegisterEmployeeFaceAsync(User, employeeId, request, cancellationToken);
                return Ok(detail);
            });
        }

        [HttpPost("registrations/{employeeId}/re-register")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> ReRegisterEmployeeFace(
            string employeeId,
            [FromForm] ReRegisterEmployeeFaceRequest? request,
            CancellationToken cancellationToken)
        {
            if (request == null ||
                ((request.ApprovedImage == null || request.ApprovedImage.Length == 0) &&
                 (!request.SessionId.HasValue || request.SessionId.Value == Guid.Empty)))
            {
                return BadRequest(new
                {
                    success = false,
                    errorCode = "FACE_IMAGE_REQUIRED",
                    message = "A captured face image is required for face re-registration."
                });
            }

            return await ExecuteSafeAsync(async () =>
            {
                var detail = await _registrationService.ReRegisterEmployeeFaceAsync(User, employeeId, request, cancellationToken);
                return Ok(detail);
            });
        }

        [HttpGet("registrations/{employeeId}/history")]
        public async Task<IActionResult> GetRegistrationHistory(
            string employeeId,
            [FromQuery] int limit = 50,
            CancellationToken cancellationToken = default)
        {
            return await ExecuteSafeAsync(async () =>
            {
                var history = await _registrationService.GetEmployeeFaceHistoryAsync(User, employeeId, limit, cancellationToken);
                return Ok(history);
            });
        }

        private async Task<IActionResult> ExecuteSafeAsync(Func<Task<IActionResult>> action)
        {
            try
            {
                return await action();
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
                    message = "The face verification request timed out. Please try again."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled error in FaceRecognitionController.");
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    errorCode = "FACE_VERIFICATION_ERROR",
                    message = "An unexpected error occurred while processing face verification."
                });
            }
        }
    }
}
