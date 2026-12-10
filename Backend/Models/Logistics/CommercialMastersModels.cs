using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_rate_cards")]
    public class RateCard : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string RateCardCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string RateCardName { get; set; } = string.Empty;

        public int? CustomerId { get; set; }
        public int? RouteId { get; set; }
        public int? VehicleTypeId { get; set; }
        public int? MaterialCategoryId { get; set; }

        [Required]
        [MaxLength(32)]
        public string PricingModel { get; set; } = "PER_KM"; // FLAT, PER_KM, PER_KG, SLAB_WEIGHT, SLAB_DISTANCE

        public decimal BaseRate { get; set; }
        public decimal MinimumCharge { get; set; }

        [MaxLength(16)]
        public string Currency { get; set; } = "INR";

        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public int Priority { get; set; } = 1;

        [MaxLength(500)]
        public string? Notes { get; set; }

        public ICollection<RateSlab> Slabs { get; set; } = new List<RateSlab>();
    }

    [Table("logistics_rate_slabs")]
    public class RateSlab : LogisticsBaseEntity
    {
        public int RateCardId { get; set; }
        public decimal FromValue { get; set; }
        public decimal ToValue { get; set; }
        public decimal RatePerUnit { get; set; }
        public decimal FixedCharge { get; set; }

        [MaxLength(16)]
        public string UnitType { get; set; } = "KG";

        public RateCard? RateCard { get; set; }
    }

    [Table("logistics_tax_charge_configs")]
    public class TaxChargeConfig : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string Code { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        [Required]
        [MaxLength(32)]
        public string ChargeType { get; set; } = "TAX"; // TAX, SURCHARGE, FUEL_SURCHARGE, TOLL, HANDLING, DISCOUNT

        [Required]
        [MaxLength(32)]
        public string CalculationMode { get; set; } = "PERCENTAGE"; // PERCENTAGE, FIXED

        public decimal RateValue { get; set; }

        [MaxLength(32)]
        public string AppliesOn { get; set; } = "BASE_PLUS_SLAB";

        public bool IsDefault { get; set; } = true;
    }

    [Table("logistics_rate_override_audits")]
    public class RateOverrideAudit : LogisticsBaseEntity
    {
        public int? RateCardId { get; set; }

        [Required]
        [MaxLength(64)]
        public string ReferenceType { get; set; } = "QUOTE";

        [MaxLength(120)]
        public string? ReferenceId { get; set; }

        public decimal QuotedAmount { get; set; }
        public decimal OverriddenAmount { get; set; }

        [Required]
        [MaxLength(500)]
        public string OverrideReason { get; set; } = string.Empty;

        [MaxLength(150)]
        public string? ApprovedBy { get; set; }

        [MaxLength(150)]
        public string OverriddenBy { get; set; } = string.Empty;

        public DateTime OverriddenAt { get; set; } = DateTime.UtcNow;
    }
}
