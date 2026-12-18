
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models
{
    [Table("EmployeeActivitySessions")]
    public class EmployeeActivitySession
    {
        [Key]
        public long ActivitySessionId { get; set; }

        [Required]
        [MaxLength(50)]
        public string EmployeeId { get; set; } = string.Empty;

        public DateTime CheckInTime { get; set; }

        public DateTime? LastHeartbeat { get; set; }

        public DateTime? CheckOutTime { get; set; }

        public long? ActiveDurationSeconds { get; set; } = 0;

        public long? IdleDurationSeconds { get; set; } = 0;

        public bool? IsActive { get; set; } = true;

        public DateTime? CreatedDate { get; set; }

        public DateTime? UpdatedDate { get; set; }
    }
}
