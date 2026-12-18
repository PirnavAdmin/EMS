namespace EmployeeManagementSystem.Models
{
    // One continuous period of keyboard/mouse inactivity reported by the Activity Agent.
    // Table: EmployeeIdleSessions (existing). DeviceId added by
    // Scripts/AddIdleTrackingColumns.sql. All times are UTC.
    public class EmployeeIdleSession
    {
        public long IdleSessionId { get; set; }

        public string EmployeeId { get; set; } = string.Empty;

        // Daily EmployeeActivitySessions row the period belongs to.
        public long ActivitySessionId { get; set; }

        public long? DeviceId { get; set; }

        public DateTime IdleStart { get; set; }

        // Null while the employee is still idle.
        public DateTime? IdleEnd { get; set; }

        // Kept up to date while open; final once IdleEnd is set. Never negative.
        public int? IdleDurationSeconds { get; set; }

        public DateTime? CreatedDate { get; set; }
    }
}
