using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models
{
    [Table("employeefaceprofiles")]
    public class EmployeeFaceProfile
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(255)]
        public string EmployeeId { get; set; } = string.Empty;

        public int OrganizationId { get; set; }

        [MaxLength(500)]
        public string? FaceReferenceKey { get; set; }

        public bool IsRegistered { get; set; }

        [Required]
        [MaxLength(50)]
        public string Status { get; set; } = "Pending"; // Pending, Active, ReRegistrationRequired, Revoked, Exempt

        public DateTime? ConsentAcceptedAt { get; set; }

        [MaxLength(50)]
        public string? ConsentVersion { get; set; }

        public DateTime? RegisteredAt { get; set; }

        public DateTime? LastVerifiedAt { get; set; }

        public DateTime? ReRegistrationRequestedAt { get; set; }

        [MaxLength(150)]
        public string? ReRegistrationRequestedBy { get; set; }

        public DateTime? RevokedAt { get; set; }

        [MaxLength(150)]
        public string? RevokedBy { get; set; }

        [MaxLength(500)]
        public string? RevocationReason { get; set; }

        public DateTime? ClearedAt { get; set; }

        [MaxLength(150)]
        public string? ClearedBy { get; set; }

        [MaxLength(500)]
        public string? ClearReason { get; set; }

        public int FailureCount { get; set; }

        public bool AllowAlternativeAttendance { get; set; }

        [MaxLength(500)]
        public string? AlternativeAttendanceReason { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public Employee? Employee { get; set; }
    }
}
