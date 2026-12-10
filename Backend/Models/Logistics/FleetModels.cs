using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_vehicles")]
    public class Vehicle : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string VehicleCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(64)]
        public string RegistrationNumber { get; set; } = string.Empty;

        public int? VehicleTypeId { get; set; }

        [MaxLength(100)]
        public string? Make { get; set; }

        [MaxLength(100)]
        public string? Model { get; set; }

        public int? ModelYear { get; set; }

        [MaxLength(100)]
        public string? VinChassisNumber { get; set; }

        [MaxLength(100)]
        public string? EngineNumber { get; set; }

        [MaxLength(32)]
        public string FuelType { get; set; } = "DIESEL";

        [MaxLength(32)]
        public string OwnershipType { get; set; } = "OWNED";

        public decimal OdometerKm { get; set; }

        [Required]
        [MaxLength(32)]
        public string CurrentStatus { get; set; } = "AVAILABLE"; // AVAILABLE, ON_TRIP, UNDER_MAINTENANCE, BLOCKED, INACTIVE

        [MaxLength(500)]
        public string? StatusReason { get; set; }

        public int? HomeLocationId { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public ICollection<VehicleDocument> Documents { get; set; } = new List<VehicleDocument>();
        public ICollection<VehicleMaintenance> MaintenanceRecords { get; set; } = new List<VehicleMaintenance>();
        public ICollection<FuelLog> FuelLogs { get; set; } = new List<FuelLog>();
    }

    [Table("logistics_vehicle_documents")]
    public class VehicleDocument : LogisticsSoftDeletableEntity
    {
        public int VehicleId { get; set; }

        [Required]
        [MaxLength(64)]
        public string DocumentType { get; set; } = string.Empty;

        [MaxLength(120)]
        public string? DocumentNumber { get; set; }

        [MaxLength(150)]
        public string? IssuingAuthority { get; set; }

        public DateTime? IssueDate { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public bool IsMandatory { get; set; } = true;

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

        public Vehicle? Vehicle { get; set; }
    }

    [Table("logistics_vehicle_maintenance")]
    public class VehicleMaintenance : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string MaintenanceCode { get; set; } = string.Empty;

        public int VehicleId { get; set; }

        [Required]
        [MaxLength(64)]
        public string MaintenanceType { get; set; } = "PREVENTIVE";

        [MaxLength(150)]
        public string? ServiceProvider { get; set; }

        [Required]
        [MaxLength(500)]
        public string Description { get; set; } = string.Empty;

        public DateTime ScheduledDate { get; set; } = DateTime.UtcNow;
        public DateTime? StartDate { get; set; }
        public DateTime? CompletedDate { get; set; }
        public decimal? OdometerAtServiceKm { get; set; }
        public decimal? EstimatedCost { get; set; }
        public decimal? ActualCost { get; set; }
        public DateTime? NextServiceDueDate { get; set; }
        public decimal? NextServiceDueOdometerKm { get; set; }

        [Required]
        [MaxLength(32)]
        public string Status { get; set; } = "IN_PROGRESS"; // SCHEDULED, IN_PROGRESS, COMPLETED, CANCELLED

        [MaxLength(500)]
        public string? Notes { get; set; }

        public Vehicle? Vehicle { get; set; }
    }

    [Table("logistics_fuel_logs")]
    public class FuelLog : LogisticsSoftDeletableEntity
    {
        public int VehicleId { get; set; }
        public DateTime FuelDate { get; set; } = DateTime.UtcNow;

        [MaxLength(150)]
        public string? FuelStation { get; set; }

        [MaxLength(32)]
        public string FuelType { get; set; } = "DIESEL";

        public decimal QuantityLiters { get; set; }
        public decimal PricePerLiter { get; set; }
        public decimal TotalCost { get; set; }
        public decimal PreviousOdometerKm { get; set; }
        public decimal OdometerKm { get; set; }
        public decimal DistanceCoveredKm { get; set; }
        public decimal? CalculatedMileageKmPerL { get; set; }
        public bool IsFullTank { get; set; } = true;

        [MaxLength(120)]
        public string? ReceiptReference { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public Vehicle? Vehicle { get; set; }
    }
}
