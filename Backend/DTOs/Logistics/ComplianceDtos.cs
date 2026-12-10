using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class InspectionTemplateDto
    {
        public int Id { get; set; }
        public string TemplateCode { get; set; } = string.Empty;
        public string TemplateName { get; set; } = string.Empty;
        public string InspectionType { get; set; } = "PRE_DISPATCH";
        public int? VehicleTypeId { get; set; }
        public string ChecklistItemsJson { get; set; } = "[]";
        public bool IsActive { get; set; }
    }

    public class SaveInspectionTemplateDto
    {
        [Required, MaxLength(64)]
        public string TemplateCode { get; set; } = string.Empty;

        [Required, MaxLength(150)]
        public string TemplateName { get; set; } = string.Empty;

        public string InspectionType { get; set; } = "PRE_DISPATCH";
        public int? VehicleTypeId { get; set; }
        public string ChecklistItemsJson { get; set; } = "[]";
        public bool IsActive { get; set; } = true;
    }

    public class VehicleInspectionDto
    {
        public int Id { get; set; }
        public string InspectionCode { get; set; } = string.Empty;
        public int VehicleId { get; set; }
        public string? VehicleRegistrationNumber { get; set; }
        public int? TemplateId { get; set; }
        public string? InspectorName { get; set; }
        public DateTime InspectionDate { get; set; }
        public decimal? OdometerKm { get; set; }
        public string? ChecklistResultsJson { get; set; }
        public string OverallStatus { get; set; } = "PASSED";
        public string OverallResult => OverallStatus;
        public bool BlocksDispatch { get; set; }
        public bool BlockCleared { get; set; }
        public string? BlockClearedBy { get; set; }
        public DateTime? BlockClearedAt { get; set; }
        public string? SignoffBy { get; set; }
        public DateTime? SignoffAt { get; set; }
        public string? SignoffNotes { get; set; }
        public string? Notes { get; set; }
    }

    public class CreateVehicleInspectionDto
    {
        [Required]
        public int VehicleId { get; set; }
        public int? TemplateId { get; set; }
        public string? InspectorName { get; set; }
        public DateTime? InspectionDate { get; set; }
        public decimal? OdometerKm { get; set; }
        public string? ChecklistResultsJson { get; set; }

        [MaxLength(32)]
        public string? OverallStatus { get; set; }

        [MaxLength(32)]
        public string? OverallResult { get; set; }

        public bool BlocksDispatch { get; set; }
        public string? Notes { get; set; }
    }

    public class InspectionSignoffDto
    {
        public string? Notes { get; set; }
    }

    public class IncidentDto
    {
        public int Id { get; set; }
        public string IncidentCode { get; set; } = string.Empty;
        public int? VehicleId { get; set; }
        public string? VehicleRegistrationNumber { get; set; }
        public int? DriverProfileId { get; set; }
        public string? DriverName { get; set; }
        public string? TripReference { get; set; }
        public DateTime IncidentDate { get; set; }
        public string IncidentType { get; set; } = string.Empty;
        public string Severity { get; set; } = string.Empty;
        public string? LocationDescription { get; set; }
        public string Description { get; set; } = string.Empty;
        public string Status { get; set; } = "OPEN";
        public string? ResolutionNotes { get; set; }
        public string? ClosedBy { get; set; }
        public DateTime? ClosedAt { get; set; }
    }

    public class SaveIncidentDto
    {
        public int? VehicleId { get; set; }
        public int? DriverProfileId { get; set; }
        public string? TripReference { get; set; }
        public DateTime? IncidentDate { get; set; }

        [Required, MaxLength(64)]
        public string IncidentType { get; set; } = "BREAKDOWN";

        [Required, MaxLength(32)]
        public string Severity { get; set; } = "MEDIUM";

        public string? LocationDescription { get; set; }

        [Required, MaxLength(1000)]
        public string Description { get; set; } = string.Empty;
        public string Status { get; set; } = "OPEN";
        public string? ResolutionNotes { get; set; }
    }

    public class InsuranceClaimDto
    {
        public int Id { get; set; }
        public string ClaimCode { get; set; } = string.Empty;
        public int? IncidentId { get; set; }
        public int VehicleId { get; set; }
        public string? VehicleRegistrationNumber { get; set; }
        public string? PolicyNumber { get; set; }
        public string? InsurerName { get; set; }
        public DateTime ClaimDate { get; set; }
        public decimal ClaimAmount { get; set; }
        public decimal? ApprovedAmount { get; set; }
        public string Status { get; set; } = "SUBMITTED";
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? Notes { get; set; }
    }

    public class SaveInsuranceClaimDto
    {
        public int? IncidentId { get; set; }

        [Required]
        public int VehicleId { get; set; }
        public string? PolicyNumber { get; set; }
        public string? InsurerName { get; set; }
        public DateTime? ClaimDate { get; set; }
        public decimal ClaimAmount { get; set; }
        public decimal? ApprovedAmount { get; set; }
        public string Status { get; set; } = "SUBMITTED";
        public string? Notes { get; set; }
    }

    public class SafetyViolationDto
    {
        public int Id { get; set; }
        public string ViolationCode { get; set; } = string.Empty;
        public int? DriverProfileId { get; set; }
        public string? DriverName { get; set; }
        public int? VehicleId { get; set; }
        public string? VehicleRegistrationNumber { get; set; }
        public DateTime ViolationDate { get; set; }
        public string ViolationType { get; set; } = string.Empty;
        public string Severity { get; set; } = string.Empty;
        public decimal? PenaltyAmount { get; set; }
        public int? DemeritPoints { get; set; }
        public string Description { get; set; } = string.Empty;
        public string Status { get; set; } = "OPEN";
        public string? ClosedBy { get; set; }
        public DateTime? ClosedAt { get; set; }
    }

    public class SaveSafetyViolationDto
    {
        public int? DriverProfileId { get; set; }
        public int? VehicleId { get; set; }
        public DateTime? ViolationDate { get; set; }

        [Required, MaxLength(64)]
        public string ViolationType { get; set; } = "SPEEDING";

        [Required, MaxLength(32)]
        public string Severity { get; set; } = "MINOR";

        public decimal? PenaltyAmount { get; set; }
        public int? DemeritPoints { get; set; }

        [Required, MaxLength(500)]
        public string Description { get; set; } = string.Empty;
        public string Status { get; set; } = "OPEN";
    }

    public class ExpiryAlertDto
    {
        public int Id { get; set; }
        public string EntityType { get; set; } = string.Empty;
        public int EntityId { get; set; }
        public int? VehicleId { get; set; }
        public int? DriverProfileId { get; set; }
        public string Title { get; set; } = string.Empty;
        public DateTime DueDate { get; set; }
        public int DaysRemaining { get; set; }
        public string AlertLevel { get; set; } = string.Empty;
        public bool IsAcknowledged { get; set; }
        public bool IsResolved => IsAcknowledged;
        public string? AcknowledgedBy { get; set; }
        public DateTime? AcknowledgedAt { get; set; }
        public DateTime NotifiedAt { get; set; }
    }
}
