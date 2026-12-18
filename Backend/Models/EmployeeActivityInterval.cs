namespace EmployeeManagementSystem.Models
{
    // One counted, time-stamped segment of tracked time (written by the device heartbeat).
    // The daily totals in EmployeeActivitySessions are running counters and cannot be
    // re-clipped; these segments let reports re-clip tracked time to the CURRENT
    // attendance (after HR/Admin corrections). Table: EmployeeActivityIntervals,
    // created by Scripts/AddActivityIntervals.sql. All times are UTC.
    public class EmployeeActivityInterval
    {
        public long IntervalId { get; set; }

        public string EmployeeId { get; set; } = string.Empty;

        public long ActivitySessionId { get; set; }

        public long? DeviceId { get; set; }

        // Attendance row that was valid when the segment was recorded (audit only;
        // reports always clip to the current attendance windows).
        public int? AttendanceId { get; set; }

        // "Active" or "Idle", as classified by the existing heartbeat rule.
        public string Kind { get; set; } = "Active";

        // Multi-signal classification (Active | WorkActivity | Meeting | Idle); null for
        // segments recorded before Scripts/AddActivityClassification.sql. Reports use
        // Classification when present, otherwise Kind.
        public string? Classification { get; set; }

        // High | Medium | Low
        public string? Confidence { get; set; }

        // Audit trail of the decision (rule + evidence counts; no names, paths or content).
        public string? Reasons { get; set; }

        public DateTime StartUtc { get; set; }

        public DateTime EndUtc { get; set; }

        public int DurationSeconds { get; set; }

        public DateTime CreatedDate { get; set; }
    }
}
