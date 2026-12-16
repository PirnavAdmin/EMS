using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_rate_cards")]
    public class LogisticsRateCard
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Column("RateCode")]
        [Required]
        [MaxLength(50)]
        public string RateCardCode { get; set; } = string.Empty;

        [Column("RateName")]
        [Required]
        [MaxLength(200)]
        public string RateCardName { get; set; } = string.Empty;

        [MaxLength(32)]
        public string RateType { get; set; } = "SLAB_WEIGHT";

        public int? CustomerId { get; set; }

        public int? RouteId { get; set; }

        public int? VehicleTypeId { get; set; }
        public int? MaterialCategoryId { get; set; }

        [NotMapped]
        public int? OriginLocationId { get; set; }

        [NotMapped]
        public int? DestinationLocationId { get; set; }

        [NotMapped]
        [MaxLength(60)]
        public string? VehicleType { get; set; }

        [Column(TypeName = "decimal(14,2)")]
        public decimal BaseAmount { get; set; }

        [Column("MinChargeAmount", TypeName = "decimal(18,2)")]
        public decimal MinCharge { get; set; }

        [Required]
        [MaxLength(10)]
        public string CurrencyCode { get; set; } = "INR";

        public bool AllowManualOverride { get; set; }

        [MaxLength(32)]
        public string Status { get; set; } = "ACTIVE";

        [Column("EffectiveFrom")]
        public DateTime EffectiveFromUtc { get; set; } = DateTime.UtcNow;

        [Column("EffectiveTo")]
        public DateTime? EffectiveToUtc { get; set; }

        public bool IsActive { get; set; } = true;

        public bool IsDeleted { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public int Priority { get; set; } = 1;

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

        public LogisticsCustomer? Customer { get; set; }
        public LogisticsRoute? Route { get; set; }
        [NotMapped]
        public LogisticsLocation? OriginLocation { get; set; }
        [NotMapped]
        public LogisticsLocation? DestinationLocation { get; set; }
        public ICollection<LogisticsRateCardSlab> Slabs { get; set; } = new List<LogisticsRateCardSlab>();
    }

    [Table("logistics_rate_slabs")]
    public class LogisticsRateCardSlab
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Required]
        public int RateCardId { get; set; }

        [Column("FromValue", TypeName = "decimal(12,3)")]
        public decimal MinWeightKg { get; set; }

        [Column("ToValue", TypeName = "decimal(12,3)")]
        public decimal? MaxWeightKg { get; set; }

        [Column("UnitRate")]
        public decimal RatePerUnit { get; set; }

        public bool IsFlatFee { get; set; } = true;

        [Column("FixedCharge", TypeName = "decimal(18,2)")]
        public decimal FlatAmount { get; set; }

        [MaxLength(16)]
        public string UnitType { get; set; } = "KG";

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public LogisticsRateCard? RateCard { get; set; }
    }
}
