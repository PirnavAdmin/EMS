using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.AttendanceSecurity
{
    [Table("attendancesecurityevents")]
    public class AttendanceSecurityEvent
    {
        [Key]
        public long Id { get; set; }

        public Guid? AttemptId { get; set; }

        [Required]
        [MaxLength(255)]
        public string EmployeeId { get; set; } = string.Empty;

        public int OrganizationId { get; set; }

        [Required]
        [MaxLength(64)]
        public string EventType { get; set; } = string.Empty;

        [Required]
        [MaxLength(32)]
        public string Platform { get; set; } = string.Empty;

        [Required]
        [MaxLength(50)]
        public string RiskCategory { get; set; } = "None";

        [Required]
        [MaxLength(32)]
        public string Decision { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? ReasonCode { get; set; }

        [MaxLength(1000)]
        public string? Details { get; set; }

        [MaxLength(100)]
        public string? ClientIpAddress { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
