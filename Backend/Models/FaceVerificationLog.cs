using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models
{
    [Table("faceverificationlogs")]
    public class FaceVerificationLog
    {
        [Key]
        public long Id { get; set; }

        [Required]
        [MaxLength(255)]
        public string EmployeeId { get; set; } = string.Empty;

        public int OrganizationId { get; set; }

        public Guid? VerificationSessionId { get; set; }

        [Required]
        [MaxLength(32)]
        public string AttendanceType { get; set; } = string.Empty;

        [Required]
        [MaxLength(50)]
        public string MatchStatus { get; set; } = "NotApplicable";

        [Column(TypeName = "decimal(5,2)")]
        public decimal? MatchScore { get; set; }

        [Required]
        [MaxLength(50)]
        public string LivenessStatus { get; set; } = "NotStarted";

        [Required]
        [MaxLength(50)]
        public string BlinkStatus { get; set; } = "NotVerified";

        [MaxLength(500)]
        public string? FailureReason { get; set; }

        [MaxLength(100)]
        public string? IpAddress { get; set; }

        [MaxLength(500)]
        public string? UserAgent { get; set; }

        public DateTime? VerifiedAt { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
