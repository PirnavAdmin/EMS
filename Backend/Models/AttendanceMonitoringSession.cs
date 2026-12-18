namespace EmployeeManagementSystem.Models
{
    // Attendance session as the monitoring gate observed it
    // (table AttendanceMonitoringSessions, Scripts/AddAttendanceMonitoringSessions.sql).
    //
    // The attendance module keeps one row per employee per day: a re-check-in after a
    // checkout overwrites Check_In (and later Check_Out) of that row. This table keeps the
    // earlier sessions of the row so their activity still lies inside a valid window.
    // Written only by AttendanceGateService; never read by attendance/payroll.
    public class AttendanceMonitoringSession
    {
        public long SessionId { get; set; }
        public int AttendanceId { get; set; }
        public string EmployeeId { get; set; } = string.Empty;
        public DateTime CheckInUtc { get; set; }
        public DateTime? CheckOutUtc { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
