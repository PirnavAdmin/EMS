using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_inspection_templates")]
    public class InspectionChecklistTemplate : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string TemplateCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        public string TemplateName { get; set; } = string.Empty;

        [Required]
        [MaxLength(32)]
        public string InspectionType { get; set; } = "PRE_DISPATCH";

        public int? VehicleTypeId { get; set; }

        [Required]
        public string ChecklistItemsJson { get; set; } = "[]";
    }

    [Table("logistics_vehicle_inspections")]
    public class VehicleInspection : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string InspectionCode { get; set; } = string.Empty;

        public int VehicleId { get; set; }
        public int? TemplateId { get; set; }

        [MaxLength(150)]
        public string? InspectorName { get; set; }

        public DateTime InspectionDate { get; set; } = DateTime.UtcNow;
        public decimal? OdometerKm { get; set; }
        public string? ChecklistResultsJson { get; set; }

        [Required]
        [MaxLength(32)]
        public string OverallStatus { get; set; } = "PASSED"; // PASSED, FAILED, CONDITIONAL

        public bool BlocksDispatch { get; set; }
        public bool BlockCleared { get; set; }

        [MaxLength(150)]
        public string? BlockClearedBy { get; set; }

        public DateTime? BlockClearedAt { get; set; }

        [MaxLength(150)]
        public string? SignoffBy { get; set; }

        public DateTime? SignoffAt { get; set; }

        [MaxLength(500)]
        public string? SignoffNotes { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }
    }

    [Table("logistics_incidents")]
    public class LogisticsIncident : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string IncidentCode { get; set; } = string.Empty;

        public int? VehicleId { get; set; }
        public int? DriverProfileId { get; set; }

        [MaxLength(120)]
        public string? TripReference { get; set; }

        public DateTime IncidentDate { get; set; } = DateTime.UtcNow;

        [Required]
        [MaxLength(64)]
        public string IncidentType { get; set; } = "BREAKDOWN";

        [Required]
        [MaxLength(32)]
        public string Severity { get; set; } = "MEDIUM";

        [MaxLength(250)]
        public string? LocationDescription { get; set; }

        [Required]
        [MaxLength(1000)]
        public string Description { get; set; } = string.Empty;

        [Required]
        [MaxLength(32)]
        public string Status { get; set; } = "OPEN"; // OPEN, UNDER_INVESTIGATION, CLOSED

        [MaxLength(500)]
        public string? ResolutionNotes { get; set; }

        [MaxLength(150)]
        public string? ClosedBy { get; set; }

        public DateTime? ClosedAt { get; set; }
    }

    [Table("logistics_insurance_claims")]
    public class InsuranceClaim : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string ClaimCode { get; set; } = string.Empty;

        public int? IncidentId { get; set; }
        public int VehicleId { get; set; }

        [MaxLength(120)]
        public string? PolicyNumber { get; set; }

        [MaxLength(150)]
        public string? InsurerName { get; set; }

        public DateTime ClaimDate { get; set; } = DateTime.UtcNow;
        public decimal ClaimAmount { get; set; }
        public decimal? ApprovedAmount { get; set; }

        [Required]
        [MaxLength(32)]
        public string Status { get; set; } = "SUBMITTED"; // SUBMITTED, UNDER_REVIEW, APPROVED, REJECTED, SETTLED

        [MaxLength(150)]
        public string? ApprovedBy { get; set; }

        public DateTime? ApprovedAt { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }
    }

    [Table("logistics_safety_violations")]
    public class SafetyViolation : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string ViolationCode { get; set; } = string.Empty;

        public int? DriverProfileId { get; set; }
        public int? VehicleId { get; set; }
        public DateTime ViolationDate { get; set; } = DateTime.UtcNow;

        [Required]
        [MaxLength(64)]
        public string ViolationType { get; set; } = "SPEEDING";

        [Required]
        [MaxLength(32)]
        public string Severity { get; set; } = "MINOR";

        public decimal? PenaltyAmount { get; set; }
        public int? DemeritPoints { get; set; }

        [Required]
        [MaxLength(500)]
        public string Description { get; set; } = string.Empty;

        [Required]
        [MaxLength(32)]
        public string Status { get; set; } = "OPEN"; // OPEN, ACKNOWLEDGED, CLOSED

        [MaxLength(150)]
        public string? ClosedBy { get; set; }

        public DateTime? ClosedAt { get; set; }
    }

    [Table("logistics_expiry_alerts")]
    public class LogisticsExpiryAlert : LogisticsBaseEntity
    {
        [Required]
        [MaxLength(64)]
        public string EntityType { get; set; } = string.Empty; // VEHICLE_DOC, DRIVER_LICENCE, VEHICLE_MAINTENANCE

        public int EntityId { get; set; }
        public int? VehicleId { get; set; }
        public int? DriverProfileId { get; set; }

        [Required]
        [MaxLength(250)]
        public string Title { get; set; } = string.Empty;

        public DateTime DueDate { get; set; }
        public int DaysRemaining { get; set; }

        [Required]
        [MaxLength(32)]
        public string AlertLevel { get; set; } = "D30"; // D30, D15, D7, EXPIRED

        public bool IsAcknowledged { get; set; }

        [MaxLength(150)]
        public string? AcknowledgedBy { get; set; }

        public DateTime? AcknowledgedAt { get; set; }
        public DateTime NotifiedAt { get; set; } = DateTime.UtcNow;
    }
}
