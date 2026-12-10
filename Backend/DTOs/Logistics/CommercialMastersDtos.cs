using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class RateSlabDto
    {
        public int Id { get; set; }
        public decimal FromValue { get; set; }
        public decimal ToValue { get; set; }
        public decimal RatePerUnit { get; set; }
        public decimal FixedCharge { get; set; }
        public string UnitType { get; set; } = "KG";
    }

    public class RateCardDto
    {
        public int Id { get; set; }
        public string RateCardCode { get; set; } = string.Empty;
        public string RateCardName { get; set; } = string.Empty;
        public int? CustomerId { get; set; }
        public string? CustomerName { get; set; }
        public int? RouteId { get; set; }
        public string? RouteName { get; set; }
        public int? VehicleTypeId { get; set; }
        public string? VehicleTypeName { get; set; }
        public int? MaterialCategoryId { get; set; }
        public string? MaterialCategoryName { get; set; }
        public string PricingModel { get; set; } = "PER_KM";
        public decimal BaseRate { get; set; }
        public decimal MinimumCharge { get; set; }
        public string Currency { get; set; } = "INR";
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public int Priority { get; set; }
        public string? Notes { get; set; }
        public bool IsActive { get; set; }
        public List<RateSlabDto> Slabs { get; set; } = new();
    }

    public class SaveRateCardDto
    {
        [MaxLength(64)]
        public string? RateCardCode { get; set; }

        [Required, MaxLength(200)]
        public string RateCardName { get; set; } = string.Empty;

        public int? CustomerId { get; set; }
        public int? RouteId { get; set; }
        public int? VehicleTypeId { get; set; }
        public int? MaterialCategoryId { get; set; }

        [Required, MaxLength(32)]
        public string PricingModel { get; set; } = "PER_KM";

        [Range(0, 100000000)]
        public decimal BaseRate { get; set; }

        [Range(0, 100000000)]
        public decimal MinimumCharge { get; set; }

        public string Currency { get; set; } = "INR";
        public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow.Date;
        public DateTime? EffectiveTo { get; set; }
        public int Priority { get; set; } = 1;
        public string? Notes { get; set; }
        public bool IsActive { get; set; } = true;
        public List<RateSlabDto> Slabs { get; set; } = new();
    }

    public class TaxChargeConfigDto
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string ChargeType { get; set; } = "TAX";
        public string CalculationMode { get; set; } = "PERCENTAGE";
        public decimal RateValue { get; set; }
        public string AppliesOn { get; set; } = "BASE_PLUS_SLAB";
        public bool IsDefault { get; set; }
        public bool IsActive { get; set; }
    }

    public class SaveTaxChargeConfigDto
    {
        [Required, MaxLength(64)]
        public string Code { get; set; } = string.Empty;

        [Required, MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        [Required, MaxLength(32)]
        public string ChargeType { get; set; } = "TAX";

        [Required, MaxLength(32)]
        public string CalculationMode { get; set; } = "PERCENTAGE";

        public decimal RateValue { get; set; }
        public string AppliesOn { get; set; } = "BASE_PLUS_SLAB";
        public bool IsDefault { get; set; } = true;
        public bool IsActive { get; set; } = true;
    }

    public class QuoteCalculationRequestDto
    {
        public int? CustomerId { get; set; }
        public int? RouteId { get; set; }
        public int? VehicleTypeId { get; set; }
        public int? MaterialCategoryId { get; set; }
        public decimal DistanceKm { get; set; }
        public decimal WeightKg { get; set; }
        public DateTime? AsOfDate { get; set; }
        public decimal? ManualOverrideAmount { get; set; }
        public string? OverrideReason { get; set; }
        public bool RecordOverrideAudit { get; set; }
        public string? ReferenceType { get; set; }
        public string? ReferenceId { get; set; }
    }

    public class QuoteTaxLineDto
    {
        public int ConfigId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string ChargeType { get; set; } = string.Empty;
        public string CalculationMode { get; set; } = string.Empty;
        public decimal RateValue { get; set; }
        public decimal Amount { get; set; }
    }

    public class QuoteCalculationResponseDto
    {
        public int? RateCardId { get; set; }
        public string? RateCardCode { get; set; }
        public string? RateCardName { get; set; }
        public string PricingModel { get; set; } = string.Empty;
        public string Currency { get; set; } = "INR";
        public decimal BaseAmount { get; set; }
        public decimal SlabAmount { get; set; }
        public decimal SubtotalBeforeTax { get; set; }
        public List<QuoteTaxLineDto> TaxLines { get; set; } = new();
        public decimal TotalTaxAndCharges { get; set; }
        public decimal QuotedTotal { get; set; }
        public decimal FinalTotal { get; set; }
        public bool WasOverridden { get; set; }
        public string? OverrideReason { get; set; }
    }

    public class RateOverrideAuditDto
    {
        public int Id { get; set; }
        public int? RateCardId { get; set; }
        public string ReferenceType { get; set; } = string.Empty;
        public string? ReferenceId { get; set; }
        public decimal QuotedAmount { get; set; }
        public decimal OverriddenAmount { get; set; }
        public string OverrideReason { get; set; } = string.Empty;
        public string? ApprovedBy { get; set; }
        public string OverriddenBy { get; set; } = string.Empty;
        public DateTime OverriddenAt { get; set; }
    }

    public class CreateRateOverrideAuditDto
    {
        public int? RateCardId { get; set; }

        [Required, MaxLength(64)]
        public string ReferenceType { get; set; } = "QUOTE";

        public string? ReferenceId { get; set; }
        public decimal QuotedAmount { get; set; }
        public decimal OverriddenAmount { get; set; }

        [Required, MaxLength(500)]
        public string OverrideReason { get; set; } = string.Empty;

        public string? ApprovedBy { get; set; }
    }
}
