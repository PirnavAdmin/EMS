using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services
{
    // Daily activity figures per employee, shared by My Activity, the admin idle
    // report, the activity report and Activity Monitoring history. Everything is
    // clipped to the CURRENT attendance (after HR/Admin corrections).
    //   tracked  = time covered by heartbeat segments inside attendance
    //   Active / WorkActivity / Meeting / Idle
    //            classified segments (never overlapping; sum == tracked).
    //            Days recorded before classification: Active/Idle as before
    //            (idle from idle periods, active = tracked - idle).
    //   Offline  = attendance time up to now with no heartbeat (agent off, no network,
    //            sleep). Never counted as Idle.
    // Days are UTC calendar days, the same as EmployeeActivitySessions.
    public static class IdleReportCalculator
    {
        public const int MaxRangeDays = 92;

        public sealed record DayRow(
            long ActivitySessionId,
            string EmployeeId,
            string EmployeeName,
            DateTime Date,
            long ActiveSeconds,
            long IdleSeconds,
            long TrackedSeconds,
            double IdlePercentage,
            int IdlePeriods,
            DateTime? LastHeartbeat,
            // Corrected attendance time on this UTC day; TrackedSeconds never exceeds it.
            long AttendanceSeconds)
        {
            public long WorkSeconds { get; init; }
            public long MeetingSeconds { get; init; }
            public long OfflineSeconds { get; init; }
            public DateTime? CheckIn { get; init; }
            public DateTime? CheckOut { get; init; }
            public bool CheckedOut { get; init; }
            public string? Department { get; init; }
            public bool Classified { get; init; }
        }

        public static bool TryParseRange(
            string? fromDate,
            string? toDate,
            out DateTime from,
            out DateTime toExclusive,
            out string? error) =>
            TryParseRange(fromDate, toDate, MaxRangeDays, out from, out toExclusive, out error);

        public static bool TryParseRange(
            string? fromDate,
            string? toDate,
            int maxDays,
            out DateTime from,
            out DateTime toExclusive,
            out string? error)
        {
            error = null;
            var today = DateTime.UtcNow.Date;

            to(toDate, today.AddDays(1), out toExclusive);
            to(fromDate, toExclusive.AddDays(-7), out from, isFrom: true);

            if (from >= toExclusive)
            {
                error = "fromDate must be on or before toDate.";
                return false;
            }

            if ((toExclusive - from).TotalDays > maxDays)
            {
                error = $"The date range cannot be longer than {maxDays} days.";
                return false;
            }

            return true;

            static void to(string? text, DateTime fallback, out DateTime value, bool isFrom = false)
            {
                if (DateTime.TryParseExact(
                        text,
                        "yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None,
                        out var parsed))
                {
                    value = isFrom ? parsed.Date : parsed.Date.AddDays(1);
                }
                else
                {
                    value = fallback;
                }
            }
        }

        public static async Task<List<DayRow>> BuildAsync(
            AppDbContext context,
            IQueryable<Employee> employees,
            DateTime rangeStart,
            DateTime toExclusive,
            string? search,
            IAttendanceGateService gate,
            bool includeAttendanceOnlyDays = false)
        {
            var term = search?.Trim();
            var now = DateTime.UtcNow;

            if (!string.IsNullOrWhiteSpace(term))
            {
                employees = employees.Where(e => e.Employee_Id.Contains(term) || e.Name.Contains(term));
            }

            var sessions = await (
                from s in context.EmployeeActivitySessions.AsNoTracking()
                join e in employees on s.EmployeeId equals e.Employee_Id
                where s.CheckInTime >= rangeStart && s.CheckInTime < toExclusive
                select new
                {
                    s.ActivitySessionId,
                    s.EmployeeId,
                    EmployeeName = e.Name,
                    e.Department,
                    s.CheckInTime,
                    s.LastHeartbeat,
                    Active = s.ActiveDurationSeconds ?? 0,
                    Idle = s.IdleDurationSeconds ?? 0
                }).ToListAsync();

            // Employees that can appear: with a session, or (activity report / My Activity)
            // with attendance but no agent data at all (fully Offline).
            var people = includeAttendanceOnlyDays
                ? await employees.AsNoTracking().Select(e => new { e.Employee_Id, e.Name, e.Department }).ToListAsync()
                : sessions.Select(s => new { Employee_Id = s.EmployeeId, Name = s.EmployeeName, s.Department }).DistinctBy(x => x.Employee_Id).ToList();

            if (people.Count == 0)
            {
                return new List<DayRow>();
            }

            var sessionIds = sessions.Select(s => s.ActivitySessionId).ToList();

            var periods = sessionIds.Count == 0
                ? new()
                : await context.EmployeeIdleSessions
                    .AsNoTracking()
                    .Where(p => sessionIds.Contains(p.ActivitySessionId))
                    .Select(p => new { p.ActivitySessionId, p.IdleStart, p.IdleEnd })
                    .ToListAsync();

            var periodsBySession = periods.GroupBy(p => p.ActivitySessionId).ToDictionary(g => g.Key, g => g.ToList());
            var intervalsBySession = await LoadSegmentsAsync(context, sessionIds);

            // CURRENT attendance (after HR/Admin corrections).
            var attendance = await gate.GetAttendanceDetailsAsync(
                people.Select(p => p.Employee_Id).Distinct().ToList(), rangeStart, toExclusive, now);

            List<(DateTime Start, DateTime End)> DayWindows(string employeeId, DateTime dayStart, DateTime cap)
            {
                var dayEnd = dayStart.AddDays(1);
                if (cap < dayEnd) dayEnd = cap;

                return AttendanceGate.Merge(
                    (attendance.TryGetValue(employeeId, out var w) ? w : new())
                        .Select(x => (Start: x.Start > dayStart ? x.Start : dayStart, End: x.End < dayEnd ? x.End : dayEnd))
                        .Where(x => x.End > x.Start));
            }

            (DateTime? In, DateTime? Out, bool Closed) Times(string employeeId, DateTime dayStart)
            {
                var dayEnd = dayStart.AddDays(1);
                var rows = (attendance.TryGetValue(employeeId, out var w) ? w : new())
                    .Where(x => x.End > dayStart && x.Start < dayEnd)
                    .ToList();

                if (rows.Count == 0) return (null, null, false);

                bool closed = rows.All(r => r.CheckOut.HasValue);
                return (rows.Min(r => r.CheckIn), closed ? rows.Max(r => r.CheckOut) : null, closed);
            }

            var result = new List<DayRow>();

            foreach (var s in sessions)
            {
                var dayStart = s.CheckInTime.Date;
                var dayWindows = DayWindows(s.EmployeeId, dayStart, DateTime.MaxValue);
                var windowsToNow = DayWindows(s.EmployeeId, dayStart, now);
                long attendanceSeconds = dayWindows.Sum(x => (long)(x.End - x.Start).TotalSeconds);
                long attendanceToNow = windowsToNow.Sum(x => (long)(x.End - x.Start).TotalSeconds);

                long tracked, idle, active, work = 0, meeting = 0;
                int count = 0;
                bool classified = false;
                bool hasSegments = intervalsBySession.TryGetValue(s.ActivitySessionId, out var segs) && segs.Count > 0;

                if (periodsBySession.TryGetValue(s.ActivitySessionId, out var list) && list.Count > 0)
                {
                    count = list
                        .Select(p => (Start: p.IdleStart, End: p.IdleEnd ?? s.LastHeartbeat ?? p.IdleStart))
                        .Count(p => AttendanceGate.ClippedSeconds(new[] { p }, dayWindows) > 0);
                }

                if (hasSegments && segs!.Any(x => x.Classification != null))
                {
                    // Multi-signal day: one class per second, sum == tracked.
                    classified = true;
                    var split = ActivityClassifier.Breakdown(
                        segs!.Select(x => (x.Start, x.End, x.Classification ?? x.Kind)), dayWindows);
                    active = split[ActivityClasses.Active];
                    work = split[ActivityClasses.WorkActivity];
                    meeting = split[ActivityClasses.Meeting];
                    idle = split[ActivityClasses.Idle];
                    tracked = active + work + meeting + idle;
                }
                else
                {
                    tracked = hasSegments
                        ? AttendanceGate.ClippedSeconds(segs!.Select(x => (x.Start, x.End)), dayWindows)
                        // Legacy day (no segments): capped at the corrected attendance time.
                        : Math.Min(Math.Max(0, s.Active) + Math.Max(0, s.Idle), attendanceSeconds);

                    if (list != null && list.Count > 0)
                    {
                        idle = AttendanceGate.ClippedSeconds(
                            list.Select(p => (Start: p.IdleStart, End: p.IdleEnd ?? s.LastHeartbeat ?? p.IdleStart)), dayWindows);
                    }
                    else if (hasSegments)
                    {
                        idle = AttendanceGate.ClippedSeconds(segs!.Where(x => x.Kind == "Idle").Select(x => (x.Start, x.End)), dayWindows);
                    }
                    else
                    {
                        idle = Math.Max(0, s.Idle);
                    }

                    idle = Math.Min(idle, tracked);
                    active = tracked - idle;
                }

                var (checkIn, checkOut, closed) = Times(s.EmployeeId, dayStart);

                result.Add(new DayRow(
                    s.ActivitySessionId, s.EmployeeId, s.EmployeeName, dayStart,
                    active, idle, tracked,
                    tracked == 0 ? 0 : Math.Round(idle * 100.0 / tracked, 1),
                    count, s.LastHeartbeat, attendanceSeconds)
                {
                    WorkSeconds = work,
                    MeetingSeconds = meeting,
                    OfflineSeconds = Math.Max(0, attendanceToNow - Math.Min(tracked, attendanceToNow)),
                    CheckIn = checkIn,
                    CheckOut = checkOut,
                    CheckedOut = closed,
                    Department = s.Department,
                    Classified = classified
                });
            }

            if (includeAttendanceOnlyDays)
            {
                var haveSession = sessions.Select(s => (s.EmployeeId, s.CheckInTime.Date)).ToHashSet();

                foreach (var p in people)
                {
                    if (!attendance.TryGetValue(p.Employee_Id, out var rows)) continue;

                    var days = rows
                        .SelectMany(r => Enumerable.Range(0, Math.Max(1, (int)Math.Ceiling((r.End.Date.AddDays(1) - r.Start.Date).TotalDays)))
                            .Select(i => r.Start.Date.AddDays(i)))
                        .Where(d => d >= rangeStart && d < toExclusive)
                        .Distinct();

                    foreach (var day in days)
                    {
                        if (haveSession.Contains((p.Employee_Id, day))) continue;

                        long attendanceSeconds = DayWindows(p.Employee_Id, day, DateTime.MaxValue).Sum(x => (long)(x.End - x.Start).TotalSeconds);
                        long toNow = DayWindows(p.Employee_Id, day, now).Sum(x => (long)(x.End - x.Start).TotalSeconds);

                        if (attendanceSeconds <= 0) continue;

                        var (checkIn, checkOut, closed) = Times(p.Employee_Id, day);

                        result.Add(new DayRow(0, p.Employee_Id, p.Name, day, 0, 0, 0, 0, 0, null, attendanceSeconds)
                        {
                            OfflineSeconds = toNow,
                            CheckIn = checkIn,
                            CheckOut = checkOut,
                            CheckedOut = closed,
                            Department = p.Department,
                            Classified = true
                        });
                    }
                }
            }

            return result
                .OrderByDescending(r => r.Date)
                .ThenBy(r => r.EmployeeName)
                .ToList();
        }

        private sealed record Segment(DateTime Start, DateTime End, string Kind, string? Classification);

        // Segments with classification; older databases without the classification
        // columns (or without the intervals table) degrade to Kind-only / legacy totals.
        private static async Task<Dictionary<long, List<Segment>>> LoadSegmentsAsync(AppDbContext context, List<long> sessionIds)
        {
            if (sessionIds.Count == 0) return new();

            try
            {
                var rows = await context.EmployeeActivityIntervals
                    .AsNoTracking()
                    .Where(i => sessionIds.Contains(i.ActivitySessionId))
                    .Select(i => new { i.ActivitySessionId, i.StartUtc, i.EndUtc, i.Kind, i.Classification })
                    .ToListAsync();

                return rows.GroupBy(i => i.ActivitySessionId)
                    .ToDictionary(g => g.Key, g => g.Select(i => new Segment(i.StartUtc, i.EndUtc, i.Kind, i.Classification)).ToList());
            }
            catch (Exception)
            {
                // Classification columns missing: fall back to Kind only.
            }

            try
            {
                var rows = await context.EmployeeActivityIntervals
                    .AsNoTracking()
                    .Where(i => sessionIds.Contains(i.ActivitySessionId))
                    .Select(i => new { i.ActivitySessionId, i.StartUtc, i.EndUtc, i.Kind })
                    .ToListAsync();

                return rows.GroupBy(i => i.ActivitySessionId)
                    .ToDictionary(g => g.Key, g => g.Select(i => new Segment(i.StartUtc, i.EndUtc, i.Kind, null)).ToList());
            }
            catch (Exception)
            {
                // Intervals table missing: legacy totals.
                return new();
            }
        }
    }
}
