
using System;
using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.Models
{
    public class EmployeeActivityDevice
    {
        [Key]
        public long DeviceId { get; set; }

        [Required]
        [MaxLength(50)]
        public string EmployeeId { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string DeviceName { get; set; } = string.Empty;

        [Required]
        [MaxLength(256)]
        public string DeviceTokenHash { get; set; } = string.Empty;

        public DateTime RegisteredDate { get; set; }

        public DateTime? LastHeartbeat { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime? RevokedDate { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
