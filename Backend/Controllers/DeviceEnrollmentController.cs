
using System.Security.Cryptography;
using System.Text;
using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/Monitoring/devices")]
    public class DeviceEnrollmentController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ILogger<DeviceEnrollmentController> _logger;
        private readonly Services.IAttendanceGateService _attendanceGate;

        public DeviceEnrollmentController(
            AppDbContext context,
            ILogger<DeviceEnrollmentController> logger,
            Services.IAttendanceGateService attendanceGate)
        {
            _context = context;
            _logger = logger;
            _attendanceGate = attendanceGate;
        }

        // =========================================
        // EMPLOYEE: CURRENT ATTENDANCE / MONITORING STATE
        // GET: api/Monitoring/devices/my-attendance-state
        // Only the caller's own state (EmployeeId from the JWT).
        // =========================================

        [Authorize]
        [HttpGet("my-attendance-state")]
        public async Task<IActionResult> GetMyAttendanceState()
        {
            string? employeeId = User.FindFirst("EmployeeId")?.Value;

            if (string.IsNullOrWhiteSpace(employeeId))
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Employee ID not found in JWT token."
                });
            }

            var now = DateTime.UtcNow;
            var gate = await _attendanceGate.EvaluateAsync(employeeId, now);

            return Ok(new
            {
                success = true,
                serverTime = now,
                monitoring = DeviceHeartbeatController.MonitoringState(gate)
            });
        }

        // =========================================
        // EMPLOYEE: GENERATE ENROLLMENT TOKEN
        // POST: api/Monitoring/devices/enroll
        // =========================================

        [Authorize]
        [HttpPost("enroll")]
        public async Task<IActionResult> Enroll()
        {
            try
            {
                string? employeeId =
                    User.FindFirst("EmployeeId")?.Value;

                if (string.IsNullOrWhiteSpace(employeeId))
                {
                    return Unauthorized(new
                    {
                        success = false,
                        message = "Employee ID not found in JWT token."
                    });
                }

                var employee = await _context.Employees
                    .FirstOrDefaultAsync(e =>
                        e.Employee_Id == employeeId &&
                        e.Status != null &&
                        e.Status.Trim().ToLower() == "active");

                if (employee == null)
                {
                    return NotFound(new
                    {
                        success = false,
                        message = "Active employee not found."
                    });
                }

                var existingDevice =
                    await _context.EmployeeActivityDevices
                        .FirstOrDefaultAsync(d =>
                            d.EmployeeId == employeeId &&
                            d.IsActive);

                if (existingDevice != null)
                {
                    return Conflict(new
                    {
                        success = false,
                        message = "A device is already registered. Contact your administrator to revoke the existing device."
                    });
                }

                // Invalidate previous unused enrollment tokens.
                var previousEnrollments =
                    await _context.EmployeeActivityEnrollments
                        .Where(e =>
                            e.EmployeeId == employeeId &&
                            !e.IsUsed)
                        .ToListAsync();

                foreach (var item in previousEnrollments)
                {
                    item.IsUsed = true;
                }

                // Generate a secure random enrollment token.
                string enrollmentToken = GenerateSecureToken();

                var enrollment =
                    new EmployeeActivityEnrollment
                    {
                        EmployeeId = employeeId,
                        EnrollmentTokenHash =
                            HashToken(enrollmentToken),
                        ExpiresAt = DateTime.UtcNow.AddMinutes(10),
                        IsUsed = false,
                        CreatedAt = DateTime.UtcNow
                    };

                _context.EmployeeActivityEnrollments.Add(enrollment);

                await _context.SaveChangesAsync();

                return Ok(new
                {
                    success = true,
                    message = "Enrollment token generated successfully.",
                    enrollmentToken,
                    expiresInMinutes = 10
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Device enrollment token generation failed.");

                return StatusCode(500, new
                {
                    success = false,
                    message = "Failed to generate enrollment token."
                });
            }
        }

        // =========================================
        // AGENT: REGISTER DEVICE
        // POST: api/Monitoring/devices/register
        // =========================================

        [AllowAnonymous]
        [HttpPost("register")]
        public async Task<IActionResult> Register(
            [FromBody] RegisterActivityDeviceRequest request)
        {
            try
            {
                if (request == null ||
                    string.IsNullOrWhiteSpace(request.EnrollmentToken))
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "Enrollment token is required."
                    });
                }

                string tokenHash = HashToken(request.EnrollmentToken);

                var enrollment =
                    await _context.EmployeeActivityEnrollments
                        .FirstOrDefaultAsync(e =>
                            e.EnrollmentTokenHash == tokenHash &&
                            !e.IsUsed &&
                            e.ExpiresAt > DateTime.UtcNow);

                if (enrollment == null)
                {
                    return Unauthorized(new
                    {
                        success = false,
                        message = "Invalid, expired, or already used enrollment token."
                    });
                }

                // EmployeeId comes from the enrollment record.
                // Never accept EmployeeId from the Agent.
                string employeeId = enrollment.EmployeeId;

                var employee = await _context.Employees
                    .FirstOrDefaultAsync(e =>
                        e.Employee_Id == employeeId &&
                        e.Status != null &&
                        e.Status.Trim().ToLower() == "active");

                if (employee == null)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "Employee is inactive or does not exist."
                    });
                }

                var activeDevice =
                    await _context.EmployeeActivityDevices
                        .FirstOrDefaultAsync(d =>
                            d.EmployeeId == employeeId &&
                            d.IsActive);

                if (activeDevice != null)
                {
                    return Conflict(new
                    {
                        success = false,
                        message = "An active device is already registered."
                    });
                }

                string deviceToken = GenerateSecureToken();
                DateTime now = DateTime.UtcNow;

                string deviceName =
                    string.IsNullOrWhiteSpace(request.DeviceName)
                        ? "Windows Device"
                        : request.DeviceName.Trim();

                // Reuse the previously revoked device row if present.
                var revokedDevice =
                    await _context.EmployeeActivityDevices
                        .FirstOrDefaultAsync(d =>
                            d.EmployeeId == employeeId &&
                            !d.IsActive);

                if (revokedDevice != null)
                {
                    revokedDevice.DeviceName = deviceName;
                    revokedDevice.DeviceTokenHash =
                        HashToken(deviceToken);
                    revokedDevice.RegisteredDate = now;
                    revokedDevice.LastHeartbeat = null;
                    revokedDevice.IsActive = true;
                    revokedDevice.RevokedDate = null;
                    revokedDevice.UpdatedAt = now;
                }
                else
                {
                    var device = new EmployeeActivityDevice
                    {
                        EmployeeId = employeeId,
                        DeviceName = deviceName,
                        DeviceTokenHash = HashToken(deviceToken),
                        RegisteredDate = now,
                        LastHeartbeat = null,
                        IsActive = true,
                        CreatedAt = now,
                        UpdatedAt = now
                    };

                    _context.EmployeeActivityDevices.Add(device);
                }

                // Enrollment token can only be used once.
                enrollment.IsUsed = true;

                await _context.SaveChangesAsync();

                _logger.LogInformation(
                    "Activity device registered for employee {EmployeeId}",
                    employeeId);

                // Return the raw device token only once.
                return Ok(new
                {
                    success = true,
                    message = "Device registered successfully.",
                    deviceToken
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Activity device registration failed.");

                return StatusCode(500, new
                {
                    success = false,
                    message = "Device registration failed."
                });
            }
        }

        // =========================================
        // EMPLOYEE: GET OWN DEVICE
        // GET: api/Monitoring/devices/my-device
        // =========================================

        [Authorize]
        [HttpGet("my-device")]
        public async Task<IActionResult> GetMyDevice()
        {
            string? employeeId =
                User.FindFirst("EmployeeId")?.Value;

            if (string.IsNullOrWhiteSpace(employeeId))
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Employee ID not found in JWT token."
                });
            }

            var device =
                await _context.EmployeeActivityDevices
                    .AsNoTracking()
                    .Where(d => d.EmployeeId == employeeId)
                    .Select(d => new
                    {
                        d.DeviceId,
                        d.EmployeeId,
                        d.DeviceName,
                        d.RegisteredDate,
                        d.LastHeartbeat,
                        d.IsActive,
                        d.RevokedDate
                    })
                    .FirstOrDefaultAsync();

            if (device == null)
            {
                return NotFound(new
                {
                    success = false,
                    message = "No device registered."
                });
            }

            return Ok(new
            {
                success = true,
                data = device
            });
        }

        // =========================================
        // EMPLOYEE: OWN ACTIVE / IDLE TIME
        // GET: api/Monitoring/devices/my-activity?fromDate=yyyy-MM-dd&toDate=yyyy-MM-dd
        // Only the caller's own data (EmployeeId from the JWT, never from input).
        // =========================================

        [Authorize]
        [HttpGet("my-activity")]
        public async Task<IActionResult> GetMyActivity(
            [FromQuery] string? fromDate,
            [FromQuery] string? toDate)
        {
            string? employeeId = User.FindFirst("EmployeeId")?.Value;

            if (string.IsNullOrWhiteSpace(employeeId))
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Employee ID not found in JWT token."
                });
            }

            if (!Services.IdleReportCalculator.TryParseRange(
                    fromDate, toDate, out var from, out var toExclusive, out var rangeError))
            {
                return BadRequest(new { success = false, message = rangeError });
            }

            try
            {
                var self = _context.Employees
                    .AsNoTracking()
                    .Where(e => e.Employee_Id == employeeId);

                var rows = await Services.IdleReportCalculator.BuildAsync(
                    _context, self, from, toExclusive, null, _attendanceGate, includeAttendanceOnlyDays: true);

                long active = rows.Sum(r => r.ActiveSeconds);
                long idle = rows.Sum(r => r.IdleSeconds);
                long tracked = rows.Sum(r => r.TrackedSeconds);

                var device = await _context.EmployeeActivityDevices
                    .AsNoTracking()
                    .Where(d => d.EmployeeId == employeeId)
                    .OrderByDescending(d => d.IsActive)
                    .Select(d => new { d.DeviceName, d.IsActive, d.LastHeartbeat })
                    .FirstOrDefaultAsync();

                return Ok(new
                {
                    success = true,
                    fromDate = from.ToString("yyyy-MM-dd"),
                    toDate = toExclusive.AddDays(-1).ToString("yyyy-MM-dd"),
                    device = device == null ? null : new
                    {
                        deviceName = device.DeviceName,
                        status = device.IsActive ? "Active" : "Revoked",
                        lastHeartbeat = device.LastHeartbeat
                    },
                    summary = new
                    {
                        activeSeconds = active,
                        workSeconds = rows.Sum(r => r.WorkSeconds),
                        meetingSeconds = rows.Sum(r => r.MeetingSeconds),
                        idleSeconds = idle,
                        offlineSeconds = rows.Sum(r => r.OfflineSeconds),
                        trackedSeconds = tracked,
                        idlePercentage = tracked == 0 ? 0 : Math.Round(idle * 100.0 / tracked, 1)
                    },
                    items = rows.Select(r => new
                    {
                        date = r.Date.ToString("yyyy-MM-dd"),
                        activeSeconds = r.ActiveSeconds,
                        workSeconds = r.WorkSeconds,
                        meetingSeconds = r.MeetingSeconds,
                        idleSeconds = r.IdleSeconds,
                        offlineSeconds = r.OfflineSeconds,
                        idlePercentage = r.IdlePercentage,
                        idlePeriods = r.IdlePeriods,
                        trackedSeconds = r.TrackedSeconds,
                        attendanceSeconds = r.AttendanceSeconds,
                        checkIn = r.CheckIn,
                        checkOut = r.CheckOut,
                        lastHeartbeat = r.LastHeartbeat
                    })
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load activity for employee {EmployeeId}.", employeeId);

                return StatusCode(500, new
                {
                    success = false,
                    message = "Failed to load your activity. Please try again later."
                });
            }
        }

        // =========================================
        // TOKEN GENERATION
        // =========================================

        private static string GenerateSecureToken()
        {
            byte[] bytes = RandomNumberGenerator.GetBytes(32);

            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }

        private static string HashToken(string token)
        {
            byte[] hash = SHA256.HashData(
                Encoding.UTF8.GetBytes(token));

            return Convert.ToHexString(hash);
        }
    }

    // =========================================
    // REGISTER REQUEST DTO
    // =========================================

    public class RegisterActivityDeviceRequest
    {
        public string EnrollmentToken { get; set; } = string.Empty;

        public string? DeviceName { get; set; }
    }
}
