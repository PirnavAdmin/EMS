using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_bookings")]
    public class Booking
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Required, MaxLength(50)]
        public string BookingNumber { get; set; } = string.Empty;

        [MaxLength(80)]
        public string? ExternalReference { get; set; }

        [Required]
        public int CustomerId { get; set; }

        public int? RouteId { get; set; }

        [Required]
        public int PickupLocationId { get; set; }

        [Required]
        public int DeliveryLocationId { get; set; }

        [MaxLength(60)]
        public string? VehicleType { get; set; }

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Confirmed";

        [Column(TypeName = "decimal(12,3)")]
        public decimal TotalWeightKg { get; set; }

        [Column(TypeName = "decimal(12,3)")]
        public decimal? TotalVolumeCbm { get; set; }

        public int TotalPackages { get; set; }

        // Pricing snapshot fields (immutable once priced unless explicitly re-priced on Draft/Confirmed update)
        public int? RateCardId { get; set; }

        [MaxLength(50)]
        public string? RateCardCodeSnapshot { get; set; }

        [MaxLength(200)]
        public string? RateCardNameSnapshot { get; set; }

        [Column(TypeName = "decimal(12,3)")]
        public decimal MatchedMinWeightKgSnapshot { get; set; }

        [Column(TypeName = "decimal(12,3)")]
        public decimal? MatchedMaxWeightKgSnapshot { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal TierFlatAmountSnapshot { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal MinChargeSnapshot { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal CalculatedFreightAmount { get; set; }

        [Required, MaxLength(10)]
        public string CurrencyCode { get; set; } = "INR";

        public DateTime PricedAtUtc { get; set; } = DateTime.UtcNow;

        public int? BulkImportBatchId { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public bool IsDeleted { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        public DateTime? UpdatedAtUtc { get; set; }

        [MaxLength(100)]
        public string? UpdatedBy { get; set; }

        public LogisticsCustomer? Customer { get; set; }
        public LogisticsRoute? Route { get; set; }
        public LogisticsLocation? PickupLocation { get; set; }
        public LogisticsLocation? DeliveryLocation { get; set; }
        public LogisticsRateCard? RateCard { get; set; }
        public BulkImportBatch? BulkImportBatch { get; set; }
        public ICollection<BookingItem> Items { get; set; } = new List<BookingItem>();
    }

    [Table("logistics_booking_items")]
    public class BookingItem
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Required]
        public int BookingId { get; set; }

        public int LineNumber { get; set; }

        [Required, MaxLength(250)]
        public string ItemDescription { get; set; } = string.Empty;

        [MaxLength(80)]
        public string? SkuCode { get; set; }

        public int Quantity { get; set; }

        [Column(TypeName = "decimal(12,3)")]
        public decimal WeightKg { get; set; }

        [Column(TypeName = "decimal(12,3)")]
        public decimal? VolumeCbm { get; set; }

        [MaxLength(50)]
        public string? PackageType { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? DeclaredValue { get; set; }

        public Booking? Booking { get; set; }
    }
}
