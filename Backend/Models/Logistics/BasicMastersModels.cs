using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_vehicle_types")]
    public class VehicleType : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string TypeCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        public decimal CapacityKg { get; set; }
        public decimal? CapacityVolumeCbm { get; set; }
        public int? AxleCount { get; set; }
        public decimal? LengthFt { get; set; }
        public decimal? WidthFt { get; set; }
        public decimal? HeightFt { get; set; }

        [MaxLength(64)]
        public string? FuelType { get; set; }

        [MaxLength(64)]
        public string? RequiresSpecialLicenseClass { get; set; }

        [MaxLength(500)]
        public string? Description { get; set; }
    }

    [Table("logistics_material_categories")]
    public class MaterialCategory : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string CategoryCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? Description { get; set; }

        public bool RequiresTemperatureControl { get; set; }
        public bool IsHazardous { get; set; }

        [MaxLength(64)]
        public string? RequiresSpecialLicenseClass { get; set; }

        [MaxLength(16)]
        public string DefaultWeightUnit { get; set; } = "KG";
    }

    [Table("logistics_customers")]
    public class LogisticsCustomer : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string CustomerCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string CustomerName { get; set; } = string.Empty;

        [MaxLength(200)]
        public string? LegalName { get; set; }

        [MaxLength(64)]
        public string CustomerType { get; set; } = "CORPORATE";

        [MaxLength(150)]
        public string? ContactPerson { get; set; }

        [MaxLength(32)]
        public string? Phone { get; set; }

        [MaxLength(150)]
        public string? Email { get; set; }

        [MaxLength(64)]
        public string? TaxNumber { get; set; }

        [MaxLength(32)]
        public string? PanNumber { get; set; }

        public decimal CreditLimit { get; set; }
        public int PaymentTermsDays { get; set; } = 30;

        [MaxLength(500)]
        public string? BillingAddress { get; set; }

        [MaxLength(120)]
        public string? City { get; set; }

        [MaxLength(120)]
        public string? State { get; set; }

        [MaxLength(120)]
        public string? Country { get; set; } = "India";

        [MaxLength(24)]
        public string? Pincode { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public int? CreatedByAdminId { get; set; }
        public int? UpdatedByAdminId { get; set; }

        [NotMapped]
        public string? PhoneNumber
        {
            get => Phone;
            set => Phone = value;
        }

        [NotMapped]
        public string? TaxRegistrationNumber
        {
            get => TaxNumber;
            set => TaxNumber = value;
        }

        [NotMapped]
        public string? PostalCode
        {
            get => Pincode;
            set => Pincode = value;
        }

        [NotMapped]
        public DateTime CreatedAtUtc
        {
            get => CreatedAt;
            set => CreatedAt = value;
        }

        [NotMapped]
        public DateTime? UpdatedAtUtc
        {
            get => UpdatedAt;
            set => UpdatedAt = value ?? DateTime.UtcNow;
        }

        public ICollection<LogisticsCustomerAddress> Addresses { get; set; } = new List<LogisticsCustomerAddress>();
    }

    [Table("logistics_customer_addresses")]
    public class LogisticsCustomerAddress : LogisticsSoftDeletableEntity
    {
        public int CustomerId { get; set; }

        [Required]
        [MaxLength(120)]
        public string AddressLabel { get; set; } = string.Empty;

        [Required]
        [MaxLength(300)]
        public string AddressLine1 { get; set; } = string.Empty;

        [MaxLength(300)]
        public string? AddressLine2 { get; set; }

        [Required]
        [MaxLength(120)]
        public string City { get; set; } = string.Empty;

        [MaxLength(120)]
        public string? State { get; set; }

        [MaxLength(32)]
        public string? PostalCode { get; set; }

        [MaxLength(120)]
        public string? Country { get; set; } = "India";

        public decimal? Latitude { get; set; }
        public decimal? Longitude { get; set; }

        [MaxLength(150)]
        public string? ContactName { get; set; }

        [MaxLength(32)]
        public string? ContactPhone { get; set; }

        public bool IsDefaultPickup { get; set; }
        public bool IsDefaultDrop { get; set; }

        public LogisticsCustomer? Customer { get; set; }
    }
}
