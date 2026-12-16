using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_driver_profiles")]
    public class LogisticsDriverProfile
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Required]
        [MaxLength(50)]
        public string DriverCode { get; set; } = string.Empty;

        [NotMapped]
        public bool IsExternalDriver { get; set; }

        [Column("EmployeeId")]
        [MaxLength(50)]
        public string? HrmsEmployeeId { get; set; }

        public int? HomeLocationId { get; set; }

        [MaxLength(64)]
        public string? BadgeNumber { get; set; }

        [MaxLength(16)]
        public string? BloodGroup { get; set; }

        [NotMapped]
        [MaxLength(150)]
        public string FullName { get; set; } = string.Empty;

        [NotMapped]
        [MaxLength(30)]
        public string PhoneNumber { get; set; } = string.Empty;

        [NotMapped]
        [MaxLength(150)]
        public string? Email { get; set; }

        [NotMapped]
        [MaxLength(80)]
        public string LicenseNumber { get; set; } = string.Empty;

        [NotMapped]
        [MaxLength(40)]
        public string? LicenseType { get; set; }

        [NotMapped]
        public DateTime? LicenseExpiryDate { get; set; }

        [MaxLength(150)]
        public string? EmergencyContactName { get; set; }

        [MaxLength(30)]
        public string? EmergencyContactPhone { get; set; }

        public int? ExperienceYears { get; set; }

        [Column("AvailabilityStatus")]
        [Required]
        [MaxLength(30)]
        public string OperationalStatus { get; set; } = "AVAILABLE";

        public bool IsDispatchEligible { get; set; } = true;

        [MaxLength(500)]
        public string? IneligibilityReason { get; set; }

        public bool IsActive { get; set; } = true;

        public bool IsHazmatCertified { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        /// <summary>
        /// External drivers cannot authenticate until an approved external-driver auth design is implemented.
        /// </summary>
        [NotMapped]
        public bool CanAuthenticate { get; set; }

        public bool IsDeleted { get; set; }

        public int? CreatedByAdminId { get; set; }
        public int? UpdatedByAdminId { get; set; }

        [Column("CreatedAt")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        [NotMapped]
        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        [Column("UpdatedAt")]
        public DateTime? UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        [NotMapped]
        [MaxLength(100)]
        public string? UpdatedBy { get; set; }
    }
}
