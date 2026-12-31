using ClosedXML.Excel;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Hangfire;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using OpenXmlPowerTools;
using System.Diagnostics;
using System.IO;
using System.Security.Claims;
using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace EmployeeManagementSystem.Services

{

    public class AttendanceService : IAttendanceService

    {

        private static readonly SemaphoreSlim CheckoutSemaphore =
        new SemaphoreSlim(40, 40);
        private static readonly Dictionary<int, (AttendanceSettings Settings, DateTime CachedAt)>
            _cachedAttendanceSettings = new();

        private static readonly object _attendanceSettingsCacheLock = new();
        private static readonly TimeSpan AttendanceSettingsCacheDuration =
            TimeSpan.FromMinutes(5);

        private static readonly Dictionary<string, (ShiftMaster? Shift, DateTime CachedAt)>
            _shiftCache = new();

        private static readonly object _shiftCacheLock = new();

        private static readonly TimeSpan ShiftCacheDuration =
            TimeSpan.FromMinutes(5);
        private static bool _shiftConfigurationChecked = false;
        private static bool _shiftConfigurationExists = false;
        private static readonly SemaphoreSlim _shiftConfigurationSemaphore = new(1, 1);
        private readonly ISelfieStorageService _selfieStorageService;
        private readonly IFaceVerificationService _faceVerificationService;

        public static void ClearShiftCache(string? employeeId = null)
        {
            lock (_shiftCacheLock)
            {
                if (string.IsNullOrWhiteSpace(employeeId))
                    _shiftCache.Clear();
                else
                    _shiftCache.Remove(employeeId.Trim());
            }
        }

        public static void ClearAttendanceSettingsCache(int? organizationId = null)
        {
            lock (_attendanceSettingsCacheLock)
            {
                if (organizationId.HasValue)
                {
                    _cachedAttendanceSettings.Remove(organizationId.Value);
                }
                else
                {
                    _cachedAttendanceSettings.Clear();
                }
            }
        }


        private readonly AppDbContext _context;

        private readonly IAdminNotificationService _notificationService;
        private readonly IEmailService _emailService;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly ILogger<AttendanceService> _logger;
        private readonly ILeaveBalanceService _leaveBalanceService;
        private readonly IPermissionService? _permissionService;
        private readonly IAuditLogService? _auditLogService;


        public AttendanceService(
     AppDbContext context,
     IAdminNotificationService notificationService,
     IEmailService emailService,
     IHttpContextAccessor httpContextAccessor,
     ISelfieStorageService selfieStorageService,
     IFaceVerificationService faceVerificationService,
     ILeaveBalanceService leaveBalanceService,
     IPermissionService? permissionService = null,
     IAuditLogService? auditLogService = null,
     ILogger<AttendanceService>? logger = null)
        {
            _context = context;
            _notificationService = notificationService;
            _emailService = emailService;
            _httpContextAccessor = httpContextAccessor;
            _selfieStorageService = selfieStorageService;
            _faceVerificationService = faceVerificationService;
            _leaveBalanceService = leaveBalanceService;
            _permissionService = permissionService;
            _auditLogService = auditLogService;
            _logger = logger ?? NullLogger<AttendanceService>.Instance;
        }

        private string GetCorrelationId()
        {
            var httpContext = _httpContextAccessor.HttpContext;
            var header = httpContext?.Request.Headers["X-Correlation-Id"].FirstOrDefault();
            return !string.IsNullOrWhiteSpace(header)
                ? header.Trim()
                : (httpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N"));
        }

        private void AttachTelemetryHeaders(string correlationId, long totalMs)
        {
            var response = _httpContextAccessor.HttpContext?.Response;
            if (response != null && !response.HasStarted)
            {
                response.Headers["X-Correlation-Id"] = correlationId;
                response.Headers["X-Server-Timing-Ms"] = totalMs.ToString();
            }
        }
        private async Task<bool> IsFaceIdentityEnabledForOrganizationAsync(int organizationId)
        {
            if (organizationId <= 0)
            {
                throw new InvalidOperationException(
                    "Unable to determine the employee's organization. Face attendance settings cannot be verified.");
            }

            const int faceIdentityModuleId = 81;

            return await (
                from permission in _context.AdminPermissions.AsNoTracking()
                join admin in _context.Admins.AsNoTracking()
                    on permission.AdminId equals admin.Id
                where admin.OrganizationId == organizationId
                      && permission.ModuleId == faceIdentityModuleId
                      && permission.CanAccess
                select permission.AdminId
            ).AnyAsync();
        }
        private sealed class ByteArrayFormFile : IFormFile
        {
            private readonly byte[] _bytes;

            public ByteArrayFormFile(byte[] bytes, string fileName, string contentType = "image/jpeg")
            {
                _bytes = bytes;
                FileName = fileName;
                Name = "Selfie";
                ContentType = contentType;
                Headers = new HeaderDictionary();
            }

            public string ContentType { get; }
            public string ContentDisposition => $"form-data; name=\"{Name}\"; filename=\"{FileName}\"";
            public IHeaderDictionary Headers { get; }
            public long Length => _bytes.LongLength;
            public string Name { get; }
            public string FileName { get; }
            public void CopyTo(Stream target) => target.Write(_bytes, 0, _bytes.Length);
            public async Task CopyToAsync(Stream target, CancellationToken cancellationToken = default)
                => await target.WriteAsync(_bytes, 0, _bytes.Length, cancellationToken);
            public Stream OpenReadStream() => new MemoryStream(_bytes, writable: false);
        }

        private async Task<IFormFile?> ResolveVerifiedSelfieAsync(
            IFormFile? clientSelfie,
            AttendanceTicketValidationResult ticketResult,
            string defaultFileName)
        {
            if (!ticketResult.UsedAlternativeProcedure && !string.IsNullOrWhiteSpace(ticketResult.ReferenceImageKey))
            {
                var trustedBytes = await _faceVerificationService.GetTrustedReferenceImageBytesAsync(ticketResult.ReferenceImageKey);
                if (trustedBytes != null && trustedBytes.Length > 0)
                {
                    return new ByteArrayFormFile(trustedBytes, defaultFileName);
                }
            }

            return clientSelfie;
        }

        private async Task<string?> StoreAttendanceSelfieAsync(
            IFormFile? clientSelfie,
            AttendanceTicketValidationResult ticketResult,
            int? organizationId,
            string employeeId,
            string imageType,
            string fallbackFileName)
        {
            if (!ticketResult.UsedAlternativeProcedure && !string.IsNullOrWhiteSpace(ticketResult.ReferenceImageKey))
            {
                try
                {
                    return await _selfieStorageService.CopyVerifiedSelfieAsync(
                        ticketResult.ReferenceImageKey,
                        organizationId,
                        employeeId,
                        imageType);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Direct S3 copy failed for verified selfie ({ImageType}); falling back to stream upload.",
                        imageType);
                }
            }

            var selfieToUpload = await ResolveVerifiedSelfieAsync(clientSelfie, ticketResult, fallbackFileName);
            if (selfieToUpload == null || selfieToUpload.Length == 0)
            {
                return null;
            }

            return await _selfieStorageService.UploadAsync(
                selfieToUpload,
                organizationId,
                employeeId,
                imageType);
        }

        //---------------------------------------

        // HELPERS

        //---------------------------------------

        private async Task<HashSet<DayOfWeek>> GetWeeklyOffDaysAsync(string employeeId)
        {
            var memberSchedule = await _context.TeamMembers
                .Where(tm => tm.EmployeeId == employeeId && tm.Team != null && tm.Team.IsActive)
                .OrderBy(tm => tm.Id)
                .Select(tm => new
                {
                    tm.Team!.WeeklyOffDays,
                    CustomWeeklyOffDays = tm.TeamMemberOverride != null && tm.TeamMemberOverride.CustomWeeklyOffDays,
                    OverrideWeeklyOffDays = tm.TeamMemberOverride != null
                        ? tm.TeamMemberOverride.OverrideWeeklyOffDays
                        : null
                })
                .FirstOrDefaultAsync();

            var configuredDays = memberSchedule?.CustomWeeklyOffDays == true
                ? memberSchedule.OverrideWeeklyOffDays
                : memberSchedule?.WeeklyOffDays;

            if (string.IsNullOrWhiteSpace(configuredDays))
                return new HashSet<DayOfWeek> { DayOfWeek.Saturday, DayOfWeek.Sunday };

            var result = new HashSet<DayOfWeek>();
            foreach (var value in configuredDays.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (Enum.TryParse<DayOfWeek>(value.Trim(), true, out var day))
                    result.Add(day);
            }

            return result.Count > 0
                ? result
                : new HashSet<DayOfWeek> { DayOfWeek.Saturday, DayOfWeek.Sunday };
        }

        private DateTime ConvertToIST(DateTime utcTime)

        {

            var istZone = TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");

            return TimeZoneInfo.ConvertTimeFromUtc(utcTime, istZone);

        }

        private string MapStatus(string status)

        {

            return status switch
            {
                "P" => "Present",
                "A" => "Absent",
                "L" => "On Leave",
                "OL" => "On Leave", // varsha
                "On Leave" => "On Leave", // varsha
                "Leave" => "On Leave", // varsha
                "W" => "Weekend",
                "H" => "Holiday",
                "LOP" => "Loss Of Pay",
                "MC" => "Missed Checkout",
                "LMC" => "Late & Missed Checkout",
                "HD" => AttendanceCalculationPolicy.HalfDayLeaveStatus,
                "Half-Day Leave" => AttendanceCalculationPolicy.HalfDayLeaveStatus,
                "Half Day" => AttendanceCalculationPolicy.LegacyHalfDayStatus,
                _ => status
            };

        }

        private string FormatHours(int minutes)

        {

            var hrs = minutes / 60;

            var mins = minutes % 60;

            return $"{hrs}h {mins}m";

        }



        private async Task<Employee?> GetEmployee(ClaimsPrincipal user)
        {
            var employeeId = user.FindFirst("EmployeeId")?.Value;

            if (string.IsNullOrWhiteSpace(employeeId))
                return null;

            return await _context.Employees
                .FirstOrDefaultAsync(e => e.Employee_Id == employeeId);
        }

        private async Task<Employee?> GetEmployeeReadOnlyAsync(ClaimsPrincipal user)
        {
            var employeeId = user.FindFirst("EmployeeId")?.Value;

            if (string.IsNullOrWhiteSpace(employeeId))
                return null;

            return await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Employee_Id == employeeId);
        }

        private async Task<(int? OrgId, List<string> EmployeeIds)> GetCurrentOrgEmployeeContextAsync()
        {
            var user = _httpContextAccessor.HttpContext?.User;
            if (user == null)
            {
                var allActive = await _context.Employees.AsNoTracking().Where(e => e.Status == "Active").Select(e => e.Employee_Id).ToListAsync();
                return (null, allActive);
            }

            var orgId = CurrentUserHelper.GetOrganizationId(user);
            int? adminId = null;

            var adminIdClaim = user.FindFirst("AdminId")?.Value;
            if (!string.IsNullOrWhiteSpace(adminIdClaim) && int.TryParse(adminIdClaim, out int aid) && aid > 0)
            {
                adminId = aid;
            }

            if (!orgId.HasValue || orgId.Value <= 0)
            {
                if (adminId.HasValue)
                {
                    var admin = await _context.Admins.AsNoTracking().FirstOrDefaultAsync(a => a.Id == adminId.Value);
                    if (admin != null && admin.OrganizationId.HasValue && admin.OrganizationId.Value > 0)
                    {
                        orgId = admin.OrganizationId.Value;
                    }
                }
            }

            if (!orgId.HasValue || orgId.Value <= 0)
            {
                var empId = CurrentUserHelper.GetEmployeeId(user);
                if (!string.IsNullOrWhiteSpace(empId))
                {
                    var emp = await _context.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Employee_Id == empId);
                    if (emp?.OrganizationId != null && emp.OrganizationId > 0)
                    {
                        orgId = emp.OrganizationId.Value;
                    }
                }
            }

            if (orgId.HasValue && orgId.Value > 0)
            {
                var orgAdminIds = await _context.Admins
                    .AsNoTracking()
                    .Where(a => a.OrganizationId == orgId.Value)
                    .Select(a => a.Id)
                    .ToListAsync();

                var empIds = await _context.Employees
                    .AsNoTracking()
                    .Where(e => e.OrganizationId == orgId.Value || (e.AdminId.HasValue && orgAdminIds.Contains(e.AdminId.Value)))
                    .Select(e => e.Employee_Id)
                    .ToListAsync();

                return (orgId.Value, empIds);
            }

            if (adminId.HasValue)
            {
                var empIds = await _context.Employees
                    .AsNoTracking()
                    .Where(e => e.AdminId == adminId.Value)
                    .Select(e => e.Employee_Id)
                    .ToListAsync();

                return (null, empIds);
            }

            return (null, new List<string>());
        }

        private AttendanceSettings? GetAttendanceSettings(int? organizationId = null)
        {
            if (!organizationId.HasValue || organizationId.Value <= 0)
            {
                return null;
            }

            int key = organizationId.Value;
            lock (_attendanceSettingsCacheLock)
            {
                if (_cachedAttendanceSettings.TryGetValue(key, out var cached) &&
                    DateTime.UtcNow - cached.CachedAt < AttendanceSettingsCacheDuration)
                {
                    return cached.Settings;
                }

                var settings = _context.AttendanceSettings
                    .AsNoTracking()
                    .Where(x => x.OrganizationId == organizationId.Value)
                    .OrderByDescending(x => x.Id)
                    .FirstOrDefault();

                if (settings == null)
                {
                    return null;
                }

                var copy = new AttendanceSettings
                {
                    Id = settings.Id,
                    OrganizationId = settings.OrganizationId,
                    OfficeStartTime = settings.OfficeStartTime,
                    OfficeEndTime = settings.OfficeEndTime,
                    CheckInStartTime = settings.CheckInStartTime,
                    LateAfterTime = settings.LateAfterTime,
                    CheckoutTime = settings.CheckoutTime,
                    HalfDayHours = settings.HalfDayHours,
                    UpdatedAt = settings.UpdatedAt
                };

                _cachedAttendanceSettings[key] = (copy, DateTime.UtcNow);
                return copy;
            }
        }

        //---------------------------------------

        // CHECK IN (FIXED ONLY HERE)

        //---------------------------------------
        public async Task<IActionResult> CheckIn(
     ClaimsPrincipal user,
     CheckInLocationDto dto)
        {
            var totalSw = Stopwatch.StartNew();
            var correlationId = GetCorrelationId();
            long employeeLookupMs = 0;
            long faceSessionValidationMs = 0;
            long dbQueryMs = 0;
            long s3UploadMs = 0;
            long txDurationMs = 0;

            var requestTimeUtc = DateTime.UtcNow;
            var requestTimeIst = ConvertToIST(requestTimeUtc);

            var stepSw = Stopwatch.StartNew();
            var emp = await GetEmployeeReadOnlyAsync(user);
            stepSw.Stop();
            employeeLookupMs = stepSw.ElapsedMilliseconds;

            if (emp == null)
                return new UnauthorizedObjectResult(new { message = "Invalid user" });

            var orgId = emp.OrganizationId ?? CurrentUserHelper.GetOrganizationId(user) ?? 0;

            stepSw.Restart();

            AttendanceTicketValidationResult ticketResult;

            var faceIdentityEnabled =
                await IsFaceIdentityEnabledForOrganizationAsync(orgId);

            if (faceIdentityEnabled)
            {
                ticketResult = await _faceVerificationService.ValidateTicketForAttendanceAsync(
      emp,
      orgId,
      dto?.VerificationId,
      dto?.LivenessVerificationToken,
      "CheckIn",
      forceRequireFace: true);
            }
            else
            {
                ticketResult = new AttendanceTicketValidationResult
                {
                    IsAllowed = true,
                    UsedAlternativeProcedure = true,
                    StatusCode = 200
                };
            }

            stepSw.Stop();
            faceSessionValidationMs = stepSw.ElapsedMilliseconds;

            if (!ticketResult.IsAllowed)
            {
                return new ObjectResult(new
                {
                    message = ticketResult.ErrorMessage ?? "Face verification failed."
                })
                {
                    StatusCode = ticketResult.StatusCode
                };
            }

            if (dto == null)
            {
                return new BadRequestObjectResult(new
                {
                    message = "Check-in payload is required."
                });
            }

            if (faceIdentityEnabled &&
                (dto.Selfie == null || dto.Selfie.Length == 0) &&
                string.IsNullOrWhiteSpace(ticketResult.ReferenceImageKey))
            {
                return new BadRequestObjectResult(new
                {
                    message = "Selfie is required for face verification."
                });
            }

            var querySw = Stopwatch.StartNew();

            // 1. Holiday Validation (SARGable date range for index use)
            var holidayStart = requestTimeIst.Date;
            var holidayEnd = holidayStart.AddDays(1);

            var holidayQuery = _context.Holidays
                .AsNoTracking()
                .Where(h => h.Holiday_Date >= holidayStart && h.Holiday_Date < holidayEnd);

            if (emp.OrganizationId.HasValue && emp.OrganizationId.Value > 0)
            {
                holidayQuery = holidayQuery.Where(h => h.OrganizationId == emp.OrganizationId.Value);
            }

            var holiday = await holidayQuery.Select(h => new { h.Id }).FirstOrDefaultAsync();

            if (holiday != null)
            {
                return new BadRequestObjectResult(new
                {
                    message = "Check-in is not allowed on holidays"
                });
            }

            var today = DateTime.UtcNow.Date;
            var tomorrow = today.AddDays(1);
            var monday = today.AddDays(
                -(int)(today.DayOfWeek == DayOfWeek.Sunday
                    ? 6
                    : today.DayOfWeek - DayOfWeek.Monday));

            // Combine missed-checkout and late-count queries into one narrow indexed weekly query.
            var weekHistory = await _context.Attendance
                .AsNoTracking()
                .Where(a =>
                    a.Employee_Id == emp.Employee_Id &&
                    a.Attendance_Date >= monday &&
                    a.Attendance_Date < today)
                .Select(a => new { a.Check_In, a.Check_Out, a.Status })
                .ToListAsync();

            var missedCheckoutCount = weekHistory.Count(a => a.Check_In != null && a.Check_Out == null);
            var lateCount = weekHistory.Count(a => a.Status == "Late");

            var shift = await GetApplicableShiftAsync(emp.Employee_Id);

            Attendance? existing = await _context.Attendance
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Employee_Id == emp.Employee_Id &&
                    x.Attendance_Date >= today &&
                    x.Attendance_Date < tomorrow);

            if (shift != null && shift.IsNightShift && existing == null)
            {
                var yesterday = today.AddDays(-1);
                existing = await _context.Attendance
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x =>
                        x.Employee_Id == emp.Employee_Id &&
                        x.Attendance_Date >= yesterday &&
                        x.Attendance_Date < today &&
                        x.Check_Out == null);
            }

            querySw.Stop();
            dbQueryMs = querySw.ElapsedMilliseconds;

            if (existing != null && existing.Check_In != null)
            {
                return new ConflictObjectResult(new
                {
                    message = "You have already checked in today."
                });
            }

            var now = requestTimeUtc;
            var ist = requestTimeIst;
            var settings = GetAttendanceSettings(emp.OrganizationId);

            if (shift == null && settings == null)
            {
                return new BadRequestObjectResult(new
                {
                    message = "Attendance settings are not configured for your organization."
                });
            }

            // 2. Earliest Allowed Check-In Time
            TimeSpan checkInStart = shift != null ? shift.StartTime : settings.CheckInStartTime;

            if (ist.TimeOfDay < checkInStart)
            {
                var formattedTime = DateTime.Today.Add(checkInStart).ToString("hh:mm tt");
                return new BadRequestObjectResult(new
                {
                    message = $"Check-in is allowed only after {formattedTime}"
                });
            }

            // 3. Status Determination (Present / Late / LOP)
            TimeSpan lateAfter = shift != null
                ? shift.StartTime.Add(TimeSpan.FromMinutes(shift.GraceTimeMinutes))
                : settings.LateAfterTime;

            string status;

            // MISSED CHECKOUT POLICY: >= 2 missed checkouts earlier this week -> LOP
            if (missedCheckoutCount >= 2)
            {
                status = "LOP";
            }
            else if (ist.TimeOfDay > lateAfter)
            {
                status = lateCount >= 2 ? "LOP" : "Late";
            }
            else
            {
                status = "Present";
            }

            var employeeName = emp.Name;

            if (string.IsNullOrWhiteSpace(employeeName))
            {
                employeeName = emp.Email ?? "Employee";
            }

            string? selfieKey = null;
            DateTime? selfieCapturedAt = null;

            if (faceIdentityEnabled)
            {
                var s3Sw = Stopwatch.StartNew();

                selfieKey = await StoreAttendanceSelfieAsync(
                    dto.Selfie,
                    ticketResult,
                    emp.OrganizationId,
                    emp.Employee_Id,
                    "checkinimage",
                    "checkin-verified.jpg");

                s3Sw.Stop();
                s3UploadMs = s3Sw.ElapsedMilliseconds;

                if (string.IsNullOrWhiteSpace(selfieKey))
                {
                    return new BadRequestObjectResult(new
                    {
                        message = "Verified face image could not be stored."
                    });
                }

                selfieCapturedAt = DateTime.UtcNow;
            }
            int? existingAttendanceId = existing?.Id;

            var txSw = Stopwatch.StartNew();
            var strategy = _context.Database.CreateExecutionStrategy();
            IActionResult transactionResult;

            try
            {
                transactionResult = await strategy.ExecuteAsync<IActionResult>(async () =>
                {
                    _context.ChangeTracker.Clear();
                    await using var transaction = await _context.Database.BeginTransactionAsync();

                    Attendance? targetAttendance = null;
                    if (existingAttendanceId.HasValue)
                    {
                        targetAttendance = await _context.Attendance
                            .FirstOrDefaultAsync(x => x.Id == existingAttendanceId.Value);

                        if (targetAttendance != null && targetAttendance.Check_In != null)
                        {
                            if (ticketResult.VerificationSessionId.HasValue &&
                                targetAttendance.CheckInVerificationId == ticketResult.VerificationSessionId)
                            {
                                await transaction.RollbackAsync();
                                return new OkObjectResult(new
                                {
                                    Message = "Check-in successful",
                                    CheckInTime = ConvertToIST(targetAttendance.Check_In.Value).ToString("hh:mm:ss tt"),
                                    Status = targetAttendance.Status,
                                    CheckInLatitude = targetAttendance.CheckInLatitude,
                                    CheckInLongitude = targetAttendance.CheckInLongitude,
                                    CheckInAddress = dto.Address,
                                    CheckInVerificationId = targetAttendance.CheckInVerificationId,
                                    MissedCheckouts = missedCheckoutCount,
                                    Reminder = missedCheckoutCount > 0
                                        ? $"You have {missedCheckoutCount} missed checkout(s) this week. On the 3rd missed checkout, LOP will be applied."
                                        : null
                                });
                            }

                            await transaction.RollbackAsync();
                            return new ConflictObjectResult(new
                            {
                                message = "You have already checked in today."
                            });
                        }
                    }
                    else
                    {
                        var duplicateAttendance = await _context.Attendance
                            .FirstOrDefaultAsync(x =>
                                x.Employee_Id == emp.Employee_Id &&
                                x.Attendance_Date >= today &&
                                x.Attendance_Date < tomorrow);

                        if (duplicateAttendance != null && duplicateAttendance.Check_In != null)
                        {
                            if (ticketResult.VerificationSessionId.HasValue &&
                                duplicateAttendance.CheckInVerificationId == ticketResult.VerificationSessionId)
                            {
                                await transaction.RollbackAsync();
                                return new OkObjectResult(new
                                {
                                    Message = "Check-in successful",
                                    CheckInTime = ConvertToIST(duplicateAttendance.Check_In.Value).ToString("hh:mm:ss tt"),
                                    Status = duplicateAttendance.Status,
                                    SelfieUploaded = !string.IsNullOrWhiteSpace(duplicateAttendance.CheckInSelfieUrl),
                                    SelfieCapturedAt = duplicateAttendance.CheckInSelfieCapturedAt,
                                    CheckInLatitude = duplicateAttendance.CheckInLatitude,
                                    CheckInLongitude = duplicateAttendance.CheckInLongitude,
                                    CheckInAddress = dto.Address,
                                    CheckInVerificationId = duplicateAttendance.CheckInVerificationId,
                                    MissedCheckouts = missedCheckoutCount,
                                    Reminder = missedCheckoutCount > 0
                                        ? $"You have {missedCheckoutCount} missed checkout(s) this week. On the 3rd missed checkout, LOP will be applied."
                                        : null
                                });
                            }

                            await transaction.RollbackAsync();
                            return new ConflictObjectResult(new
                            {
                                message = "You have already checked in today."
                            });
                        }

                        targetAttendance = duplicateAttendance;
                    }

                    if (ticketResult.VerificationSessionId.HasValue)
                    {
                        var consumed = await _faceVerificationService.ConsumeTicketAtomicallyAsync(
                            ticketResult.VerificationSessionId.Value,
                            emp.Employee_Id,
                            orgId,
                            "CheckIn");
                        if (!consumed)
                        {
                            await transaction.RollbackAsync();
                            return new ConflictObjectResult(new
                            {
                                message = "This verification ticket has already been used or expired. Please verify again."
                            });
                        }
                    }

                    if (targetAttendance != null)
                    {
                        targetAttendance.Check_In = now;
                        targetAttendance.Status = status;
                        targetAttendance.CheckInLatitude = dto.Latitude;
                        targetAttendance.CheckInLongitude = dto.Longitude;
                        targetAttendance.LastActivityTime = DateTime.UtcNow;
                        targetAttendance.CheckInSelfieUrl = selfieKey;
                        targetAttendance.CheckInSelfieCapturedAt = selfieCapturedAt;
                        targetAttendance.CheckInVerificationId = ticketResult.VerificationSessionId;

                        _context.ActivityLogs.Add(new ActivityLog
                        {
                            OrganizationId = emp.OrganizationId,
                            Activity = $"{employeeName} checked in",
                            CreatedAt = DateTime.UtcNow
                        });

                        await _context.SaveChangesAsync();
                        await transaction.CommitAsync();

                        return new OkObjectResult(new
                        {
                            Message = "Check-in successful",
                            CheckInTime = ConvertToIST(now).ToString("hh:mm:ss tt"),
                            Status = status,
                            CheckInLatitude = targetAttendance.CheckInLatitude,
                            CheckInLongitude = targetAttendance.CheckInLongitude,
                            CheckInAddress = dto.Address,
                            CheckInVerificationId = targetAttendance.CheckInVerificationId,
                            MissedCheckouts = missedCheckoutCount,
                            Reminder = missedCheckoutCount > 0
                                ? $"You have {missedCheckoutCount} missed checkout(s) this week. On the 3rd missed checkout, LOP will be applied."
                                : null
                        });
                    }

                    var newAttendance = new Attendance
                    {
                        Employee_Id = emp.Employee_Id,
                        Attendance_Date = today,
                        Check_In = now,
                        Status = status,
                        WorkingMinutes = 0,
                        CheckInLatitude = dto.Latitude,
                        CheckInLongitude = dto.Longitude,
                        LastActivityTime = DateTime.UtcNow,

                        CheckInSelfieUrl = selfieKey,
                        CheckInSelfieCapturedAt = selfieCapturedAt,
                        CheckInVerificationId = ticketResult.VerificationSessionId
                    };
                    _context.Attendance.Add(newAttendance);

                    _context.ActivityLogs.Add(new ActivityLog
                    {
                        OrganizationId = emp.OrganizationId,
                        Activity = $"{employeeName} checked in",
                        CreatedAt = DateTime.UtcNow
                    });

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    // 4. Success Response
                    return new OkObjectResult(new
                    {
                        Message = "Check-in successful",
                        CheckInTime = ConvertToIST(now).ToString("hh:mm:ss tt"),
                        Status = status,
                        SelfieUploaded = !string.IsNullOrWhiteSpace(newAttendance.CheckInSelfieUrl),
                        SelfieCapturedAt = selfieCapturedAt,
                        CheckInLatitude = dto.Latitude,
                        CheckInLongitude = dto.Longitude,
                        CheckInAddress = dto.Address,
                        CheckInVerificationId = newAttendance.CheckInVerificationId,
                        MissedCheckouts = missedCheckoutCount,
                        Reminder = missedCheckoutCount > 0
                            ? $"You have {missedCheckoutCount} missed checkout(s) this week. On the 3rd missed checkout, LOP will be applied."
                            : null
                    });
                });
            }
            catch
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(selfieKey))
                    {
                        await _selfieStorageService.DeleteAsync(selfieKey);
                    }
                }
                catch
                {
                    // Preserve the original database exception.
                }

                throw;
            }

            if (transactionResult is not OkObjectResult)
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(selfieKey))
                    {
                        await _selfieStorageService.DeleteAsync(selfieKey);
                    }
                }
                catch
                {
                    // Best-effort cleanup for unused selfie upload.
                }
            }

            txSw.Stop();
            txDurationMs = txSw.ElapsedMilliseconds;
            totalSw.Stop();

            AttachTelemetryHeaders(correlationId, totalSw.ElapsedMilliseconds);
            _logger.LogInformation(
                "Attendance CheckIn completed: CorrelationId={CorrelationId}, EmployeeId={EmployeeId}, OrganizationId={OrganizationId}, Success={Success}, EmployeeLookupMs={EmployeeLookupMs}, FaceSessionValidationMs={FaceSessionValidationMs}, DatabaseQueryMs={DatabaseQueryMs}, S3UploadMs={S3UploadMs}, TransactionDurationMs={TransactionDurationMs}, TotalApiDurationMs={TotalApiDurationMs}",
                correlationId,
                emp.Employee_Id,
                orgId,
                transactionResult is OkObjectResult,
                employeeLookupMs,
                faceSessionValidationMs,
                dbQueryMs,
                s3UploadMs,
                txDurationMs,
                totalSw.ElapsedMilliseconds);

            return transactionResult;
        }

        //---------------------------------------

        // CHECK OUT

        //---------------------------------------

        public async Task<IActionResult> CheckOut(
      ClaimsPrincipal user,
      CheckOutLocationDto dto)
        {
            var totalSw = Stopwatch.StartNew();
            var correlationId = GetCorrelationId();
            long employeeLookupMs = 0;
            long faceSessionValidationMs = 0;
            long gpsValidationMs = 0;
            long dbQueryMs = 0;
            long s3UploadMs = 0;
            long txDurationMs = 0;

            var requestTimeUtc = DateTime.UtcNow;
            var requestTimeIst = ConvertToIST(requestTimeUtc);
            await CheckoutSemaphore.WaitAsync();

            try
            {
                var employeeId = user.FindFirst("EmployeeId")?.Value;

                if (string.IsNullOrWhiteSpace(employeeId))
                    return new UnauthorizedObjectResult(new { message = "Invalid user" });

                var today = DateTime.UtcNow.Date;
                var tomorrow = today.AddDays(1);

                var querySw = Stopwatch.StartNew();
                var shift = await GetApplicableShiftAsync(employeeId);

                Attendance? att = null;

                if (shift != null && shift.IsNightShift)
                {
                    // Try today's attendance first
                    att = await _context.Attendance.AsNoTracking().FirstOrDefaultAsync(x =>
                        x.Employee_Id == employeeId &&
                        x.Attendance_Date >= today &&
                        x.Attendance_Date < tomorrow);

                    // If not found, check yesterday's attendance
                    if (att == null)
                    {
                        att = await _context.Attendance.AsNoTracking().FirstOrDefaultAsync(x =>
                            x.Employee_Id == employeeId &&
                            x.Attendance_Date >= today.AddDays(-1) &&
                            x.Attendance_Date < today);
                    }
                }
                else
                {
                    att = await _context.Attendance.AsNoTracking().FirstOrDefaultAsync(x =>
                        x.Employee_Id == employeeId &&
                        x.Attendance_Date >= today &&
                        x.Attendance_Date < tomorrow);
                }
                querySw.Stop();
                dbQueryMs = querySw.ElapsedMilliseconds;

                // 1. Missing Check-In Check
                if (att == null || att.Check_In == null)
                {
                    return new BadRequestObjectResult(new
                    {
                        message = "Check-in not found"
                    });
                }

                if (att.Check_Out != null)
                {
                    return new ConflictObjectResult(new
                    {
                        message = "You have already checked out today."
                    });
                }

                var empSw = Stopwatch.StartNew();
                var emp = await _context.Employees.AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Employee_Id == employeeId);
                empSw.Stop();
                employeeLookupMs = empSw.ElapsedMilliseconds;

                if (emp == null)
                    return new UnauthorizedObjectResult(new { message = "Invalid user" });

                var orgId = emp.OrganizationId ?? CurrentUserHelper.GetOrganizationId(user) ?? 0;

                var faceSw = Stopwatch.StartNew();

                AttendanceTicketValidationResult ticketResult;

                var faceIdentityEnabled =
                    await IsFaceIdentityEnabledForOrganizationAsync(orgId);

                if (faceIdentityEnabled)
                {
                    ticketResult = await _faceVerificationService.ValidateTicketForAttendanceAsync(
    emp,
    orgId,
    dto?.VerificationId,
    dto?.LivenessVerificationToken,
    "CheckOut",
    forceRequireFace: true);
                }
                else
                {
                    ticketResult = new AttendanceTicketValidationResult
                    {
                        IsAllowed = true,
                        UsedAlternativeProcedure = true,
                        StatusCode = 200
                    };
                }

                faceSw.Stop();
                faceSessionValidationMs = faceSw.ElapsedMilliseconds;

                if (!ticketResult.IsAllowed)
                {
                    return new ObjectResult(new
                    {
                        message = ticketResult.ErrorMessage ?? "Face verification failed."
                    })
                    {
                        StatusCode = ticketResult.StatusCode
                    };
                }

                if (dto == null)
                {
                    return new BadRequestObjectResult(new
                    {
                        message = "Check-out payload is required."
                    });
                }

                if (faceIdentityEnabled &&
                    (dto.Selfie == null || dto.Selfie.Length == 0) &&
                    string.IsNullOrWhiteSpace(ticketResult.ReferenceImageKey))
                {
                    return new BadRequestObjectResult(new
                    {
                        message = "Selfie is required for face verification."
                    });
                }
                var now = requestTimeUtc;
                var istNow = requestTimeIst;

                var settings = GetAttendanceSettings(emp?.OrganizationId);
                if (shift == null && settings == null)
                {
                    return new BadRequestObjectResult(new
                    {
                        message = "Attendance settings are not configured for your organization."
                    });
                }

                // 2. Check-Out Cutoff Window
                TimeSpan checkoutTime;
                int grace;

                if (shift != null)
                {
                    checkoutTime = shift.EndTime;
                    grace = shift.GraceTimeMinutes;
                }
                else
                {
                    checkoutTime = settings.CheckoutTime;
                    grace = 0;
                }

                bool isNightShift = shift != null && (shift.IsNightShift || shift.ShiftEndNextDay == 1);
                DateTime cutoffTime = isNightShift
                    ? att.Attendance_Date.Date.AddDays(1).Add(checkoutTime).AddMinutes(grace)
                    : att.Attendance_Date.Date.Add(checkoutTime).AddMinutes(grace);

                if (istNow > cutoffTime)
                {
                    var formattedCutoff = cutoffTime.ToString("hh:mm tt");
                    return new BadRequestObjectResult(new
                    {
                        message = $"Checkout allowed only until {formattedCutoff}"
                    });
                }

                var checkOutTimeUtc = now;

                // 3. Working Hours & Final Status Calculation (exact 6-hour threshold, safe break subtraction)
                var breakLogEntries = await _context.BreakLogs
                    .AsNoTracking()
                    .Where(b => b.AttendanceId == att.Id)
                    .Select(b => new ValueTuple<DateTime, DateTime?, int>(b.BreakStart, b.BreakEnd, b.BreakMinutes))
                    .ToListAsync();

                int effectiveBreakMinutes = AttendanceCalculationPolicy.ResolveEffectiveBreakMinutes(
                    att.TotalBreakMinutes,
                    breakLogEntries);

                var workingMinutes = AttendanceCalculationPolicy.CalculateWorkingMinutes(
                    att.Check_In.Value,
                    checkOutTimeUtc,
                    effectiveBreakMinutes,
                    excludeBreaks: true);

                string previousStatusBeforeCheckout = att.Status ?? AttendanceCalculationPolicy.PresentStatus;
                string finalStatus = AttendanceCalculationPolicy.DetermineStatus(
                    workingMinutes,
                    att.Status,
                    preserveLateOnSufficientHours: true);

                // 4. GPS / Geofencing Validation
                if (dto == null)
                {
                    return new BadRequestObjectResult(new { message = "Checkout payload is null" });
                }

                if (dto.Latitude == 0 || dto.Longitude == 0)
                {
                    return new BadRequestObjectResult(new { message = "Latitude/Longitude missing" });
                }

                decimal? checkOutLatitude = dto.Latitude;
                decimal? checkOutLongitude = dto.Longitude;
                decimal? distanceMeters = att.DistanceMeters;
                string? locationStatus = att.LocationStatus;
                bool isLocationMismatch = att.IsLocationMismatch;
                string? locationChangeReason = att.LocationChangeReason;
                List<string>? mismatchRecipients = null;
                string mismatchEmployeeName = string.Empty;
                string mismatchEmployeeEmail = string.Empty;
                decimal? checkInLatForEmail = att.CheckInLatitude;
                decimal? checkInLonForEmail = att.CheckInLongitude;
                decimal mismatchDistance = 0m;

                if (att.CheckInLatitude.HasValue && att.CheckInLongitude.HasValue)
                {
                    var gpsSw = Stopwatch.StartNew();
                    var distance = GeoHelper.CalculateDistance(
                        (double)att.CheckInLatitude.Value,
                        (double)att.CheckInLongitude.Value,
                        (double)dto.Latitude,
                        (double)dto.Longitude);

                    distanceMeters = (decimal)distance;

                    if (distance <= 1)
                    {
                        locationStatus = "VALID";
                        isLocationMismatch = false;
                        locationChangeReason = null;
                    }
                    else
                    {
                        if (string.IsNullOrWhiteSpace(dto.LocationChangeReason))
                        {
                            // Preserve and briefly extend the verified checkout ticket for the second request carrying LocationChangeReason.
                            if (ticketResult.VerificationSessionId.HasValue)
                            {
                                await _faceVerificationService.ValidateTicketForAttendanceAsync(
     emp,
     orgId,
     ticketResult.VerificationSessionId,
     null,
     "CheckOut",
     extendForCheckoutContinuation: true,
     forceRequireFace: faceIdentityEnabled);
                            }

                            return new BadRequestObjectResult(new
                            {
                                requiresReason = true,
                                verificationId = ticketResult.VerificationSessionId,
                                message = "Reason is required when checkout location is more than 1 KM away."
                            });
                        }

                        locationStatus = "MISMATCH";
                        isLocationMismatch = true;
                        locationChangeReason = dto.LocationChangeReason.Trim();
                        mismatchDistance = (decimal)distance;

                        var allowedRoles = new[]
                        {
                            "HR",
                            "HR Admin",
                            "Manager"
                        };

                        var recipients = await (
                            from u in _context.Users
                            join r in _context.Roles on u.RoleId equals r.RoleId
                            where u.Email != null && allowedRoles.Contains(r.Name)
                            select u.Email
                        ).ToListAsync();

                        recipients.Add("hr.admin@pirnav.com");
                        recipients.Add("hr@pirnav.com");

                        recipients = recipients
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .ToList();

                        var notification = await _context.NotificationSettings
                            .AsNoTracking()
                            .FirstOrDefaultAsync();

                        if (notification != null &&
                            notification.EnableEmailNotifications &&
                            notification.EnableLocationMismatchEmails)
                        {
                            mismatchRecipients = recipients;
                            mismatchEmployeeName = emp.Name ?? "";
                            mismatchEmployeeEmail = emp.Email ?? "";
                        }
                    }

                    gpsSw.Stop();
                    gpsValidationMs = gpsSw.ElapsedMilliseconds;
                }

                string? checkOutSelfieKey = null;
                DateTime? checkOutSelfieCapturedAt = null;

                if (faceIdentityEnabled)
                {
                    var s3Sw = Stopwatch.StartNew();

                    checkOutSelfieKey = await StoreAttendanceSelfieAsync(
                        dto.Selfie,
                        ticketResult,
                        emp.OrganizationId,
                        emp.Employee_Id,
                        "checkoutimage",
                        "checkout-verified.jpg");

                    s3Sw.Stop();
                    s3UploadMs = s3Sw.ElapsedMilliseconds;

                    if (string.IsNullOrWhiteSpace(checkOutSelfieKey))
                    {
                        return new BadRequestObjectResult(new
                        {
                            message = "Verified face image could not be stored."
                        });
                    }

                    checkOutSelfieCapturedAt = DateTime.UtcNow;
                }
                int attendanceId = att.Id;

                var txSw = Stopwatch.StartNew();
                var strategy = _context.Database.CreateExecutionStrategy();
                IActionResult transactionResult;

                try
                {
                    transactionResult = await strategy.ExecuteAsync<IActionResult>(async () =>
                    {
                        _context.ChangeTracker.Clear();
                        await using var transaction = await _context.Database.BeginTransactionAsync();

                        var dbAtt = await _context.Attendance.FirstOrDefaultAsync(x => x.Id == attendanceId);
                        if (dbAtt == null || dbAtt.Check_In == null)
                        {
                            await transaction.RollbackAsync();
                            return new BadRequestObjectResult(new
                            {
                                message = "Check-in not found"
                            });
                        }

                        if (dbAtt.Check_Out != null)
                        {
                            if (ticketResult.VerificationSessionId.HasValue &&
                                dbAtt.CheckOutVerificationId == ticketResult.VerificationSessionId)
                            {
                                var existingAutoTx = await _context.LeaveBalanceTransactions
                                    .AsNoTracking()
                                    .Where(t =>
                                        t.EmployeeId == emp.Employee_Id &&
                                        t.AttendanceId == dbAtt.Id &&
                                        t.Source == AttendanceCalculationPolicy.AutoAttendanceSource &&
                                        t.TransactionType == "Deduction" &&
                                        !t.IsReversed)
                                    .OrderByDescending(t => t.Id)
                                    .FirstOrDefaultAsync();

                                await transaction.RollbackAsync();
                                return new OkObjectResult(new
                                {
                                    Message = "Check-out successful",
                                    CheckOutTime = ConvertToIST(dbAtt.Check_Out.Value).ToString("hh:mm:ss tt"),
                                    CheckOutLatitude = dbAtt.CheckOutLatitude,
                                    CheckOutLongitude = dbAtt.CheckOutLongitude,
                                    CheckOutSelfieUploaded = !string.IsNullOrWhiteSpace(dbAtt.CheckOutSelfieUrl),
                                    CheckOutSelfieCapturedAt = dbAtt.CheckOutSelfieCapturedAt,
                                    CheckOutVerificationId = dbAtt.CheckOutVerificationId,
                                    Distance = Math.Round((double)(dbAtt.DistanceMeters ?? 0), 2),
                                    DistanceUnit = "KM",
                                    WorkingMinutes = dbAtt.WorkingMinutes,
                                    WorkingHours = FormatHours(dbAtt.WorkingMinutes),
                                    BreakMinutes = dbAtt.TotalBreakMinutes,
                                    Status = dbAtt.Status,
                                    LeaveDeduction = existingAutoTx != null
                                        ? new AutoLeaveDeductionResultDto
                                        {
                                            DeductionApplied = existingAutoTx.PaidDaysDeducted > 0m,
                                            LopApplied = existingAutoTx.LopDaysDeducted > 0m,
                                            Outcome = "AlreadyDeducted",
                                            Days = existingAutoTx.Days,
                                            PaidDaysDeducted = existingAutoTx.PaidDaysDeducted,
                                            LopDaysDeducted = existingAutoTx.LopDaysDeducted,
                                            RemainingBalance = existingAutoTx.BalanceAfter,
                                            LeaveCategory = existingAutoTx.LeaveCategory,
                                            TransactionId = existingAutoTx.Id,
                                            Message = "Automatic 0.5-day half-day leave deduction was already recorded for this date."
                                        }
                                        : new AutoLeaveDeductionResultDto
                                        {
                                            Outcome = "NoAction",
                                            Message = "No leave balance adjustment required."
                                        }
                                });
                            }

                            await transaction.RollbackAsync();
                            return new ConflictObjectResult(new
                            {
                                message = "You have already checked out today."
                            });
                        }

                        if (ticketResult.VerificationSessionId.HasValue)
                        {
                            var consumed = await _faceVerificationService.ConsumeTicketAtomicallyAsync(
                                ticketResult.VerificationSessionId.Value,
                                emp.Employee_Id,
                                orgId,
                                "CheckOut");
                            if (!consumed)
                            {
                                await transaction.RollbackAsync();
                                return new ConflictObjectResult(new
                                {
                                    message = "This verification ticket has already been used or expired. Please verify again."
                                });
                            }
                        }

                        var txBreakLogs = await _context.BreakLogs
                            .AsNoTracking()
                            .Where(b => b.AttendanceId == dbAtt.Id)
                            .Select(b => new ValueTuple<DateTime, DateTime?, int>(b.BreakStart, b.BreakEnd, b.BreakMinutes))
                            .ToListAsync();

                        int txEffectiveBreakMinutes = AttendanceCalculationPolicy.ResolveEffectiveBreakMinutes(
                            dbAtt.TotalBreakMinutes,
                            txBreakLogs);

                        int txWorkingMinutes = AttendanceCalculationPolicy.CalculateWorkingMinutes(
                            dbAtt.Check_In.Value,
                            checkOutTimeUtc,
                            txEffectiveBreakMinutes,
                            excludeBreaks: true);

                        string txPreviousStatus = dbAtt.Status ?? AttendanceCalculationPolicy.PresentStatus;
                        string txFinalStatus = AttendanceCalculationPolicy.DetermineStatus(
                            txWorkingMinutes,
                            dbAtt.Status,
                            preserveLateOnSufficientHours: true);

                        dbAtt.Check_Out = checkOutTimeUtc;
                        dbAtt.WorkingMinutes = txWorkingMinutes;
                        dbAtt.TotalBreakMinutes = txEffectiveBreakMinutes;
                        dbAtt.Status = txFinalStatus;
                        dbAtt.CheckOutLatitude = checkOutLatitude;
                        dbAtt.CheckOutLongitude = checkOutLongitude;
                        dbAtt.DistanceMeters = distanceMeters;
                        dbAtt.LocationStatus = locationStatus;
                        dbAtt.IsLocationMismatch = isLocationMismatch;
                        dbAtt.LocationChangeReason = locationChangeReason;
                        dbAtt.CheckOutSelfieUrl = checkOutSelfieKey;
                        dbAtt.CheckOutSelfieCapturedAt = checkOutSelfieCapturedAt;
                        dbAtt.CheckOutVerificationId = ticketResult.VerificationSessionId;

                        var deductionResult = await _leaveBalanceService.ReconcileAutoHalfDayLeaveAsync(
                            emp.Employee_Id,
                            dbAtt.Attendance_Date,
                            dbAtt.Id,
                            txPreviousStatus,
                            txFinalStatus,
                            actor: emp.Employee_Id,
                            saveChanges: false);

                        if (txFinalStatus == AttendanceCalculationPolicy.HalfDayLeaveStatus)
                        {
                            _context.UserNotifications.Add(new UserNotification
                            {
                                Employee_Id = emp.Employee_Id,
                                Title = "Half-Day Leave Classified",
                                Message = $"Attendance on {dbAtt.Attendance_Date:dd MMM yyyy} ({FormatHours(dbAtt.WorkingMinutes)}) was classified as Half-Day Leave (below 6 hours). {deductionResult.Message}",
                                IsRead = false,
                                CreatedAt = DateTime.UtcNow
                            });
                        }

                        await _context.SaveChangesAsync();
                        deductionResult.TransactionId ??= await _context.LeaveBalanceTransactions
                            .AsNoTracking()
                            .Where(t =>
                                t.EmployeeId == emp.Employee_Id &&
                                t.AttendanceId == dbAtt.Id &&
                                t.Source == AttendanceCalculationPolicy.AutoAttendanceSource &&
                                !t.IsReversed)
                            .OrderByDescending(t => t.Id)
                            .Select(t => (int?)t.Id)
                            .FirstOrDefaultAsync();

                        await transaction.CommitAsync();

                        finalStatus = txFinalStatus;
                        workingMinutes = txWorkingMinutes;

                        if (_auditLogService != null)
                        {
                            await _auditLogService.LogActionAsync(
                                action: deductionResult.Outcome == "InsufficientBalanceLop"
                                    ? "AutoHalfDayDeductionInsufficientBalance"
                                    : txFinalStatus == AttendanceCalculationPolicy.HalfDayLeaveStatus
                                        ? "AutoHalfDayLeaveDeduction"
                                        : "AutoAttendanceClassification",
                                module: "Attendance",
                                entityName: "Attendance",
                                entityId: dbAtt.Id.ToString(),
                                description: $"Checkout classified {emp.Employee_Id} on {dbAtt.Attendance_Date:yyyy-MM-dd} as '{txFinalStatus}' ({FormatHours(txWorkingMinutes)}). Leave outcome: {deductionResult.Outcome}.",
                                oldValues: new { Status = txPreviousStatus },
                                newValues: new
                                {
                                    Status = txFinalStatus,
                                    WorkingMinutes = txWorkingMinutes,
                                    BreakMinutes = txEffectiveBreakMinutes,
                                    LeaveDeduction = deductionResult
                                },
                                statusCode: 200,
                                user: user);
                        }

                        return new OkObjectResult(new
                        {
                            Message = "Check-out successful",
                            CheckOutTime = ConvertToIST(dbAtt.Check_Out.Value).ToString("hh:mm:ss tt"),
                            CheckOutLatitude = dbAtt.CheckOutLatitude,
                            CheckOutLongitude = dbAtt.CheckOutLongitude,
                            CheckOutSelfieUploaded = !string.IsNullOrWhiteSpace(dbAtt.CheckOutSelfieUrl),
                            CheckOutSelfieCapturedAt = dbAtt.CheckOutSelfieCapturedAt,
                            CheckOutVerificationId = dbAtt.CheckOutVerificationId,
                            Distance = Math.Round((double)(dbAtt.DistanceMeters ?? 0), 2),
                            DistanceUnit = "KM",
                            WorkingMinutes = dbAtt.WorkingMinutes,
                            WorkingHours = FormatHours(dbAtt.WorkingMinutes),
                            BreakMinutes = dbAtt.TotalBreakMinutes,
                            Status = dbAtt.Status,
                            LeaveDeduction = deductionResult
                        });
                    });
                }
                catch
                {
                    try
                    {
                        if (!string.IsNullOrWhiteSpace(checkOutSelfieKey))
                        {
                            await _selfieStorageService.DeleteAsync(checkOutSelfieKey);
                        }
                    }
                    catch
                    {
                        // Preserve the original database exception.
                    }

                    throw;
                }

                if (transactionResult is not OkObjectResult)
                {
                    try
                    {
                        if (!string.IsNullOrWhiteSpace(checkOutSelfieKey))
                        {
                            await _selfieStorageService.DeleteAsync(checkOutSelfieKey);
                        }
                    }
                    catch
                    {
                        // Best-effort cleanup for unused selfie upload.
                    }
                }
                else if (isLocationMismatch &&
                    mismatchRecipients != null &&
                    mismatchRecipients.Count > 0 &&
                    checkInLatForEmail.HasValue &&
                    checkInLonForEmail.HasValue &&
                    !string.IsNullOrWhiteSpace(locationChangeReason))
                {
                    foreach (var email in mismatchRecipients)
                    {
                        BackgroundJob.Enqueue<LocationMismatchEmailJobService>(
                            service => service.SendAsync(
                                email,
                                employeeId,
                                mismatchEmployeeName,
                                mismatchEmployeeEmail,
                                checkInLatForEmail.Value,
                                checkInLonForEmail.Value,
                                (decimal)dto.Latitude,
                                (decimal)dto.Longitude,
                                mismatchDistance,
                                locationChangeReason));
                    }
                }

                txSw.Stop();
                txDurationMs = txSw.ElapsedMilliseconds;
                totalSw.Stop();
                AttachTelemetryHeaders(correlationId, totalSw.ElapsedMilliseconds);
                _logger.LogInformation(
                    "Attendance CheckOut completed: CorrelationId={CorrelationId}, EmployeeId={EmployeeId}, OrganizationId={OrganizationId}, Success={Success}, EmployeeLookupMs={EmployeeLookupMs}, FaceSessionValidationMs={FaceSessionValidationMs}, GpsValidationMs={GpsValidationMs}, DatabaseQueryMs={DatabaseQueryMs}, S3UploadMs={S3UploadMs}, TransactionDurationMs={TransactionDurationMs}, TotalApiDurationMs={TotalApiDurationMs}",
                    correlationId,
                    emp.Employee_Id,
                    orgId,
                    transactionResult is OkObjectResult,
                    employeeLookupMs,
                    faceSessionValidationMs,
                    gpsValidationMs,
                    dbQueryMs,
                    s3UploadMs,
                    txDurationMs,
                    totalSw.ElapsedMilliseconds);

                return transactionResult;
            }
            finally
            {
                CheckoutSemaphore.Release();
            }
        }


        //---------------------------------------

        // ADMIN - TODAY

        //---------------------------------------
        public async Task<IActionResult> UpdateActivity(
    ClaimsPrincipal user)
        {
            var emp = await GetEmployee(user);

            if (emp == null)
                return new UnauthorizedObjectResult(new { message = "Invalid user" });

            var attendance = await _context.Attendance
                .FirstOrDefaultAsync(x =>
                    x.Employee_Id == emp.Employee_Id &&
                    x.Check_Out == null);

            if (attendance == null)
                return new OkObjectResult("No active attendance");

            attendance.LastActivityTime = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            return new OkObjectResult("Activity Updated");
        }


        public async Task<List<object>> GetAttendanceByDate(
      DateTime date,
      string status = "All",
      string search = "")
        {
            await CheckMissingCheckouts();

            date = date.Date;

            var (currentOrgId, orgEmployeeIds) = await GetCurrentOrgEmployeeContextAsync();

            if (currentOrgId.HasValue && currentOrgId.Value > 0)
            {
                if (!orgEmployeeIds.Any())
                {
                    return new List<object>();
                }
            }
            else if (!orgEmployeeIds.Any())
            {
                return new List<object>();
            }

            var employeesQuery = _context.Employees
                .AsNoTracking()
                .Where(e => e.Status != null &&
                            e.Status.Trim().ToLower() == "active" &&
                            orgEmployeeIds.Contains(e.Employee_Id));

            var employees = await employeesQuery
                .OrderBy(e => e.Employee_Id)
                .ToListAsync();

            if (!employees.Any())
            {
                return new List<object>();
            }

            var employeeIds = employees.Select(e => e.Employee_Id).ToList();

            var nextDate = date.AddDays(1);

            var attendanceList = await _context.Attendance
                .AsNoTracking()
                .Where(x =>
                    employeeIds.Contains(x.Employee_Id) &&
                    x.Attendance_Date >= date &&
                    x.Attendance_Date < nextDate)
                .ToListAsync();
            var leaves = await _context.EmployeeLeaves
    .AsNoTracking()
    .Where(x =>
        employeeIds.Contains(x.EmployeeId) &&
        x.Status != null &&
        x.Status.StartsWith("Approved") &&
        x.FromDate < nextDate &&
        x.ToDate >= date)
    .ToListAsync();

            var autoDeductionMap = await _context.LeaveBalanceTransactions
                .AsNoTracking()
                .Where(t =>
                    employeeIds.Contains(t.EmployeeId) &&
                    t.AttendanceDate >= date &&
                    t.AttendanceDate < nextDate &&
                    t.Source == AttendanceCalculationPolicy.AutoAttendanceSource &&
                    t.TransactionType == "Deduction" &&
                    !t.IsReversed)
                .GroupBy(t => t.EmployeeId)
                .Select(g => g.OrderByDescending(t => t.Id).First())
                .ToDictionaryAsync(t => t.EmployeeId, t => t);

            var result = new List<object>();

            foreach (var emp in employees)
            {
                var weeklyOffDays = await GetWeeklyOffDaysAsync(emp.Employee_Id);
                var att = attendanceList
                    .FirstOrDefault(x => x.Employee_Id == emp.Employee_Id);
                var approvedLeave = leaves.FirstOrDefault(l =>
     l.EmployeeId == emp.Employee_Id &&
     date >= l.FromDate.Date &&
     date <= l.ToDate.Date);

                string finalStatus;

                if (att != null)
                {
                    // ✅ Attendance has priority over leave/WFH
                    finalStatus = MapStatus(att.Status);
                }
                else if (weeklyOffDays.Contains(date.DayOfWeek))
                {
                    finalStatus = "Weekend";
                }
                else if (approvedLeave != null &&
                         string.Equals(
                             approvedLeave.ApprovedType,
                             "WFH",
                             StringComparison.OrdinalIgnoreCase))
                {
                    finalStatus = "WFH";
                }
                else if (approvedLeave != null)
                {
                    finalStatus = "On Leave";
                }
                else
                {
                    finalStatus = "Absent";
                }

                if (!string.Equals(status, "All", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(finalStatus, status, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!string.IsNullOrWhiteSpace(search))
                {
                    if (!(emp.Name?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
                          emp.Employee_Id?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
                          emp.Department?.Contains(search, StringComparison.OrdinalIgnoreCase) == true))
                    {
                        continue;
                    }
                }

                result.Add(new

                {

                    emp.Name,

                    emp.Employee_Id,

                    emp.Department,

                    Date = date.ToString("yyyy-MM-dd"),

                    Status = finalStatus,

                    CheckIn = att?.Check_In != null

            ? (DateTime?)ConvertToIST(att.Check_In.Value)

            : null,

                    CheckOut = att?.Check_Out != null

            ? (DateTime?)ConvertToIST(att.Check_Out.Value)

            : null,

                    CheckInLatitude = att?.CheckInLatitude,

                    CheckInLongitude = att?.CheckInLongitude,

                    CheckOutLatitude = att?.CheckOutLatitude,

                    CheckOutLongitude = att?.CheckOutLongitude,

                    CheckInMapUrl =

            att?.CheckInLatitude != null &&

            att?.CheckInLongitude != null

                ? $"https://www.google.com/maps/search/?api=1&query={att.CheckInLatitude},{att.CheckInLongitude}"

                : null,

                    CheckOutMapUrl =

            att?.CheckOutLatitude != null &&

            att?.CheckOutLongitude != null

                ? $"https://www.google.com/maps/search/?api=1&query={att.CheckOutLatitude},{att.CheckOutLongitude}"

                : null,
                    CheckInSelfie = _selfieStorageService.GetPresignedUrl(
    att?.CheckInSelfieUrl
),

                    CheckOutSelfie = _selfieStorageService.GetPresignedUrl(
    att?.CheckOutSelfieUrl
),

                    WorkingMinutes = att == null
        ? 0
        : att.Check_In == null
            ? 0
            : att.Check_Out == null
                ? Math.Max(
                    0,
                    Math.Min(
                        (int)(DateTime.UtcNow - att.Check_In.Value).TotalMinutes,
                        720
                    ) - att.TotalBreakMinutes
                  )
                : att.WorkingMinutes,
                    AutoDeductionDays = autoDeductionMap.TryGetValue(emp.Employee_Id, out var autoTx)
                        ? autoTx.Days
                        : 0m,
                    AutoDeductionStatus = autoDeductionMap.TryGetValue(emp.Employee_Id, out var autoTxStatus)
                        ? (autoTxStatus.PaidDaysDeducted > 0m ? "Deducted" : autoTxStatus.LopDaysDeducted > 0m ? "InsufficientBalanceLop" : null)
                        : null,
                    Hours = FormatHours(
    att == null
        ? 0
        : att.Check_In == null
            ? 0
            : att.Check_Out == null
                ? Math.Max(
                    0,
                    Math.Min(
                        (int)(DateTime.UtcNow - att.Check_In.Value).TotalMinutes,
                        720
                    ) - att.TotalBreakMinutes
                  )
                : att.WorkingMinutes
)

                });

            }

            return result;
        }
        //---------------------------------------

        // ADMIN - MONTHLY

        //---------------------------------------

        public async Task<List<AdminEmployeeAttendanceDto>> GetAllEmployeeAttendance(int month, int year)
        {
            await CheckMissingCheckouts();

            var (currentOrgId, orgEmployeeIds) = await GetCurrentOrgEmployeeContextAsync();

            if (currentOrgId.HasValue && currentOrgId.Value > 0)
            {
                if (!orgEmployeeIds.Any())
                {
                    return new List<AdminEmployeeAttendanceDto>();
                }
            }
            else if (!orgEmployeeIds.Any())
            {
                return new List<AdminEmployeeAttendanceDto>();
            }

            var employeesQuery = _context.Employees
                .AsNoTracking()
                .Where(e => e.Status != null &&
                            e.Status.Trim().ToLower() == "active" &&
                            orgEmployeeIds.Contains(e.Employee_Id));

            var employees = await employeesQuery
                .OrderBy(e => e.Employee_Id)
                .ToListAsync();

            if (!employees.Any())
            {
                return new List<AdminEmployeeAttendanceDto>();
            }

            var employeeIds = employees.Select(e => e.Employee_Id).ToList();

            var monthStart = new DateTime(
     year,
     month,
     1,
     0,
     0,
     0,
     DateTimeKind.Utc);

            var monthEnd = monthStart.AddMonths(1);

            var attendanceData = await _context.Attendance
                .AsNoTracking()
                .Where(x =>
                    employeeIds.Contains(x.Employee_Id) &&
                    x.Attendance_Date >= monthStart &&
                    x.Attendance_Date < monthEnd)
                .ToListAsync();

            var holidaysQuery = _context.Holidays
      .AsNoTracking()
      .Where(h =>
          h.Holiday_Date >= monthStart &&
          h.Holiday_Date < monthEnd);

            if (currentOrgId.HasValue && currentOrgId.Value > 0)
            {
                holidaysQuery = holidaysQuery.Where(h => h.OrganizationId == currentOrgId.Value);
            }

            var holidays = await holidaysQuery.ToListAsync();

            var leaves = await _context.EmployeeLeaves
     .AsNoTracking()
     .Where(l =>
         employeeIds.Contains(l.EmployeeId) &&
         l.Status != null &&
         l.Status.StartsWith("Approved") &&
         l.FromDate < monthEnd &&
         l.ToDate >= monthStart)
     .ToListAsync();

            var leaveSettings = await _context.LeaveSettings
                .AsNoTracking()
                .FirstOrDefaultAsync();

            int totalLeaves = leaveSettings?.MaxLeaveDays ?? 12;

            // Load all monthly balances once
            var leaveBalances = await _context.EmployeeMonthlyLeaveBalances
                .AsNoTracking()
                .Where(x => x.LeaveYear == year)
                .ToListAsync();

            var result = new List<AdminEmployeeAttendanceDto>();

            foreach (var emp in employees)
            {
                // =====================================================
                // LEAVE BALANCE UP TO SELECTED MONTH
                //
                // Example:
                // Jan = 1 credit
                // Feb = 1 credit
                // Mar = 1 credit
                //
                // If viewing March:
                // TL = 3
                // UL = leaves used from Jan-Mar
                // BL = latest RemainingLeaves
                // =====================================================

                var employeeBalances = leaveBalances
                    .Where(x =>
                        x.Employee_Id == emp.Employee_Id &&
                        x.LeaveYear == year &&
                        x.LeaveMonth <= month)
                    .OrderBy(x => x.LeaveMonth)
                    .ToList();

                // Total leaves credited/earned up to selected month
                decimal totalLeavesEarned = employeeBalances
                    .Sum(x => x.MonthlyCredit);

                // Total PAID leaves consumed up to selected month
                decimal usedLeaves = employeeBalances
                    .Sum(x => x.UsedLeaves);

                // Get latest available monthly balance
                var latestBalance = employeeBalances
                    .OrderByDescending(x => x.LeaveMonth)
                    .FirstOrDefault();

                // RemainingLeaves already includes carry forward
                decimal balanceLeaves = latestBalance?.RemainingLeaves ?? 0m;

                var weeklyOffDays = await GetWeeklyOffDaysAsync(emp.Employee_Id);
                var days = new List<AdminAttendanceDayDto>();

                // YOUR EXISTING CODE CONTINUES...

                for (int d = 1; d <= DateTime.DaysInMonth(year, month); d++)
                {
                    var date = new DateTime(year, month, d);

                    // =====================================================
                    // BEFORE EMPLOYEE JOINING DATE
                    // Show as Absent, but it will NOT count in TotalWorkingDays
                    // =====================================================
                    // =====================================================
                    // BEFORE EMPLOYEE JOINING DATE
                    // Do not show/count attendance before JoiningDate
                    // =====================================================
                    if (date.Date < emp.JoiningDate.Date)
                    {
                        days.Add(new AdminAttendanceDayDto
                        {
                            Day = d,
                            Status = "-",
                            CheckIn = null,
                            CheckOut = null,
                            WorkingMinutes = 0
                        });

                        continue;
                    }

                    // Weekend
                    if (weeklyOffDays.Contains(date.DayOfWeek))
                    {
                        days.Add(new AdminAttendanceDayDto
                        {
                            Day = d,
                            Status = "W"
                        });
                        continue;
                    }

                    // Holiday
                    var holiday = holidays.FirstOrDefault(h =>
                        h.Holiday_Date.Date == date.Date);

                    if (holiday != null)
                    {
                        days.Add(new AdminAttendanceDayDto
                        {
                            Day = d,
                            Status = "H"
                        });
                        continue;
                    }
                    // =====================================================
                    // ATTENDANCE
                    // =====================================================

                    var att = attendanceData.FirstOrDefault(x =>
                        x.Employee_Id == emp.Employee_Id &&
                        x.Attendance_Date.Date == date.Date);

                    // =====================================================
                    // APPROVED LEAVE / WFH
                    // =====================================================

                    var leave = leaves.FirstOrDefault(l =>
                        l.EmployeeId == emp.Employee_Id &&
                        date.Date >= l.FromDate.Date &&
                        date.Date <= l.ToDate.Date);

                    if (leave != null && att == null)
                    {
                        string leaveStatus =
                            string.Equals(
                                leave.ApprovedType,
                                "WFH",
                                StringComparison.OrdinalIgnoreCase)
                                ? "WFH"
                                : "OL";

                        days.Add(new AdminAttendanceDayDto
                        {
                            Day = d,
                            Status = leaveStatus,
                            CheckIn = null,
                            CheckOut = null,
                            WorkingMinutes = 0
                        });

                        continue;
                    }

                    // =====================================================
                    // ATTENDANCE
                    // =====================================================

                    //var att = attendanceData.FirstOrDefault(x =>
                    //    x.Employee_Id == emp.Employee_Id &&
                    //    x.Attendance_Date.Date == date.Date);

                    if (att != null)
                    {
                        string displayStatus = att.Status switch
                        {
                            "Present" => "P",
                            "Absent" => "A",
                            "Late" => "LT",
                            "Half Day" => "HD",
                            "Half-Day Leave" => "HD",

                            "On Leave" => "OL",
                            "OL" => "OL",

                            "WFH" => "WFH",

                            "Weekend" => "W",
                            "Holiday" => "H",
                            "LOP" => "LOP",
                            "MC" => "MC",
                            "LMC" => "LMC",

                            _ => att.Status
                        };

                        days.Add(new AdminAttendanceDayDto
                        {
                            Day = d,

                            Status = date.Date > DateTime.UtcNow.Date
                                ? "-"
                                : displayStatus,

                            CheckIn = att.Check_In != null
                                ? ConvertToIST(att.Check_In.Value)
                                : null,

                            CheckOut = att.Check_Out != null
                                ? ConvertToIST(att.Check_Out.Value)
                                : null,

                            WorkingMinutes = att.WorkingMinutes
                        });

                        continue;
                    }
                }
                // =====================================================
                // TOTAL WORKING DAYS
                // Include: P, LT, MC, LMC, HD, OL, W, H
                // Exclude: Absent/A, LOP and future "-"
                // =====================================================

                // =====================================================
                // TOTAL WORKING DAYS
                //
                // Start calculation ONLY from JoiningDate.
                //
                // Include:
                // P, LT, MC, LMC, HD, OL, W, H
                //
                // Exclude:
                // Before JoiningDate
                // A / Absent
                // LOP
                // Future "-"
                // =====================================================

                int totalWorkingDays = days.Count(x =>
                {
                    DateTime currentDate =
                        new DateTime(year, month, x.Day);

                    // ---------------------------------------------
                    // 1. DO NOT COUNT BEFORE JOINING DATE
                    // ---------------------------------------------
                    if (currentDate.Date < emp.JoiningDate.Date)
                    {
                        return false;
                    }

                    // ---------------------------------------------
                    // 2. DO NOT COUNT FUTURE DATES
                    // ---------------------------------------------
                    if (currentDate.Date > DateTime.Today)
                    {
                        return false;
                    }

                    // ---------------------------------------------
                    // 3. DO NOT COUNT ABSENT
                    // ---------------------------------------------
                    if (x.Status == "A" ||
                        x.Status == "Absent")
                    {
                        return false;
                    }

                    // ---------------------------------------------
                    // 4. DO NOT COUNT LOP
                    // ---------------------------------------------
                    if (x.Status == "LOP" ||
                        x.Status == "Loss Of Pay")
                    {
                        return false;
                    }

                    // ---------------------------------------------
                    // 5. DO NOT COUNT FUTURE PLACEHOLDER
                    // ---------------------------------------------
                    if (x.Status == "-")
                    {
                        return false;
                    }

                    // ---------------------------------------------
                    // COUNT:
                    // P, LT, MC, LMC, HD, OL, W, H
                    // ---------------------------------------------
                    return true;
                });

                result.Add(new AdminEmployeeAttendanceDto
                {
                    EmployeeId = emp.Employee_Id,
                    EmployeeName = emp.Name,

                    TL = totalLeavesEarned,
                    UL = usedLeaves,
                    BL = balanceLeaves,
                    TotalWorkingDays = totalWorkingDays,

                    Days = days
                });
            }

            return result;
        }
        //---------------------------------------

        // REQUIRED METHODS (UNCHANGED)

        //---------------------------------------

        public async Task<IActionResult> GetWeeklyAttendance(ClaimsPrincipal user)
        {
            var emp = await GetEmployeeReadOnlyAsync(user);

            if (emp == null)
                return new UnauthorizedObjectResult(new { message = "Invalid user" });

            //    await CheckMissingCheckouts();          

            var today = DateTime.UtcNow.Date;
            int diff = (7 + (today.DayOfWeek - DayOfWeek.Monday)) % 7;

            var monday = DateTime.SpecifyKind(today.AddDays(-diff), DateTimeKind.Utc);
            var weekEnd = monday.AddDays(7);

            // Attendance
            var attendances = await _context.Attendance
                .Where(a => a.Employee_Id == emp.Employee_Id &&
                            a.Attendance_Date >= monday &&
                            a.Attendance_Date < weekEnd)
                .AsNoTracking()
                .ToListAsync();

            // Holidays
            var holidaysQuery = _context.Holidays
                .Where(h => h.Holiday_Date >= monday &&
                            h.Holiday_Date < weekEnd);

            if (emp.OrganizationId.HasValue && emp.OrganizationId.Value > 0)
            {
                holidaysQuery = holidaysQuery.Where(h => h.OrganizationId == emp.OrganizationId.Value);
            }

            var holidays = await holidaysQuery
                .AsNoTracking()
                .ToListAsync();

            // Approved Leaves bounded to the requested week for index usage
            var leaves = await _context.EmployeeLeaves
                .Where(l => l.EmployeeId == emp.Employee_Id &&
                            l.Status.StartsWith("Approved") &&
                            l.FromDate < weekEnd &&
                            l.ToDate >= monday)
                .AsNoTracking()
                .ToListAsync();

            var weeklyOffDays = await GetWeeklyOffDaysAsync(emp.Employee_Id);
            var autoDeductionByDate = await _context.LeaveBalanceTransactions
                .AsNoTracking()
                .Where(t =>
                    t.EmployeeId == emp.Employee_Id &&
                    t.AttendanceDate >= monday &&
                    t.AttendanceDate < weekEnd &&
                    t.Source == AttendanceCalculationPolicy.AutoAttendanceSource &&
                    t.TransactionType == "Deduction" &&
                    !t.IsReversed)
                .ToListAsync();
            var result = new List<object>();

            for (int i = 0; i < 7; i++)
            {
                var date = monday.AddDays(i);

                // Team-specific weekly off
                if (weeklyOffDays.Contains(date.DayOfWeek))
                {
                    result.Add(new
                    {
                        Day = date.DayOfWeek.ToString(),
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "Weekend",
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"
                    });

                    continue;
                }

                // Holiday
                var holiday = holidays.FirstOrDefault(h => h.Holiday_Date.Date == date.Date);

                if (holiday != null)
                {
                    result.Add(new
                    {
                        Day = date.DayOfWeek.ToString(),
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "Holiday",
                        HolidayName = holiday.Holiday_Name,
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"
                    });

                    continue;
                }

                // Approved Leave
                // ✅ Attendance FIRST
                var att = attendances.FirstOrDefault(a =>
                    a.Attendance_Date.Date == date.Date);

                // ✅ Approved Leave
                var leave = leaves.FirstOrDefault(l =>
                    date.Date >= l.FromDate.Date &&
                    date.Date <= l.ToDate.Date);

                // ✅ Show leave ONLY when there is NO attendance
                if (leave != null && att == null)
                {
                    result.Add(new
                    {
                        Day = date.DayOfWeek.ToString(),
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "On Leave",
                        LeaveType = leave.LeaveType,
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"
                    });

                    continue;
                }

                DateTime? checkIn = null;
                DateTime? checkOut = null;

                if (att?.Check_In != null)
                    checkIn = ConvertToIST(att.Check_In.Value);

                if (att?.Check_Out != null)
                    checkOut = ConvertToIST(att.Check_Out.Value);

                var todayIst = ConvertToIST(DateTime.UtcNow).Date;

                string status;

                if (date.Date > todayIst)
                {
                    status = "-";
                }
                else if (att != null)
                {
                    status = att.Status switch
                    {
                        "Present" => "Present",
                        "Late" => "Late",
                        "Half Day" => "Half Day",
                        "Half-Day Leave" => "Half-Day Leave",
                        "OL" => "On Leave", // varsha
                        "On Leave" => "On Leave", // varsha
                        "L" => "On Leave", // varsha
                        "Leave" => "On Leave", // varsha
                        "LOP" => "Loss Of Pay",
                        "MC" => "Missed Checkout",
                        "LMC" => "Late Missed Checkout",
                        _ => att.Status
                    };
                }
                else
                {
                    status = "Absent";
                }

                string hours = "0h 0m";

                if (att != null && att.Check_In.HasValue)
                {
                    int minutes = att.Check_Out.HasValue
                        ? att.WorkingMinutes
                        : Math.Max(
                            0,
                            Math.Min(
                                (int)(DateTime.UtcNow - att.Check_In.Value).TotalMinutes,
                                720
                            ) - att.TotalBreakMinutes);

                    hours = FormatHours(minutes);
                }

                var autoTx = autoDeductionByDate
                    .Where(t => t.AttendanceDate.Date == date.Date)
                    .OrderByDescending(t => t.Id)
                    .FirstOrDefault();

                result.Add(new
                {
                    Day = date.DayOfWeek.ToString(),
                    Date = date.ToString("dd MMM yyyy"),
                    Status = status,
                    CheckIn = checkIn?.ToString("hh:mm tt"),
                    CheckOut = checkOut?.ToString("hh:mm tt"),
                    WorkingMinutes = att != null && att.Check_In.HasValue
                        ? (att.Check_Out.HasValue
                            ? att.WorkingMinutes
                            : Math.Max(0, Math.Min((int)(DateTime.UtcNow - att.Check_In.Value).TotalMinutes, 720) - att.TotalBreakMinutes))
                        : 0,
                    Hours = hours,
                    AutoDeductionDays = autoTx?.Days ?? 0m,
                    AutoDeductionStatus = autoTx != null
                        ? (autoTx.PaidDaysDeducted > 0m ? "Deducted" : autoTx.LopDaysDeducted > 0m ? "InsufficientBalanceLop" : null)
                        : null,
                    LeaveDeductionMessage = autoTx?.Reason
                });
            }

            return new OkObjectResult(result);
        }
        public async Task<IActionResult> GetPreviousWeekAttendance(ClaimsPrincipal user)

        {
            await CheckMissingCheckouts();

            var emp = await GetEmployee(user);

            if (emp == null)

                return new UnauthorizedObjectResult(new { message = "Invalid user" });

            var today = DateTime.UtcNow.Date;

            int diff = (7 + (today.DayOfWeek - DayOfWeek.Monday)) % 7;

            var currentMonday = DateTime.SpecifyKind(today.AddDays(-diff), DateTimeKind.Utc);

            var monday = currentMonday.AddDays(-7); // ✅ previous week

            var weekEnd = monday.AddDays(7);

            var attendances = await _context.Attendance

                .Where(a => a.Employee_Id == emp.Employee_Id &&

                            a.Attendance_Date >= monday &&

                            a.Attendance_Date < weekEnd)

               .AsNoTracking().ToListAsync();
            var holidaysQuery = _context.Holidays
                .Where(h =>
                    h.Holiday_Date >= monday &&
                    h.Holiday_Date < weekEnd);

            if (emp.OrganizationId.HasValue && emp.OrganizationId.Value > 0)
            {
                holidaysQuery = holidaysQuery.Where(h => h.OrganizationId == emp.OrganizationId.Value);
            }

            var holidays = await holidaysQuery
                .AsNoTracking()
                .ToListAsync();

            var weeklyOffDays = await GetWeeklyOffDaysAsync(emp.Employee_Id);
            var autoDeductionByDate = await _context.LeaveBalanceTransactions
                .AsNoTracking()
                .Where(t =>
                    t.EmployeeId == emp.Employee_Id &&
                    t.AttendanceDate >= monday &&
                    t.AttendanceDate < weekEnd &&
                    t.Source == AttendanceCalculationPolicy.AutoAttendanceSource &&
                    t.TransactionType == "Deduction" &&
                    !t.IsReversed)
                .ToListAsync();
            var result = new List<object>();


            for (int i = 0; i < 7; i++)
            {
                var date = monday.AddDays(i);

                // Team-specific weekly off
                if (weeklyOffDays.Contains(date.DayOfWeek))
                {
                    result.Add(new
                    {
                        Day = date.DayOfWeek.ToString(),
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "Weekend",
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"

                    });
                    continue;
                }

                // ✅ STEP 4: HOLIDAY CHECK
                var holiday = holidays.FirstOrDefault(h =>
       h.Holiday_Date.Date == date.Date);

                if (holiday != null)
                {
                    result.Add(new
                    {
                        Day = date.DayOfWeek.ToString(),
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "Holiday",
                        HolidayName = holiday.Holiday_Name,
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"

                    });

                    continue;
                }

                var att = attendances
                    .FirstOrDefault(a => a.Attendance_Date.Date == date.Date);

                DateTime? checkIn = att?.Check_In != null ? ConvertToIST(att.Check_In.Value) : null;
                DateTime? checkOut = att?.Check_Out != null ? ConvertToIST(att.Check_Out.Value) : null;

                result.Add(new
                {
                    Day = date.DayOfWeek.ToString(),
                    Date = date.ToString("dd MMM yyyy"),
                    Status = att != null
         ? att.Status switch
         {
             "Present" => "Present",
             "Late" => "Late",
             "Half Day" => "Half Day",
             "Half-Day Leave" => "Half-Day Leave",
             "OL" => "On Leave", // varsha
             "On Leave" => "On Leave", // varsha
             "L" => "On Leave", // varsha
             "Leave" => "On Leave", // varsha
             "LOP" => "Loss Of Pay",
             "MC" => "Missed Checkout",
             "LMC" => "Late Missed Checkout",
             _ => att.Status
         }
         : "Absent",

                    CheckIn = checkIn?.ToString("hh:mm tt"),
                    CheckOut = checkOut?.ToString("hh:mm tt"),
                    Hours = att == null
    ? "0h 0m"
    : att.Check_In == null
        ? "0h 0m"
        : FormatHours(
            att.Check_Out != null
                ? att.WorkingMinutes
                : Math.Max(
                    0,
                    Math.Min(
                        (int)(DateTime.UtcNow - att.Check_In.Value).TotalMinutes,
                        720
                    ) - att.TotalBreakMinutes
                  )
          )

                });

            }

            return new OkObjectResult(result);

        }

        // CURRENT MONTH ATTENDANCE

        public async Task<IActionResult> GetCurrentMonthAttendance(ClaimsPrincipal user)

        {
            await CheckMissingCheckouts();

            var emp = await GetEmployee(user);

            if (emp == null)

                return new UnauthorizedObjectResult(new { message = "Invalid user" });

            var today = DateTime.UtcNow;

            // ✅ First day of current month

            var startOfMonth = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc);

            // ✅ Tomorrow (to avoid time issues)

            var tomorrow = today.Date.AddDays(1);
            var employeeId = emp.Employee_Id;
            var weeklyOffDays = await GetWeeklyOffDaysAsync(employeeId);

            var attendances = await _context.Attendance

                .Where(a => a.Employee_Id == emp.Employee_Id &&

                            a.Attendance_Date >= startOfMonth &&

                            a.Attendance_Date < tomorrow)

                .AsNoTracking().ToListAsync();
            var holidaysQuery = _context.Holidays
                .AsNoTracking()
                .Where(h =>
                    h.Holiday_Date >= startOfMonth &&
                    h.Holiday_Date < tomorrow);

            if (emp.OrganizationId.HasValue && emp.OrganizationId.Value > 0)
            {
                holidaysQuery = holidaysQuery.Where(h => h.OrganizationId == emp.OrganizationId.Value);
            }

            var holidays = await holidaysQuery.ToListAsync();
            var leaves = await _context.EmployeeLeaves
    .AsNoTracking()
    .Where(l =>
        l.EmployeeId == employeeId &&
        l.Status.StartsWith("Approved") &&
        l.FromDate < tomorrow &&
        l.ToDate >= startOfMonth)
    .ToListAsync();
            var totalDays = DateTime.DaysInMonth(today.Year, today.Month);

            var result = new List<object>();

            for (int day = 1; day <= totalDays; day++)

            {

                var date = DateTime.SpecifyKind(

    new DateTime(today.Year, today.Month, day),

    DateTimeKind.Utc

);

                // ✅ Weekend check

                if (weeklyOffDays.Contains(date.DayOfWeek))

                {

                    result.Add(new
                    {
                        Day = date.DayOfWeek.ToString(),
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "Weekend",
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"

                    });
                    continue;

                }

                // ✅ Holiday check

                var holiday = holidays.FirstOrDefault(h =>
     h.Holiday_Date.Date == date.Date);

                if (holiday != null)
                {
                    result.Add(new
                    {
                        Day = date.DayOfWeek.ToString(),
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "Holiday",
                        HolidayName = holiday.Holiday_Name,
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"
                    });

                    continue;
                }

                // ✅ Leave check

                // ✅ Attendance check FIRST
                var att = attendances
                    .FirstOrDefault(a => a.Attendance_Date.Date == date.Date);

                var leave = leaves.FirstOrDefault(l =>
        date.Date >= l.FromDate.Date &&
        date.Date <= l.ToDate.Date);

                // Show leave ONLY when there is NO attendance record
                if (leave != null && att == null)
                {
                    result.Add(new
                    {
                        Day = date.Day,
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "OL",
                        LeaveType = leave.LeaveType,
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"
                    });

                    continue;
                }
                DateTime? checkIn = null;

                DateTime? checkOut = null;

                if (att?.Check_In != null)

                    checkIn = ConvertToIST(att.Check_In.Value);

                if (att?.Check_Out != null)

                    checkOut = ConvertToIST(att.Check_Out.Value);

                result.Add(new
                {
                    Day = day,
                    Status = date.Date > DateTime.UtcNow.Date
    ? "-"
    : (att != null
        ? (att.Status == "Half Day" || att.Status == "Half-Day Leave" ? "HD"
          : att.Status == "Present" ? "P"
          : att.Status == "Late" ? "LT"
          : att.Status == "On Leave" || att.Status == "Leave" || att.Status == "L" ? "OL" // varsha
          : att.Status)
        : "A"),

                    CheckIn = checkIn?.ToString("hh:mm tt"),
                    CheckOut = checkOut?.ToString("hh:mm tt"),

                    Hours = att != null
           ? FormatHours(att.WorkingMinutes)
           : "0h 0m"


                });

            }

            return new OkObjectResult(result);

        }

        //PREVIOUS MONTH

        public async Task<IActionResult> GetPreviousMonthAttendance(ClaimsPrincipal user)

        {
            await CheckMissingCheckouts();

            var emp = await GetEmployee(user);

            if (emp == null)

                return new UnauthorizedObjectResult(new { message = "Invalid user" });

            var today = DateTime.UtcNow;

            var firstDayCurrentMonth = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc);

            var lastMonthEnd = firstDayCurrentMonth.AddDays(-1);

            var lastMonthStart = new DateTime(lastMonthEnd.Year, lastMonthEnd.Month, 1, 0, 0, 0, DateTimeKind.Utc);

            var employeeId = emp.Employee_Id;
            var weeklyOffDays = await GetWeeklyOffDaysAsync(employeeId);

            var attendances = await _context.Attendance
                .Where(a => a.Employee_Id == employeeId &&
                            a.Attendance_Date >= lastMonthStart &&
                            a.Attendance_Date <= lastMonthEnd)
                .AsNoTracking()
                .ToListAsync();

            var leaves = await _context.EmployeeLeaves
                .AsNoTracking()
                .Where(l =>
                    l.EmployeeId == employeeId &&
                    l.Status.StartsWith("Approved") &&
                    l.FromDate < firstDayCurrentMonth &&
                    l.ToDate >= lastMonthStart)
                .ToListAsync();

            var holidaysQuery = _context.Holidays
                .AsNoTracking()
                .Where(h =>
                    h.Holiday_Date >= lastMonthStart &&
                    h.Holiday_Date < firstDayCurrentMonth);

            if (emp.OrganizationId.HasValue && emp.OrganizationId.Value > 0)
            {
                holidaysQuery = holidaysQuery.Where(h => h.OrganizationId == emp.OrganizationId.Value);
            }

            var holidays = await holidaysQuery.ToListAsync();

            var totalDays = DateTime.DaysInMonth(
                lastMonthStart.Year,
                lastMonthStart.Month);


            var result = new List<object>();

            for (int day = 1; day <= totalDays; day++)
            {
                var date = DateTime.SpecifyKind(
                    new DateTime(lastMonthStart.Year, lastMonthStart.Month, day),
                    DateTimeKind.Utc
                );

                // ✅ Weekend
                if (weeklyOffDays.Contains(date.DayOfWeek))
                {
                    result.Add(new
                    {
                        Day = date.DayOfWeek.ToString(),
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "Weekend",
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"
                    });
                    continue;
                }

                // ✅ Holiday
                var holiday = holidays.FirstOrDefault(h =>
    h.Holiday_Date.Date == date.Date);
                if (holiday != null)
                {
                    result.Add(new
                    {
                        Day = date.DayOfWeek.ToString(),
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "Holiday",
                        HolidayName = holiday.Holiday_Name,
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"
                    });


                    continue;
                }

                // ✅ Leave
                // ✅ Attendance check FIRST
                var att = attendances
                    .FirstOrDefault(a => a.Attendance_Date.Date == date.Date);

                // ✅ Leave check
                var leave = leaves.FirstOrDefault(l =>
    date.Date >= l.FromDate.Date &&
    date.Date <= l.ToDate.Date);

                // ✅ Show leave ONLY when there is NO attendance record
                if (leave != null && att == null)
                {
                    result.Add(new
                    {
                        Day = date.Day,
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "OL",
                        LeaveType = leave.LeaveType,
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"
                    });

                    continue;
                }

                DateTime? checkIn = att?.Check_In != null ? ConvertToIST(att.Check_In.Value) : null;
                DateTime? checkOut = att?.Check_Out != null ? ConvertToIST(att.Check_Out.Value) : null;

                result.Add(new
                {
                    Day = day,
                    Status = date.Date > DateTime.UtcNow.Date
    ? "-"
    : (att != null
        ? (att.Status == "Half Day" || att.Status == "Half-Day Leave" ? "HD"
          : att.Status == "Present" ? "P"
          : att.Status == "Late" ? "LT"
          : att.Status == "On Leave" || att.Status == "Leave" || att.Status == "L" ? "OL" // varsha
          : att.Status)
        : "A"),
                    CheckIn = checkIn?.ToString("hh:mm tt"),
                    CheckOut = checkOut?.ToString("hh:mm tt"),

                    Hours = att != null
            ? FormatHours(att.WorkingMinutes)
            : "0h 0m",


                });
            }

            return new OkObjectResult(result);

        }

        public async Task CheckMissedCheckIns()
        {
            await Task.CompletedTask;
        }


        public async Task CheckMissingCheckouts()
        {
            var istNow = ConvertToIST(DateTime.UtcNow);
            var today = istNow.Date;

            // Step 1: Find records where checkout is missing.
            var pendingRecords = await _context.Attendance
                .Where(a =>
                    a.Check_In != null &&
                    a.Check_Out == null &&
                    (a.Status == "Present" || a.Status == "Late") &&
                    a.Attendance_Date < today)
                .OrderBy(a => a.Employee_Id)
                .ThenBy(a => a.Attendance_Date)
                .ToListAsync();

            bool changed = false;

            // Step 2: Convert eligible missing checkouts into MC/LMC.
            foreach (var attendance in pendingRecords)
            {
                var attendanceDate = attendance.Attendance_Date.Date;

                var shift = await GetApplicableShiftAsync(
                    attendance.Employee_Id);

                var emp = await _context.Employees
                    .AsNoTracking()
                    .Where(e => e.Employee_Id == attendance.Employee_Id)
                    .Select(e => new { e.OrganizationId })
                    .FirstOrDefaultAsync();

                var settings = GetAttendanceSettings(emp?.OrganizationId);

                TimeSpan checkoutTime;
                int graceMinutes;

                if (shift != null)
                {
                    checkoutTime = shift.EndTime;
                    graceMinutes = shift.GraceTimeMinutes;
                }
                else
                {
                    checkoutTime = settings?.CheckoutTime
                        ?? TimeSpan.FromHours(18);

                    graceMinutes = 0;
                }

                bool isNightShift = shift != null &&
                    (shift.IsNightShift || shift.ShiftEndNextDay == 1);

                DateTime cutoffTimeIst = isNightShift
                    ? attendanceDate.AddDays(1)
                        .Add(checkoutTime)
                        .AddMinutes(graceMinutes)
                    : attendanceDate
                        .Add(checkoutTime)
                        .AddMinutes(graceMinutes);

                if (istNow < cutoffTimeIst)
                    continue;

                if (attendance.Status == "Present")
                {
                    attendance.Status = "MC";
                    changed = true;
                }
                else if (attendance.Status == "Late")
                {
                    attendance.Status = "LMC";
                    changed = true;
                }
            }

            // Save MC/LMC changes before calculating consecutive records.
            if (changed)
            {
                await _context.SaveChangesAsync();
            }

            // Step 3: Get employees having missed checkout records.
            var employeeIds = await _context.Attendance
                .Where(a =>
                    a.Attendance_Date < today &&
                    a.Check_In != null &&
                    a.Check_Out == null &&
                    (a.Status == "MC" ||
                     a.Status == "LMC" ||
                     a.Status == "LOP"))
                .Select(a => a.Employee_Id)
                .Distinct()
                .ToListAsync();

            // Step 4: Calculate consecutive missed checkouts employee-wise.
            foreach (var employeeId in employeeIds)
            {
                var attendanceRecords = await _context.Attendance
                    .Where(a =>
                        a.Employee_Id == employeeId &&
                        a.Attendance_Date < today)
                    .OrderBy(a => a.Attendance_Date)
                    .ToListAsync();

                int consecutiveMissedCheckouts = 0;

                foreach (var attendance in attendanceRecords)
                {
                    // A valid checkout resets the consecutive count.
                    if (attendance.Check_Out != null)
                    {
                        consecutiveMissedCheckouts = 0;
                        continue;
                    }

                    bool isMissedCheckout =
                        attendance.Check_In != null &&
                        (attendance.Status == "MC" ||
                         attendance.Status == "LMC" ||
                         attendance.Status == "LOP");

                    if (isMissedCheckout)
                    {
                        consecutiveMissedCheckouts++;

                        // Third and subsequent missed checkouts become LOP.
                        if (consecutiveMissedCheckouts >= 3 &&
                            attendance.Status != "LOP")
                        {
                            attendance.Status = "LOP";
                            changed = true;
                        }
                    }
                    else
                    {
                        // Absent, Leave, Holiday, Week Off, etc. reset the count.
                        consecutiveMissedCheckouts = 0;
                    }
                }
            }

            // Step 5: Save final LOP changes.
            if (changed)
            {
                await _context.SaveChangesAsync();
            }
        }
        public async Task<object> GetTodayStats()
        {
            await CheckMissingCheckouts();

            var today = DateTime.UtcNow.Date;
            var tomorrow = today.AddDays(1);

            // 🔥 Tenant-scoped employee context
            var (orgId, tenantEmployeeIds) = await GetCurrentOrgEmployeeContextAsync();
            var totalEmployees = tenantEmployeeIds.Count;

            if (totalEmployees == 0)
            {
                return new
                {
                    TotalEmployees = 0,
                    Present = 0,
                    Late = 0,
                    MissedCheckout = 0,
                    LOP = 0,
                    Absent = 0
                };
            }

            var statusCounts = await _context.Attendance
                .AsNoTracking()
                .Where(a =>
                    tenantEmployeeIds.Contains(a.Employee_Id) &&
                    a.Attendance_Date >= today &&
                    a.Attendance_Date < tomorrow)
                .GroupBy(a => a.Status)
                .Select(g => new
                {
                    Status = g.Key,
                    Count = g.Count()
                })
                .ToListAsync();

            var presentCount = statusCounts
                .Where(x => x.Status == "Present")
                .Select(x => x.Count)
                .FirstOrDefault();

            var lateCount = statusCounts
                .Where(x => x.Status == "Late")
                .Select(x => x.Count)
                .FirstOrDefault();

            var missedCheckoutCount = statusCounts
                .Where(x => x.Status == "MC")
                .Select(x => x.Count)
                .FirstOrDefault();

            var lopCount = statusCounts
                .Where(x => x.Status == "LOP")
                .Select(x => x.Count)
                .FirstOrDefault();

            var absentCount = totalEmployees -
                (presentCount + lateCount + missedCheckoutCount + lopCount);

            if (absentCount < 0) absentCount = 0;

            return new
            {
                TotalEmployees = totalEmployees,
                Present = presentCount,
                Late = lateCount,
                MissedCheckout = missedCheckoutCount,
                LossOfPay = lopCount,
                Absent = absentCount
            };
        }

        public async Task<IActionResult> GetMonthAttendance(
    ClaimsPrincipal user,
    int month,
    int year)
        {
            var emp = await GetEmployee(user);
            if (emp == null)
                return new UnauthorizedObjectResult(new { message = "Invalid user" });

            var employeeId = emp.Employee_Id;
            var weeklyOffDays = await GetWeeklyOffDaysAsync(employeeId);

            var daysInMonth = DateTime.DaysInMonth(year, month);
            var monthStart = new DateTime(
    year,
    month,
    1,
    0,
    0,
    0,
    DateTimeKind.Utc);

            var monthEnd = monthStart.AddMonths(1);

            var attendances = await _context.Attendance
                .AsNoTracking()
                .Where(a =>
                    a.Employee_Id == employeeId &&
                    a.Attendance_Date >= monthStart &&
                    a.Attendance_Date < monthEnd)
                .ToListAsync();

            var holidaysQuery = _context.Holidays
                .AsNoTracking()
                .Where(h =>
                    h.Holiday_Date >= monthStart &&
                    h.Holiday_Date < monthEnd);

            if (emp.OrganizationId.HasValue && emp.OrganizationId.Value > 0)
            {
                holidaysQuery = holidaysQuery.Where(h => h.OrganizationId == emp.OrganizationId.Value);
            }

            var holidays = await holidaysQuery.ToListAsync();

            var leaves = await _context.EmployeeLeaves
                .AsNoTracking()
                .Where(l =>
                    l.EmployeeId == employeeId &&
                    l.Status == "Approved" &&
                    l.FromDate < monthEnd &&
                    l.ToDate >= monthStart)
                .ToListAsync();

            var result = new List<object>();

            for (int i = 1; i <= daysInMonth; i++)
            {
                var date = DateTime.SpecifyKind(
    new DateTime(year, month, i),
    DateTimeKind.Utc
);

                // ✅ WEEKEND
                if (weeklyOffDays.Contains(date.DayOfWeek))
                {
                    result.Add(new
                    {
                        Day = i,
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "W",
                        HolidayName = (string?)null,
                        LeaveType = (string?)null,
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"
                    });
                    continue;
                }

                // ✅ HOLIDAY
                var holiday = holidays.FirstOrDefault(h =>
     h.Holiday_Date.Date == date.Date);

                if (holiday != null)
                {
                    result.Add(new
                    {
                        Day = i,
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "H",
                        HolidayName = holiday.Holiday_Name,
                        LeaveType = (string?)null,
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"
                    });
                    continue;
                }

                // ✅ LEAVE
                // ✅ ATTENDANCE FIRST
                var att = attendances.FirstOrDefault(a =>
     a.Attendance_Date.Date == date.Date);

                // ✅ LEAVE
                var leave = leaves.FirstOrDefault(l =>
    date >= l.FromDate &&
    date <= l.ToDate);

                // ✅ Show leave ONLY when there is NO attendance
                if (leave != null && att == null)
                {
                    result.Add(new
                    {
                        Day = i,
                        Date = date.ToString("dd MMM yyyy"),
                        Status = "OL",
                        HolidayName = (string?)null,
                        LeaveType = leave.LeaveType,
                        CheckIn = (string?)null,
                        CheckOut = (string?)null,
                        Hours = "0h 0m"
                    });

                    continue;
                }
                DateTime? checkIn = null;
                DateTime? checkOut = null;

                if (att?.Check_In != null)
                    checkIn = ConvertToIST(att.Check_In.Value);

                if (att?.Check_Out != null)
                    checkOut = ConvertToIST(att.Check_Out.Value);

                result.Add(new
                {
                    Day = i,
                    Date = date.ToString("dd MMM yyyy"),
                    Status = date.Date > DateTime.UtcNow.Date
    ? "-"
    : (att != null
        ? (att.Status == "Half Day" || att.Status == "Half-Day Leave" ? "HD"
          : att.Status == "Present" ? "P"
          : att.Status == "Late" ? "P"
          : att.Status == "On Leave" || att.Status == "Leave" || att.Status == "L" ? "OL" // varsha
          : att.Status)
        : "A"),
                    HolidayName = (string?)null,
                    LeaveType = (string?)null,
                    CheckIn = checkIn?.ToString("hh:mm tt"),
                    CheckOut = checkOut?.ToString("hh:mm tt"),
                    Hours = att != null ? FormatHours(att.WorkingMinutes) : "0h 0m"
                });
            }

            return new OkObjectResult(result);
        }


        public async Task<object> GetYearlySummary(int year)
        {
            await CheckMissingCheckouts();

            var startDate = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var endDate = startDate.AddYears(1);

            // 🔥 Tenant-scoped employee context
            var (orgId, tenantEmployeeIds) = await GetCurrentOrgEmployeeContextAsync();
            var totalEmployees = tenantEmployeeIds.Count;

            // Load attendance strictly for this organization's employees
            var attendance = totalEmployees > 0
                ? await _context.Attendance
                    .AsNoTracking()
                    .Where(a =>
                        tenantEmployeeIds.Contains(a.Employee_Id) &&
                        a.Attendance_Date >= startDate &&
                        a.Attendance_Date < endDate)
                    .ToListAsync()
                : new List<Attendance>();

            var result = new List<object>();

            for (int month = 1; month <= 12; month++)
            {
                var monthStart = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
                var monthEnd = monthStart.AddMonths(1);

                var monthAttendance = attendance
                    .Where(a =>
                        a.Attendance_Date >= monthStart &&
                        a.Attendance_Date < monthEnd)
                    .ToList();

                var presentCount = monthAttendance.Count(a => a.Status == "Present");
                var lateCount = monthAttendance.Count(a => a.Status == "Late");
                var workingDays = DateTime.DaysInMonth(year, month);
                var totalExpected = totalEmployees * workingDays;
                var absentCount = totalExpected - (presentCount + lateCount);
                if (absentCount < 0) absentCount = 0;

                result.Add(new
                {
                    Month = monthStart.ToString("MMMM"),
                    Present = presentCount,
                    Late = lateCount,
                    Absent = absentCount
                });
            }

            return result;
        }

        public async Task<IActionResult> AdminUpdateAttendance(
       ClaimsPrincipal user,
       string employeeId,
       DateTime date,
       DateTime? checkIn,
       DateTime? checkOut)
        {
            if (string.IsNullOrWhiteSpace(employeeId))
                return new BadRequestObjectResult(new { message = "Employee ID is required." });

            employeeId = employeeId.Trim();

            var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();
            var roleClaim = user.FindFirst(ClaimTypes.Role)?.Value?.Trim();
            bool isSuperAdmin = string.Equals(roleClaim, "SuperAdmin", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(user.FindFirst("SuperAdminId")?.Value);

            Admin? admin = null;
            if (!string.IsNullOrWhiteSpace(email))
            {
                admin = await _context.Admins
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Email.ToLower() == email);
            }

            if (admin == null)
            {
                var adminIdClaim = user.FindFirst("AdminId")?.Value;
                if (!string.IsNullOrWhiteSpace(adminIdClaim) && int.TryParse(adminIdClaim, out int aid) && aid > 0)
                {
                    admin = await _context.Admins.AsNoTracking().FirstOrDefaultAsync(a => a.Id == aid);
                }
            }

            Employee? callerEmployee = null;
            int? callerOrgId = admin?.OrganizationId ?? CurrentUserHelper.GetOrganizationId(user);
            bool hasHrEditPermission = false;

            if (admin == null && !isSuperAdmin)
            {
                var callerEmpId = CurrentUserHelper.GetEmployeeId(user);
                if (!string.IsNullOrWhiteSpace(callerEmpId))
                {
                    callerEmployee = await _context.Employees
                        .AsNoTracking()
                        .FirstOrDefaultAsync(e => e.Employee_Id == callerEmpId);
                }
                else if (!string.IsNullOrWhiteSpace(email))
                {
                    callerEmployee = await _context.Employees
                        .AsNoTracking()
                        .FirstOrDefaultAsync(e => e.Email != null && e.Email.ToLower() == email);
                }

                if (_permissionService != null)
                {
                    hasHrEditPermission = await _permissionService.HasModulePermission(user, "Attendance", "Edit");
                }

                if (!hasHrEditPermission)
                {
                    return new ObjectResult(new { message = "Only Admins or authorized HR users can update attendance." })
                    {
                        StatusCode = StatusCodes.Status403Forbidden
                    };
                }

                callerOrgId ??= callerEmployee?.OrganizationId;
            }

            // Verify employee exists and belongs to caller's organization (strict tenant isolation)
            var targetEmployee = await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Employee_Id == employeeId);

            if (targetEmployee == null ||
                (!isSuperAdmin && callerOrgId.HasValue && callerOrgId.Value > 0 && targetEmployee.OrganizationId != callerOrgId.Value))
            {
                return new ObjectResult(new { message = "Employee not found in your organization." })
                {
                    StatusCode = StatusCodes.Status403Forbidden
                };
            }

            // If non-Admin employee caller is branch-scoped, enforce branch isolation
            if (admin == null && !isSuperAdmin && callerEmployee != null)
            {
                if (!string.IsNullOrWhiteSpace(callerEmployee.Branch_Id) &&
                    !string.IsNullOrWhiteSpace(targetEmployee.Branch_Id) &&
                    !string.Equals(callerEmployee.Branch_Id, targetEmployee.Branch_Id, StringComparison.OrdinalIgnoreCase))
                {
                    return new ObjectResult(new { message = "You can only update attendance for employees in your branch." })
                    {
                        StatusCode = StatusCodes.Status403Forbidden
                    };
                }
            }

            // Future date validation
            if (date.Date > DateTime.UtcNow.Date)
                return new BadRequestObjectResult(new { message = "Cannot mark future attendance" });

            // Team-specific weekly off validation
            var weeklyOffDays = await GetWeeklyOffDaysAsync(employeeId);
            if (weeklyOffDays.Contains(date.DayOfWeek))
            {
                return new BadRequestObjectResult(new { message = "Weekend attendance cannot be updated" });
            }

            var utcDate = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);

            // Holiday validation
            int? orgFilterId = isSuperAdmin ? targetEmployee.OrganizationId : callerOrgId;
            var isHoliday = await _context.Holidays
                .AnyAsync(h => h.Holiday_Date.Date == utcDate.Date &&
                    (!orgFilterId.HasValue || orgFilterId.Value == 0 || h.OrganizationId == orgFilterId.Value));
            if (isHoliday)
                return new BadRequestObjectResult(new { message = "Holiday attendance cannot be updated" });

            var istZone = TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");

            DateTime? checkInUtc = null;
            DateTime? checkOutUtc = null;

            if (checkIn != null && checkIn.Value.TimeOfDay == TimeSpan.Zero)
                return new BadRequestObjectResult(new { message = "Invalid check-in time" });

            if (checkOut != null && checkOut.Value.TimeOfDay == TimeSpan.Zero)
                return new BadRequestObjectResult(new { message = "Invalid check-out time" });

            if (checkIn != null)
            {
                checkInUtc = TimeZoneInfo.ConvertTimeToUtc(
                    DateTime.SpecifyKind(checkIn.Value, DateTimeKind.Unspecified),
                    istZone);
            }

            if (checkOut != null)
            {
                checkOutUtc = TimeZoneInfo.ConvertTimeToUtc(
                    DateTime.SpecifyKind(checkOut.Value, DateTimeKind.Unspecified),
                    istZone);
            }

            var shift = await GetApplicableShiftAsync(employeeId);
            bool isNightShift = shift != null && (shift.IsNightShift || shift.ShiftEndNextDay == 1);

            // Overnight shift correction: roll checkout forward by 1 day when times share the same calendar date
            if (isNightShift && checkInUtc != null && checkOutUtc != null && checkOutUtc < checkInUtc &&
                checkIn!.Value.Date == checkOut!.Value.Date)
            {
                checkOutUtc = checkOutUtc.Value.AddDays(1);
            }

            if (checkInUtc != null &&
                checkOutUtc != null &&
                checkOutUtc < checkInUtc)
            {
                return new BadRequestObjectResult(new { message = "Check-out cannot be before check-in" });
            }

            string actor = admin?.Email
                ?? callerEmployee?.Employee_Id
                ?? email
                ?? "Admin";

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync<IActionResult>(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();

                var attendance = await _context.Attendance
                    .FirstOrDefaultAsync(a =>
                        a.Employee_Id == employeeId &&
                        a.Attendance_Date >= utcDate &&
                        a.Attendance_Date < utcDate.AddDays(1));

                string? previousStatus = attendance?.Status;

                if (attendance == null)
                {
                    attendance = new Attendance
                    {
                        Employee_Id = employeeId,
                        Attendance_Date = utcDate
                    };

                    _context.Attendance.Add(attendance);
                }

                attendance.Check_In = checkInUtc;
                attendance.Check_Out = checkOutUtc;

                AutoLeaveDeductionResultDto deductionResult = new()
                {
                    Outcome = "NoAction",
                    Message = "No leave balance adjustment required."
                };

                if (attendance.Check_In != null &&
                    attendance.Check_Out != null)
                {
                    var breakLogs = attendance.Id > 0
                        ? await _context.BreakLogs
                            .AsNoTracking()
                            .Where(b => b.AttendanceId == attendance.Id)
                            .Select(b => new ValueTuple<DateTime, DateTime?, int>(b.BreakStart, b.BreakEnd, b.BreakMinutes))
                            .ToListAsync()
                        : new List<(DateTime, DateTime?, int)>();

                    int effectiveBreakMinutes = AttendanceCalculationPolicy.ResolveEffectiveBreakMinutes(
                        attendance.TotalBreakMinutes,
                        breakLogs);

                    int minutes = AttendanceCalculationPolicy.CalculateWorkingMinutes(
                        attendance.Check_In.Value,
                        attendance.Check_Out.Value,
                        effectiveBreakMinutes,
                        excludeBreaks: true);

                    attendance.WorkingMinutes = minutes;
                    attendance.TotalBreakMinutes = effectiveBreakMinutes;
                    attendance.Status = AttendanceCalculationPolicy.DetermineStatus(
                        minutes,
                        previousStatus,
                        preserveLateOnSufficientHours: false);

                    await _context.SaveChangesAsync();

                    deductionResult = await _leaveBalanceService.ReconcileAutoHalfDayLeaveAsync(
                        employeeId,
                        attendance.Attendance_Date,
                        attendance.Id,
                        previousStatus,
                        attendance.Status,
                        actor: actor,
                        saveChanges: false);

                    if (deductionResult.Outcome == "Deducted" || deductionResult.Outcome == "InsufficientBalanceLop")
                    {
                        _context.UserNotifications.Add(new UserNotification
                        {
                            Employee_Id = employeeId,
                            Title = "Attendance Updated — Half-Day Leave",
                            Message = $"Your attendance for {attendance.Attendance_Date:dd MMM yyyy} ({FormatHours(attendance.WorkingMinutes)}) was updated to Half-Day Leave. {deductionResult.Message}",
                            IsRead = false,
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                    else if (deductionResult.Reversed)
                    {
                        _context.UserNotifications.Add(new UserNotification
                        {
                            Employee_Id = employeeId,
                            Title = "Attendance Corrected — Leave Deduction Reversed",
                            Message = $"Your attendance for {attendance.Attendance_Date:dd MMM yyyy} ({FormatHours(attendance.WorkingMinutes)}) was updated to {attendance.Status}. {deductionResult.Message}",
                            IsRead = false,
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                }
                else if (attendance.Check_In != null &&
                         attendance.Check_Out == null)
                {
                    attendance.WorkingMinutes = 0;
                    attendance.Status = AttendanceCalculationPolicy.PresentStatus;
                    await _context.SaveChangesAsync();

                    deductionResult = await _leaveBalanceService.ReconcileAutoHalfDayLeaveAsync(
                        employeeId,
                        attendance.Attendance_Date,
                        attendance.Id,
                        previousStatus,
                        attendance.Status,
                        actor: actor,
                        saveChanges: false);
                }
                else
                {
                    attendance.WorkingMinutes = 0;
                    attendance.Status = "Absent";
                    await _context.SaveChangesAsync();

                    deductionResult = await _leaveBalanceService.ReconcileAutoHalfDayLeaveAsync(
                        employeeId,
                        attendance.Attendance_Date,
                        attendance.Id,
                        previousStatus,
                        attendance.Status,
                        actor: actor,
                        saveChanges: false);
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                if (_auditLogService != null)
                {
                    await _auditLogService.LogActionAsync(
                        action: deductionResult.Reversed
                            ? "AttendanceCorrectionDeductionReversed"
                            : deductionResult.Outcome is "Deducted" or "InsufficientBalanceLop"
                                ? "AttendanceCorrectionHalfDayDeduction"
                                : "AttendanceCorrection",
                        module: "Attendance",
                        entityName: "Attendance",
                        entityId: attendance.Id.ToString(),
                        description: $"Admin/HR updated attendance for {employeeId} on {utcDate:yyyy-MM-dd}: '{previousStatus}' -> '{attendance.Status}' ({FormatHours(attendance.WorkingMinutes)}). Leave outcome: {deductionResult.Outcome}.",
                        oldValues: new { Status = previousStatus },
                        newValues: new
                        {
                            Status = attendance.Status,
                            WorkingMinutes = attendance.WorkingMinutes,
                            LeaveDeduction = deductionResult
                        },
                        statusCode: 200,
                        user: user);
                }

                return new OkObjectResult(new
                {
                    message = "Attendance updated successfully.",
                    Status = attendance.Status,
                    WorkingMinutes = attendance.WorkingMinutes,
                    WorkingHours = FormatHours(attendance.WorkingMinutes),
                    BreakMinutes = attendance.TotalBreakMinutes,
                    PreviousStatus = previousStatus,
                    LeaveDeduction = deductionResult
                });
            });
        }
        //ATTENDANCE SUMMARY

        public async Task<AttendanceSummaryDto> GetMonthlyAttendanceSummary(
     string employeeId,
     int month,
     int year,
     DateTime? calculationFromDate = null)
        {
            var weeklyOffDays = await GetWeeklyOffDaysAsync(employeeId);
            // ==========================================
            // MONTH RANGE
            // ==========================================

            var monthStart = new DateTime(
                year,
                month,
                1,
                0,
                0,
                0,
                DateTimeKind.Utc);

            var monthEnd = monthStart.AddMonths(1);

            // ==========================================
            // CALCULATION START DATE
            // ==========================================

            var start = monthStart;

            if (calculationFromDate.HasValue)
            {
                var joiningDate =
                    calculationFromDate.Value.Date;

                if (joiningDate > monthStart.Date &&
                    joiningDate < monthEnd.Date)
                {
                    start = new DateTime(
                        joiningDate.Year,
                        joiningDate.Month,
                        joiningDate.Day,
                        0,
                        0,
                        0,
                        DateTimeKind.Utc);
                }
            }

            var end = monthEnd;

            // ==========================================
            // ATTENDANCE
            // ==========================================

            var attendances = await _context.Attendance
                .AsNoTracking()
                .Where(a =>
                    a.Employee_Id == employeeId &&
                    a.Attendance_Date >= start &&
                    a.Attendance_Date < end)
                .Select(a => new
                {
                    a.Attendance_Date,
                    a.Status
                })
                .ToListAsync();

            var attendanceLookup = attendances
                .GroupBy(a => a.Attendance_Date.Date)
                .ToDictionary(
                    g => g.Key,
                    g => g.First());

            // ==========================================
            // HOLIDAYS
            // ==========================================

            var emp = await _context.Employees.AsNoTracking()
                .Where(e => e.Employee_Id == employeeId)
                .Select(e => new { e.OrganizationId })
                .FirstOrDefaultAsync();

            var holidayQuery = _context.Holidays
                .AsNoTracking()
                .Where(h =>
                    h.Holiday_Date >= start &&
                    h.Holiday_Date < end);

            if (emp?.OrganizationId.HasValue == true && emp.OrganizationId.Value > 0)
            {
                holidayQuery = holidayQuery.Where(h => h.OrganizationId == emp.OrganizationId.Value);
            }

            var holidaySet =
                (
                    await holidayQuery
                        .Select(h => h.Holiday_Date.Date)
                        .ToListAsync()
                ).ToHashSet();

            // ==========================================
            // COUNTERS
            // ==========================================

            decimal present = 0;
            decimal halfDays = 0;

            int paidLeaveDays = 0;
            int absent = 0;
            int lopDays = 0;
            int weekendDays = 0;
            int holidayDays = 0;

            // ==========================================
            // CALCULATION DATE RANGE
            // ==========================================

            var calculationStartDate =
                start.Date;

            var calculationEndDate =
                end.Date.AddDays(-1);

            var today =
                DateTime.UtcNow.Date;

            // Current month
            // Calculate only up to today
            if (month == today.Month &&
                year == today.Year &&
                today < calculationEndDate)
            {
                calculationEndDate = today;
            }

            int totalDays =
                (calculationEndDate -
                 calculationStartDate).Days + 1;

            if (totalDays < 0)
            {
                totalDays = 0;
            }

            // Active automatic half-day deductions for this month (so paid 0.5-day deductions aren't double-penalized as LOP)
            var paidAutoDeductionDates = await _context.LeaveBalanceTransactions
                .AsNoTracking()
                .Where(t =>
                    t.EmployeeId == employeeId &&
                    t.LeaveYear == year &&
                    t.LeaveMonth == month &&
                    t.Source == AttendanceCalculationPolicy.AutoAttendanceSource &&
                    t.TransactionType == "Deduction" &&
                    !t.IsReversed &&
                    t.PaidDaysDeducted > 0m)
                .Select(t => t.AttendanceDate.Date)
                .ToListAsync();
            var paidAutoDeductionDateSet = paidAutoDeductionDates.ToHashSet();

            // ==========================================
            // CALCULATE ATTENDANCE
            // ==========================================

            for (
                var date = calculationStartDate;
                date <= calculationEndDate;
                date = date.AddDays(1))
            {
                // ==========================================
                // WEEKEND
                // ==========================================

                if (weeklyOffDays.Contains(date.DayOfWeek))
                {
                    weekendDays++;
                    continue;
                }

                // ==========================================
                // HOLIDAY
                // ==========================================

                if (holidaySet.Contains(date.Date))
                {
                    holidayDays++;
                    continue;
                }

                // ==========================================
                // ATTENDANCE
                // ==========================================

                if (attendanceLookup.TryGetValue(
                        date.Date,
                        out var att))
                {
                    switch (att.Status)
                    {
                        case "Present":
                        case "P":
                        case "Late":

                            present++;
                            break;

                        case "OL":

                            present++;
                            paidLeaveDays++;
                            break;

                        case "Half Day":
                        case "Half-Day Leave":

                            present += 0.5m;
                            halfDays += 0.5m;

                            if (paidAutoDeductionDateSet.Contains(date.Date))
                            {
                                // Other 0.5 day was deducted from paid leave balance; do not also mark as LOP.
                                present += 0.5m;
                            }
                            else
                            {
                                absent++;
                                lopDays++;
                            }

                            break;

                        case "LOP":
                        case "Absent":
                        case "A":
                        case "MC":
                        case "LMC":

                            absent++;
                            lopDays++;

                            break;

                        default:

                            absent++;
                            lopDays++;

                            break;
                    }
                }
                else
                {
                    absent++;
                    lopDays++;
                }
            }

            // ==========================================
            // RESULT
            // ==========================================

            return new AttendanceSummaryDto
            {
                PresentDays = present,

                PaidLeaveDays = paidLeaveDays,

                HalfDays = halfDays,

                LopDays = lopDays,

                AbsentDays = absent,

                Holidays = holidayDays,

                Weekends = weekendDays,

                PayrollDays = totalDays,

                PayableDays =
                    present +
                    weekendDays +
                    holidayDays
            };
        }
        public async Task<string> UploadMonthlyAttendance(
     ClaimsPrincipal user,
     IFormFile file,
     int month,
     int year)
        {
            try
            {
                // =========================================================
                // 1. VALIDATION
                // =========================================================

                if (file == null || file.Length == 0)
                    return "No file uploaded";

                if (month < 1 || month > 12)
                    return "Invalid month";

                if (year < 2000 || year > 2100)
                    return "Invalid year";

                if (!Path.GetExtension(file.FileName)
                    .Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
                {
                    return "Please upload only .xlsx files";
                }


                // =========================================================
                // 2. READ EXCEL
                // =========================================================

                using var stream = new MemoryStream();

                await file.CopyToAsync(stream);

                stream.Position = 0;

                using var workbook = new XLWorkbook(stream);

                var worksheet = workbook.Worksheet(1);

                if (worksheet == null)
                    return "Worksheet not found";

                var lastRowUsed = worksheet.LastRowUsed();

                if (lastRowUsed == null)
                    return "Excel file is empty";

                int lastRow = lastRowUsed.RowNumber();

                int daysInMonth = DateTime.DaysInMonth(year, month);

                var monthStart = new DateTime(year, month, 1);
                var monthEnd = monthStart.AddMonths(1);


                // =========================================================
                // 3. LOAD ATTENDANCE ONCE
                // =========================================================

                var attendanceList = await _context.Attendance
                    .Where(x =>
                        x.Attendance_Date >= monthStart &&
                        x.Attendance_Date < monthEnd)
                    .ToListAsync();


                // IMPORTANT:
                // Use case-insensitive employee IDs
                var attendanceDictionary = attendanceList
                    .GroupBy(x =>
                        $"{x.Employee_Id.Trim().ToUpperInvariant()}_" +
                        $"{x.Attendance_Date:yyyy-MM-dd}")
                    .ToDictionary(
                        x => x.Key,
                        x => x.First());


                // =========================================================
                // 4. LOAD EMPLOYEES ONCE
                // =========================================================

                var (uploadOrgId, uploadOrgEmpIds) = await GetCurrentOrgEmployeeContextAsync();
                var empQuery = _context.Employees
                    .AsNoTracking()
                    .Where(x => x.Employee_Id != null);
                if (uploadOrgId.HasValue && uploadOrgId.Value > 0)
                {
                    empQuery = empQuery.Where(x => uploadOrgEmpIds.Contains(x.Employee_Id));
                }
                var employeeIds = await empQuery
                    .Select(x => x.Employee_Id)
                    .ToListAsync();


                var employeeSet = employeeIds
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim().ToUpperInvariant())
                    .ToHashSet();


                // =========================================================
                // 5. COUNTERS
                // =========================================================

                int updatedCount = 0;
                int insertedCount = 0;
                int skippedEmployees = 0;
                int invalidStatuses = 0;


                // =========================================================
                // 6. PROCESS EXCEL ROWS
                // =========================================================

                for (int row = 2; row <= lastRow; row++)
                {
                    var employeeId = worksheet
                        .Cell(row, 1)
                        .GetString()
                        .Trim();

                    if (string.IsNullOrWhiteSpace(employeeId))
                        continue;


                    var normalizedEmployeeId =
                        employeeId.ToUpperInvariant();


                    // -----------------------------------------------------
                    // Employee validation
                    // -----------------------------------------------------

                    if (!employeeSet.Contains(normalizedEmployeeId))
                    {
                        skippedEmployees++;
                        continue;
                    }


                    // =====================================================
                    // 7. PROCESS EACH DAY
                    // =====================================================

                    for (int day = 1; day <= daysInMonth; day++)
                    {
                        // Export format:
                        //
                        // Column 1 = Employee Id
                        // Column 2 = Employee Name
                        // Column 3 = Day 1
                        // Column 4 = Day 2
                        //
                        // Therefore day + 2 is correct.

                        var excelStatus = worksheet
                            .Cell(row, day + 2)
                            .GetString()
                            .Trim()
                            .ToUpperInvariant();


                        if (string.IsNullOrWhiteSpace(excelStatus))
                            continue;


                        // =================================================
                        // 8. EXCEL STATUS -> DATABASE STATUS
                        // =================================================

                        string? dbStatus = excelStatus switch
                        {
                            "P" => "Present",

                            "A" => "Absent",

                            "HD" => "Half Day",

                            "LT" => "Late",

                            "OL" => "OL",

                            "WFH" => "WFH",

                            "MC" => "MC",

                            "LMC" => "LMC",

                            "LOP" => "LOP",

                            "W" => "Weekend",

                            "H" => "Holiday",

                            "PRESENT" => "Present",

                            "ABSENT" => "Absent",

                            "HALF DAY" => "Half Day",

                            "HALF-DAY LEAVE" => "Half-Day Leave",

                            "LATE" => "Late",

                            "ON LEAVE" => "OL",

                            "WORK FROM HOME" => "WFH",

                            "WEEKEND" => "Weekend",

                            "HOLIDAY" => "Holiday",

                            _ => null
                        };
                        if (string.IsNullOrWhiteSpace(dbStatus))
                        {
                            invalidStatuses++;

                            Console.WriteLine(
                                $"Invalid status '{excelStatus}' " +
                                $"at row {row}, day {day}");

                            continue;
                        }


                        var attendanceDate =
                            new DateTime(year, month, day);


                        var key =
                            $"{normalizedEmployeeId}_" +
                            $"{attendanceDate:yyyy-MM-dd}";


                        // =================================================
                        // 9. EXISTING ATTENDANCE
                        // =================================================

                        if (attendanceDictionary.TryGetValue(key, out var attendance))
                        {
                            var oldStatus = attendance.Status?
                                .Trim()
                                .ToUpperInvariant();

                            Console.WriteLine(
     $"EXCEL UPDATE => Employee={employeeId}, " +
     $"Date={attendanceDate:yyyy-MM-dd}, " +
     $"ExcelStatus={excelStatus}, " +
     $"OldStatus={oldStatus}, " +
     $"NewStatus={dbStatus}, " +
     $"CheckIn={attendance.Check_In}, " +
     $"CheckOut={attendance.Check_Out}");


                            // ================================================
                            // ALWAYS UPDATE STATUS BASED ON EXCEL
                            // ================================================

                            attendance.Status = dbStatus;


                            // ================================================
                            // IF STATUS IS CHANGED TO PRESENT
                            //
                            // Example:
                            // MC  -> P
                            // LMC -> P
                            // LOP -> P
                            // A   -> P
                            //
                            // If Check_In exists but Check_Out does not,
                            // set Check_Out so CheckMissingCheckouts()
                            // does not convert Present back to MC.
                            // ================================================

                            if (dbStatus == "Present" &&
                                attendance.Check_In.HasValue &&
                                !attendance.Check_Out.HasValue)
                            {
                                var istZone =
                                    TimeZoneInfo.FindSystemTimeZoneById(
                                        "India Standard Time");

                                var checkoutIst =
                                    new DateTime(
                                        year,
                                        month,
                                        day,
                                        18,
                                        0,
                                        0,
                                        DateTimeKind.Unspecified);

                                var checkoutUtc =
                                    TimeZoneInfo.ConvertTimeToUtc(
                                        checkoutIst,
                                        istZone);

                                attendance.Check_Out = checkoutUtc;


                                // Recalculate WorkingMinutes
                                int workingMinutes =
                                    (int)(checkoutUtc -
                                        attendance.Check_In.Value)
                                        .TotalMinutes;

                                workingMinutes -=
                                    attendance.TotalBreakMinutes;

                                attendance.WorkingMinutes =
                                    Math.Max(0, workingMinutes);
                            }


                            updatedCount++;
                        }   // =================================================
                        // 10. ATTENDANCE DOES NOT EXIST
                        // =================================================

                        else
                        {
                            var newAttendance =
                                new Attendance
                                {
                                    Employee_Id =
                                        employeeId,

                                    Attendance_Date =
                                        attendanceDate,

                                    Status =
                                        dbStatus,

                                    Check_In =
                                        null,

                                    Check_Out =
                                        null,

                                    WorkingMinutes =
                                        0,

                                    TotalBreakMinutes =
                                        0,

                                    IsLocationMismatch =
                                        false
                                };


                            _context.Attendance.Add(
                                newAttendance);


                            attendanceDictionary.Add(
                                key,
                                newAttendance);


                            insertedCount++;
                        }
                    }
                }


                // =========================================================
                // 11. SAVE ONCE
                // =========================================================

                await _context.SaveChangesAsync();


                // =========================================================
                // 12. RESULT
                // =========================================================

                return
                    $"Attendance Upload Completed. " +
                    $"Updated: {updatedCount}, " +
                    $"Inserted: {insertedCount}, " +
                    $"Skipped Employees: {skippedEmployees}, " +
                    $"Invalid Statuses: {invalidStatuses}";
            }

            catch (Exception ex)
            {
                Console.WriteLine(ex.ToString());

                return $"Upload Failed : {ex.Message}";
            }
        }
        public async Task<IActionResult> GetEmployeeWorkingHours(
    string employeeId,
    DateOnly fromDate,
    DateOnly toDate)
        {
            var startDate = DateTime.SpecifyKind(
                fromDate.ToDateTime(TimeOnly.MinValue),
                DateTimeKind.Utc);

            var endDate = DateTime.SpecifyKind(
                toDate.ToDateTime(TimeOnly.MinValue).AddDays(1),
                DateTimeKind.Utc);

            // selected date range attendance
            var attendance = await _context.Attendance
                .Where(a => a.Employee_Id == employeeId &&
                            a.Attendance_Date >= startDate &&
                            a.Attendance_Date < endDate)
                .OrderBy(a => a.Attendance_Date)
                .Select(a => new
                {
                    a.Attendance_Date,
                    a.WorkingMinutes,
                    a.Status
                })
                .ToListAsync();

            var totalSelectedMinutes = attendance.Sum(a => a.WorkingMinutes);

            // day-wise data
            var dailyWorkingHours = attendance
                .GroupBy(a => a.Attendance_Date.Date)
                .Select(g => new
                {
                    Date = g.Key.ToString("yyyy-MM-dd"),
                    Day = g.Key.DayOfWeek.ToString(),
                    Status = g.First().Status,
                    WorkingHours = Math.Round(g.Sum(x => x.WorkingMinutes) / 60.0, 2)
                })
                .ToList();

            // week-wise data
            var weeklyWorkingHours = attendance
                .GroupBy(a =>
                {
                    var date = a.Attendance_Date.Date;
                    int diff = (7 + (date.DayOfWeek - DayOfWeek.Monday)) % 7;
                    return date.AddDays(-diff);
                })
                .Select(g => new
                {
                    WeekStart = g.Key < startDate.Date
                        ? startDate.Date.ToString("yyyy-MM-dd")
                        : g.Key.ToString("yyyy-MM-dd"),

                    WeekEnd = g.Key.AddDays(6) > toDate.ToDateTime(TimeOnly.MinValue).Date
                        ? toDate.ToString("yyyy-MM-dd")
                        : g.Key.AddDays(6).ToString("yyyy-MM-dd"),

                    TotalWorkingHours = Math.Round(g.Sum(x => x.WorkingMinutes) / 60.0, 2),

                    Days = g.Select(x => new
                    {
                        Date = x.Attendance_Date.ToString("yyyy-MM-dd"),
                        Day = x.Attendance_Date.DayOfWeek.ToString(),
                        Status = x.Status,
                        WorkingHours = Math.Round(x.WorkingMinutes / 60.0, 2)
                    }).ToList()
                })
                .ToList();

            // complete month working hours based on fromDate month
            var monthStart = new DateTime(fromDate.Year, fromDate.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var monthEnd = monthStart.AddMonths(1);

            var monthlyMinutes = await _context.Attendance
                .Where(a => a.Employee_Id == employeeId &&
                            a.Attendance_Date >= monthStart &&
                            a.Attendance_Date < monthEnd)
                .SumAsync(a => (int?)a.WorkingMinutes) ?? 0;

            return new OkObjectResult(new
            {
                EmployeeId = employeeId,
                FromDate = fromDate.ToString("yyyy-MM-dd"),
                ToDate = toDate.ToString("yyyy-MM-dd"),

                SelectedRangeWorkingHours = Math.Round(totalSelectedMinutes / 60.0, 2),

                DailyWorkingHours = dailyWorkingHours,

                WeeklyWorkingHours = weeklyWorkingHours,

                Month = fromDate.ToString("MMMM yyyy"),
                CompleteMonthWorkingHours = Math.Round(monthlyMinutes / 60.0, 2)
            });
        }

        public async Task<byte[]> ExportMonthlyAttendance(int month, int year)
        {
            // GetAllEmployeeAttendance() already calls CheckMissingCheckouts()
            // so don't call it again here.
            var attendance = await GetAllEmployeeAttendance(month, year);

            attendance = attendance
                .OrderBy(x => x.EmployeeId)
                .ToList();

            var monthName = new DateTime(year, month, 1)
                .ToString("MMMM");

            using var workbook = new XLWorkbook();

            var worksheet =
                workbook.Worksheets.Add(
                    $"{monthName} Attendance");

            // =====================================================
            // HEADERS
            // =====================================================

            worksheet.Cell(1, 1).Value = "Employee Id";
            worksheet.Cell(1, 2).Value = "Employee Name";

            int totalDays =
                DateTime.DaysInMonth(year, month);

            // Day columns
            for (int day = 1; day <= totalDays; day++)
            {
                worksheet.Cell(1, day + 2).Value = day;
            }

            // =====================================================
            // SUMMARY COLUMNS
            // =====================================================

            int summaryStart = totalDays + 3;

            worksheet.Cell(1, summaryStart).Value = "P";
            worksheet.Cell(1, summaryStart + 1).Value = "A";
            worksheet.Cell(1, summaryStart + 2).Value = "OL";
            worksheet.Cell(1, summaryStart + 3).Value = "LT";
            worksheet.Cell(1, summaryStart + 4).Value = "W";
            worksheet.Cell(1, summaryStart + 5).Value = "HD";
            worksheet.Cell(1, summaryStart + 6).Value = "H";
            worksheet.Cell(1, summaryStart + 7).Value = "LOP";
            worksheet.Cell(1, summaryStart + 8).Value = "MC";
            worksheet.Cell(1, summaryStart + 9).Value = "LMC";

            // NEW COLUMNS
            worksheet.Cell(1, summaryStart + 10).Value =
                "Total Working Days";

            worksheet.Cell(1, summaryStart + 11).Value =
                "TL";

            worksheet.Cell(1, summaryStart + 12).Value =
                "UL";

            worksheet.Cell(1, summaryStart + 13).Value =
                "BL";


            // =====================================================
            // HEADER STYLE
            // =====================================================

            var header = worksheet.Range(
                1,
                1,
                1,
                summaryStart + 13);

            header.Style.Font.Bold = true;

            header.Style.Fill.BackgroundColor =
                XLColor.FromHtml("#1F2937");

            header.Style.Font.FontColor =
                XLColor.White;

            header.Style.Alignment.Horizontal =
                XLAlignmentHorizontalValues.Center;

            header.Style.Alignment.Vertical =
                XLAlignmentVerticalValues.Center;

            header.Style.Border.OutsideBorder =
                XLBorderStyleValues.Thin;


            // =====================================================
            // EMPLOYEE DATA
            // =====================================================

            int row = 2;

            foreach (var emp in attendance)
            {
                int presentCount = 0;
                int absentCount = 0;
                int leaveCount = 0;
                int lateCount = 0;
                int weekendCount = 0;
                int halfDayCount = 0;
                int holidayCount = 0;
                int lopCount = 0;
                int mcCount = 0;
                int lmcCount = 0;


                worksheet.Cell(row, 1).Value =
                    emp.EmployeeId;

                worksheet.Cell(row, 2).Value =
                    emp.EmployeeName;


                // =================================================
                // DAILY ATTENDANCE
                // =================================================

                for (int day = 1; day <= totalDays; day++)
                {
                    var dayData = emp.Days
                        .FirstOrDefault(x => x.Day == day);

                    var status = dayData?.Status ?? "";


                    // =============================================
                    // COUNTS
                    // =============================================

                    switch (status)
                    {
                        // PRESENT
                        case "Present":
                        case "P":

                            presentCount++;
                            break;


                        // ABSENT
                        case "Absent":
                        case "A":

                            absentCount++;
                            break;


                        // ON LEAVE
                        case "L":
                        case "On Leave":
                        case "OL":

                            leaveCount++;
                            break;


                        // LATE
                        case "Late":
                        case "LT":

                            lateCount++;
                            break;


                        // WEEKEND
                        case "W":
                        case "Weekend":

                            weekendCount++;
                            break;


                        // HALF DAY
                        case "HD":
                        case "Half Day":
                        case "Half-Day Leave":

                            halfDayCount++;
                            break;


                        // HOLIDAY
                        case "H":
                        case "Holiday":

                            holidayCount++;
                            break;


                        // LOSS OF PAY
                        case "LOP":
                        case "Loss Of Pay":

                            lopCount++;
                            break;


                        // MISSED CHECKOUT
                        case "Missed Checkout":
                        case "MC":

                            mcCount++;
                            break;


                        // LATE + MISSED CHECKOUT
                        case "Late & Missed Checkout":
                        case "LMC":

                            lmcCount++;
                            break;
                    }


                    // =============================================
                    // SHORT STATUS FOR EXCEL
                    // =============================================

                    string displayStatus = status switch
                    {
                        "Present" => "P",

                        "Absent" => "A",

                        "On Leave" => "OL",

                        "Late" => "LT",

                        "Half Day" => "HD",

                        "Holiday" => "H",

                        "Weekend" => "W",

                        "Loss Of Pay" => "LOP",

                        "Missed Checkout" => "MC",

                        "Late & Missed Checkout" => "LMC",

                        _ => status
                    };

                    var cell = worksheet.Cell(
        row,
        day + 2);

                    cell.Value =
                        displayStatus;

                    ApplyStatusColor(
                        cell,
                        displayStatus);
                }


                // =================================================
                // ATTENDANCE COUNTS
                // =================================================

                worksheet.Cell(
                    row,
                    summaryStart)
                    .Value = presentCount;

                worksheet.Cell(
                    row,
                    summaryStart + 1)
                    .Value = absentCount;

                worksheet.Cell(
                    row,
                    summaryStart + 2)
                    .Value = leaveCount;

                worksheet.Cell(
                    row,
                    summaryStart + 3)
                    .Value = lateCount;

                worksheet.Cell(
                    row,
                    summaryStart + 4)
                    .Value = weekendCount;

                worksheet.Cell(
                    row,
                    summaryStart + 5)
                    .Value = halfDayCount;

                worksheet.Cell(
                    row,
                    summaryStart + 6)
                    .Value = holidayCount;

                worksheet.Cell(
                    row,
                    summaryStart + 7)
                    .Value = lopCount;

                worksheet.Cell(
                    row,
                    summaryStart + 8)
                    .Value = mcCount;

                worksheet.Cell(
                    row,
                    summaryStart + 9)
                    .Value = lmcCount;


                // =================================================
                // TOTAL WORKING DAYS
                // =================================================
                //
                // Comes directly from GetAllEmployeeAttendance()
                //
                // Included:
                // P, LT, MC, LMC, HD, OL, W, H
                //
                // Excluded:
                // A, LOP, "-"
                //
                // =================================================

                worksheet.Cell(
                    row,
                    summaryStart + 10)
                    .Value = emp.TotalWorkingDays;


                // =================================================
                // LEAVE DETAILS
                // =================================================

                // Total Leaves
                worksheet.Cell(
                    row,
                    summaryStart + 11)
                    .Value = emp.TL;

                // Used Leaves
                worksheet.Cell(
                    row,
                    summaryStart + 12)
                    .Value = emp.UL;

                // Balance Leaves
                worksheet.Cell(
                    row,
                    summaryStart + 13)
                    .Value = emp.BL;


                row++;
            }


            // =====================================================
            // EXCEL FORMATTING
            // =====================================================

            worksheet.Rows().Height = 24;

            // Set every attendance day column explicitly
            for (int day = 1; day <= totalDays; day++)
            {
                worksheet.Column(day + 2).Width = 5;
            }

            for (int day = 1; day <= totalDays; day++)
            {
                var headerCell = worksheet.Cell(1, day + 2);

                headerCell.Value = day;
                headerCell.Style.Alignment.Horizontal =
                    XLAlignmentHorizontalValues.Center;

                headerCell.Style.Alignment.Vertical =
                    XLAlignmentVerticalValues.Center;
            }

            // Employee columns
            worksheet.Column(1).Width = 18;
            worksheet.Column(2).Width = 25;

            // Summary columns
            for (int col = summaryStart; col <= summaryStart + 13; col++)
            {
                worksheet.Column(col).AdjustToContents();
            }

            worksheet.SheetView.FreezeRows(1);
            worksheet.SheetView.FreezeColumns(2);


            // Center daily attendance + summary
            if (row > 2)
            {
                worksheet.Range(
                        2,
                        3,
                        row - 1,
                        summaryStart + 13)
                    .Style.Alignment.Horizontal =
                        XLAlignmentHorizontalValues.Center;
            }


            // =====================================================
            // SAVE
            // =====================================================

            using var stream =
                new MemoryStream();

            workbook.SaveAs(stream);

            return stream.ToArray();
        }
        public async Task<byte[]> ExportAbsentEmployees(DateTime date)
        {
            await CheckMissingCheckouts();
            date = date.Date;

            //var employees = await _context.Employees
            //    .AsNoTracking()
            //    .ToListAsync();

            var (orgId, tenantEmployeeIds) = await GetCurrentOrgEmployeeContextAsync();

            var employees = await _context.Employees
                .AsNoTracking()
                .Where(e => e.Status == "Active" && tenantEmployeeIds.Contains(e.Employee_Id))
                .ToListAsync();

            var attendance = await _context.Attendance
                .AsNoTracking()
                .Where(a => tenantEmployeeIds.Contains(a.Employee_Id) && a.Attendance_Date.Date == date)
                .ToListAsync();


            var absentEmployees = employees
    .Where(emp => !attendance.Any(a => a.Employee_Id == emp.Employee_Id))
    .OrderBy(emp => int.TryParse(
        new string(emp.Employee_Id.Where(char.IsDigit).ToArray()),
        out var id) ? id : int.MaxValue)
    .ThenBy(emp => emp.Employee_Id)
    .ToList();

            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Absent Employees");

            worksheet.Cell(1, 1).Value = "Employee ID";
            worksheet.Cell(1, 2).Value = "Employee Name";
            worksheet.Cell(1, 3).Value = "Department";
            worksheet.Cell(1, 4).Value = "Date";
            worksheet.Cell(1, 5).Value = "Status";

            int row = 2;

            foreach (var emp in absentEmployees)
            {
                worksheet.Cell(row, 1).Value = emp.Employee_Id;
                worksheet.Cell(row, 2).Value = emp.Name;
                worksheet.Cell(row, 3).Value = emp.Department;
                worksheet.Cell(row, 4).Value = date.ToString("dd-MMM-yyyy");
                worksheet.Cell(row, 5).Value = "Absent";
                row++;
            }

            worksheet.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);

            return stream.ToArray();
        }

        public async Task<byte[]> ExportPresentAndLateEmployees(DateTime date)
        {
            await CheckMissingCheckouts();
            date = date.Date;

            var (orgId, tenantEmployeeIds) = await GetCurrentOrgEmployeeContextAsync();

            var attendance = (await _context.Attendance
                .AsNoTracking()
                .Where(a =>
                    tenantEmployeeIds.Contains(a.Employee_Id) &&
                    a.Attendance_Date.Date == date &&
                    (a.Status == "Present" || a.Status == "Late"))
                .ToListAsync())
                .OrderBy(a => int.TryParse(
                    new string(a.Employee_Id.Where(char.IsDigit).ToArray()),
                    out var id) ? id : int.MaxValue)
                .ThenBy(a => a.Employee_Id)
                .ToList();

            var employees = await _context.Employees
                .AsNoTracking()
                .Where(e => e.Status == "Active" && tenantEmployeeIds.Contains(e.Employee_Id))
                .ToDictionaryAsync(e => e.Employee_Id);



            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Present & Late");

            worksheet.Cell(1, 1).Value = "Employee ID";
            worksheet.Cell(1, 2).Value = "Employee Name";
            worksheet.Cell(1, 3).Value = "Department";
            worksheet.Cell(1, 4).Value = "Check In";
            worksheet.Cell(1, 5).Value = "Check Out";
            worksheet.Cell(1, 6).Value = "Status";

            int row = 2;

            foreach (var att in attendance)
            {
                if (!employees.TryGetValue(att.Employee_Id, out var emp))
                    continue;

                worksheet.Cell(row, 1).Value = emp.Employee_Id;
                worksheet.Cell(row, 2).Value = emp.Name;
                worksheet.Cell(row, 3).Value = emp.Department;
                worksheet.Cell(row, 4).Value =
    att.Check_In != null
        ? ConvertToIST(att.Check_In.Value).ToString("dd-MM-yyyy hh:mm tt")
        : "-";

                worksheet.Cell(row, 5).Value =
                    att.Check_Out != null
                        ? ConvertToIST(att.Check_Out.Value).ToString("dd-MM-yyyy hh:mm tt")
                        : "-";
                worksheet.Cell(row, 6).Value = att.Status;

                row++;
            }

            worksheet.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);

            return stream.ToArray();
        }



        public async Task<byte[]> ExportWeeklyAttendance(DateTime weekStartDate)
        {
            await CheckMissingCheckouts();
            var monday = DateTime.SpecifyKind(weekStartDate.Date, DateTimeKind.Utc);
            var weekEnd = monday.AddDays(7);

            //var employees = await _context.Employees
            //    .AsNoTracking()
            //    .ToListAsync();

            var (orgId, tenantEmployeeIds) = await GetCurrentOrgEmployeeContextAsync();

            var employees = await _context.Employees
                .AsNoTracking()
                .Where(e => e.Status == "Active" && tenantEmployeeIds.Contains(e.Employee_Id))
                .ToListAsync();

            var attendanceData = await _context.Attendance
                .AsNoTracking()
                .Where(a => tenantEmployeeIds.Contains(a.Employee_Id) && a.Attendance_Date >= monday && a.Attendance_Date < weekEnd)
                .ToListAsync();

            var holidays = await _context.Holidays
                .AsNoTracking()
                .Where(h => (orgId == null || h.OrganizationId == orgId) && h.Holiday_Date >= monday && h.Holiday_Date < weekEnd)
                .ToListAsync();

            var leaves = await _context.EmployeeLeaves
                .AsNoTracking()
                .Where(l => tenantEmployeeIds.Contains(l.EmployeeId) && l.Status.StartsWith("Approved"))
                .ToListAsync();


            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Weekly Attendance");

            worksheet.Cell(1, 1).Value = "Employee Id";
            worksheet.Cell(1, 2).Value = "Employee Name";

            for (int i = 0; i < 7; i++)
            {
                worksheet.Cell(1, i + 3).Value = monday.AddDays(i).ToString("dddd dd MMM");
            }
            worksheet.Cell(1, 10).Value = "P";
            worksheet.Cell(1, 11).Value = "A";
            worksheet.Cell(1, 12).Value = "OL";
            worksheet.Cell(1, 13).Value = "LT";
            worksheet.Cell(1, 14).Value = "W";
            worksheet.Cell(1, 15).Value = "HD";
            worksheet.Cell(1, 16).Value = "H";

            var header = worksheet.Range(1, 1, 1, 9);

            header.Style.Font.Bold = true;
            header.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F2937");
            header.Style.Font.FontColor = XLColor.White;
            header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            header.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;

            int row = 2;

            foreach (var emp in employees)
            {
                var weeklyOffDays = await GetWeeklyOffDaysAsync(emp.Employee_Id);
                int presentCount = 0;
                int absentCount = 0;
                int leaveCount = 0;
                int lateCount = 0;
                int weekendCount = 0;
                int halfDayCount = 0;
                int holidayCount = 0;
                worksheet.Cell(row, 1).Value = emp.Employee_Id;
                worksheet.Cell(row, 2).Value = emp.Name;

                for (int i = 0; i < 7; i++)
                {
                    var date = monday.AddDays(i);

                    string status;

                    if (weeklyOffDays.Contains(date.DayOfWeek))
                    {
                        status = "W";
                    }
                    else if (holidays.Any(h => h.Holiday_Date.Date == date.Date))
                    {
                        status = "H";
                    }
                    else if (leaves.Any(l =>
                        l.EmployeeId == emp.Employee_Id &&
                        date >= l.FromDate.Date &&
                        date <= l.ToDate.Date))
                    {
                        status = "L";
                    }
                    else
                    {
                        var att = attendanceData.FirstOrDefault(a =>
                            a.Employee_Id == emp.Employee_Id &&
                            a.Attendance_Date.Date == date.Date);

                        status = att != null ? MapStatus(att.Status) : "Absent";
                    }

                    var cell = worksheet.Cell(row, i + 3);
                    cell.Value = status;
                    switch (status)
                    {
                        case "P":
                        case "Present":
                            presentCount++;
                            break;

                        case "A":
                        case "Absent":
                            absentCount++;
                            break;

                        case "L":
                        case "On Leave":
                            leaveCount++;
                            break;

                        case "LT":
                        case "Late":
                            lateCount++;
                            break;

                        case "W":
                            weekendCount++;
                            break;

                        case "HD":
                        case "Half Day":
                        case "Half-Day Leave":
                            halfDayCount++;
                            break;

                        case "H":
                            holidayCount++;
                            break;
                    }

                    ApplyStatusColor(cell, status);
                }
                worksheet.Cell(row, 10).Value = presentCount;
                worksheet.Cell(row, 11).Value = absentCount;
                worksheet.Cell(row, 12).Value = leaveCount;
                worksheet.Cell(row, 13).Value = lateCount;
                worksheet.Cell(row, 14).Value = weekendCount;
                worksheet.Cell(row, 15).Value = halfDayCount;
                worksheet.Cell(row, 16).Value = holidayCount;

                row++;
            }

            worksheet.Rows().Height = 24;
            worksheet.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);

            return stream.ToArray();
        }
        public async Task<byte[]> ExportDailyAttendance(DateTime date)
        {
            await CheckMissingCheckouts();
            date = date.Date;

            //var employees = await _context.Employees
            //    .AsNoTracking()
            //    .ToListAsync();

            var (orgId, tenantEmployeeIds) = await GetCurrentOrgEmployeeContextAsync();

            var employees = await _context.Employees
                .AsNoTracking()
                .Where(e => e.Status == "Active" && tenantEmployeeIds.Contains(e.Employee_Id))
                .ToListAsync();

            var attendanceData = await _context.Attendance
                .AsNoTracking()
                .Where(a => tenantEmployeeIds.Contains(a.Employee_Id) && a.Attendance_Date.Date == date)
                .ToListAsync();

            var reportData = employees

        .Select(emp => {
            var att = attendanceData.FirstOrDefault(a => a.Employee_Id == emp.Employee_Id);

            var status = att != null
        ? MapStatus(att.Status)
        : "Absent";

            return new
            {
                Employee = emp,
                Attendance = att,
                Status = status
            };

        }).OrderBy(x => x.Status == "Present" ? 1 : x.Status == "Late" ? 2 : (x.Status == "Half Day" || x.Status == "Half-Day Leave") ? 3 : x.Status == "On Leave" ? 4 : 5).ThenBy(x => x.Attendance?.Check_In);

            var presentEmployees = reportData
     .Where(x => x.Attendance != null &&
                 x.Attendance.Status != "MC" &&
                 x.Attendance.Status != "LOP" && // varsha
                 x.Attendance.Status != "OL" && // varsha
                 x.Attendance.Status != "On Leave") // varsha
     .ToList();

            var absentEmployees = reportData
                .Where(x => x.Attendance == null)
                .ToList();

            var settings = GetAttendanceSettings(orgId);
            var lateAfterTime = settings?.LateAfterTime ?? TimeSpan.FromHours(9.25);

            var lateEmployees = reportData
                .Where(x =>
                    x.Attendance?.Check_In != null &&
                    ConvertToIST(x.Attendance.Check_In.Value)
                        .TimeOfDay > lateAfterTime)
                .ToList();

            var lopEmployees = reportData
    .Where(x =>
        x.Attendance != null &&
        x.Attendance.Status == "LOP")
    .ToList();

            var missedCheckoutEmployees = reportData
                .Where(x =>
                    x.Attendance != null &&
                    x.Attendance.Status == "MC")
                .ToList();

            var lateMissedCheckoutEmployees = reportData
                .Where(x =>
                    x.Attendance != null &&
                    x.Attendance.Status == "MC" &&
                    x.Attendance.Check_In != null &&
                    ConvertToIST(x.Attendance.Check_In.Value)
                        .TimeOfDay > new TimeSpan(9, 15, 0))
                .ToList();
            using var workbook = new XLWorkbook();

            var presentSheet =
                workbook.Worksheets.Add("Present Employees");

            var absentSheet =
                workbook.Worksheets.Add("Absent Employees");

            var lateSheet =
                workbook.Worksheets.Add("Late Employees");

            var lopSheet = workbook.Worksheets.Add("LOP Employees");

            var mcSheet = workbook.Worksheets.Add("Missed Checkouts");

            var lateMcSheet = workbook.Worksheets.Add("Late Missed Checkouts");

            //=====================================
            // PRESENT EMPLOYEES SHEET
            //=====================================

            presentSheet.Cell(1, 1).Value =

        "Present Employees Report";

            presentSheet.Cell(2, 1).Value =
                $"Report Date : {date:dd-MMM-yyyy}";

            presentSheet.Cell(3, 1).Value =
                $"Total Employees : {employees.Count}";

            presentSheet.Cell(3, 4).Value =
                $"Total Present : {presentEmployees.Count}";

            presentSheet.Cell(5, 1).Value = "Employee ID";
            presentSheet.Cell(5, 2).Value = "Employee Name";
            presentSheet.Cell(5, 3).Value = "Department";
            presentSheet.Cell(5, 4).Value = "Date";
            presentSheet.Cell(5, 5).Value = "Check In";
            presentSheet.Cell(5, 6).Value = "Check Out";
            presentSheet.Cell(5, 7).Value = "Working Hours";

            var presentHeader =

        presentSheet.Range(5, 1, 5, 7);

            presentHeader.Style.Font.Bold = true;
            presentHeader.Style.Fill.BackgroundColor =
                XLColor.DarkBlue;

            presentHeader.Style.Font.FontColor =
                XLColor.White;

            int presentRow = 6;

            foreach (var item in presentEmployees)
            {
                var emp = item.Employee;
                var att = item.Attendance;

                presentSheet.Cell(presentRow, 1).Value =
                    emp.Employee_Id;

                presentSheet.Cell(presentRow, 2).Value =
                    emp.Name;

                presentSheet.Cell(presentRow, 3).Value =
                    emp.Department;

                presentSheet.Cell(presentRow, 4).Value =
                    date.ToString("dd-MMM-yyyy");

                presentSheet.Cell(presentRow, 5).Value =
                    att?.Check_In != null
                    ? ConvertToIST(att.Check_In.Value)
                        .ToString("hh:mm tt")
                    : "-";

                presentSheet.Cell(presentRow, 6).Value =
                    att?.Check_Out != null
                    ? ConvertToIST(att.Check_Out.Value)
                        .ToString("hh:mm tt")
                    : "-";

                presentSheet.Cell(presentRow, 7).Value =
                    att != null
    ? FormatHours(att.WorkingMinutes)
    : "0h 0m";
                presentRow++;
            }

            presentSheet.Columns()
                .AdjustToContents();

            //=====================================
            // ABSENT EMPLOYEES SHEET
            //=====================================

            absentSheet.Cell(1, 1).Value =

        "Absent Employees Report";

            absentSheet.Cell(2, 1).Value =
                $"Report Date : {date:dd-MMM-yyyy}";

            absentSheet.Cell(3, 1).Value =
                $"Total Employees : {employees.Count}";

            absentSheet.Cell(3, 4).Value =
                $"Total Absent : {absentEmployees.Count}";

            absentSheet.Cell(5, 1).Value = "Employee ID";
            absentSheet.Cell(5, 2).Value = "Employee Name";
            absentSheet.Cell(5, 3).Value = "Department";
            absentSheet.Cell(5, 4).Value = "Date";
            absentSheet.Cell(5, 5).Value = "Status";

            var absentHeader =

        absentSheet.Range(5, 1, 5, 5);

            absentHeader.Style.Font.Bold = true;
            absentHeader.Style.Fill.BackgroundColor =
                XLColor.DarkRed;

            absentHeader.Style.Font.FontColor =
                XLColor.White;

            int absentRow = 6;

            foreach (var item in absentEmployees)
            {
                absentSheet.Cell(absentRow, 1).Value =
                    item.Employee.Employee_Id;

                absentSheet.Cell(absentRow, 2).Value =
                    item.Employee.Name;

                absentSheet.Cell(absentRow, 3).Value =
                    item.Employee.Department;

                absentSheet.Cell(absentRow, 4).Value =
                    date.ToString("dd-MMM-yyyy");

                absentSheet.Cell(absentRow, 5).Value =
                    "Absent";

                absentRow++;
            }

            absentSheet.Columns()
                .AdjustToContents();


            //----- LOP sheets ------
            lopSheet.Cell(1, 1).Value = "LOP Employees Report";

            lopSheet.Cell(2, 1).Value =
                $"Report Date : {date:dd-MMM-yyyy}";

            lopSheet.Cell(3, 1).Value =
                $"Total Employees : {employees.Count}";

            lopSheet.Cell(3, 4).Value =
                $"Total LOP : {lopEmployees.Count}";

            lopSheet.Cell(5, 1).Value = "Employee ID";
            lopSheet.Cell(5, 2).Value = "Employee Name";
            lopSheet.Cell(5, 3).Value = "Department";
            lopSheet.Cell(5, 4).Value = "Date";
            lopSheet.Cell(5, 5).Value = "Status";

            var lopHeader = lopSheet.Range(5, 1, 5, 5);

            lopHeader.Style.Font.Bold = true;
            lopHeader.Style.Fill.BackgroundColor = XLColor.Red;
            lopHeader.Style.Font.FontColor = XLColor.White;

            int lopRow = 6;

            foreach (var item in lopEmployees)
            {
                lopSheet.Cell(lopRow, 1).Value =
                    item.Employee.Employee_Id;

                lopSheet.Cell(lopRow, 2).Value =
                    item.Employee.Name;

                lopSheet.Cell(lopRow, 3).Value =
                    item.Employee.Department;

                lopSheet.Cell(lopRow, 4).Value =
                    date.ToString("dd-MMM-yyyy");

                lopSheet.Cell(lopRow, 5).Value =
                    "LOP";

                lopRow++;
            }

            lopSheet.Columns().AdjustToContents();


            // ---- MIssed Checkout sheets -------
            mcSheet.Cell(1, 1).Value =
    "Missed Checkout Employees Report";

            mcSheet.Cell(2, 1).Value =
                $"Report Date : {date:dd-MMM-yyyy}";

            mcSheet.Cell(3, 1).Value =
                $"Total Employees : {employees.Count}";

            mcSheet.Cell(3, 4).Value =
                $"Total MC : {missedCheckoutEmployees.Count}";

            mcSheet.Cell(5, 1).Value = "Employee ID";
            mcSheet.Cell(5, 2).Value = "Employee Name";
            mcSheet.Cell(5, 3).Value = "Department";
            mcSheet.Cell(5, 4).Value = "Date";
            mcSheet.Cell(5, 5).Value = "Check In";
            mcSheet.Cell(5, 6).Value = "Status";

            var mcHeader = mcSheet.Range(5, 1, 5, 6);

            mcHeader.Style.Font.Bold = true;
            mcHeader.Style.Fill.BackgroundColor = XLColor.Brown;
            mcHeader.Style.Font.FontColor = XLColor.White;

            int mcRow = 6;

            foreach (var item in missedCheckoutEmployees)
            {
                mcSheet.Cell(mcRow, 1).Value =
                    item.Employee.Employee_Id;

                mcSheet.Cell(mcRow, 2).Value =
                    item.Employee.Name;

                mcSheet.Cell(mcRow, 3).Value =
                    item.Employee.Department;

                mcSheet.Cell(mcRow, 4).Value =
                    date.ToString("dd-MMM-yyyy");

                mcSheet.Cell(mcRow, 5).Value =
                    item.Attendance?.Check_In != null
                        ? ConvertToIST(item.Attendance.Check_In.Value)
                            .ToString("hh:mm tt")
                        : "-";

                mcSheet.Cell(mcRow, 6).Value = "MC";

                mcRow++;
            }

            mcSheet.Columns().AdjustToContents();

            //---  LAte Missed CHeckouts,----
            lateMcSheet.Cell(1, 1).Value =
    "Late Missed Checkout Report";

            lateMcSheet.Cell(2, 1).Value =
                $"Report Date : {date:dd-MMM-yyyy}";

            lateMcSheet.Cell(3, 1).Value =
                $"Total Employees : {employees.Count}";

            lateMcSheet.Cell(3, 4).Value =
                $"Total Late MC : {lateMissedCheckoutEmployees.Count}";

            lateMcSheet.Cell(5, 1).Value = "Employee ID";
            lateMcSheet.Cell(5, 2).Value = "Employee Name";
            lateMcSheet.Cell(5, 3).Value = "Department";
            lateMcSheet.Cell(5, 4).Value = "Date";
            lateMcSheet.Cell(5, 5).Value = "Check In";
            lateMcSheet.Cell(5, 6).Value = "Late By";
            lateMcSheet.Cell(5, 7).Value = "Status";

            var lateMcHeader =
                lateMcSheet.Range(5, 1, 5, 7);

            lateMcHeader.Style.Font.Bold = true;
            lateMcHeader.Style.Fill.BackgroundColor =
                XLColor.Orange;

            lateMcHeader.Style.Font.FontColor =
                XLColor.White;

            int lateMcRow = 6;

            foreach (var item in lateMissedCheckoutEmployees)
            {
                var checkIn =
                    ConvertToIST(item.Attendance.Check_In.Value);

                var lateMinutes = (int)((checkIn.TimeOfDay - new TimeSpan(9, 15, 0)).TotalMinutes);

                lateMcSheet.Cell(lateMcRow, 1).Value =
                    item.Employee.Employee_Id;

                lateMcSheet.Cell(lateMcRow, 2).Value =
                    item.Employee.Name;

                lateMcSheet.Cell(lateMcRow, 3).Value =
                    item.Employee.Department;

                lateMcSheet.Cell(lateMcRow, 4).Value =
                    date.ToString("dd-MMM-yyyy");

                lateMcSheet.Cell(lateMcRow, 5).Value =
                    checkIn.ToString("hh:mm tt");

                lateMcSheet.Cell(lateMcRow, 6).Value =
                    $"{lateMinutes} Min";

                lateMcSheet.Cell(lateMcRow, 7).Value =
                    "MC";

                lateMcRow++;
            }

            lateMcSheet.Columns().AdjustToContents();


            //=====================================
            // LATE EMPLOYEES SHEET
            //=====================================

            lateSheet.Cell(1, 1).Value =

        "Late Employees Report";

            lateSheet.Cell(2, 1).Value =
                $"Report Date : {date:dd-MMM-yyyy}";

            lateSheet.Cell(3, 1).Value =
                $"Total Employees : {employees.Count}";

            lateSheet.Cell(3, 4).Value =
                $"Total Late : {lateEmployees.Count}";

            lateSheet.Cell(5, 1).Value = "Employee ID";
            lateSheet.Cell(5, 2).Value = "Employee Name";
            lateSheet.Cell(5, 3).Value = "Department";
            lateSheet.Cell(5, 4).Value = "Date";
            lateSheet.Cell(5, 5).Value = "Check In";
            lateSheet.Cell(5, 6).Value = "Late By";

            var lateHeader =

        lateSheet.Range(5, 1, 5, 6);

            lateHeader.Style.Font.Bold = true;
            lateHeader.Style.Fill.BackgroundColor =
                XLColor.DarkOrange;

            lateHeader.Style.Font.FontColor =
                XLColor.White;

            int lateRow = 6;

            foreach (var item in lateEmployees)
            {
                var checkInTime =
                    ConvertToIST(
                        item.Attendance.Check_In.Value);

                var lateMinutes = (int)((checkInTime.TimeOfDay - new TimeSpan(9, 15, 0)).TotalMinutes);

                lateSheet.Cell(lateRow, 1).Value =
                    item.Employee.Employee_Id;

                lateSheet.Cell(lateRow, 2).Value =
                    item.Employee.Name;

                lateSheet.Cell(lateRow, 3).Value =
                    item.Employee.Department;

                lateSheet.Cell(lateRow, 4).Value =
                    date.ToString("dd-MMM-yyyy");

                lateSheet.Cell(lateRow, 5).Value =
                    checkInTime.ToString("hh:mm tt");

                lateSheet.Cell(lateRow, 6).Value =
                    $"{lateMinutes} Min";

                lateRow++;
            }

            lateSheet.Columns()
                .AdjustToContents();

            using var stream = new MemoryStream();

            workbook.SaveAs(stream);

            return stream.ToArray();
        }
        public async Task<AttendanceDashboardDto> GetDashboardAttendance(
      ClaimsPrincipal user)
        {
            //await CheckMissingCheckouts();

            var emp = await GetEmployee(user);

            if (emp == null)
                throw new Exception("Invalid User");

            var today = ConvertToIST(DateTime.UtcNow).Date;

            var monthStart = new DateTime(
     today.Year,
     today.Month,
     1);

            var monthEnd = monthStart.AddMonths(1);

            // Monthly Attendance
            var attendance = await _context.Attendance
                .Where(x =>
    x.Employee_Id == emp.Employee_Id &&
    x.Attendance_Date >= monthStart &&
    x.Attendance_Date < monthEnd)
                .ToListAsync();

            // Holidays
            var holidays = await _context.Holidays
                .Where(x =>
                    x.Holiday_Date >= monthStart &&
                    x.Holiday_Date < monthEnd)
                .Select(x => x.Holiday_Date.Date)
                .ToListAsync();

            // Approved Leaves
            var leaves = await _context.EmployeeLeaves
    .Where(x =>
        x.EmployeeId == emp.Employee_Id &&
        x.Status != null &&
        x.Status.StartsWith("Approved"))
    .ToListAsync();

            int present = 0;
            int absent = 0;
            int halfDay = 0;
            int leave = 0;
            int workingDays = 0;
            var weeklyOffDays = await GetWeeklyOffDaysAsync(emp.Employee_Id);

            for (var date = monthStart.Date; date <= today; date = date.AddDays(1))
            {
                if (weeklyOffDays.Contains(date.DayOfWeek))
                    continue;

                if (holidays.Contains(date))
                    continue;

                workingDays++;

                bool isLeave = leaves.Any(l =>
                    date >= l.FromDate.Date &&
                    date <= l.ToDate.Date);

                if (isLeave)
                {
                    leave++;
                    continue;
                }

                var att = attendance.FirstOrDefault(x =>
                    x.Attendance_Date.Date == date);

                if (att == null)
                {
                    absent++;
                    continue;
                }

                switch (att.Status)
                {
                    case "Present":
                    case "Late":
                    case "MC":
                    case "LMC":
                        present++;
                        break;

                    case "Half Day":
                    case "Half-Day Leave":
                        halfDay++;
                        break;

                    case "OL": // varsha
                    case "On Leave": // varsha
                    case "Leave": // varsha
                        leave++; // varsha
                        break; // varsha

                    case "LOP":
                    case "Absent":
                        absent++;
                        break;
                }
            }

            double attendancePercentage = 0;

            if (workingDays > 0)
            {
                attendancePercentage = Math.Round(
     ((present + leave + (halfDay * 0.5)) / workingDays) * 100,
     1);
            }

            // Today's Hours
            var todayAttendance = attendance
                .FirstOrDefault(x =>
                    x.Attendance_Date.Date == today);

            string todayHours = "0h 0m";

            if (todayAttendance != null)
            {
                int minutes = 0;

                if (todayAttendance.Check_In.HasValue &&
                    !todayAttendance.Check_Out.HasValue)
                {
                    var now = ConvertToIST(DateTime.UtcNow);

                    minutes = (int)(now - ConvertToIST(todayAttendance.Check_In.Value)).TotalMinutes;

                    // Stop after 12 hours
                    minutes = Math.Min(minutes, 720);

                    // Remove break time
                    minutes -= todayAttendance.TotalBreakMinutes;

                    // Prevent negative values
                    minutes = Math.Max(minutes, 0);
                }
                else
                {
                    minutes = todayAttendance.WorkingMinutes;
                }

                todayHours = FormatHours(minutes);
            }
            // ==========================================
            // CURRENT RUNNING WEEK
            // ==========================================

            int diff = (7 + (today.DayOfWeek - DayOfWeek.Monday)) % 7;
            var monday = today.AddDays(-diff);
            var nextMonday = monday.AddDays(7);

            // Get attendance only for the current week
            var weekAttendance = await _context.Attendance
                .Where(a =>
                    a.Employee_Id == emp.Employee_Id &&
                    a.Attendance_Date >= monday &&
                    a.Attendance_Date < nextMonday)
                .AsNoTracking()
                .ToListAsync();

            // ==========================================
            // CURRENT WEEK TOTAL WORKING HOURS
            // ==========================================

            int currentWeekWorkingMinutes = 0;

            foreach (var att in weekAttendance)
            {
                // Don't include future dates
                if (att.Attendance_Date.Date > today)
                    continue;

                int minutes = 0;

                if (att.Check_In.HasValue &&
    (att.Check_Out.HasValue ||
     att.Attendance_Date.Date < today))
                {
                    minutes = att.WorkingMinutes;
                }
                else if (att.Check_In.HasValue &&
                         att.Attendance_Date.Date == today)
                {
                    // Employee is currently working today
                    var now = ConvertToIST(DateTime.UtcNow);

                    minutes = (int)(
                        now - ConvertToIST(att.Check_In.Value)
                    ).TotalMinutes;

                    // Maximum 12 hours
                    minutes = Math.Min(minutes, 720);

                    // Remove break time
                    minutes -= att.TotalBreakMinutes;

                    // Prevent negative value
                    minutes = Math.Max(minutes, 0);
                }

                currentWeekWorkingMinutes += minutes;
            }

            // Convert total current-week minutes to hours
            string currentWeekWorkingHours =
                FormatHours(currentWeekWorkingMinutes);


            // ==========================================
            // WEEKLY DISPLAY - MONDAY TO FRIDAY
            // ==========================================

            var weekHolidays = holidays
                .Where(x =>
                    x >= monday.Date &&
                    x < nextMonday.Date)
                .ToHashSet();

            var weekLeaves = leaves;

            var weeklyAttendance = new List<WeeklyWorkingHourDto>();

            for (int i = 0; i < 5; i++)
            {
                var date = monday.AddDays(i);

                var att = weekAttendance
                    .FirstOrDefault(x =>
                        x.Attendance_Date.Date == date.Date);

                string status;

                if (date > today)
                {
                    status = "-";
                }
                else if (weekHolidays.Contains(date.Date))
                {
                    status = "Holiday";
                }
                else if (weekLeaves.Any(x =>
                    date >= x.FromDate.Date &&
                    date <= x.ToDate.Date))
                {
                    status = "Leave";
                }
                else if (att == null)
                {
                    status = "Absent";
                }
                else
                {
                    status = att.Status switch
                    {
                        "Present" => "Present",
                        "Late" => "Late",
                        "Half Day" => "Half Day",
                        "Half-Day Leave" => "Half-Day Leave",
                        "OL" => "Leave", // varsha
                        "On Leave" => "Leave", // varsha
                        "L" => "Leave", // varsha
                        "LOP" => "Loss Of Pay",
                        "MC" => "Missed Checkout",
                        "LMC" => "Late Missed Checkout",
                        _ => att.Status ?? ""
                    };
                }

                // Individual day's hours
                int dailyWorkingMinutes = 0;

                if (att != null && att.Check_In.HasValue)
                {
                    // Completed attendance OR past missed-checkout attendance
                    if (att.Check_Out.HasValue || date.Date < today)
                    {
                        dailyWorkingMinutes = att.WorkingMinutes;
                    }
                    // Today is still running
                    else if (date.Date == today)
                    {
                        var now = ConvertToIST(DateTime.UtcNow);

                        dailyWorkingMinutes = (int)(
                            now - ConvertToIST(att.Check_In.Value)
                        ).TotalMinutes;

                        dailyWorkingMinutes = Math.Min(
                            dailyWorkingMinutes,
                            720);

                        dailyWorkingMinutes -= att.TotalBreakMinutes;

                        dailyWorkingMinutes = Math.Max(
                            dailyWorkingMinutes,
                            0);
                    }
                }
                weeklyAttendance.Add(new WeeklyWorkingHourDto
                {
                    Day = date.ToString("ddd"),
                    Date = date,
                    Status = status,

                    // This is only the individual day's hours
                    WorkingHours = FormatHours(dailyWorkingMinutes)
                });
            }
            return new AttendanceDashboardDto
            {
                AttendancePercentage = attendancePercentage,
                PresentDays = present,
                AbsentDays = absent,
                HalfDays = halfDay,
                LeaveDays = leave,

                TodayWorkingHours = todayHours,

                // TOTAL WORKING HOURS OF CURRENT WEEK
                CurrentWeekWorkingHours = currentWeekWorkingHours,

                WeeklyHours = weeklyAttendance
            };
        }

        public async Task<IActionResult> SaveLocation(EmployeeLocationDto dto)
        {
            var location = new EmployeeLocation
            {
                Latitude = dto.Latitude,
                Longitude = dto.Longitude
            };

            _context.EmployeeLocations.Add(location);

            await _context.SaveChangesAsync();

            return new OkObjectResult(new
            {
                Message = "Location saved successfully."
            });
        }
        public async Task<object> GetAdminDashboardOverview()
        {
            await CheckMissingCheckouts();

            // ==========================================
            // GET ADMIN ID FROM LOGGED-IN USER
            // ==========================================
            var user = _httpContextAccessor.HttpContext?.User;

            var adminIdClaim = user?.FindFirst("AdminId")?.Value;

            int adminId;

            if (!string.IsNullOrWhiteSpace(adminIdClaim) &&
                int.TryParse(adminIdClaim, out adminId))
            {
                // AdminId found directly from JWT
            }
            else
            {
                // If logged-in user is an employee/HR,
                // get AdminId through EmployeeId
                var employeeId = user?.FindFirst("EmployeeId")?.Value;

                if (string.IsNullOrWhiteSpace(employeeId))
                {
                    throw new UnauthorizedAccessException(
                        "AdminId/EmployeeId missing in token.");
                }

                var loggedInEmployee = await _context.Employees
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Employee_Id == employeeId);

                if (loggedInEmployee?.AdminId == null)
                {
                    throw new UnauthorizedAccessException(
                        "Logged-in user is not assigned to an Admin/company.");
                }

                adminId = loggedInEmployee.AdminId.Value;
            }

            // ==========================================
            // TODAY
            // ==========================================
            var today = DateTime.UtcNow.Date;

            // ==========================================
            // EMPLOYEES BELONGING TO THIS ADMIN
            // ==========================================
            //var adminEmployeeIds = await _context.Employees
            //    .Where(e =>
            //        e.AdminId == adminId &&
            //        e.Status == "Active")
            //    .Select(e => e.Employee_Id)
            //    .ToListAsync();

            //var totalEmployees = adminEmployeeIds.Count;

            var admin = await _context.Admins.AsNoTracking().FirstOrDefaultAsync(a => a.Id == adminId);

            var isOrg = admin != null && admin.OrganizationId.HasValue && admin.OrganizationId.Value > 0;

            int orgId = isOrg ? admin!.OrganizationId!.Value : 0;

            List<int> orgAdminIds = new List<int> { adminId };

            if (isOrg)

            {

                orgAdminIds = await _context.Admins

                    .AsNoTracking()

                    .Where(a => a.OrganizationId == orgId)

                    .Select(a => a.Id)

                    .ToListAsync();

            }

            var adminEmployeeIds = await _context.Employees

                .Where(e =>

                    (isOrg

                        ? (e.OrganizationId == orgId || (e.AdminId.HasValue && orgAdminIds.Contains(e.AdminId.Value)))

                        : e.AdminId == adminId) &&

                    e.Status == "Active")

                .Select(e => e.Employee_Id)

                .ToListAsync();

            var totalEmployees = adminEmployeeIds.Count;



            // ==========================================
            // TODAY'S ATTENDANCE - THIS ADMIN ONLY
            // ==========================================
            var attendance = await _context.Attendance
                .Where(a =>
                    a.Attendance_Date.Date == today &&
                    adminEmployeeIds.Contains(a.Employee_Id))
                .ToListAsync();

            // ==========================================
            // TODAY'S APPROVED LEAVES - THIS ADMIN ONLY
            // ==========================================
            var leaveEmployeeIds = await _context.EmployeeLeaves
                .Where(l =>
                    l.Status.StartsWith("Approved") &&
                    today >= l.FromDate.Date &&
                    today <= l.ToDate.Date &&
                    adminEmployeeIds.Contains(l.EmployeeId))
                .Select(l => l.EmployeeId)
                .Distinct()
                .ToListAsync();

            // ==========================================
            // PRESENT
            // ==========================================
            var present = attendance.Count(a =>
                a.Status == "Present" ||
                a.Status == "Half Day" ||
                a.Status == "Half-Day Leave");

            // ==========================================
            // LATE
            // ==========================================
            var late = attendance.Count(a =>
                a.Status == "Late");

            // ==========================================
            // ON LEAVE
            // ==========================================
            var onLeave = leaveEmployeeIds.Count;

            // ==========================================
            // ABSENT
            // ==========================================
            var absent = totalEmployees -
                         (present + late + onLeave);

            if (absent < 0)
                absent = 0;

            return new
            {
                TotalEmployees = totalEmployees,
                Present = present,
                Late = late,
                OnLeave = onLeave,
                Absent = absent
            };
        }
        public async Task<IActionResult> GetLocations()
        {
            var locations = await _context.EmployeeLocations
                .OrderByDescending(x => x.Id)
                .Select(x => new EmployeeLocationDto
                {
                    Id = x.Id,
                    Latitude = x.Latitude,
                    Longitude = x.Longitude
                })
                .ToListAsync();

            return new OkObjectResult(locations);
        }
        private void ApplyStatusColor(IXLCell cell, string status)
        {
            status = status?.Trim();

            cell.Style.Font.Bold = true;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = XLColor.LightGray;

            cell.Style.Font.FontColor = XLColor.Black;
            switch (status)
            {
                case "Present":
                case "P":
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DFF6DD");
                    cell.Value = "P";
                    break;

                case "Late":
                case "LT":
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DFF6DD");
                    cell.Value = "LT";
                    break;

                case "Late & Missed Checkout":
                case "LMC":
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DFF6DD");
                    cell.Value = "LMC";
                    break;

                case "Missed Checkout":
                case "MC":
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFE699"); // Light Orange
                    cell.Value = "MC";
                    break;

                case "Absent":
                case "A":
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FDE2E1");
                    cell.Value = "A";
                    break;

                case "Half Day":
                case "Half-Day Leave":
                case "HD":
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFF4CC");
                    cell.Value = "HD";
                    break;

                case "W":
                case "Weekend":
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E5E7EB");
                    cell.Value = "W";
                    break;

                case "H":
                case "Holiday":
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCEBFF");
                    cell.Value = "H";
                    break;

                case "L":
                case "On Leave":
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E9D5FF");
                    cell.Value = "OL";
                    break;

                case "LOP":
                case "Loss Of Pay":
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFB3B3");
                    cell.Value = "LOP";
                    break;

                default:
                    cell.Style.Fill.BackgroundColor = XLColor.White;
                    break;
            }
        }

        private async Task<ShiftMaster?> GetEmployeeShiftAsync(string employeeId)

        {

            var today = DateTime.UtcNow.Date;

            return await _context.EmployeeShiftAssignments

                .Include(x => x.Shift)

                .Where(x =>

                    x.Employee_Id == employeeId &&

                    x.IsActive &&

                    x.EffectiveFrom.Date <= today &&

                    (x.EffectiveTo == null || x.EffectiveTo.Value.Date >= today))

                .Select(x => x.Shift)

                .FirstOrDefaultAsync();

        }

        private async Task<ShiftMaster?> GetApplicableShiftAsync(string employeeId)
        {
            if (string.IsNullOrWhiteSpace(employeeId))
                return null;

            var empId = employeeId.Trim();
            var today = DateTime.UtcNow.Date;

            lock (_shiftCacheLock)
            {
                if (_shiftCache.TryGetValue(empId, out var cached) &&
                    cached.CachedAt.Date == today &&
                    DateTime.UtcNow - cached.CachedAt < ShiftCacheDuration)
                {
                    return cached.Shift;
                }
            }

            var resolvedShift = await ResolveApplicableShiftUncachedAsync(empId, employeeId, today);

            lock (_shiftCacheLock)
            {
                _shiftCache[empId] = (resolvedShift, DateTime.UtcNow);
            }

            return resolvedShift;
        }

        private async Task<ShiftMaster?> ResolveApplicableShiftUncachedAsync(string empId, string employeeId, DateTime today)
        {
            var tomorrow = today.AddDays(1);

            // 1. Check Team Membership (Team Override / Team Shift has highest authority for team members)
            var teamMember = await _context.TeamMembers
                .AsNoTracking()
                .Include(tm => tm.Team)
                .FirstOrDefaultAsync(tm => (tm.EmployeeId == empId || tm.EmployeeId == employeeId) && tm.Team != null && tm.Team.IsActive);

            if (teamMember != null)
            {
                var overrideData = await _context.TeamMemberOverrides
                    .AsNoTracking()
                    .FirstOrDefaultAsync(o => o.TeamMemberId == teamMember.Id);

                // If member has a custom shift override in the team
                if (overrideData != null && overrideData.CustomShift)
                {
                    if (overrideData.OverrideShiftId.HasValue && overrideData.OverrideShiftId.Value > 0)
                    {
                        return await _context.ShiftMasters
                            .AsNoTracking()
                            .FirstOrDefaultAsync(x => x.ShiftId == overrideData.OverrideShiftId.Value && x.IsActive);
                    }
                    else
                    {
                        // Explicitly Unassigned / No Shift -> Return null so AttendanceSettings are used
                        return null;
                    }
                }

                // If member has no override, check if the team has an assigned base shift
                if (teamMember.Team != null && teamMember.Team.IsActive && teamMember.Team.ShiftId.HasValue && teamMember.Team.ShiftId.Value > 0)
                {
                    return await _context.ShiftMasters
                        .AsNoTracking()
                        .FirstOrDefaultAsync(x => x.ShiftId == teamMember.Team.ShiftId.Value && x.IsActive);
                }

                // Team has NO shift assigned -> Return null so AttendanceSettings are used
                return null;
            }

            // 2. If employee is NOT in any active team, check Daily Shift Roster
            var rosterShiftId = await _context.ShiftRosters
                .AsNoTracking()
                .Where(x =>
                    (x.Employee_Id == empId || x.Employee_Id == employeeId) &&
                    x.RosterDate >= today &&
                    x.RosterDate < tomorrow &&
                    x.IsPublished)
                .Select(x => x.ShiftId)
                .FirstOrDefaultAsync();

            if (rosterShiftId != 0)
            {
                var rosterShift = await _context.ShiftMasters
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.ShiftId == rosterShiftId && x.IsActive);
                if (rosterShift != null)
                    return rosterShift;
            }

            // 3. Approved Shift Swap
            var swap = await _context.ShiftSwaps
                .AsNoTracking()
                .Where(x =>
                    (x.FromEmployeeId == empId || x.ToEmployeeId == empId) &&
                    x.ShiftDate.Date == today &&
                    (x.Status.StartsWith("Approved") || x.Status == "Accepted"))
                .FirstOrDefaultAsync();

            if (swap != null)
            {
                var swapShift = await _context.ShiftMasters
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.ShiftId == swap.ShiftId && x.IsActive);
                if (swapShift != null)
                    return swapShift;
            }

            // 4. Shift Rotation
            var rotation = await _context.ShiftRotations
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    (x.Employee_Id == empId || x.Employee_Id == employeeId) &&
                    x.IsActive &&
                    x.EffectiveFrom < tomorrow);

            if (rotation != null)
            {
                int shiftId = rotation.Shift1Id;
                if (rotation.RotationType == "Weekly")
                {
                    var weeks = (today - rotation.EffectiveFrom.Date).Days / 7;
                    var shifts = new List<int> { rotation.Shift1Id };
                    if (rotation.Shift2Id.HasValue) shifts.Add(rotation.Shift2Id.Value);
                    if (rotation.Shift3Id.HasValue) shifts.Add(rotation.Shift3Id.Value);
                    if (shifts.Count > 0)
                        shiftId = shifts[Math.Abs(weeks) % shifts.Count];
                }

                var rotationShift = await _context.ShiftMasters
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.ShiftId == shiftId && x.IsActive);
                if (rotationShift != null)
                    return rotationShift;
            }

            // 5. Direct Employee Shift Assignment (For employees without a team)
            var assignment = await _context.EmployeeShiftAssignments
                .AsNoTracking()
                .Where(x =>
                    (x.Employee_Id == empId || x.Employee_Id == employeeId) &&
                    x.IsActive &&
                    x.EffectiveFrom.Date <= today &&
                    (x.EffectiveTo == null || x.EffectiveTo.Value.Date >= today))
                .OrderByDescending(x => x.EffectiveFrom)
                .FirstOrDefaultAsync();

            if (assignment != null)
            {
                return await _context.ShiftMasters
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.ShiftId == assignment.ShiftId && x.IsActive);
            }

            // 6. No Shift Assigned -> Return null to use AttendanceSettings
            return null;
        }

        private async Task<bool> IsWeeklyOffAsync(string employeeId, DateTime date)

        {

            var weeklyOff = await _context.EmployeeWeeklyOffs

                .AsNoTracking()

                .FirstOrDefaultAsync(x =>

                    x.Employee_Id == employeeId &&

                    x.IsActive &&

                    x.EffectiveFrom.Date <= date.Date &&

                    (x.EffectiveTo == null || x.EffectiveTo >= date.Date));

            if (weeklyOff == null)

                return false;

            return weeklyOff.DayName.Equals(

                date.DayOfWeek.ToString(),

                StringComparison.OrdinalIgnoreCase);

        }


        //vishnu change

        public Task<ShiftMaster?> GetShiftForMonitoringAsync(string employeeId)

        {

            return GetApplicableShiftAsync(employeeId);

        }

        //


    }
}

