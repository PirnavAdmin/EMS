using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_vehicles")]
    public class LogisticsVehicle
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Required]
        [MaxLength(64)]
        public string VehicleCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(40)]
        public string RegistrationNumber { get; set; } = string.Empty;

        public int? VehicleTypeId { get; set; }
        public int? HomeLocationId { get; set; }

        [MaxLength(32)]
        public string? OwnershipType { get; set; } = "OWNED";

        [MaxLength(100)]
        public string? Make { get; set; }

        [MaxLength(100)]
        public string? Model { get; set; }

        public int? ManufactureYear { get; set; }

        [MaxLength(100)]
        public string? ChassisNumber { get; set; }

        [MaxLength(100)]
        public string? EngineNumber { get; set; }

        [MaxLength(32)]
        public string? FuelType { get; set; } = "DIESEL";

        public decimal? FuelCapacityLiters { get; set; }
        public decimal OdometerKm { get; set; }

        [NotMapped]
        [MaxLength(60)]
        public string VehicleType { get; set; } = string.Empty;

        [NotMapped]
        [MaxLength(80)]
        public string? MakeModel { get; set; }

        [NotMapped]
        [Column(TypeName = "decimal(12,3)")]
        public decimal CapacityKg { get; set; }

        [NotMapped]
        [Column(TypeName = "decimal(12,3)")]
        public decimal? CapacityVolumeCbm { get; set; }

        [Column("CurrentStatus")]
        [Required]
        [MaxLength(30)]
        public string OperationalStatus { get; set; } = "AVAILABLE";

        [MaxLength(500)]
        public string? StatusReason { get; set; }

        public bool IsActive { get; set; } = true;

        [MaxLength(500)]
        public string? Notes { get; set; }

        [NotMapped]
        public DateTime? InsuranceExpiryDate { get; set; }

        [NotMapped]
        public DateTime? FitnessExpiryDate { get; set; }

        [NotMapped]
        [MaxLength(80)]
        public string? PermitNumber { get; set; }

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
