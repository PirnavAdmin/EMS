using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.AttendanceSecurity
{
    [Table("attendancegeofences")]
    public class AttendanceGeofence
    {
        [Key]
        public int Id { get; set; }

        public int OrganizationId { get; set; }

        public int? BranchId { get; set; }

        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        [Column(TypeName = "decimal(10,7)")]
        public decimal Latitude { get; set; }

        [Column(TypeName = "decimal(10,7)")]
        public decimal Longitude { get; set; }

        public int RadiusMeters { get; set; } = 150;

        public bool IsActive { get; set; } = true;

        [MaxLength(150)]
        public string? CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
