using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class VehicleTypeDto
    {
        public int Id { get; set; }
        public string TypeCode { get; set; } = string.Empty;
        public string Code => TypeCode;
        public string Name { get; set; } = string.Empty;
        public decimal CapacityKg { get; set; }
        public decimal? CapacityVolumeCbm { get; set; }
        public int? AxleCount { get; set; }
        public decimal? LengthFt { get; set; }
        public decimal? WidthFt { get; set; }
        public decimal? HeightFt { get; set; }
        public string? FuelType { get; set; }
        public string? RequiresSpecialLicenseClass { get; set; }
        public string? Description { get; set; }
        public bool IsActive { get; set; }
    }

    public class SaveVehicleTypeDto
    {
        [MaxLength(64)]
        public string? TypeCode { get; set; }

        [MaxLength(64)]
        public string? Code { get; set; }

        [Required, MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        [Range(0, 1000000)]
        public decimal CapacityKg { get; set; }

        public decimal? CapacityVolumeCbm { get; set; }
        public int? AxleCount { get; set; }
        public decimal? LengthFt { get; set; }
        public decimal? WidthFt { get; set; }
        public decimal? HeightFt { get; set; }
        public string? FuelType { get; set; }
        public string? RequiresSpecialLicenseClass { get; set; }
        public string? Description { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class MaterialCategoryDto
    {
        public int Id { get; set; }
        public string CategoryCode { get; set; } = string.Empty;
        public string Code => CategoryCode;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool RequiresTemperatureControl { get; set; }
        public bool IsHazardous { get; set; }
        public string? RequiresSpecialLicenseClass { get; set; }
        public string DefaultWeightUnit { get; set; } = "KG";
        public bool IsActive { get; set; }
    }

    public class SaveMaterialCategoryDto
    {
        [MaxLength(64)]
        public string? CategoryCode { get; set; }

        [MaxLength(64)]
        public string? Code { get; set; }

        [Required, MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }
        public bool RequiresTemperatureControl { get; set; }
        public bool IsHazardous { get; set; }
        public string? RequiresSpecialLicenseClass { get; set; }
        public string DefaultWeightUnit { get; set; } = "KG";
        public bool IsActive { get; set; } = true;
    }

    public class CustomerAddressDto
    {
        public int Id { get; set; }
        public int CustomerId { get; set; }
        public string AddressLabel { get; set; } = string.Empty;
        public string AddressLine1 { get; set; } = string.Empty;
        public string? AddressLine2 { get; set; }
        public string City { get; set; } = string.Empty;
        public string? State { get; set; }
        public string? PostalCode { get; set; }
        public string? Country { get; set; }
        public decimal? Latitude { get; set; }
        public decimal? Longitude { get; set; }
        public string? ContactName { get; set; }
        public string? ContactPhone { get; set; }
        public bool IsDefaultPickup { get; set; }
        public bool IsDefaultDrop { get; set; }
        public bool IsActive { get; set; }
    }

    public class SaveCustomerAddressDto
    {
        [Required, MaxLength(120)]
        public string AddressLabel { get; set; } = string.Empty;

        [Required, MaxLength(300)]
        public string AddressLine1 { get; set; } = string.Empty;

        public string? AddressLine2 { get; set; }

        [Required, MaxLength(120)]
        public string City { get; set; } = string.Empty;

        public string? State { get; set; }
        public string? PostalCode { get; set; }
        public string? Country { get; set; } = "India";
        public decimal? Latitude { get; set; }
        public decimal? Longitude { get; set; }
        public string? ContactName { get; set; }
        public string? ContactPhone { get; set; }
        public bool IsDefaultPickup { get; set; }
        public bool IsDefaultDrop { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class CustomerDto
    {
        public int Id { get; set; }
        public string CustomerCode { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerType { get; set; } = "CORPORATE";
        public string? ContactPerson { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? TaxNumber { get; set; }
        public decimal CreditLimit { get; set; }
        public int PaymentTermsDays { get; set; }
        public string? BillingAddress { get; set; }
        public string? Notes { get; set; }
        public bool IsActive { get; set; }
        public List<CustomerAddressDto> Addresses { get; set; } = new();
    }

    public class SaveCustomerDto
    {
        [MaxLength(64)]
        public string? CustomerCode { get; set; }

        [Required, MaxLength(200)]
        public string CustomerName { get; set; } = string.Empty;

        public string CustomerType { get; set; } = "CORPORATE";
        public string? ContactPerson { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? TaxNumber { get; set; }
        public decimal CreditLimit { get; set; }
        public int PaymentTermsDays { get; set; } = 30;
        public string? BillingAddress { get; set; }
        public string? Notes { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
