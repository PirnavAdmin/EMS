using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class VehicleDto
    {
        public int Id { get; set; }
        public string VehicleCode { get; set; } = string.Empty;
        public string RegistrationNumber { get; set; } = string.Empty;
        public int? VehicleTypeId { get; set; }
        public string? VehicleTypeName { get; set; }
        public string? Make { get; set; }
        public string? Model { get; set; }
        public int? ModelYear { get; set; }
        public string? VinChassisNumber { get; set; }
        public string? EngineNumber { get; set; }
        public string FuelType { get; set; } = "DIESEL";
        public string OwnershipType { get; set; } = "OWNED";
        public decimal OdometerKm { get; set; }
        public string CurrentStatus { get; set; } = "AVAILABLE";
        public string? StatusReason { get; set; }
        public int? HomeLocationId { get; set; }
        public string? HomeLocationName { get; set; }
        public string? Notes { get; set; }
        public bool IsActive { get; set; }
    }

    public class SaveVehicleDto
    {
        [MaxLength(64)]
        public string? VehicleCode { get; set; }

        [Required, MaxLength(64)]
        public string RegistrationNumber { get; set; } = string.Empty;

        public int? VehicleTypeId { get; set; }
        public string? Make { get; set; }
        public string? Model { get; set; }
        public int? ModelYear { get; set; }
        public string? VinChassisNumber { get; set; }
        public string? EngineNumber { get; set; }
        public string FuelType { get; set; } = "DIESEL";
        public string OwnershipType { get; set; } = "OWNED";
        public decimal OdometerKm { get; set; }
        public int? HomeLocationId { get; set; }
        public string? Notes { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class UpdateVehicleStatusDto
    {
        [Required, MaxLength(32)]
        public string CurrentStatus { get; set; } = "AVAILABLE";
        public string? Reason { get; set; }
    }

    public class VehicleDocumentDto
    {
        public int Id { get; set; }
        public int VehicleId { get; set; }
        public string DocumentType { get; set; } = string.Empty;
        public string? DocumentNumber { get; set; }
        public string? IssuingAuthority { get; set; }
        public DateTime? IssueDate { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public bool IsMandatory { get; set; }
        public string? FilePath { get; set; }
        public string? OriginalFileName { get; set; }
        public string VerificationStatus { get; set; } = "PENDING";
        public string? VerifiedBy { get; set; }
        public DateTime? VerifiedAt { get; set; }
        public string? RejectionReason { get; set; }
    }

    public class UploadVehicleDocumentDto
    {
        [Required, MaxLength(64)]
        public string DocumentType { get; set; } = string.Empty;
        public string? DocumentNumber { get; set; }
        public string? IssuingAuthority { get; set; }
        public DateTime? IssueDate { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public bool IsMandatory { get; set; } = true;
        public IFormFile? File { get; set; }
    }

    public class VehicleMaintenanceDto
    {
        public int Id { get; set; }
        public string MaintenanceCode { get; set; } = string.Empty;
        public int VehicleId { get; set; }
        public string? VehicleRegistrationNumber { get; set; }
        public string MaintenanceType { get; set; } = string.Empty;
        public string? ServiceProvider { get; set; }
        public string Description { get; set; } = string.Empty;
        public DateTime ScheduledDate { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? CompletedDate { get; set; }
        public decimal? OdometerAtServiceKm { get; set; }
        public decimal? EstimatedCost { get; set; }
        public decimal? ActualCost { get; set; }
        public DateTime? NextServiceDueDate { get; set; }
        public decimal? NextServiceDueOdometerKm { get; set; }
        public string Status { get; set; } = "IN_PROGRESS";
        public string? Notes { get; set; }
    }

    public class CreateVehicleMaintenanceDto
    {
        public int? VehicleId { get; set; }

        [MaxLength(64)]
        public string? MaintenanceCode { get; set; }

        [Required, MaxLength(64)]
        public string MaintenanceType { get; set; } = "PREVENTIVE";
        public string? ServiceProvider { get; set; }

        [Required, MaxLength(500)]
        public string Description { get; set; } = string.Empty;
        public DateTime? ScheduledDate { get; set; }
        public decimal? OdometerAtServiceKm { get; set; }
        public decimal? EstimatedCost { get; set; }
        public decimal? ActualCost { get; set; }
        public DateTime? NextServiceDueDate { get; set; }
        public decimal? NextServiceDueOdometerKm { get; set; }
        public bool StartImmediately { get; set; } = true;
        public string? Status { get; set; }
        public string? Notes { get; set; }
    }

    public class CompleteVehicleMaintenanceDto
    {
        public decimal? ActualCost { get; set; }
        public decimal? OdometerAtServiceKm { get; set; }
        public DateTime? NextServiceDueDate { get; set; }
        public decimal? NextServiceDueOdometerKm { get; set; }
        public string? Notes { get; set; }
    }

    public class FuelLogDto
    {
        public int Id { get; set; }
        public int VehicleId { get; set; }
        public DateTime FuelDate { get; set; }
        public string? FuelStation { get; set; }
        public string FuelType { get; set; } = "DIESEL";
        public decimal QuantityLiters { get; set; }
        public decimal PricePerLiter { get; set; }
        public decimal TotalCost { get; set; }
        public decimal PreviousOdometerKm { get; set; }
        public decimal OdometerKm { get; set; }
        public decimal DistanceCoveredKm { get; set; }
        public decimal? CalculatedMileageKmPerL { get; set; }
        public bool IsFullTank { get; set; }
        public string? ReceiptReference { get; set; }
        public string? Notes { get; set; }
    }

    public class CreateFuelLogDto
    {
        public int? VehicleId { get; set; }
        public DateTime? FuelDate { get; set; }
        public string? FuelStation { get; set; }
        public string FuelType { get; set; } = "DIESEL";

        [Range(0.01, 100000)]
        public decimal QuantityLiters { get; set; }

        [Range(0, 100000)]
        public decimal PricePerLiter { get; set; }

        [Range(0, 10000000)]
        public decimal OdometerKm { get; set; }

        public bool IsFullTank { get; set; } = true;
        public string? ReceiptReference { get; set; }
        public string? Notes { get; set; }
    }
}
