
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace EmployeeManagementSystem.Controllers
{
    // Activity Monitoring (admin/HR). Every endpoint requires login plus the
    // "Monitoring" module permission, and only returns employees of the caller's
    // own company (platform SuperAdmin: all companies).
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class MonitoringController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IEmployeeScopeService _scope;
        private readonly IAttendanceGateService _attendanceGate;

        private const int OfflineThresholdMinutes = 3;
        private const int IdleThresholdMinutes = 5;

        public MonitoringController(
            AppDbContext context,
            IEmployeeScopeService scope,
            IAttendanceGateService attendanceGate)
        {
            _context = context;
            _scope = scope;
            _attendanceGate = attendanceGate;
        }

        private async Task<(IQueryable<Employee>? Employees, IActionResult? Denied)> ScopeAsync()
        {
            var result = await _scope.ResolveAsync(User, ModuleNames.Monitoring);

            return result.Employees != null
                ? (result.Employees, null)
                : (null, StatusCode(result.DeniedStatus ?? 403, new { success = false, message = result.DeniedMessage }));
        }

        private bool IsPlatformSuperAdmin() =>
            string.Equals(
                (User.FindFirst(ClaimTypes.Role)?.Value ?? User.FindFirst("role")?.Value)?.Trim(),
                "SuperAdmin",
                StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(User.FindFirst("SuperAdminId")?.Value);

        // =========================================
        // GET MONITORING SETTINGS
        // =========================================
        [HttpGet("settings")]
        public async Task<IActionResult> GetSettings()
        {
            var (_, denied) = await ScopeAsync();

            if (denied != null)
            {
                return denied;
            }

            var settings = await _context.MonitoringSettings
                .AsNoTracking()
                .FirstOrDefaultAsync();

            if (settings == null)
            {
                return NotFound(new
                {
                    message = "Monitoring settings not found"
                });
            }

            // Monitoring is metadata-only: screenshot capture and upload do not exist
            // (the agent has no capture code; POST api/Screenshot/upload returns 410).
            // Older rows may still say "enabled"; never report them as active.
            settings.EnableScreenshotMonitoring = false;
            settings.EnableAutoUpload = false;

            return Ok(settings);
        }

        // =========================================
        // SAVE MONITORING SETTINGS
        // =========================================
        [HttpPut("settings")]
        public async Task<IActionResult> SaveSettings(
            [FromBody] MonitoringSettingsDto dto)
        {
            // MonitoringSettings is one platform-wide row (no company column), so only
            // the platform SuperAdmin may change it.
            if (!IsPlatformSuperAdmin())
            {
                return StatusCode(403, new
                {
                    success = false,
                    message = "Only the platform SuperAdmin can change monitoring settings."
                });
            }

            if (dto == null)
            {
                return BadRequest(new
                {
                    message = "Invalid monitoring settings."
                });
            }

            var settings = await _context.MonitoringSettings
                .FirstOrDefaultAsync();

            if (settings == null)
            {
                settings = new MonitoringSettings();
                _context.MonitoringSettings.Add(settings);
            }

            if (dto.EnableScreenshotMonitoring || dto.EnableAutoUpload)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Screenshot monitoring and upload are not supported. PeopleHRSync monitoring is metadata-only."
                });
            }

            settings.ScreenshotInterval = dto.ScreenshotInterval;
            settings.EnableScreenshotMonitoring = false;
            settings.EnableActiveWindowTracking =
                dto.EnableActiveWindowTracking;
            settings.EnableIdleDetection = dto.EnableIdleDetection;
            settings.EnableAutoUpload = false;
            settings.EnableBackgroundMonitoring =
                dto.EnableBackgroundMonitoring;
            settings.UpdatedAt = DateTime.Now;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = "Monitoring settings updated successfully"
            });
        }

        // =========================================
        // DASHBOARD SUMMARY
        // =========================================
        [HttpGet("dashboard")]
        public async Task<IActionResult> GetDashboard()
        {
            var (scoped, denied) = await ScopeAsync();

            if (denied != null)
            {
                return denied;
            }

            var now = DateTime.UtcNow;
            var cutoff = now.AddMinutes(-OfflineThresholdMinutes);

            var activeEmployeeIds = await scoped!
                .Where(e =>
                    e.Status != null &&
                    e.Status.Trim().ToLower() == "active")
                .Select(e => e.Employee_Id)
                .ToListAsync();

            var latestTimes = activeEmployeeIds.Count == 0
                ? new List<(string EmployeeId, DateTime LastHeartbeat)>()
                : (await _context.MonitoringLogs
                    .AsNoTracking()
                    .Where(x => activeEmployeeIds.Contains(x.EmployeeId))
                    .GroupBy(x => x.EmployeeId)
                    .Select(g => new
                    {
                        EmployeeId = g.Key,
                        LastHeartbeat = g.Max(x => x.CreatedAt)
                    })
                    .ToListAsync())
                    .Select(x => (x.EmployeeId, x.LastHeartbeat))
                    .ToList();

            var activeCount = 0;
            var idleCount = 0;
            var offlineCount = 0;

            var employeesWithHeartbeats = latestTimes
                .Select(x => x.EmployeeId)
                .ToHashSet();

            offlineCount += activeEmployeeIds
                .Distinct()
                .Except(employeesWithHeartbeats)
                .Count();

            foreach (var item in latestTimes)
            {
                var log = await _context.MonitoringLogs
                    .AsNoTracking()
                    .Where(x =>
                        x.EmployeeId == item.EmployeeId &&
                        x.CreatedAt == item.LastHeartbeat)
                    .OrderByDescending(x => x.Id)
                    .FirstOrDefaultAsync();

                if (log == null || log.CreatedAt < cutoff)
                {
                    offlineCount++;
                }
                else if (log.IdleMinutes >= IdleThresholdMinutes)
                {
                    idleCount++;
                }
                else
                {
                    activeCount++;
                }
            }

            var today = now.Date;

            var screenshotsToday = await _context.EmployeeScreenshots
                .AsNoTracking()
                .CountAsync(x =>
                    activeEmployeeIds.Contains(x.EmployeeId) &&
                    x.CreatedAt >= today &&
                    x.CreatedAt < today.AddDays(1));

            return Ok(new
            {
                totalMonitored = activeEmployeeIds.Distinct().Count(),
                activeEmployees = activeCount,
                idleEmployees = idleCount,
                offlineEmployees = offlineCount,
                inactiveEmployees = idleCount + offlineCount,
                screenshotsToday
            });
        }

        // =========================================
        // EMPLOYEE MONITORING LIST
        // =========================================
        [HttpGet("employees")]
        public async Task<IActionResult> GetEmployees()
        {
            var (scoped, denied) = await ScopeAsync();

            if (denied != null)
            {
                return denied;
            }

            var cutoff = DateTime.UtcNow.AddMinutes(
                -OfflineThresholdMinutes);

            var activeEmployees = await scoped!
                .Where(e =>
                    e.Status != null &&
                    e.Status.Trim().ToLower() == "active")
                .Select(e => new
                {
                    EmployeeId = e.Employee_Id,
                    EmployeeName = e.Name,
                    EmployeeStatus = e.Status
                })
                .ToListAsync();

            var employeeIds = activeEmployees
                .Select(e => e.EmployeeId)
                .Distinct()
                .ToList();

            var latestTimes = employeeIds.Count == 0
                ? new List<(string EmployeeId, DateTime LastHeartbeat)>()
                : (await _context.MonitoringLogs
                    .AsNoTracking()
                    .Where(x => employeeIds.Contains(x.EmployeeId))
                    .GroupBy(x => x.EmployeeId)
                    .Select(g => new
                    {
                        EmployeeId = g.Key,
                        LastHeartbeat = g.Max(x => x.CreatedAt)
                    })
                    .ToListAsync())
                    .Select(x => (x.EmployeeId, x.LastHeartbeat))
                    .ToList();

            var latestLogs = new Dictionary<string, MonitoringLog>();

            foreach (var item in latestTimes)
            {
                var log = await _context.MonitoringLogs
                    .AsNoTracking()
                    .Where(x =>
                        x.EmployeeId == item.EmployeeId &&
                        x.CreatedAt == item.LastHeartbeat)
                    .OrderByDescending(x => x.Id)
                    .FirstOrDefaultAsync();

                if (log != null)
                {
                    latestLogs[item.EmployeeId] = log;
                }
            }

            var result = activeEmployees
                .Select(employee =>
                {
                    latestLogs.TryGetValue(
                        employee.EmployeeId, out var log);

                    string status;

                    if (log == null || log.CreatedAt < cutoff)
                    {
                        status = "Offline";
                    }
                    else if (log.IdleMinutes >= IdleThresholdMinutes)
                    {
                        status = "Idle";
                    }
                    else
                    {
                        status = "Active";
                    }

                    return new
                    {
                        employeeId = employee.EmployeeId,
                        employeeName = employee.EmployeeName,
                        employeeStatus = employee.EmployeeStatus,
                        status,
                        idleMinutes = log?.IdleMinutes ?? 0,
                        activeWindow = log?.ActiveWindow ?? "No heartbeat",
                        lastActivity = log?.LastActiveTime,
                        lastHeartbeat = log?.CreatedAt
                    };
                })
                .OrderBy(x => x.status == "Offline" ? 1 : 0)
                .ThenBy(x => x.employeeName)
                .ToList();

            return Ok(result);
        }

        // =========================================
        // RECEIVE ACTIVITY HEARTBEAT
        // SAVE LOG AND ACCUMULATE DAILY DURATIONS
        // =========================================
        // Retired: this endpoint accepted an EmployeeId from the request body with no
        // authentication, so anyone could write activity for any employee and bypass
        // device tokens and the attendance gate. The Windows agent uses
        // POST api/Monitoring/device-heartbeat (device token + attendance gate).
        [AllowAnonymous]
        [HttpPost("heartbeat")]
        public IActionResult Heartbeat()
        {
            return StatusCode(StatusCodes.Status410Gone, new
            {
                success = false,
                message = "This endpoint is no longer supported. Install the current PeopleHRSync Activity Agent, which uses api/Monitoring/device-heartbeat."
            });
        }

        // =========================================
        // ACTIVITY HISTORY
        // Optional filters: fromDate, toDate, employeeId
        // =========================================
        [HttpGet("history")]
        public async Task<IActionResult> GetActivityHistory(
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] string? employeeId)
        {
            var (scoped, denied) = await ScopeAsync();

            if (denied != null)
            {
                return denied;
            }

            var startDate = (fromDate ?? DateTime.UtcNow.Date).Date;
            var endDate = (toDate ?? DateTime.UtcNow.Date).Date;

            if (endDate < startDate)
            {
                return BadRequest(new
                {
                    message = "toDate must be on or after fromDate."
                });
            }

            // Avoid overflowing DateTime when adding one day.
            if (endDate == DateTime.MaxValue.Date)
            {
                return BadRequest(new
                {
                    message = "toDate is outside the supported range."
                });
            }

            var endExclusive = endDate.AddDays(1);

            var employees = scoped!;

            if (!string.IsNullOrWhiteSpace(employeeId))
            {
                var id = employeeId.Trim();
                employees = employees.Where(e => e.Employee_Id == id);
            }

            var history = await (
                from x in _context.EmployeeActivitySessions.AsNoTracking()
                join e in employees on x.EmployeeId equals e.Employee_Id
                where x.CheckInTime >= startDate && x.CheckInTime < endExclusive
                orderby x.CheckInTime
                select new
                {
                    x.ActivitySessionId,
                    x.EmployeeId,
                    x.CheckInTime,
                    x.LastHeartbeat,
                    x.CheckOutTime,
                    x.IsActive
                })
                .ToListAsync();

            // Durations clipped to the CURRENT attendance (same rules as My Activity
            // and the Admin activity report), never the raw running totals.
            var clipped = (await IdleReportCalculator.BuildAsync(
                    _context, employees, startDate, endExclusive, null, _attendanceGate))
                .ToDictionary(r => r.ActivitySessionId);

            return Ok(history.Select(x =>
            {
                clipped.TryGetValue(x.ActivitySessionId, out var r);
                long active = r?.ActiveSeconds ?? 0;
                long idle = r?.IdleSeconds ?? 0;

                return new
                {
                    x.ActivitySessionId,
                    x.EmployeeId,
                    ActivityDate = x.CheckInTime.Date,
                    x.CheckInTime,
                    x.LastHeartbeat,
                    x.CheckOutTime,
                    ActiveDurationSeconds = active,
                    IdleDurationSeconds = idle,
                    ActiveMinutes = active / 60,
                    IdleMinutes = idle / 60,
                    // Multi-signal categories (0 for days recorded before classification).
                    WorkDurationSeconds = r?.WorkSeconds ?? 0,
                    MeetingDurationSeconds = r?.MeetingSeconds ?? 0,
                    OfflineDurationSeconds = r?.OfflineSeconds ?? 0,
                    x.IsActive
                };
            }));
        }
    }
}
