using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services
{
    // =====================================================================
    // ATTENDANCE GATE
    // Activity may be recorded only inside a valid attendance window:
    //   start = Check_In
    //   end   = Check_Out, or when there is no checkout:
    //           min(shift end + grace + LateCheckoutMinutes, Check_In + AutoCheckoutHours)
    //           (no shift resolved -> Check_In + AutoCheckoutHours only; default 12 h)
    // Blocked: approved full-day leave on the attendance day (WFH is not leave).
    // Holidays and weekly offs do not block: a valid check-in means working.
    // Any failure to verify attendance -> disabled (fail safe).
    // All times are UTC; shift times are IST wall-clock times.
    // =====================================================================

    public static class GateReasons
    {
        public const string Monitoring = "Monitoring";
        public const string NotCheckedIn = "NotCheckedIn";
        public const string CheckedOut = "CheckedOut";
        public const string BeyondAllowedEnd = "BeyondAllowedEnd";
        public const string OnApprovedLeave = "OnApprovedLeave";
        public const string InvalidAttendance = "InvalidAttendance";
        public const string AttendanceUnavailable = "AttendanceUnavailable";
    }

    public sealed record ShiftWindow(
        TimeSpan Start,
        TimeSpan End,
        int GraceMinutes,
        int LateCheckoutMinutes,
        int AutoCheckoutHours,
        bool EndsNextDay,
        int EarlyCheckInMinutes = 30);

    public sealed record AttendanceSnapshot(
        int AttendanceId,
        DateTime CheckInUtc,
        DateTime? CheckOutUtc,
        string? Status);

    public sealed record GateResult(
        bool Enabled,
        string Reason,
        int? AttendanceId,
        DateTime? WindowStartUtc,
        DateTime? WindowEndUtc,
        // Window may be used to finish counting an interval that started inside it
        // (e.g. the minute before checkout). False for leave/invalid/unavailable.
        bool WindowCountable)
    {
        public static GateResult Disabled(string reason) =>
            new(false, reason, null, null, null, false);
    }

    public static class AttendanceGate
    {
        public const int DefaultAutoCheckoutHours = 12;

        private static readonly TimeZoneInfo Ist = ResolveIst();

        private static TimeZoneInfo ResolveIst()
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); }
            catch { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
        }

        public static DateTime ToIst(DateTime utc) =>
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Unspecified), Ist);

        public static DateTime IstToUtc(DateTime ist) =>
            TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(ist, DateTimeKind.Unspecified), Ist);

        // Latest moment activity may be recorded for an attendance with no checkout.
        public static DateTime AllowedEndUtc(DateTime checkInUtc, ShiftWindow? shift)
        {
            int hours = shift?.AutoCheckoutHours > 0 ? shift.AutoCheckoutHours : DefaultAutoCheckoutHours;
            var cap = checkInUtc.AddHours(hours);

            if (shift == null)
            {
                return cap;
            }

            // The check-in belongs to the shift instance that started on the IST day of
            // check-in or the day before (night shift, check-in after midnight):
            //   1. the instance whose [start - early check-in, limit] contains the check-in,
            //      latest start first;
            //   2. otherwise (very early check-in) the earliest limit after check-in.
            var checkInIst = ToIst(checkInUtc);
            DateTime? containing = null;
            DateTime? earliestAfter = null;

            foreach (var day in new[] { checkInIst.Date.AddDays(-1), checkInIst.Date })
            {
                var startIst = day.Add(shift.Start);
                var endIst = day.Add(shift.End);

                if (shift.EndsNextDay || shift.End <= shift.Start)
                {
                    endIst = endIst.AddDays(1);
                }

                var opensUtc = IstToUtc(startIst).AddMinutes(-Math.Max(0, shift.EarlyCheckInMinutes));
                var limit = IstToUtc(endIst)
                    .AddMinutes(Math.Max(0, shift.GraceMinutes))
                    .AddMinutes(Math.Max(0, shift.LateCheckoutMinutes));

                if (limit <= checkInUtc)
                {
                    continue;
                }

                if (opensUtc <= checkInUtc)
                {
                    containing = limit; // later day overrides: latest start wins
                }

                if (earliestAfter == null || limit < earliestAfter)
                {
                    earliestAfter = limit;
                }
            }

            var limitUtc = containing ?? earliestAfter;

            // Checked in after this shift's limit (out-of-shift work): only the cap applies.
            return limitUtc.HasValue && limitUtc.Value < cap ? limitUtc.Value : cap;
        }

        public static GateResult Evaluate(
            AttendanceSnapshot? attendance,
            ShiftWindow? shift,
            bool onApprovedLeave,
            DateTime nowUtc)
        {
            if (attendance == null)
            {
                return GateResult.Disabled(GateReasons.NotCheckedIn);
            }

            var start = attendance.CheckInUtc;
            var checkOut = EffectiveCheckOut(start, attendance.CheckOutUtc);

            if (checkOut.HasValue && checkOut.Value <= start)
            {
                return GateResult.Disabled(GateReasons.InvalidAttendance);
            }

            if (onApprovedLeave)
            {
                return GateResult.Disabled(GateReasons.OnApprovedLeave) with
                {
                    AttendanceId = attendance.AttendanceId
                };
            }

            var end = checkOut ?? AllowedEndUtc(start, shift);

            string reason;
            bool enabled = false;

            if (nowUtc < start)
            {
                reason = GateReasons.NotCheckedIn;
            }
            else if (nowUtc >= end)
            {
                // A session whose window closed on an earlier IST day (e.g. checkout or a
                // missed checkout on Friday, evaluated on Monday morning) is not today's
                // state: the employee simply has not checked in yet. Window values are
                // unchanged, so clipping of that earlier session is not affected.
                if (ToIst(nowUtc).Date > ToIst(end).Date)
                {
                    reason = GateReasons.NotCheckedIn;
                }
                else
                {
                    reason = checkOut.HasValue
                        ? GateReasons.CheckedOut
                        : GateReasons.BeyondAllowedEnd;
                }
            }
            else
            {
                reason = GateReasons.Monitoring;
                enabled = true;
            }

            return new GateResult(enabled, reason, attendance.AttendanceId, start, end, true);
        }

        // Same-day re-check-in: the attendance module reuses the day's row, overwriting
        // Check_In but leaving the earlier session's Check_Out. A checkout EARLIER than the
        // check-in therefore belongs to the previous session; the current one is open.
        // (Checkout equal to check-in stays invalid.)
        public static DateTime? EffectiveCheckOut(DateTime checkInUtc, DateTime? checkOutUtc) =>
            checkOutUtc.HasValue && checkOutUtc.Value < checkInUtc ? null : checkOutUtc;

        // Earlier sessions of the same attendance row (re-check-in), as recorded by the
        // gate. A recorded session counts only if it was closed and ended no later than
        // the row's CURRENT check-in; anything else is a correction of the row, and the
        // corrected values win (activity is re-clipped to them).
        public static List<(DateTime Start, DateTime End)> EarlierSessions(
            DateTime currentCheckInUtc,
            IEnumerable<(DateTime CheckInUtc, DateTime? CheckOutUtc)> recorded)
        {
            return recorded
                .Where(r => r.CheckOutUtc.HasValue &&
                            r.CheckInUtc < r.CheckOutUtc.Value &&
                            r.CheckOutUtc.Value <= currentCheckInUtc &&
                            r.CheckInUtc != currentCheckInUtc)
                .Select(r => (r.CheckInUtc, r.CheckOutUtc!.Value))
                .Distinct()
                .OrderBy(r => r.CheckInUtc)
                .ToList();
        }

        // Seconds of [previous, now] that fall inside the window, capped at maxSeconds.
        public static long CountableSeconds(
            DateTime? previousUtc,
            DateTime nowUtc,
            GateResult gate,
            int maxSeconds)
        {
            if (!previousUtc.HasValue || !gate.WindowCountable ||
                !gate.WindowStartUtc.HasValue || !gate.WindowEndUtc.HasValue)
            {
                return 0;
            }

            var from = previousUtc.Value > gate.WindowStartUtc.Value ? previousUtc.Value : gate.WindowStartUtc.Value;
            var to = nowUtc < gate.WindowEndUtc.Value ? nowUtc : gate.WindowEndUtc.Value;
            var seconds = (to - from).TotalSeconds;

            return (long)Math.Clamp(seconds, 0, Math.Max(0, maxSeconds));
        }

        public static DateTime TrimToSeconds(DateTime value) =>
            new(value.Ticks - value.Ticks % TimeSpan.TicksPerSecond, value.Kind);

        // The exact segment a heartbeat counts: [previous, now] inside the window, in whole
        // seconds (MySQL DATETIME), at most maxSeconds long. After a gap (sleep/offline)
        // the segment is the time right after the last confirmed contact.
        public static (DateTime StartUtc, DateTime EndUtc)? CountableRange(
            DateTime? previousUtc,
            DateTime nowUtc,
            GateResult gate,
            int maxSeconds)
        {
            if (!previousUtc.HasValue || !gate.WindowCountable ||
                !gate.WindowStartUtc.HasValue || !gate.WindowEndUtc.HasValue || maxSeconds <= 0)
            {
                return null;
            }

            var from = TrimToSeconds(previousUtc.Value > gate.WindowStartUtc.Value ? previousUtc.Value : gate.WindowStartUtc.Value);
            var to = TrimToSeconds(nowUtc < gate.WindowEndUtc.Value ? nowUtc : gate.WindowEndUtc.Value);

            if (to <= from)
            {
                return null;
            }

            if ((to - from).TotalSeconds > maxSeconds)
            {
                to = from.AddSeconds(maxSeconds);
            }

            return (from, to);
        }

        // Total seconds of the union of `segments` that lies inside the union of `windows`.
        // Overlapping input (e.g. a race between two heartbeats) is never counted twice,
        // so the result can never exceed the total attendance time.
        public static long ClippedSeconds(
            IEnumerable<(DateTime Start, DateTime End)> segments,
            IReadOnlyList<(DateTime Start, DateTime End)> windows)
        {
            var mergedWindows = Merge(windows);
            long total = 0;

            foreach (var seg in Merge(segments))
            {
                foreach (var w in mergedWindows)
                {
                    var s = seg.Start > w.Start ? seg.Start : w.Start;
                    var e = seg.End < w.End ? seg.End : w.End;

                    if (e > s)
                    {
                        total += (long)(e - s).TotalSeconds;
                    }
                }
            }

            return total;
        }

        public static List<(DateTime Start, DateTime End)> Merge(IEnumerable<(DateTime Start, DateTime End)> ranges)
        {
            var result = new List<(DateTime Start, DateTime End)>();

            foreach (var r in ranges.Where(r => r.End > r.Start).OrderBy(r => r.Start))
            {
                if (result.Count > 0 && r.Start <= result[^1].End)
                {
                    if (r.End > result[^1].End)
                    {
                        result[^1] = (result[^1].Start, r.End);
                    }
                }
                else
                {
                    result.Add(r);
                }
            }

            return result;
        }

        // Window of an attendance row as it is NOW (after any correction).
        // Null when the row cannot contain activity (no check-in, checkout not after check-in).
        public static (DateTime Start, DateTime End)? CurrentWindow(
            DateTime? checkInUtc,
            DateTime? checkOutUtc,
            ShiftWindow? shift,
            DateTime nowUtc)
        {
            if (!checkInUtc.HasValue)
            {
                return null;
            }

            var start = checkInUtc.Value;
            var checkOut = EffectiveCheckOut(start, checkOutUtc);
            DateTime end;

            if (checkOut.HasValue)
            {
                end = checkOut.Value;
            }
            else
            {
                end = AllowedEndUtc(start, shift);

                if (end > nowUtc)
                {
                    end = nowUtc;
                }
            }

            return end > start ? (start, end) : null;
        }

        // employeeleave / workfromhomerequests use free-text statuses such as
        // "Approved", "Approved By admin", "Approved As WFH By Vijitha", "Approved As Leave By admin".
        public static bool IsApproved(string? status) =>
            status != null && status.Trim().StartsWith("Approved", StringComparison.OrdinalIgnoreCase);

        public static bool IsWfh(string? value) =>
            value != null && value.Contains("WFH", StringComparison.OrdinalIgnoreCase);
    }

    public interface IAttendanceGateService
    {
        Task<GateResult> EvaluateAsync(string employeeId, DateTime nowUtc);

        // Current attendance windows (after corrections) per employee that may overlap
        // [fromUtc, toUtc). Used by reports to re-clip stored activity.
        Task<Dictionary<string, List<(DateTime Start, DateTime End)>>> GetAttendanceWindowsAsync(
            IReadOnlyCollection<string> employeeIds,
            DateTime fromUtc,
            DateTime toUtc,
            DateTime nowUtc);

        // Same windows plus the recorded check-in / checkout (checkout null = still open).
        Task<Dictionary<string, List<AttendanceWindowDetail>>> GetAttendanceDetailsAsync(
            IReadOnlyCollection<string> employeeIds,
            DateTime fromUtc,
            DateTime toUtc,
            DateTime nowUtc);
    }

    public sealed record AttendanceWindowDetail(DateTime Start, DateTime End, DateTime CheckIn, DateTime? CheckOut);

    public class AttendanceGateService : IAttendanceGateService
    {
        private readonly AppDbContext _context;
        private readonly IAttendanceService _attendanceService;
        private readonly ILogger<AttendanceGateService> _logger;

        public AttendanceGateService(
            AppDbContext context,
            IAttendanceService attendanceService,
            ILogger<AttendanceGateService> logger)
        {
            _context = context;
            _attendanceService = attendanceService;
            _logger = logger;
        }

        public async Task<GateResult> EvaluateAsync(string employeeId, DateTime nowUtc)
        {
            try
            {
                // Latest attendance that has started. Read fresh every time so manual
                // corrections and checkouts take effect on the next heartbeat.
                // MySQL DATETIME rounds to the nearest second, so a check-in made in the
                // last half second can be stored up to 1 s "in the future".
                var tolerance = nowUtc.AddSeconds(1);

                var row = await _context.Attendance
                    .AsNoTracking()
                    .Where(a =>
                        a.Employee_Id == employeeId &&
                        a.Check_In != null &&
                        a.Check_In <= tolerance)
                    .OrderByDescending(a => a.Check_In)
                    .Select(a => new { a.Id, a.Check_In, a.Check_Out, a.Status })
                    .FirstOrDefaultAsync();

                if (row == null)
                {
                    return GateResult.Disabled(GateReasons.NotCheckedIn);
                }

                var snapshot = new AttendanceSnapshot(row.Id, row.Check_In!.Value, row.Check_Out, row.Status);
                var effectiveCheckOut = AttendanceGate.EffectiveCheckOut(snapshot.CheckInUtc, snapshot.CheckOutUtc);

                await RecordSessionAsync(employeeId, snapshot);

                // Only the window of an open attendance depends on the shift.
                ShiftWindow? shift = null;

                if (effectiveCheckOut == null)
                {
                    var master = await _attendanceService.GetShiftForMonitoringAsync(employeeId);

                    if (master != null)
                    {
                        shift = new ShiftWindow(
                            master.StartTime,
                            master.EndTime,
                            master.GraceTimeMinutes,
                            master.LateCheckoutMinutes,
                            master.AutoCheckoutHours,
                            master.IsNightShift || master.ShiftEndNextDay != 0,
                            master.EarlyCheckInMinutes);
                    }
                }

                var attendanceDay = AttendanceGate.ToIst(snapshot.CheckInUtc).Date;
                bool onLeave = await IsOnApprovedFullDayLeaveAsync(employeeId, attendanceDay);

                // Rounded-up check-in (<= 1 s ahead): evaluate at the check-in instant.
                var evaluateAt = snapshot.CheckInUtc > nowUtc ? snapshot.CheckInUtc : nowUtc;

                return AttendanceGate.Evaluate(snapshot, shift, onLeave, evaluateAt);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Attendance gate could not verify attendance for {EmployeeId}.", employeeId);
                return GateResult.Disabled(GateReasons.AttendanceUnavailable);
            }
        }

        // Keeps the session of the attendance row as the gate sees it now, so a later
        // re-check-in (which overwrites the row) does not erase the earlier session.
        //   open / closed row      -> upsert (row, Check_In) with its effective checkout
        //   stale checkout (< Check_In, i.e. re-checked in) -> also close the earlier open
        //                            session of the row at that checkout, in case the
        //                            device was offline when the employee checked out.
        // Raw SQL so nothing tracked by the caller is saved. Failure (e.g. the script
        // has not been run) never affects the gate decision.
        private async Task RecordSessionAsync(string employeeId, AttendanceSnapshot snapshot)
        {
            try
            {
                var checkIn = snapshot.CheckInUtc;
                var effective = AttendanceGate.EffectiveCheckOut(checkIn, snapshot.CheckOutUtc);

                if (effective.HasValue && effective.Value <= checkIn)
                {
                    return; // Invalid row: nothing to keep.
                }

                await _context.Database.ExecuteSqlInterpolatedAsync($@"
                    INSERT INTO AttendanceMonitoringSessions (AttendanceId, EmployeeId, CheckInUtc, CheckOutUtc, CreatedAt)
                    VALUES ({snapshot.AttendanceId}, {employeeId}, {checkIn}, {effective}, UTC_TIMESTAMP())
                    ON DUPLICATE KEY UPDATE CheckOutUtc = VALUES(CheckOutUtc)");

                if (snapshot.CheckOutUtc.HasValue && effective == null)
                {
                    var previousCheckOut = snapshot.CheckOutUtc.Value;

                    await _context.Database.ExecuteSqlInterpolatedAsync($@"
                        UPDATE AttendanceMonitoringSessions
                        SET CheckOutUtc = {previousCheckOut}
                        WHERE AttendanceId = {snapshot.AttendanceId}
                          AND CheckOutUtc IS NULL
                          AND CheckInUtc < {previousCheckOut}");
                }

                // Any other session of the row still open now is a check-in that was
                // corrected (not a re-check-in): forget it so the correction wins.
                await _context.Database.ExecuteSqlInterpolatedAsync($@"
                    DELETE FROM AttendanceMonitoringSessions
                    WHERE AttendanceId = {snapshot.AttendanceId}
                      AND CheckOutUtc IS NULL
                      AND CheckInUtc <> {checkIn}");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Attendance session for {EmployeeId} could not be recorded.", employeeId);
            }
        }

        public async Task<Dictionary<string, List<(DateTime Start, DateTime End)>>> GetAttendanceWindowsAsync(
            IReadOnlyCollection<string> employeeIds,
            DateTime fromUtc,
            DateTime toUtc,
            DateTime nowUtc)
        {
            var details = await GetAttendanceDetailsAsync(employeeIds, fromUtc, toUtc, nowUtc);
            return details.ToDictionary(kv => kv.Key, kv => kv.Value.Select(d => (d.Start, d.End)).ToList());
        }

        public async Task<Dictionary<string, List<AttendanceWindowDetail>>> GetAttendanceDetailsAsync(
            IReadOnlyCollection<string> employeeIds,
            DateTime fromUtc,
            DateTime toUtc,
            DateTime nowUtc)
        {
            var result = employeeIds.Distinct().ToDictionary(id => id, _ => new List<AttendanceWindowDetail>());

            if (result.Count == 0)
            {
                return result;
            }

            var ids = result.Keys.ToList();

            // A window lasts at most AutoCheckoutHours (or until an explicit checkout), so
            // check-ins from the day before the range can still reach into it.
            var loadFrom = fromUtc.AddDays(-1);

            var rows = await _context.Attendance
                .AsNoTracking()
                .Where(a =>
                    ids.Contains(a.Employee_Id) &&
                    a.Check_In != null &&
                    a.Check_In >= loadFrom &&
                    a.Check_In < toUtc)
                .Select(a => new { a.Id, a.Employee_Id, a.Check_In, a.Check_Out })
                .ToListAsync();

            if (rows.Count == 0)
            {
                return result;
            }

            // Earlier sessions of re-checked-in rows (missing table -> none).
            var attendanceIds = rows.Select(r => r.Id).ToList();
            var recorded = new Dictionary<int, List<(DateTime CheckInUtc, DateTime? CheckOutUtc)>>();

            try
            {
                var sessions = await _context.AttendanceMonitoringSessions
                    .AsNoTracking()
                    .Where(s => attendanceIds.Contains(s.AttendanceId) && s.CheckOutUtc != null)
                    .Select(s => new { s.AttendanceId, s.CheckInUtc, s.CheckOutUtc })
                    .ToListAsync();

                recorded = sessions
                    .GroupBy(s => s.AttendanceId)
                    .ToDictionary(g => g.Key, g => g.Select(s => (s.CheckInUtc, s.CheckOutUtc)).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Recorded attendance sessions unavailable; reports use the current attendance only.");
            }

            var fromDay = AttendanceGate.ToIst(loadFrom).Date;
            var toDay = AttendanceGate.ToIst(toUtc).Date;

            var leaves = await _context.EmployeeLeaves
                .AsNoTracking()
                .Where(l => ids.Contains(l.EmployeeId!) && l.FromDate <= toDay && l.ToDate >= fromDay)
                .Select(l => new { l.EmployeeId, l.FromDate, l.ToDate, l.Status, l.LeaveType, l.ApprovedType })
                .ToListAsync();

            var wfhLeaves = await _context.WorkFromHomeRequests
                .AsNoTracking()
                .Where(w => ids.Contains(w.EmployeeId) && w.FromDate <= toDay && w.ToDate >= fromDay)
                .Select(w => new { w.EmployeeId, w.FromDate, w.ToDate, w.Status, w.ApprovedType })
                .ToListAsync();

            bool OnLeave(string employeeId, DateTime day) =>
                leaves.Any(l =>
                    l.EmployeeId == employeeId && l.FromDate.Date <= day && l.ToDate.Date >= day &&
                    AttendanceGate.IsApproved(l.Status) &&
                    !AttendanceGate.IsWfh(l.Status) && !AttendanceGate.IsWfh(l.LeaveType) && !AttendanceGate.IsWfh(l.ApprovedType)) ||
                wfhLeaves.Any(w =>
                    w.EmployeeId == employeeId && w.FromDate.Date <= day && w.ToDate.Date >= day &&
                    AttendanceGate.IsApproved(w.Status) &&
                    ((w.Status ?? string.Empty).Contains("As Leave", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(w.ApprovedType, "Leave", StringComparison.OrdinalIgnoreCase)));

            var shiftCache = new Dictionary<string, ShiftWindow?>();

            foreach (var row in rows)
            {
                ShiftWindow? shift = null;
                var effectiveCheckOut = AttendanceGate.EffectiveCheckOut(row.Check_In!.Value, row.Check_Out);

                if (effectiveCheckOut == null)
                {
                    if (!shiftCache.TryGetValue(row.Employee_Id, out shift))
                    {
                        var master = await _attendanceService.GetShiftForMonitoringAsync(row.Employee_Id);
                        shift = master == null ? null : new ShiftWindow(
                            master.StartTime, master.EndTime, master.GraceTimeMinutes, master.LateCheckoutMinutes,
                            master.AutoCheckoutHours, master.IsNightShift || master.ShiftEndNextDay != 0,
                            master.EarlyCheckInMinutes);
                        shiftCache[row.Employee_Id] = shift;
                    }
                }

                if (OnLeave(row.Employee_Id, AttendanceGate.ToIst(row.Check_In!.Value).Date))
                {
                    continue;
                }

                if (recorded.TryGetValue(row.Id, out var earlier))
                {
                    foreach (var (start, end) in AttendanceGate.EarlierSessions(row.Check_In!.Value, earlier))
                    {
                        result[row.Employee_Id].Add(new AttendanceWindowDetail(start, end, start, end));
                    }
                }

                var window = AttendanceGate.CurrentWindow(row.Check_In, row.Check_Out, shift, nowUtc);

                if (window.HasValue)
                {
                    result[row.Employee_Id].Add(new AttendanceWindowDetail(window.Value.Start, window.Value.End, row.Check_In!.Value, effectiveCheckOut));
                }
            }

            return result;
        }

        private async Task<bool> IsOnApprovedFullDayLeaveAsync(string employeeId, DateTime day)
        {
            // Leave records have no half-day field, so an approved leave covers the full day.
            var leaves = await _context.EmployeeLeaves
                .AsNoTracking()
                .Where(l =>
                    l.EmployeeId == employeeId &&
                    l.FromDate <= day &&
                    l.ToDate >= day)
                .Select(l => new { l.Status, l.LeaveType, l.ApprovedType })
                .ToListAsync();

            if (leaves.Any(l =>
                    AttendanceGate.IsApproved(l.Status) &&
                    !AttendanceGate.IsWfh(l.Status) &&
                    !AttendanceGate.IsWfh(l.LeaveType) &&
                    !AttendanceGate.IsWfh(l.ApprovedType)))
            {
                return true;
            }

            // A WFH request approved as leave ("Approved As Leave By ...") is leave.
            var wfh = await _context.WorkFromHomeRequests
                .AsNoTracking()
                .Where(w =>
                    w.EmployeeId == employeeId &&
                    w.FromDate <= day &&
                    w.ToDate >= day)
                .Select(w => new { w.Status, w.ApprovedType })
                .ToListAsync();

            return wfh.Any(w =>
                AttendanceGate.IsApproved(w.Status) &&
                ((w.Status ?? string.Empty).Contains("As Leave", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(w.ApprovedType, "Leave", StringComparison.OrdinalIgnoreCase)));
        }
    }
}
