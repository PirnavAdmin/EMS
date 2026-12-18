
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace EmployeeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/Monitoring")]
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    public class DeviceHeartbeatController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ILogger<DeviceHeartbeatController> _logger;
        private readonly IAttendanceGateService _attendanceGate;
        private readonly IActivityApplicationService _apps;

        private const int IdleThresholdMinutes = 5;
        private const int MaxHeartbeatIntervalSeconds = 90;

        public DeviceHeartbeatController(
            AppDbContext context,
            ILogger<DeviceHeartbeatController> logger,
            IAttendanceGateService attendanceGate,
            IActivityApplicationService apps)
        {
            _context = context;
            _logger = logger;
            _attendanceGate = attendanceGate;
            _apps = apps;
        }

        // =========================================
        // DEVICE: AGENT CONFIGURATION
        // GET api/Monitoring/device/config  (Authorization: Bearer <device token>)
        // Enabled allowlisted applications for the device's own company. The company
        // comes only from the device's employee record. configVersion changes only when
        // something the agent uses changes, so the agent re-applies without a rebuild.
        // Process names only; nothing here asks the agent for content.
        // =========================================
        [HttpGet("device/config")]
        public async Task<IActionResult> GetDeviceConfig()
        {
            try
            {
                var (device, error) = await AuthenticateDeviceAsync();

                if (error != null)
                {
                    return error;
                }

                var company = await _apps.ScopeForEmployeeAsync(device!.EmployeeId);
                var enabled = (await _apps.GetEffectiveAsync(company)).Where(a => a.IsEnabled).ToList();
                var (folders, _) = await _apps.GetWorkFoldersAsync(company);
                var (settings, _) = await _apps.GetSettingsAsync(company);
                var buildNames = ActivityApplicationRules.ParseProcessNames(settings.BuildProcessNames, 20) ?? new List<string>();

                return Ok(new
                {
                    success = true,
                    configVersion = ActivityApplicationRules.Version(enabled) + "-" +
                        ActivityApplicationRules.Version(new[]
                        {
                            new EffectiveApp("folders", string.Join("|", folders), buildNames, Array.Empty<string>(), "", "", true, 30, "", DateTime.MinValue, null)
                        })[..8],
                    // Company idle threshold (the agent's own Active/Idle label follows it).
                    idleThresholdMinutes = Math.Max(1, settings.IdleThresholdSeconds / 60),
                    idleThresholdSeconds = settings.IdleThresholdSeconds,
                    sampleSeconds = 2,
                    // Folder paths and executable names only; the agent counts file changes
                    // and tool starts there - it never reads or sends names or contents.
                    workFolders = folders,
                    buildProcessNames = buildNames,
                    applications = enabled.Select(a => new
                    {
                        appKey = a.AppKey,
                        name = a.Name,
                        processNames = a.ProcessNames,
                        hostProcessNames = a.HostProcessNames,
                        category = a.Category,
                        detectionMethod = a.DetectionMethod,
                        signalFreshnessSeconds = a.SignalFreshnessSeconds
                    })
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load device configuration.");

                return StatusCode(500, new
                {
                    success = false,
                    message = "Failed to load agent configuration."
                });
            }
        }

        // =========================================
        // SECURE DEVICE HEARTBEAT
        // EmployeeId is obtained from registered device.
        // Device token is sent in Authorization header.
        // =========================================
        [HttpPost("device-heartbeat")]
        public async Task<IActionResult> DeviceHeartbeat(
            [FromBody] DeviceHeartbeatDto dto)
        {
            try
            {
                if (dto == null)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "Invalid monitoring data."
                    });
                }

                if (dto.IdleMinutes < 0)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "IdleMinutes cannot be negative."
                    });
                }

                // Read device token from Authorization header.
                var authorizationHeader =
                    Request.Headers.Authorization.ToString();

                if (string.IsNullOrWhiteSpace(authorizationHeader) ||
                    !authorizationHeader.StartsWith(
                        "Bearer ",
                        StringComparison.OrdinalIgnoreCase))
                {
                    return Unauthorized(new
                    {
                        success = false,
                        message = "Device token is required."
                    });
                }

                var deviceToken = authorizationHeader.Substring(7).Trim();

                if (string.IsNullOrWhiteSpace(deviceToken))
                {
                    return Unauthorized(new
                    {
                        success = false,
                        message = "Invalid device token."
                    });
                }

                // Hash the supplied token.
                var deviceTokenHash = Convert.ToHexString(
                    SHA256.HashData(
                        Encoding.UTF8.GetBytes(deviceToken)));

                // Find registered active device.
                var device = await _context.EmployeeActivityDevices
                    .FirstOrDefaultAsync(x =>
                        x.DeviceTokenHash == deviceTokenHash &&
                        x.IsActive);

                if (device == null)
                {
                    return Unauthorized(new
                    {
                        success = false,
                        message = "Device is invalid or has been revoked."
                    });
                }

                // EmployeeId comes only from the device database record.
                var employeeId = device.EmployeeId;

                // Verify employee is still active.
                var employeeExists = await _context.Employees
                    .AsNoTracking()
                    .AnyAsync(e =>
                        e.Employee_Id == employeeId &&
                        e.Status != null &&
                        e.Status.Trim().ToLower() == "active");

                if (!employeeExists)
                {
                    return Unauthorized(new
                    {
                        success = false,
                        message = "Employee is inactive or not found."
                    });
                }

                var now = DateTime.UtcNow;

                // ATTENDANCE GATE (server-side, never trusts the agent):
                // activity is recorded only inside a valid attendance window.
                var gate = await _attendanceGate.EvaluateAsync(employeeId, now);

                // Get previous heartbeat before adding the new log.
                var previousLog = await _context.MonitoringLogs
                    .AsNoTracking()
                    .Where(x => x.EmployeeId == employeeId)
                    .OrderByDescending(x => x.CreatedAt)
                    .ThenByDescending(x => x.Id)
                    .FirstOrDefaultAsync();

                // Daily session based on UTC calendar day.
                var dayStart = now.Date;
                var dayEnd = dayStart.AddDays(1);

                var session = await _context.EmployeeActivitySessions
                    .Where(x =>
                        x.EmployeeId == employeeId &&
                        x.CheckInTime >= dayStart &&
                        x.CheckInTime < dayEnd)
                    .OrderByDescending(x => x.CheckInTime)
                    .FirstOrDefaultAsync();

                (DateTime StartUtc, DateTime EndUtc)? countedRange = null;
                string countedKind = "Active";

                if (session == null)
                {
                    // No activity session is ever created outside attendance.
                    if (gate.Enabled)
                    {
                        session = new EmployeeActivitySession
                        {
                            EmployeeId = employeeId,
                            CheckInTime = now,
                            LastHeartbeat = now,
                            CheckOutTime = null,
                            ActiveDurationSeconds = 0,
                            IdleDurationSeconds = 0,
                            IsActive = true,
                            CreatedDate = now,
                            UpdatedDate = now
                        };

                        _context.EmployeeActivitySessions.Add(session);
                    }
                }
                else
                {
                    var previousSessionHeartbeat = session.LastHeartbeat;

                    if (session.LastHeartbeat.HasValue)
                    {
                        countedRange = AttendanceGate.CountableRange(
                            session.LastHeartbeat,
                            now,
                            gate,
                            MaxHeartbeatIntervalSeconds);

                        // Only the part of the interval inside the attendance window counts
                        // (e.g. heartbeat after checkout counts up to checkout only),
                        // capped as before.
                        var secondsToAdd = AttendanceGate.CountableSeconds(
                            session.LastHeartbeat,
                            now,
                            gate,
                            MaxHeartbeatIntervalSeconds);

                        var previousStatus = previousLog?.ActiveWindow;

                        var wasIdle = string.Equals(
                            previousStatus?.Trim(),
                            "Idle",
                            StringComparison.OrdinalIgnoreCase);

                        countedKind = wasIdle ? "Idle" : "Active";

                        if (wasIdle)
                        {
                            session.IdleDurationSeconds =
                                (session.IdleDurationSeconds ?? 0)
                                + secondsToAdd;
                        }
                        else
                        {
                            session.ActiveDurationSeconds =
                                (session.ActiveDurationSeconds ?? 0)
                                + secondsToAdd;
                        }
                    }

                    session.LastHeartbeat = now;
                    session.UpdatedDate = now;

                    if (gate.Enabled)
                    {
                        session.CheckOutTime = null;
                        session.IsActive = true;
                    }
                    else if (session.IsActive == true)
                    {
                        // Monitoring stopped: close the session at the attendance end,
                        // or at the last heartbeat when there is no attendance window.
                        session.IsActive = false;
                        session.CheckOutTime =
                            gate.WindowCountable && gate.WindowEndUtc.HasValue && gate.WindowEndUtc.Value <= now
                                ? gate.WindowEndUtc.Value
                                : previousSessionHeartbeat ?? now;
                    }
                }

                var activeWindow =
                    string.IsNullOrWhiteSpace(dto.ActiveWindow)
                        ? "Unknown"
                        : dto.ActiveWindow.Trim();

                // Save monitoring log (activity) only inside attendance.
                if (gate.Enabled)
                {
                    _context.MonitoringLogs.Add(new MonitoringLog
                    {
                        EmployeeId = employeeId,
                        ActiveWindow = activeWindow,
                        IdleMinutes = dto.IdleMinutes,
                        LastActiveTime = dto.LastActiveTime,
                        CreatedAt = now
                    });
                }

                // Existing attendance update, now on the attendance the gate validated.
                var attendanceUpdated = false;

                if (gate.Enabled && gate.AttendanceId.HasValue)
                {
                    var attendance = await _context.Attendance
                        .FirstOrDefaultAsync(a => a.Id == gate.AttendanceId.Value);

                    if (attendance != null)
                    {
                        if (dto.IdleMinutes < IdleThresholdMinutes)
                        {
                            attendance.LastActivityTime = now;
                        }

                        attendanceUpdated = true;
                    }
                }

                // Update registered device heartbeat time.
                var previousDeviceHeartbeat = device.LastHeartbeat;
                device.LastHeartbeat = now;
                device.UpdatedAt = now;

                await _context.SaveChangesAsync();

                // Time-stamped copy of the counted segment, so reports can re-clip it
                // to the attendance as corrected later. Separate save: a failure here
                // (e.g. AddActivityIntervals.sql not run yet) never loses the heartbeat.
                ClassificationResult? classification = null;

                // Company allowlist + thresholds, loaded once for classification AND idle
                // periods so both use the same idle threshold. Unavailable -> defaults.
                List<EffectiveApp>? enabledApps = null;
                ActivityClassificationSetting? classificationSettings = null;

                if (gate.Enabled && session != null)
                {
                    try
                    {
                        var company = await _apps.ScopeForEmployeeAsync(employeeId);
                        enabledApps = (await _apps.GetEffectiveAsync(company)).Where(a => a.IsEnabled).ToList();
                        (classificationSettings, _) = await _apps.GetSettingsAsync(company);
                    }
                    catch (Exception settingsEx)
                    {
                        _logger.LogWarning(settingsEx, "Classification settings unavailable; using keyboard/mouse only.");
                        enabledApps = null;
                        classificationSettings = null;
                    }
                }

                if (session != null && countedRange.HasValue)
                {
                    try
                    {
                        // Central classification of this segment from the interval's evidence,
                        // with this company's allowlist and thresholds. Any failure falls back
                        // to the keyboard/mouse rule (never to a guess).
                        classification = enabledApps != null && classificationSettings != null
                            ? ActivityClassifier.Classify(dto.IdleSeconds ?? dto.IdleMinutes * 60, dto.Signals, enabledApps, classificationSettings)
                            : ActivityClassifier.Classify(dto.IdleSeconds ?? dto.IdleMinutes * 60, null, Array.Empty<EffectiveApp>(), ActivitySettingsRules.Defaults());

                        _context.EmployeeActivityIntervals.Add(new EmployeeActivityInterval
                        {
                            EmployeeId = employeeId,
                            ActivitySessionId = session.ActivitySessionId,
                            DeviceId = device.DeviceId,
                            AttendanceId = gate.AttendanceId,
                            Kind = countedKind,
                            Classification = classification.Classification,
                            Confidence = classification.Confidence,
                            Reasons = classification.Reasons,
                            StartUtc = countedRange.Value.StartUtc,
                            EndUtc = countedRange.Value.EndUtc,
                            DurationSeconds = (int)(countedRange.Value.EndUtc - countedRange.Value.StartUtc).TotalSeconds,
                            CreatedDate = now
                        });

                        await _context.SaveChangesAsync();
                    }
                    catch (Exception intervalEx)
                    {
                        // Includes the unique (EmployeeId, StartUtc) key rejecting a duplicate.
                        _context.ChangeTracker.Clear();
                        _logger.LogWarning(intervalEx,
                            "Activity interval not stored for device {DeviceId}.", device.DeviceId);
                    }
                }

                // Idle periods are recorded separately so a failure here can never
                // lose the heartbeat, daily totals or attendance update saved above.
                try
                {
                    if (gate.Enabled && session != null && gate.WindowStartUtc.HasValue)
                    {
                        await RecordIdlePeriodAsync(
                            employeeId,
                            device.DeviceId,
                            device.RegisteredDate,
                            session,
                            dto,
                            activeWindow,
                            previousDeviceHeartbeat,
                            now,
                            gate.WindowStartUtc.Value,
                            // Multi-signal agents: the server's company threshold decides,
                            // so idle periods always agree with the classification.
                            dto.Signals != null ? classificationSettings?.IdleThresholdSeconds ?? IdleThresholdMinutes * 60 : null);
                    }
                    else
                    {
                        await CloseOpenIdlePeriodsAsync(
                            employeeId,
                            gate.WindowCountable ? gate.WindowEndUtc : null,
                            now);
                    }
                }
                catch (Exception idleEx)
                {
                    _context.ChangeTracker.Clear();
                    _logger.LogError(idleEx,
                        "Failed to record idle period for device {DeviceId}.", device.DeviceId);
                }

                return Ok(new
                {
                    success = true,
                    message = gate.Enabled
                        ? "Device heartbeat recorded successfully."
                        : "Device heartbeat received. Activity is not recorded: " + GateMessage(gate.Reason),
                    employeeId = employeeId,
                    deviceId = device.DeviceId,
                    deviceName = device.DeviceName,
                    idleMinutes = dto.IdleMinutes,
                    activeWindow = activeWindow,
                    attendanceUpdated,
                    lastHeartbeat = now,
                    monitoring = MonitoringState(gate),
                    activity = classification == null ? null : new
                    {
                        classification = classification.Classification,
                        confidence = classification.Confidence
                    },
                    dailyActiveSeconds =
                        session?.ActiveDurationSeconds ?? 0,
                    dailyIdleSeconds =
                        session?.IdleDurationSeconds ?? 0,
                    dailyActiveMinutes =
                        (session?.ActiveDurationSeconds ?? 0) / 60,
                    dailyIdleMinutes =
                        (session?.IdleDurationSeconds ?? 0) / 60
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to record device heartbeat.");

                return StatusCode(500, new
                {
                    success = false,
                    message = "Failed to record device heartbeat."
                });
            }
        }

        // =========================================
        // DEVICE: ATTENDANCE STATE
        // GET api/Monitoring/device/attendance-state  (Authorization: Bearer <device token>)
        // The agent asks this while monitoring is off (before check-in, after checkout,
        // after a restart) and starts collecting activity only when enabled = true.
        // No activity is recorded here; it only marks the device as online and closes
        // anything left open when attendance has ended.
        // =========================================
        [HttpGet("device/attendance-state")]
        public async Task<IActionResult> GetDeviceAttendanceState()
        {
            try
            {
                var (device, error) = await AuthenticateDeviceAsync();

                if (error != null)
                {
                    return error;
                }

                var now = DateTime.UtcNow;
                var gate = await _attendanceGate.EvaluateAsync(device!.EmployeeId, now);

                device.LastHeartbeat = now;
                device.UpdatedAt = now;
                await _context.SaveChangesAsync();

                if (!gate.Enabled)
                {
                    try
                    {
                        await CloseOpenIdlePeriodsAsync(
                            device.EmployeeId,
                            gate.WindowCountable ? gate.WindowEndUtc : null,
                            now);
                    }
                    catch (Exception idleEx)
                    {
                        _context.ChangeTracker.Clear();
                        _logger.LogError(idleEx, "Failed to close idle periods for device {DeviceId}.", device.DeviceId);
                    }
                }

                return Ok(new
                {
                    success = true,
                    deviceId = device.DeviceId,
                    serverTime = now,
                    monitoring = MonitoringState(gate)
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to read device attendance state.");

                return StatusCode(500, new
                {
                    success = false,
                    message = "Failed to read attendance state."
                });
            }
        }

        // Same device-token checks as the heartbeat: active device, active employee.
        private async Task<(EmployeeActivityDevice? device, IActionResult? error)> AuthenticateDeviceAsync()
        {
            var header = Request.Headers.Authorization.ToString();

            if (string.IsNullOrWhiteSpace(header) ||
                !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(header.Substring(7).Trim()))
            {
                return (null, Unauthorized(new { success = false, message = "Device token is required." }));
            }

            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(header.Substring(7).Trim())));

            var device = await _context.EmployeeActivityDevices
                .FirstOrDefaultAsync(x => x.DeviceTokenHash == hash && x.IsActive);

            if (device == null)
            {
                return (null, Unauthorized(new { success = false, message = "Device is invalid or has been revoked." }));
            }

            var employeeActive = await _context.Employees
                .AsNoTracking()
                .AnyAsync(e =>
                    e.Employee_Id == device.EmployeeId &&
                    e.Status != null &&
                    e.Status.Trim().ToLower() == "active");

            if (!employeeActive)
            {
                return (null, Unauthorized(new { success = false, message = "Employee is inactive or not found." }));
            }

            return (device, null);
        }

        internal static object MonitoringState(GateResult gate) => new
        {
            enabled = gate.Enabled,
            reason = gate.Reason,
            message = GateMessage(gate.Reason),
            attendanceId = gate.AttendanceId,
            attendanceStart = gate.WindowCountable ? gate.WindowStartUtc : null,
            allowedUntil = gate.WindowCountable ? gate.WindowEndUtc : null
        };

        internal static string GateMessage(string reason) => reason switch
        {
            GateReasons.Monitoring => "Checked in. Activity monitoring is on.",
            GateReasons.NotCheckedIn => "Not checked in.",
            GateReasons.CheckedOut => "Checked out.",
            GateReasons.BeyondAllowedEnd => "Shift time is over (no checkout recorded).",
            GateReasons.OnApprovedLeave => "On approved leave.",
            GateReasons.InvalidAttendance => "Attendance record is invalid.",
            _ => "Attendance could not be verified."
        };

        // =========================================
        // IDLE PERIODS (EmployeeIdleSessions)
        // Rules:
        //   * Idle when the agent reports "Idle" or idle seconds >= threshold.
        //   * Times come from the server clock: start = now - reported idle seconds,
        //     so agent clock drift and retried heartbeats cannot shift or duplicate periods.
        //   * At most one open period (IdleEnd = null) per employee.
        //   * A gap longer than OfflineGapSeconds since the previous heartbeat means
        //     sleep, shutdown or no network: the open period ends at that last heartbeat.
        //   * Periods never cross the UTC day of the daily activity session, never
        //     overlap the previous period, and durations are never negative.
        // =========================================
        private const int OfflineGapSeconds = 300;

        private async Task RecordIdlePeriodAsync(
            string employeeId,
            long deviceId,
            DateTime deviceRegisteredAt,
            EmployeeActivitySession session,
            DeviceHeartbeatDto dto,
            string activeWindow,
            DateTime? previousHeartbeat,
            DateTime now,
            DateTime attendanceStart,
            int? serverIdleThresholdSeconds = null)
        {
            // MySQL DATETIME keeps whole seconds; work in whole seconds so the stored
            // duration always equals IdleEnd - IdleStart.
            now = TrimToSeconds(now);
            attendanceStart = TrimToSeconds(attendanceStart);

            // MySQL rounds the stored check-in to the nearest second, so a heartbeat that
            // arrives in the same instant can be up to 1 s "before" the recorded check-in.
            // The attendance gate already evaluates such a heartbeat at the check-in instant
            // (AttendanceGateService: evaluateAt); use the same instant here. Otherwise the
            // idle start is clipped to the check-in and then pulled back to the earlier
            // "now" by Open(), placing it before the attendance (AT4b).
            if (now < attendanceStart)
            {
                now = attendanceStart;
            }

            int reportedIdleSeconds = Math.Clamp(
                dto.IdleSeconds ?? dto.IdleMinutes * 60,
                0,
                7 * 24 * 3600);

            // Older agents: their own Idle label or the 5-minute rule (unchanged).
            // Multi-signal agents: only the server's company threshold.
            bool isIdleNow = serverIdleThresholdSeconds.HasValue
                ? reportedIdleSeconds >= serverIdleThresholdSeconds.Value
                : string.Equals(activeWindow, "Idle", StringComparison.OrdinalIgnoreCase) ||
                  reportedIdleSeconds >= IdleThresholdMinutes * 60;

            var dayStart = now.Date;
            bool resumedAfterGap = previousHeartbeat.HasValue &&
                (now - previousHeartbeat.Value).TotalSeconds > OfflineGapSeconds;

            var open = await _context.EmployeeIdleSessions
                .Where(x => x.EmployeeId == employeeId && x.IdleEnd == null)
                .OrderByDescending(x => x.IdleStart)
                .ToListAsync();

            // Defensive: if duplicates ever exist, keep the newest open one and close the rest.
            var current = open.FirstOrDefault();

            foreach (var stale in open.Skip(1))
            {
                Close(stale, stale.IdleStart.AddSeconds(Math.Max(0, stale.IdleDurationSeconds ?? 0)), now);
            }

            if (current != null)
            {
                // Last moment this period was confirmed by a heartbeat
                // (IdleDurationSeconds is refreshed on every idle heartbeat).
                var lastObserved = current.IdleStart.AddSeconds(
                    Math.Max(0, current.IdleDurationSeconds ?? 0));

                // A replacement laptop reuses the revoked device row (same DeviceId), so
                // also treat a period last seen before the current registration as the old device's.
                bool fromOtherDevice =
                    (current.DeviceId.HasValue && current.DeviceId.Value != deviceId) ||
                    lastObserved < deviceRegisteredAt;

                if (current.IdleStart < attendanceStart)
                {
                    // Belongs to an earlier attendance (agent offline across checkout and
                    // a new check-in): it cannot run past this attendance's start.
                    Close(current, lastObserved < attendanceStart ? lastObserved : attendanceStart, now);
                    current = null;
                    resumedAfterGap = true;
                }
                else if (fromOtherDevice ||
                    resumedAfterGap ||
                    (now - lastObserved).TotalSeconds > OfflineGapSeconds)
                {
                    // Agent was asleep/off/offline, or the device was replaced:
                    // idle time is only known up to the last heartbeat that saw it.
                    Close(current, lastObserved, now);
                    current = null;
                    resumedAfterGap = true;
                }
                else if (current.IdleStart < dayStart)
                {
                    // Split at midnight UTC so each period belongs to one daily session.
                    Close(current, dayStart, now);
                    current = null;

                    if (isIdleNow)
                    {
                        current = Open(employeeId, deviceId, session, dayStart, now);
                    }
                }
                else if (!isIdleNow)
                {
                    // Input resumed: idle ended at the last keyboard/mouse input.
                    Close(current, now.AddSeconds(-reportedIdleSeconds), now);
                    current = null;
                }
                else
                {
                    current.IdleDurationSeconds = Seconds(current.IdleStart, now);
                }
            }

            if (current == null && isIdleNow)
            {
                var start = now.AddSeconds(-reportedIdleSeconds);

                if (start < dayStart)
                {
                    start = dayStart;
                }

                // First heartbeat after sleep/shutdown/offline: only time the agent observed
                // counts (same cap as the daily totals), so sleep is never counted as idle.
                var earliestObserved = now.AddSeconds(-MaxHeartbeatIntervalSeconds);

                if ((resumedAfterGap || !previousHeartbeat.HasValue) && start < earliestObserved)
                {
                    start = earliestObserved;
                }

                var lastEnd = await _context.EmployeeIdleSessions
                    .AsNoTracking()
                    .Where(x => x.EmployeeId == employeeId && x.IdleEnd != null)
                    .OrderByDescending(x => x.IdleEnd)
                    .Select(x => x.IdleEnd)
                    .FirstOrDefaultAsync();

                if (lastEnd.HasValue && start < lastEnd.Value)
                {
                    start = lastEnd.Value;
                }

                // Never before check-in: idle before attendance is not recorded.
                if (start < attendanceStart)
                {
                    start = attendanceStart;
                }

                Open(employeeId, deviceId, session, start, now);
            }

            await _context.SaveChangesAsync();
        }

        // Monitoring is off (checked out, beyond allowed end, leave, not checked in):
        // close any open idle period at the last moment it was both observed and
        // inside the attendance window.
        private async Task CloseOpenIdlePeriodsAsync(string employeeId, DateTime? windowEnd, DateTime now)
        {
            now = TrimToSeconds(now);

            var open = await _context.EmployeeIdleSessions
                .Where(x => x.EmployeeId == employeeId && x.IdleEnd == null)
                .ToListAsync();

            if (open.Count == 0)
            {
                return;
            }

            foreach (var period in open)
            {
                var lastObserved = period.IdleStart.AddSeconds(Math.Max(0, period.IdleDurationSeconds ?? 0));
                var end = windowEnd.HasValue && windowEnd.Value < lastObserved ? windowEnd.Value : lastObserved;

                Close(period, end, now);
            }

            await _context.SaveChangesAsync();
        }

        private EmployeeIdleSession Open(
            string employeeId,
            long deviceId,
            EmployeeActivitySession session,
            DateTime start,
            DateTime now)
        {
            start = TrimToSeconds(start);

            if (start > now)
            {
                start = now;
            }

            var period = new EmployeeIdleSession
            {
                EmployeeId = employeeId,
                ActivitySessionId = session.ActivitySessionId,
                DeviceId = deviceId,
                IdleStart = start,
                IdleEnd = null,
                IdleDurationSeconds = Seconds(start, now),
                CreatedDate = now
            };

            _context.EmployeeIdleSessions.Add(period);

            return period;
        }

        private static DateTime TrimToSeconds(DateTime value) =>
            new(value.Ticks - value.Ticks % TimeSpan.TicksPerSecond, value.Kind);

        private static void Close(EmployeeIdleSession period, DateTime end, DateTime now)
        {
            end = TrimToSeconds(end);
            if (end > now) end = now;
            if (end < period.IdleStart) end = period.IdleStart;

            period.IdleEnd = end;
            period.IdleDurationSeconds = Seconds(period.IdleStart, end);
        }

        private static int Seconds(DateTime start, DateTime end) =>
            (int)Math.Max(0, Math.Min(int.MaxValue, (end - start).TotalSeconds));
    }

    // =========================================
    // DEVICE HEARTBEAT REQUEST DTO
    // EmployeeId is intentionally excluded.
    // =========================================
    public class DeviceHeartbeatDto
    {
        public string? ActiveWindow { get; set; }

        public int IdleMinutes { get; set; }

        // Seconds since last keyboard/mouse input (agent 1.0+). Optional for older agents.
        public int? IdleSeconds { get; set; }

        public DateTime LastActiveTime { get; set; }

        // Multi-signal agent: metadata-only evidence for the interval just ended.
        // Absent for older agents (keyboard/mouse only).
        public DeviceSignalsDto? Signals { get; set; }
    }
}
