namespace EmployeeManagementSystem.Helpers
{
    /// <summary>
    /// Single source of truth for automatic attendance duration calculation
    /// and Half-Day Leave classification rules.
    /// </summary>
    public static class AttendanceCalculationPolicy
    {
        /// <summary>Exact threshold in minutes: strictly below 360 (6 hours) = Half-Day Leave; 360 or more = Present.</summary>
        public const int HalfDayThresholdMinutes = 360;

        /// <summary>Canonical status stored when actual working duration is strictly below 6 hours.</summary>
        public const string HalfDayLeaveStatus = "Half-Day Leave";

        /// <summary>Legacy half-day status recognized for backward compatibility.</summary>
        public const string LegacyHalfDayStatus = "Half Day";

        /// <summary>Canonical status stored when actual working duration is 6 hours or more.</summary>
        public const string PresentStatus = "Present";

        /// <summary>Late status preserved on checkout when duration meets or exceeds 6 hours.</summary>
        public const string LateStatus = "Late";

        /// <summary>Automatic half-day leave deduction amount in days.</summary>
        public const decimal AutoHalfDayDeductionDays = 0.50m;

        /// <summary>Source identifier recorded on automatic leave balance transactions.</summary>
        public const string AutoAttendanceSource = "AutoAttendance";

        /// <summary>
        /// Returns true if the given status represents a half-day attendance classification
        /// (new "Half-Day Leave" or legacy "Half Day" / "HD").
        /// </summary>
        public static bool IsHalfDayStatus(string? status)
        {
            if (string.IsNullOrWhiteSpace(status))
                return false;

            var normalized = status.Trim().ToLowerInvariant()
                .Replace("-", "")
                .Replace("_", "")
                .Replace(" ", "");

            return normalized is "halfdayleave" or "halfday" or "hd";
        }

        /// <summary>
        /// Returns true only for the canonical automatic half-day leave status.
        /// </summary>
        public static bool IsAutoHalfDayLeaveStatus(string? status)
        {
            if (string.IsNullOrWhiteSpace(status))
                return false;

            var normalized = status.Trim().ToLowerInvariant()
                .Replace("-", "")
                .Replace("_", "")
                .Replace(" ", "");

            return normalized == "halfdayleave";
        }

        /// <summary>
        /// Resolves effective break minutes without double-subtracting BreakLog entries
        /// and Attendance.TotalBreakMinutes. If BreakLogs exist for the attendance record,
        /// closed BreakLog durations are used; otherwise Attendance.TotalBreakMinutes is used.
        /// </summary>
        public static int ResolveEffectiveBreakMinutes(
            int storedTotalBreakMinutes,
            IEnumerable<(DateTime BreakStart, DateTime? BreakEnd, int BreakMinutes)>? breakLogs)
        {
            if (breakLogs != null)
            {
                var logList = breakLogs as IList<(DateTime BreakStart, DateTime? BreakEnd, int BreakMinutes)>
                    ?? breakLogs.ToList();

                if (logList.Count > 0)
                {
                    int total = 0;
                    foreach (var log in logList)
                    {
                        if (log.BreakMinutes > 0)
                        {
                            total += log.BreakMinutes;
                        }
                        else if (log.BreakEnd.HasValue && log.BreakEnd.Value > log.BreakStart)
                        {
                            total += (int)(log.BreakEnd.Value - log.BreakStart).TotalMinutes;
                        }
                    }

                    return Math.Max(0, total);
                }
            }

            return Math.Max(0, storedTotalBreakMinutes);
        }

        /// <summary>
        /// Computes actual working minutes between UTC check-in and check-out timestamps.
        /// Naturally handles overnight shifts because both timestamps are in UTC.
        /// Clamps result to non-negative minutes.
        /// </summary>
        public static int CalculateWorkingMinutes(
            DateTime checkInUtc,
            DateTime checkOutUtc,
            int effectiveBreakMinutes = 0,
            bool excludeBreaks = true)
        {
            if (checkOutUtc <= checkInUtc)
                return 0;

            var rawMinutes = (int)Math.Floor((checkOutUtc - checkInUtc).TotalMinutes);
            var breakToSubtract = excludeBreaks ? Math.Max(0, effectiveBreakMinutes) : 0;
            return Math.Max(0, rawMinutes - breakToSubtract);
        }

        /// <summary>
        /// Determines attendance status using the exact 6-hour (360-minute) threshold:
        /// - Strictly below 360 minutes -> "Half-Day Leave"
        /// - Exactly 360 minutes or above -> "Present" (preserving "Late" on checkout when requested)
        /// </summary>
        public static string DetermineStatus(
            int workingMinutes,
            string? existingStatus = null,
            bool preserveLateOnSufficientHours = true)
        {
            if (workingMinutes < HalfDayThresholdMinutes)
            {
                return HalfDayLeaveStatus;
            }

            if (preserveLateOnSufficientHours &&
                string.Equals(existingStatus?.Trim(), LateStatus, StringComparison.OrdinalIgnoreCase))
            {
                return LateStatus;
            }

            return PresentStatus;
        }
    }
}
