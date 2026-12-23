using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.AttendanceSecurity
{
    [Table("employeeattendancepolicies")]
    public class EmployeeAttendancePolicy
    {
        [Key]
        public int Id { get; set; }

        public int OrganizationId { get; set; }

        [Required]
        [MaxLength(255)]
        public string EmployeeId { get; set; } = string.Empty;

        [Required]
        [MaxLength(32)]
        public string AttendanceMode { get; set; } = "Office"; // Office, WFH, Field, Exempt

        public int? ApprovedGeofenceId { get; set; }

        public bool? RequireStrictOfficeGeofence { get; set; }

        [MaxLength(500)]
        public string? Reason { get; set; }

        [MaxLength(150)]
        public string? ApprovedBy { get; set; }

        public DateTime? EffectiveFrom { get; set; }

        public DateTime? EffectiveTo { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
