namespace EmployeeManagementSystem.DTOs
{
    public class MonitoringLogDto
    {
        public string EmployeeId { get; set; } = string.Empty;

        public string? ActiveWindow { get; set; }

        public int IdleMinutes { get; set; }

        public DateTime LastActiveTime { get; set; }
    }
}