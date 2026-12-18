
using System.Security.Claims;
using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/admin/devices")]
    [Authorize]
    public class AdminDeviceController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ILogger<AdminDeviceController> _logger;

        // Set by ResolveEmployeeScopeAsync for the current request. Describes the
        // caller's own scope only; it never contains another organization.
        private DeviceScope? _resolvedScope;

        private sealed record DeviceScope(
            bool AllOrganizations,
            int? OrganizationId,
            string? OrganizationName);

        // Access is controlled by the "Device Management" module in the existing
        // Permissions system (adminpermissions / rolepermissions / userpermission),
        // checked through IPermissionService. No role names are hardcoded here.
        private readonly IPermissionService _permissionService;
        private readonly EmployeeManagementSystem.Services.IAttendanceGateService _attendanceGate;

        public AdminDeviceController(
            AppDbContext context,
            ILogger<AdminDeviceController> logger,
            IPermissionService permissionService,
            EmployeeManagementSystem.Services.IAttendanceGateService attendanceGate)
        {
            _context = context;
            _logger = logger;
            _permissionService = permissionService;
            _attendanceGate = attendanceGate;
        }

        // =========================================
        // 1. GET ALL REGISTERED EMPLOYEE DEVICES
        // =========================================
        [HttpGet]
        public async Task<IActionResult> GetAllDevices()
        {
            try
            {
                var (scopedEmployees, denied) = await ResolveEmployeeScopeAsync();

                if (denied != null)
                {
                    return denied;
                }

                var rows = await (
                    from device in _context.EmployeeActivityDevices.AsNoTracking()
                    join employee in scopedEmployees!
                        on device.EmployeeId equals employee.Employee_Id
                    orderby device.RegisteredDate descending
                    select new DeviceRow(
                        device.DeviceId,
                        device.EmployeeId,
                        employee.Name,
                        device.DeviceName,
                        device.RegisteredDate,
                        device.LastHeartbeat,
                        device.IsActive,
                        device.RevokedDate,
                        employee.OrganizationId,
                        employee.AdminId)
                ).ToListAsync();

                var devices = await ToDeviceResponsesAsync(rows);

                return Ok(new
                {
                    success = true,
                    totalDevices = devices.Count,
                    activeDevices = devices.Count(x => x.IsActive),
                    revokedDevices = devices.Count(x => !x.IsActive),
                    devices,
                    // Additional: lets the UI show the caller's own organization even
                    // when it has no devices. Derived from the JWT, not from client input.
                    scope = new
                    {
                        allOrganizations = _resolvedScope?.AllOrganizations ?? false,
                        organizationId = _resolvedScope?.OrganizationId,
                        organizationName = _resolvedScope?.OrganizationName
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve registered activity devices.");

                return StatusCode(500, new
                {
                    success = false,
                    message = "Failed to retrieve registered devices. Please try again later."
                });
            }
        }

        // =========================================
        // IDLE TIME REPORT
        // GET api/admin/devices/idle-report?fromDate=yyyy-MM-dd&toDate=yyyy-MM-dd&search=&page=1&pageSize=20
        // Same permission and organization scope as the device list.
        // =========================================
        [HttpGet("idle-report")]
        public async Task<IActionResult> GetIdleReport(
            [FromQuery] string? fromDate,
            [FromQuery] string? toDate,
            [FromQuery] string? search,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20)
        {
            try
            {
                var (scopedEmployees, denied) = await ResolveEmployeeScopeAsync();

                if (denied != null)
                {
                    return denied;
                }

                if (!EmployeeManagementSystem.Services.IdleReportCalculator.TryParseRange(
                        fromDate, toDate, out var from, out var toExclusive, out var rangeError))
                {
                    return BadRequest(new { success = false, message = rangeError });
                }

                page = Math.Max(1, page);
                pageSize = Math.Clamp(pageSize, 1, 100);

                var rows = await EmployeeManagementSystem.Services.IdleReportCalculator.BuildAsync(
                    _context, scopedEmployees!, from, toExclusive, search, _attendanceGate);

                var pageRows = rows
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .ToList();

                var employeeIds = pageRows.Select(r => r.EmployeeId).Distinct().ToList();

                var devices = await _context.EmployeeActivityDevices
                    .AsNoTracking()
                    .Where(d => employeeIds.Contains(d.EmployeeId))
                    .Select(d => new
                    {
                        d.EmployeeId,
                        d.DeviceId,
                        d.DeviceName,
                        d.IsActive,
                        d.LastHeartbeat
                    })
                    .ToListAsync();

                var deviceByEmployee = devices
                    .GroupBy(d => d.EmployeeId)
                    .ToDictionary(g => g.Key, g => g.OrderByDescending(d => d.IsActive).First());

                long totalActive = rows.Sum(r => r.ActiveSeconds);
                long totalIdle = rows.Sum(r => r.IdleSeconds);
                long totalTracked = totalActive + totalIdle;

                return Ok(new
                {
                    success = true,
                    fromDate = from.ToString("yyyy-MM-dd"),
                    toDate = toExclusive.AddDays(-1).ToString("yyyy-MM-dd"),
                    page,
                    pageSize,
                    totalCount = rows.Count,
                    summary = new
                    {
                        employees = rows.Select(r => r.EmployeeId).Distinct().Count(),
                        activeSeconds = totalActive,
                        idleSeconds = totalIdle,
                        idlePercentage = totalTracked == 0 ? 0 : Math.Round(totalIdle * 100.0 / totalTracked, 1)
                    },
                    items = pageRows.Select(r =>
                    {
                        deviceByEmployee.TryGetValue(r.EmployeeId, out var device);

                        return new
                        {
                            employeeId = r.EmployeeId,
                            employeeName = r.EmployeeName,
                            date = r.Date.ToString("yyyy-MM-dd"),
                            activeSeconds = r.ActiveSeconds,
                            idleSeconds = r.IdleSeconds,
                            trackedSeconds = r.TrackedSeconds,
                            attendanceSeconds = r.AttendanceSeconds,
                            idlePercentage = r.IdlePercentage,
                            idlePeriods = r.IdlePeriods,
                            lastHeartbeat = r.LastHeartbeat,
                            deviceId = device?.DeviceId,
                            deviceName = device?.DeviceName,
                            deviceStatus = device == null ? "No device" : device.IsActive ? "Active" : "Revoked",
                            deviceLastHeartbeat = device?.LastHeartbeat
                        };
                    })
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to build idle report.");

                return StatusCode(500, new
                {
                    success = false,
                    message = "Failed to load the idle time report. Please try again later."
                });
            }
        }

        // =========================================
        // ACTIVITY REPORT (multi-signal)
        // GET api/admin/devices/activity-report?fromDate&toDate&period=day|week|month
        //     &department=&category=Active|WorkActivity|Meeting|Idle|Offline&search=&page&pageSize
        // Same permission and organization scope as the device list. All figures are
        // clipped to the current attendance; categories never overlap.
        // =========================================
        [HttpGet("activity-report")]
        public async Task<IActionResult> GetActivityReport(
            [FromQuery] string? fromDate,
            [FromQuery] string? toDate,
            [FromQuery] string? period,
            [FromQuery] string? department,
            [FromQuery] string? category,
            [FromQuery] string? search,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20)
        {
            try
            {
                var (scopedEmployees, denied) = await ResolveEmployeeScopeAsync();

                if (denied != null)
                {
                    return denied;
                }

                if (!EmployeeManagementSystem.Services.IdleReportCalculator.TryParseRange(
                        fromDate, toDate, 366, out var from, out var toExclusive, out var rangeError))
                {
                    return BadRequest(new { success = false, message = rangeError });
                }

                var mode = (period ?? "day").Trim().ToLowerInvariant();

                if (mode is not ("day" or "week" or "month"))
                {
                    return BadRequest(new { success = false, message = "period must be day, week or month." });
                }

                var cat = string.IsNullOrWhiteSpace(category) ? null : category.Trim();

                if (cat != null && !EmployeeManagementSystem.Services.ActivityClasses.All.Contains(cat))
                {
                    return BadRequest(new { success = false, message = "category must be one of: " + string.Join(", ", EmployeeManagementSystem.Services.ActivityClasses.All) + "." });
                }

                var employees = scopedEmployees!;

                if (!string.IsNullOrWhiteSpace(department))
                {
                    var dept = department.Trim();
                    employees = employees.Where(e => e.Department == dept);
                }

                page = Math.Max(1, page);
                pageSize = Math.Clamp(pageSize, 1, 100);

                var days = await EmployeeManagementSystem.Services.IdleReportCalculator.BuildAsync(
                    _context, employees, from, toExclusive, search, _attendanceGate, includeAttendanceOnlyDays: true);

                DateTime PeriodStart(DateTime d) => mode switch
                {
                    "week" => d.AddDays(-(((int)d.DayOfWeek + 6) % 7)),
                    "month" => new DateTime(d.Year, d.Month, 1),
                    _ => d
                };

                DateTime PeriodEnd(DateTime start) => mode switch
                {
                    "week" => start.AddDays(6),
                    "month" => start.AddMonths(1).AddDays(-1),
                    _ => start
                };

                var grouped = days
                    .GroupBy(r => (r.EmployeeId, Start: PeriodStart(r.Date)))
                    .Select(g => new
                    {
                        g.Key.EmployeeId,
                        EmployeeName = g.First().EmployeeName,
                        Department = g.First().Department,
                        PeriodStart = g.Key.Start,
                        PeriodEnd = PeriodEnd(g.Key.Start),
                        Days = g.Count(),
                        Active = g.Sum(r => r.ActiveSeconds),
                        Work = g.Sum(r => r.WorkSeconds),
                        Meeting = g.Sum(r => r.MeetingSeconds),
                        Idle = g.Sum(r => r.IdleSeconds),
                        Offline = g.Sum(r => r.OfflineSeconds),
                        Tracked = g.Sum(r => r.TrackedSeconds),
                        Attendance = g.Sum(r => r.AttendanceSeconds),
                        CheckIn = g.Min(r => r.CheckIn),
                        CheckOut = g.All(r => r.CheckedOut) ? g.Max(r => r.CheckOut) : null
                    })
                    .ToList();

                long Value(dynamic row, string c) => c switch
                {
                    "Active" => row.Active,
                    "WorkActivity" => row.Work,
                    "Meeting" => row.Meeting,
                    "Idle" => row.Idle,
                    _ => row.Offline
                };

                if (cat != null)
                {
                    grouped = grouped.Where(r => Value(r, cat) > 0).OrderByDescending(r => Value(r, cat)).ToList();
                }
                else
                {
                    grouped = grouped.OrderByDescending(r => r.PeriodStart).ThenBy(r => r.EmployeeName).ToList();
                }

                var pageRows = grouped.Skip((page - 1) * pageSize).Take(pageSize).ToList();
                var ids = pageRows.Select(r => r.EmployeeId).Distinct().ToList();

                var devices = (await _context.EmployeeActivityDevices
                        .AsNoTracking()
                        .Where(d => ids.Contains(d.EmployeeId))
                        .Select(d => new { d.EmployeeId, d.DeviceName, d.IsActive, d.LastHeartbeat })
                        .ToListAsync())
                    .GroupBy(d => d.EmployeeId)
                    .ToDictionary(g => g.Key, g => g.OrderByDescending(d => d.IsActive).First());

                long active = grouped.Sum(r => r.Active), work = grouped.Sum(r => r.Work), meeting = grouped.Sum(r => r.Meeting);
                long idle = grouped.Sum(r => r.Idle), offline = grouped.Sum(r => r.Offline);

                return Ok(new
                {
                    success = true,
                    fromDate = from.ToString("yyyy-MM-dd"),
                    toDate = toExclusive.AddDays(-1).ToString("yyyy-MM-dd"),
                    period = mode,
                    category = cat,
                    department = string.IsNullOrWhiteSpace(department) ? null : department.Trim(),
                    page,
                    pageSize,
                    totalCount = grouped.Count,
                    summary = new
                    {
                        employees = grouped.Select(r => r.EmployeeId).Distinct().Count(),
                        activeSeconds = active,
                        workSeconds = work,
                        meetingSeconds = meeting,
                        idleSeconds = idle,
                        offlineSeconds = offline,
                        trackedSeconds = active + work + meeting + idle,
                        attendanceSeconds = grouped.Sum(r => r.Attendance)
                    },
                    items = pageRows.Select(r =>
                    {
                        devices.TryGetValue(r.EmployeeId, out var d);

                        return new
                        {
                            employeeId = r.EmployeeId,
                            employeeName = r.EmployeeName,
                            department = r.Department,
                            periodStart = r.PeriodStart.ToString("yyyy-MM-dd"),
                            periodEnd = r.PeriodEnd.ToString("yyyy-MM-dd"),
                            days = r.Days,
                            activeSeconds = r.Active,
                            workSeconds = r.Work,
                            meetingSeconds = r.Meeting,
                            idleSeconds = r.Idle,
                            offlineSeconds = r.Offline,
                            trackedSeconds = r.Tracked,
                            attendanceSeconds = r.Attendance,
                            checkIn = r.CheckIn,
                            checkOut = r.CheckOut,
                            deviceName = d?.DeviceName,
                            deviceStatus = d == null ? "No device" : d.IsActive ? "Active" : "Revoked",
                            lastHeartbeat = d?.LastHeartbeat
                        };
                    })
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to build activity report.");

                return StatusCode(500, new
                {
                    success = false,
                    message = "Failed to load the activity report. Please try again later."
                });
            }
        }

        // Departments of the caller's own company (for the report filter).
        [HttpGet("activity-report/departments")]
        public async Task<IActionResult> GetActivityReportDepartments()
        {
            var (scopedEmployees, denied) = await ResolveEmployeeScopeAsync();

            if (denied != null)
            {
                return denied;
            }

            var departments = await scopedEmployees!
                .Where(e => e.Department != null && e.Department != "")
                .Select(e => e.Department!)
                .Distinct()
                .OrderBy(d => d)
                .ToListAsync();

            return Ok(new { success = true, departments });
        }

        // =========================================
        // 2. GET DEVICE DETAILS
        // =========================================
        [HttpGet("{deviceId:long}")]
        public async Task<IActionResult> GetDeviceById(long deviceId)
        {
            try
            {
                var (scopedEmployees, denied) = await ResolveEmployeeScopeAsync();

                if (denied != null)
                {
                    return denied;
                }

                var row = await (
                    from d in _context.EmployeeActivityDevices.AsNoTracking()
                    join e in scopedEmployees!
                        on d.EmployeeId equals e.Employee_Id
                    where d.DeviceId == deviceId
                    select new DeviceRow(
                        d.DeviceId,
                        d.EmployeeId,
                        e.Name,
                        d.DeviceName,
                        d.RegisteredDate,
                        d.LastHeartbeat,
                        d.IsActive,
                        d.RevokedDate,
                        e.OrganizationId,
                        e.AdminId)
                ).FirstOrDefaultAsync();

                // Devices of other companies are reported as not found,
                // so their existence is not disclosed.
                if (row == null)
                {
                    return NotFound(new
                    {
                        success = false,
                        message = "Device not found."
                    });
                }

                var device = (await ToDeviceResponsesAsync(new List<DeviceRow> { row }))[0];

                return Ok(new
                {
                    success = true,
                    device
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve activity device {DeviceId}.", deviceId);

                return StatusCode(500, new
                {
                    success = false,
                    message = "Failed to retrieve device details. Please try again later."
                });
            }
        }

        // =========================================
        // 3. REVOKE DEVICE
        // Admin can revoke an employee's old laptop.
        // Employee can then register a new laptop.
        // =========================================
        [HttpPut("{deviceId:long}/revoke")]
        public async Task<IActionResult> RevokeDevice(long deviceId)
        {
            try
            {
                var (scopedEmployees, denied) = await ResolveEmployeeScopeAsync();

                if (denied != null)
                {
                    return denied;
                }

                // Load the device as a tracked entity on its own. Composing the
                // AsNoTracking() scope query into this query would make EF Core
                // return an untracked entity, and SaveChanges would persist nothing.
                var device = await _context.EmployeeActivityDevices
                    .FirstOrDefaultAsync(x => x.DeviceId == deviceId);

                // Devices outside the caller's company are reported as not found.
                if (device != null &&
                    !await scopedEmployees!.AnyAsync(e => e.Employee_Id == device.EmployeeId))
                {
                    device = null;
                }

                if (device == null)
                {
                    return NotFound(new
                    {
                        success = false,
                        message = "Device not found."
                    });
                }

                if (!device.IsActive)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "This device has already been revoked."
                    });
                }

                var now = DateTime.UtcNow;

                device.IsActive = false;
                device.RevokedDate = now;
                device.UpdatedAt = now;

                // Invalidate any unused enrollment tokens for this employee.
                var pendingEnrollments =
                    await _context.EmployeeActivityEnrollments
                        .Where(x =>
                            x.EmployeeId == device.EmployeeId &&
                            !x.IsUsed)
                        .ToListAsync();

                foreach (var enrollment in pendingEnrollments)
                {
                    enrollment.IsUsed = true;
                }

                await _context.SaveChangesAsync();

                _logger.LogInformation(
                    "Activity device {DeviceId} of employee {EmployeeId} revoked by {User}.",
                    device.DeviceId,
                    device.EmployeeId,
                    User.FindFirst(ClaimTypes.Email)?.Value ?? "unknown user");

                return Ok(new
                {
                    success = true,
                    message = "Device revoked successfully. Employee can now register a new device.",
                    deviceId = device.DeviceId,
                    employeeId = device.EmployeeId,
                    deviceName = device.DeviceName,
                    revokedDate = device.RevokedDate
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to revoke activity device {DeviceId}.", deviceId);

                return StatusCode(500, new
                {
                    success = false,
                    message = "Failed to revoke device. Please try again later."
                });
            }
        }

        // =========================================
        // PERMISSION CHECK
        // =========================================

        private string? GetUserRole()
        {
            return User.FindFirst(ClaimTypes.Role)?.Value
                ?? User.FindFirst("role")?.Value
                ?? User.FindFirst("Role")?.Value;
        }

        // SuperAdmin tokens are issued only by SuperAdminService and always carry
        // a SuperAdminId claim. Requiring it prevents a company-defined role that
        // happens to be named "SuperAdmin" from gaining cross-company access.
        private bool IsPlatformSuperAdmin(string? role)
        {
            return string.Equals(
                       role?.Trim(),
                       "SuperAdmin",
                       StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(
                       User.FindFirst("SuperAdminId")?.Value);
        }

        // =========================================
        // COMPANY SCOPE
        // Same resolution as EmployeeService / AttendanceService:
        //   1. AdminId claim (Admin login, and HR login when the employee has an AdminId)
        //   2. otherwise EmployeeId claim -> Employees.AdminId
        //   3. if that Admin belongs to an Organization, include every Admin of
        //      that Organization; otherwise only employees of that AdminId.
        // =========================================

        private async Task<(IQueryable<Employee>? Employees, IActionResult? Denied)>
            ResolveEmployeeScopeAsync()
        {
            // Same permission for list, details and revoke.
            if (!await _permissionService.HasModulePermission(
                    User,
                    ModuleNames.DeviceManagement,
                    nameof(PermissionAction.Access)))
            {
                return (null, Forbidden(
                    "You do not have permission to manage employee devices."));
            }

            var role = GetUserRole();

            var employees = _context.Employees.AsNoTracking();

            // Platform-level SuperAdmin keeps access to all companies.
            if (IsPlatformSuperAdmin(role))
            {
                _resolvedScope = new DeviceScope(true, null, null);
                return (employees, null);
            }

            int? adminId = null;

            var adminIdClaim = User.FindFirst("AdminId")?.Value;

            if (!string.IsNullOrWhiteSpace(adminIdClaim) &&
                int.TryParse(adminIdClaim, out int tokenAdminId))
            {
                adminId = tokenAdminId;
            }
            else
            {
                var employeeId = User.FindFirst("EmployeeId")?.Value;

                if (!string.IsNullOrWhiteSpace(employeeId))
                {
                    adminId = await _context.Employees
                        .AsNoTracking()
                        .Where(e => e.Employee_Id == employeeId)
                        .Select(e => e.AdminId)
                        .FirstOrDefaultAsync();
                }
            }

            if (!adminId.HasValue || adminId.Value <= 0)
            {
                return (null, Forbidden(
                    "Your account is not assigned to a company."));
            }

            int scopedAdminId = adminId.Value;

            var scopedAdmin = await _context.Admins
                .AsNoTracking()
                .Where(a => a.Id == scopedAdminId)
                .Select(a => new { a.OrganizationId, a.OrganizationName })
                .FirstOrDefaultAsync();

            int? organizationId = scopedAdmin?.OrganizationId;

            if (organizationId.HasValue && organizationId.Value > 0)
            {
                int orgId = organizationId.Value;

                var orgAdminIds = await _context.Admins
                    .AsNoTracking()
                    .Where(a => a.OrganizationId == orgId)
                    .Select(a => a.Id)
                    .ToListAsync();

                var orgName = await _context.Organizations
                    .AsNoTracking()
                    .Where(o => o.Id == orgId)
                    .Select(o => o.OrganizationName)
                    .FirstOrDefaultAsync();

                _resolvedScope = new DeviceScope(
                    false,
                    orgId,
                    string.IsNullOrWhiteSpace(orgName) ? scopedAdmin!.OrganizationName : orgName);

                return (employees.Where(e =>
                    e.OrganizationId == orgId ||
                    (e.AdminId.HasValue && orgAdminIds.Contains(e.AdminId.Value))), null);
            }

            _resolvedScope = new DeviceScope(false, null, scopedAdmin?.OrganizationName);

            return (employees.Where(e => e.AdminId == scopedAdminId), null);
        }

        private ObjectResult Forbidden(string message)
        {
            return StatusCode(403, new
            {
                success = false,
                message
            });
        }

        // =========================================
        // RESPONSE SHAPE
        // Serialized in camelCase (ASP.NET Core default), so the existing property
        // names are unchanged: deviceId, employeeId, employeeName, deviceName,
        // registeredDate, lastHeartbeat, isActive, status, revokedDate.
        // organizationId / organizationName are additional. Token hashes are never selected.
        // =========================================

        private sealed record DeviceRow(
            long DeviceId,
            string EmployeeId,
            string EmployeeName,
            string DeviceName,
            DateTime RegisteredDate,
            DateTime? LastHeartbeat,
            bool IsActive,
            DateTime? RevokedDate,
            int? EmployeeOrganizationId,
            int? EmployeeAdminId);

        private sealed class AdminDeviceResponse
        {
            public long DeviceId { get; init; }
            public string EmployeeId { get; init; } = string.Empty;
            public string EmployeeName { get; init; } = string.Empty;
            public string DeviceName { get; init; } = string.Empty;
            public DateTime RegisteredDate { get; init; }
            public DateTime? LastHeartbeat { get; init; }
            public bool IsActive { get; init; }
            public string Status { get; init; } = string.Empty;
            public DateTime? RevokedDate { get; init; }
            public int? OrganizationId { get; init; }
            public string? OrganizationName { get; init; }
        }

        // Organization = Employees.OrganizationId, otherwise the employee's Admin's
        // OrganizationId. Name from the organizations table, otherwise Admins.OrganizationName.
        private async Task<List<AdminDeviceResponse>> ToDeviceResponsesAsync(
            List<DeviceRow> rows)
        {
            var adminIds = rows
                .Where(r => r.EmployeeAdminId.HasValue)
                .Select(r => r.EmployeeAdminId!.Value)
                .Distinct()
                .ToList();

            var admins = adminIds.Count == 0
                ? new Dictionary<int, (int? OrganizationId, string? OrganizationName)>()
                : (await _context.Admins
                    .AsNoTracking()
                    .Where(a => adminIds.Contains(a.Id))
                    .Select(a => new { a.Id, a.OrganizationId, a.OrganizationName })
                    .ToListAsync())
                    .ToDictionary(
                        a => a.Id,
                        a => (a.OrganizationId, a.OrganizationName));

            int? ResolveOrganizationId(DeviceRow row)
            {
                if (row.EmployeeOrganizationId.HasValue && row.EmployeeOrganizationId.Value > 0)
                {
                    return row.EmployeeOrganizationId;
                }

                if (row.EmployeeAdminId.HasValue &&
                    admins.TryGetValue(row.EmployeeAdminId.Value, out var admin) &&
                    admin.OrganizationId.HasValue &&
                    admin.OrganizationId.Value > 0)
                {
                    return admin.OrganizationId;
                }

                return null;
            }

            var organizationIds = rows
                .Select(ResolveOrganizationId)
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .Distinct()
                .ToList();

            var organizationNames = organizationIds.Count == 0
                ? new Dictionary<int, string>()
                : await _context.Organizations
                    .AsNoTracking()
                    .Where(o => organizationIds.Contains(o.Id))
                    .ToDictionaryAsync(o => o.Id, o => o.OrganizationName);

            return rows.Select(row =>
            {
                var organizationId = ResolveOrganizationId(row);

                string? organizationName = null;

                if (organizationId.HasValue &&
                    organizationNames.TryGetValue(organizationId.Value, out var name) &&
                    !string.IsNullOrWhiteSpace(name))
                {
                    organizationName = name;
                }
                else if (row.EmployeeAdminId.HasValue &&
                         admins.TryGetValue(row.EmployeeAdminId.Value, out var admin) &&
                         !string.IsNullOrWhiteSpace(admin.OrganizationName))
                {
                    organizationName = admin.OrganizationName;
                }

                return new AdminDeviceResponse
                {
                    DeviceId = row.DeviceId,
                    EmployeeId = row.EmployeeId,
                    EmployeeName = row.EmployeeName,
                    DeviceName = row.DeviceName,
                    RegisteredDate = row.RegisteredDate,
                    LastHeartbeat = row.LastHeartbeat,
                    IsActive = row.IsActive,
                    Status = row.IsActive ? "Active" : "Revoked",
                    RevokedDate = row.RevokedDate,
                    OrganizationId = organizationId,
                    OrganizationName = organizationName
                };
            }).ToList();
        }
    }
}
