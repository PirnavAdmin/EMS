using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_driver_profiles")]
    public class DriverProfile : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(100)]
        public string EmployeeId { get; set; } = string.Empty;

        [Required]
        [MaxLength(64)]
        public string DriverCode { get; set; } = string.Empty;

        [MaxLength(150)]
        public string? EmergencyContactName { get; set; }

        [MaxLength(32)]
        public string? EmergencyContactPhone { get; set; }

        [MaxLength(16)]
        public string? BloodGroup { get; set; }

        public int? HomeLocationId { get; set; }

        [Required]
        [MaxLength(32)]
        public string AvailabilityStatus { get; set; } = "AVAILABLE"; // AVAILABLE, ON_DUTY, ON_TRIP, OFF_DUTY, SUSPENDED

        public decimal ExperienceYears { get; set; } = 0m;
        public bool IsHazmatCertified { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public ICollection<DriverLicence> Licences { get; set; } = new List<DriverLicence>();
        public ICollection<DriverVehicleAssignment> VehicleAssignments { get; set; } = new List<DriverVehicleAssignment>();
        public ICollection<DriverDutyLog> DutyLogs { get; set; } = new List<DriverDutyLog>();
    }

    [Table("logistics_driver_licences")]
    public class DriverLicence : LogisticsSoftDeletableEntity
    {
        public int DriverProfileId { get; set; }

        [Required]
        [MaxLength(100)]
        public string LicenceNumber { get; set; } = string.Empty;

        [Required]
        [MaxLength(64)]
        public string LicenceClass { get; set; } = "HMV"; // LMV, HMV, TRANS, HAZMAT

        [MaxLength(150)]
        public string? IssuingAuthority { get; set; }

        public DateTime? IssueDate { get; set; }
        public DateTime ExpiryDate { get; set; }
        public DateTime? HazmatEndorsementExpiry { get; set; }

        [MaxLength(500)]
        public string? FilePath { get; set; }

        [MaxLength(255)]
        public string? OriginalFileName { get; set; }

        [Required]
        [MaxLength(32)]
        public string VerificationStatus { get; set; } = "PENDING"; // PENDING, VERIFIED, REJECTED

        [MaxLength(150)]
        public string? VerifiedBy { get; set; }

        public DateTime? VerifiedAt { get; set; }

        [MaxLength(500)]
        public string? RejectionReason { get; set; }

        public DriverProfile? DriverProfile { get; set; }
    }

    [Table("logistics_driver_vehicle_assignments")]
    public class DriverVehicleAssignment : LogisticsBaseEntity
    {
        public int DriverProfileId { get; set; }
        public int VehicleId { get; set; }
        public bool IsPrimary { get; set; } = true;
        public DateTime AssignedFrom { get; set; } = DateTime.UtcNow;
        public DateTime? AssignedTo { get; set; }

        [Required]
        [MaxLength(32)]
        public string Status { get; set; } = "ACTIVE"; // ACTIVE, RELEASED

        [MaxLength(500)]
        public string? Notes { get; set; }

        public DriverProfile? DriverProfile { get; set; }
    }

    [Table("logistics_driver_duty_logs")]
    public class DriverDutyLog : LogisticsBaseEntity
    {
        public int DriverProfileId { get; set; }
        public int? VehicleId { get; set; }
        public DateTime DutyStartAt { get; set; } = DateTime.UtcNow;
        public DateTime? DutyEndAt { get; set; }
        public int? TotalMinutes { get; set; }

        [MaxLength(32)]
        public string ShiftType { get; set; } = "REGULAR";

        [Required]
        [MaxLength(32)]
        public string Status { get; set; } = "OPEN"; // OPEN, CLOSED

        [MaxLength(500)]
        public string? Notes { get; set; }

        public DriverProfile? DriverProfile { get; set; }
    }
}
