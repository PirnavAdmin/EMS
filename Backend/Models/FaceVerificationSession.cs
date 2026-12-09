using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models
{
    [Table("faceverificationsessions")]
    public class FaceVerificationSession
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        [MaxLength(255)]
        public string EmployeeId { get; set; } = string.Empty;

        public int OrganizationId { get; set; }

        [Required]
        [MaxLength(128)]
        public string AwsSessionId { get; set; } = string.Empty;

        [Required]
        [MaxLength(32)]
        public string AttendanceType { get; set; } = string.Empty; // Registration, CheckIn, CheckOut

        public bool BlinkVerified { get; set; }

        public int BlinkCount { get; set; }

        [Required]
        [MaxLength(50)]
        public string LivenessStatus { get; set; } = "Created"; // Created, Succeeded, Failed, Expired

        [Column(TypeName = "decimal(5,2)")]
        public decimal? LivenessConfidence { get; set; }

        [MaxLength(500)]
        public string? ReferenceImageKey { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        public decimal? FaceMatchScore { get; set; }

        [Required]
        [MaxLength(50)]
        public string VerificationStatus { get; set; } = "Pending"; // Pending, LivenessPassed, Verified, Consumed, Failed, Expired

        public bool ContinuationExtended { get; set; }

        [MaxLength(500)]
        public string? FailureReason { get; set; }

        public DateTime ExpiresAt { get; set; }

        public DateTime? ConsumedAt { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public Employee? Employee { get; set; }
    }
}
