using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_consignments")]
    public class Consignment
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Required]
        public int BookingId { get; set; }

        [Required, MaxLength(60)]
        public string LrNumber { get; set; } = string.Empty;

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Created";

        [Required, MaxLength(200)]
        public string ConsignorNameSnapshot { get; set; } = string.Empty;

        [Required, MaxLength(200)]
        public string ConsigneeLocationSnapshot { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string OriginCitySnapshot { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string DestinationCitySnapshot { get; set; } = string.Empty;

        [Column(TypeName = "decimal(12,3)")]
        public decimal TotalWeightKg { get; set; }

        public int TotalPackages { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal FreightAmount { get; set; }

        [Required, MaxLength(10)]
        public string CurrencyCode { get; set; } = "INR";

        [Required, MaxLength(30)]
        public string PdfGenerationStatus { get; set; } = "Pending";

        public DateTime? LastPdfGeneratedAtUtc { get; set; }

        [MaxLength(500)]
        public string? LastPdfError { get; set; }

        public bool IsDeleted { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        public DateTime? UpdatedAtUtc { get; set; }

        [MaxLength(100)]
        public string? UpdatedBy { get; set; }

        public Booking? Booking { get; set; }
    }

    [Table("logistics_lr_sequences")]
    public class LogisticsLrSequence
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        public int SequenceYear { get; set; }

        public long LastNumber { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
