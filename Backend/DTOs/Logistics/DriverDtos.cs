using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class EligibleDriverEmployeeDto
    {
        public string EmployeeId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string Department { get; set; } = string.Empty;
        public string RoleName { get; set; } = string.Empty;
        public bool IsLogisticsDepartment { get; set; }
    }

    public class DriverProfileDto
    {
        public int Id { get; set; }
        public string EmployeeId { get; set; } = string.Empty;
        public string EmployeeName { get; set; } = string.Empty;
        public string? EmployeeEmail { get; set; }
        public string? DepartmentName { get; set; }
        public string? RoleName { get; set; }
        public string? EmployeeStatus { get; set; }
        public string DriverCode { get; set; } = string.Empty;
        public string? EmergencyContactName { get; set; }
        public string? EmergencyContactPhone { get; set; }
        public string? BloodGroup { get; set; }
        public int? HomeLocationId { get; set; }
        public string? HomeLocationName { get; set; }
        public string AvailabilityStatus { get; set; } = "AVAILABLE";
        public int? ExperienceYears { get; set; }
        public bool IsHazmatCertified { get; set; }
        public string? Notes { get; set; }
        public bool IsActive { get; set; }
    }

    public class SaveDriverProfileDto
    {
        [Required]
        public string EmployeeId { get; set; } = string.Empty;

        [MaxLength(64)]
        public string? DriverCode { get; set; }

        public string? EmergencyContactName { get; set; }
        public string? EmergencyContactPhone { get; set; }
        public string? BloodGroup { get; set; }
        public int? HomeLocationId { get; set; }
        public string AvailabilityStatus { get; set; } = "AVAILABLE";
        public int? ExperienceYears { get; set; }
        public bool IsHazmatCertified { get; set; }
        public string? Notes { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class DriverLicenceDto
    {
        public int Id { get; set; }
        public int DriverProfileId { get; set; }
        public string LicenceNumber { get; set; } = string.Empty;
        public string LicenceClass { get; set; } = "HMV";
        public string? IssuingAuthority { get; set; }
        public DateTime? IssueDate { get; set; }
        public DateTime ExpiryDate { get; set; }
        public DateTime? HazmatEndorsementExpiry { get; set; }
        public string? FilePath { get; set; }
        public string? OriginalFileName { get; set; }
        public string VerificationStatus { get; set; } = "PENDING";
        public string? VerifiedBy { get; set; }
        public DateTime? VerifiedAt { get; set; }
        public string? RejectionReason { get; set; }
    }

    public class SaveDriverLicenceDto
    {
        [Required, MaxLength(100)]
        public string LicenceNumber { get; set; } = string.Empty;

        [Required, MaxLength(64)]
        public string LicenceClass { get; set; } = "HMV";

        public string? IssuingAuthority { get; set; }
        public DateTime? IssueDate { get; set; }

        [Required]
        public DateTime ExpiryDate { get; set; }

        public DateTime? HazmatEndorsementExpiry { get; set; }

        public IFormFile? File { get; set; }
    }

    public class DriverVehicleAssignmentDto
    {
        public int Id { get; set; }
        public int DriverProfileId { get; set; }
        public int VehicleId { get; set; }
        public string? VehicleRegistrationNumber { get; set; }
        public bool IsPrimary { get; set; }
        public DateTime AssignedFrom { get; set; }
        public DateTime? AssignedTo { get; set; }
        public string Status { get; set; } = "ACTIVE";
        public string? Notes { get; set; }
    }

    public class CreateDriverAssignmentDto
    {
        public int? DriverProfileId { get; set; }

        [Required]
        public int VehicleId { get; set; }
        public bool IsPrimary { get; set; } = true;
        public DateTime? AssignedFrom { get; set; }
        public string? Notes { get; set; }
    }

    public class DriverDutyLogDto
    {
        public int Id { get; set; }
        public int DriverProfileId { get; set; }
        public int? VehicleId { get; set; }
        public string? VehicleRegistrationNumber { get; set; }
        public DateTime DutyStartAt { get; set; }
        public DateTime? DutyEndAt { get; set; }
        public int? TotalMinutes { get; set; }
        public string ShiftType { get; set; } = "REGULAR";
        public string Status { get; set; } = "OPEN";
        public string? Notes { get; set; }
    }

    public class StartDriverDutyDto
    {
        public int? VehicleId { get; set; }
        public DateTime? DutyStartAt { get; set; }
        public string ShiftType { get; set; } = "REGULAR";
        public string? Notes { get; set; }
    }

    public class EndDriverDutyDto
    {
        public DateTime? DutyEndAt { get; set; }
        public string? Notes { get; set; }
    }
}
