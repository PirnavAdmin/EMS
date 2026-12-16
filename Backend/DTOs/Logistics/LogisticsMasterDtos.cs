using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public sealed class LogisticsPagedResult<T>
    {
        public IReadOnlyList<T> Items { get; init; } = Array.Empty<T>();
        public int TotalCount { get; init; }
        public int Page { get; init; }
        public int PageSize { get; init; }
    }

    // ==================== DRIVER PROFILE ====================
    public sealed class CreateLogisticsDriverProfileDto
    {
        [Required, MaxLength(50)]
        public string DriverCode { get; set; } = string.Empty;

        public bool IsExternalDriver { get; set; }

        [MaxLength(50)]
        public string? HrmsEmployeeId { get; set; }

        [MaxLength(150)]
        public string? FullName { get; set; }

        [Required, MaxLength(30)]
        public string PhoneNumber { get; set; } = string.Empty;

        [EmailAddress, MaxLength(150)]
        public string? Email { get; set; }

        [Required, MaxLength(80)]
        public string LicenseNumber { get; set; } = string.Empty;

        [MaxLength(40)]
        public string? LicenseType { get; set; }

        public DateTime? LicenseExpiryDate { get; set; }

        [MaxLength(150)]
        public string? EmergencyContactName { get; set; }

        [MaxLength(30)]
        public string? EmergencyContactPhone { get; set; }

        [MaxLength(30)]
        public string OperationalStatus { get; set; } = "Active";
    }

    public sealed class UpdateLogisticsDriverProfileDto
    {
        [MaxLength(150)]
        public string? FullName { get; set; }

        [Required, MaxLength(30)]
        public string PhoneNumber { get; set; } = string.Empty;

        [EmailAddress, MaxLength(150)]
        public string? Email { get; set; }

        [Required, MaxLength(80)]
        public string LicenseNumber { get; set; } = string.Empty;

        [MaxLength(40)]
        public string? LicenseType { get; set; }

        public DateTime? LicenseExpiryDate { get; set; }

        [MaxLength(150)]
        public string? EmergencyContactName { get; set; }

        [MaxLength(30)]
        public string? EmergencyContactPhone { get; set; }

        [Required, MaxLength(30)]
        public string OperationalStatus { get; set; } = "Active";
    }

    // ==================== VEHICLE ====================
    public sealed class CreateLogisticsVehicleDto
    {
        [Required, MaxLength(40)]
        public string RegistrationNumber { get; set; } = string.Empty;

        [Required, MaxLength(60)]
        public string VehicleType { get; set; } = string.Empty;

        [MaxLength(80)]
        public string? MakeModel { get; set; }

        [Range(0.001, 1000000)]
        public decimal CapacityKg { get; set; }

        [Range(0.001, 100000)]
        public decimal? CapacityVolumeCbm { get; set; }

        [MaxLength(30)]
        public string OperationalStatus { get; set; } = "Active";

        public DateTime? InsuranceExpiryDate { get; set; }
        public DateTime? FitnessExpiryDate { get; set; }

        [MaxLength(80)]
        public string? PermitNumber { get; set; }
    }

    public sealed class UpdateLogisticsVehicleDto
    {
        [Required, MaxLength(60)]
        public string VehicleType { get; set; } = string.Empty;

        [MaxLength(80)]
        public string? MakeModel { get; set; }

        [Range(0.001, 1000000)]
        public decimal CapacityKg { get; set; }

        [Range(0.001, 100000)]
        public decimal? CapacityVolumeCbm { get; set; }

        [Required, MaxLength(30)]
        public string OperationalStatus { get; set; } = "Active";

        public DateTime? InsuranceExpiryDate { get; set; }
        public DateTime? FitnessExpiryDate { get; set; }

        [MaxLength(80)]
        public string? PermitNumber { get; set; }
    }

    // ==================== CUSTOMER ====================
    public sealed class CreateLogisticsCustomerDto
    {
        [Required, MaxLength(50)]
        public string CustomerCode { get; set; } = string.Empty;

        [Required, MaxLength(200)]
        public string CustomerName { get; set; } = string.Empty;

        [MaxLength(150)]
        public string? ContactPerson { get; set; }

        [EmailAddress, MaxLength(150)]
        public string? Email { get; set; }

        [Required, MaxLength(30)]
        public string PhoneNumber { get; set; } = string.Empty;

        [Required, MaxLength(500)]
        public string BillingAddress { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? City { get; set; }

        [MaxLength(100)]
        public string? State { get; set; }

        [MaxLength(100)]
        public string? Country { get; set; }

        [MaxLength(20)]
        public string? PostalCode { get; set; }

        [MaxLength(40)]
        public string? TaxRegistrationNumber { get; set; }

        public bool IsActive { get; set; } = true;
    }

    public sealed class UpdateLogisticsCustomerDto
    {
        [Required, MaxLength(200)]
        public string CustomerName { get; set; } = string.Empty;

        [MaxLength(150)]
        public string? ContactPerson { get; set; }

        [EmailAddress, MaxLength(150)]
        public string? Email { get; set; }

        [Required, MaxLength(30)]
        public string PhoneNumber { get; set; } = string.Empty;

        [Required, MaxLength(500)]
        public string BillingAddress { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? City { get; set; }

        [MaxLength(100)]
        public string? State { get; set; }

        [MaxLength(100)]
        public string? Country { get; set; }

        [MaxLength(20)]
        public string? PostalCode { get; set; }

        [MaxLength(40)]
        public string? TaxRegistrationNumber { get; set; }

        public bool IsActive { get; set; } = true;
    }

    // ==================== LOCATION ====================
    public sealed class CreateLogisticsLocationDto
    {
        [Required, MaxLength(50)]
        public string LocationCode { get; set; } = string.Empty;

        [Required, MaxLength(200)]
        public string LocationName { get; set; } = string.Empty;

        [Required, MaxLength(40)]
        public string LocationType { get; set; } = "Hub";

        [Required, MaxLength(500)]
        public string Address { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string City { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? State { get; set; }

        [MaxLength(100)]
        public string? Country { get; set; }

        [MaxLength(20)]
        public string? PostalCode { get; set; }

        [Range(-90, 90)]
        public decimal? Latitude { get; set; }

        [Range(-180, 180)]
        public decimal? Longitude { get; set; }

        [Range(1, 100000)]
        public int? GeofenceRadiusMeters { get; set; }

        public bool IsActive { get; set; } = true;
    }

    public sealed class UpdateLogisticsLocationDto
    {
        [Required, MaxLength(200)]
        public string LocationName { get; set; } = string.Empty;

        [Required, MaxLength(40)]
        public string LocationType { get; set; } = "Hub";

        [Required, MaxLength(500)]
        public string Address { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string City { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? State { get; set; }

        [MaxLength(100)]
        public string? Country { get; set; }

        [MaxLength(20)]
        public string? PostalCode { get; set; }

        [Range(-90, 90)]
        public decimal? Latitude { get; set; }

        [Range(-180, 180)]
        public decimal? Longitude { get; set; }

        [Range(1, 100000)]
        public int? GeofenceRadiusMeters { get; set; }

        public bool IsActive { get; set; } = true;
    }

    // ==================== ROUTE ====================
    public sealed class LogisticsRouteStopDto
    {
        [Required]
        public int LocationId { get; set; }

        [Range(1, 1000)]
        public int StopOrder { get; set; }

        [Required, MaxLength(30)]
        public string StopType { get; set; } = "Waypoint";

        [Range(0, 1000000)]
        public int? EstimatedArrivalOffsetMinutes { get; set; }
    }

    public sealed class CreateLogisticsRouteDto
    {
        [Required, MaxLength(50)]
        public string RouteCode { get; set; } = string.Empty;

        [Required, MaxLength(200)]
        public string RouteName { get; set; } = string.Empty;

        [Required]
        public int OriginLocationId { get; set; }

        [Required]
        public int DestinationLocationId { get; set; }

        [Range(0, 1000000)]
        public decimal? EstimatedDistanceKm { get; set; }

        [Range(0, 1000000)]
        public int? EstimatedDurationMinutes { get; set; }

        public bool IsActive { get; set; } = true;

        public List<LogisticsRouteStopDto> Stops { get; set; } = new();
    }

    public sealed class UpdateLogisticsRouteDto
    {
        [Required, MaxLength(200)]
        public string RouteName { get; set; } = string.Empty;

        [Required]
        public int OriginLocationId { get; set; }

        [Required]
        public int DestinationLocationId { get; set; }

        [Range(0, 1000000)]
        public decimal? EstimatedDistanceKm { get; set; }

        [Range(0, 1000000)]
        public int? EstimatedDurationMinutes { get; set; }

        public bool IsActive { get; set; } = true;

        public List<LogisticsRouteStopDto> Stops { get; set; } = new();
    }

    // ==================== RATE CARD & PRICING ====================
    public sealed class LogisticsRateCardSlabDto
    {
        [Range(0, 10000000)]
        public decimal MinWeightKg { get; set; }

        [Range(0.001, 10000000)]
        public decimal? MaxWeightKg { get; set; }

        [Range(0, 100000000)]
        public decimal FlatAmount { get; set; }
    }

    public sealed class CreateLogisticsRateCardDto
    {
        [Required, MaxLength(50)]
        public string RateCardCode { get; set; } = string.Empty;

        [Required, MaxLength(200)]
        public string RateCardName { get; set; } = string.Empty;

        public int? CustomerId { get; set; }
        public int? RouteId { get; set; }
        public int? OriginLocationId { get; set; }
        public int? DestinationLocationId { get; set; }

        [MaxLength(60)]
        public string? VehicleType { get; set; }

        [Range(0, 100000000)]
        public decimal MinCharge { get; set; }

        [Required, MaxLength(10)]
        public string CurrencyCode { get; set; } = "INR";

        public DateTime EffectiveFromUtc { get; set; } = DateTime.UtcNow;
        public DateTime? EffectiveToUtc { get; set; }
        public bool IsActive { get; set; } = true;

        [Required, MinLength(1)]
        public List<LogisticsRateCardSlabDto> Slabs { get; set; } = new();
    }

    public sealed class UpdateLogisticsRateCardDto
    {
        [Required, MaxLength(200)]
        public string RateCardName { get; set; } = string.Empty;

        public int? CustomerId { get; set; }
        public int? RouteId { get; set; }
        public int? OriginLocationId { get; set; }
        public int? DestinationLocationId { get; set; }

        [MaxLength(60)]
        public string? VehicleType { get; set; }

        [Range(0, 100000000)]
        public decimal MinCharge { get; set; }

        [Required, MaxLength(10)]
        public string CurrencyCode { get; set; } = "INR";

        public DateTime EffectiveFromUtc { get; set; } = DateTime.UtcNow;
        public DateTime? EffectiveToUtc { get; set; }
        public bool IsActive { get; set; } = true;

        [Required, MinLength(1)]
        public List<LogisticsRateCardSlabDto> Slabs { get; set; } = new();
    }

    public sealed class CalculateRateQuoteRequestDto
    {
        public int? CustomerId { get; set; }
        public int? RouteId { get; set; }
        public int? OriginLocationId { get; set; }
        public int? DestinationLocationId { get; set; }

        [MaxLength(60)]
        public string? VehicleType { get; set; }

        [Range(0.001, 10000000)]
        public decimal WeightKg { get; set; }

        public DateTime? EffectiveAtUtc { get; set; }
    }

    public sealed class RateQuoteResultDto
    {
        public int RateCardId { get; set; }
        public string RateCardCode { get; set; } = string.Empty;
        public string RateCardName { get; set; } = string.Empty;
        public int SpecificityScore { get; set; }
        public string CurrencyCode { get; set; } = "INR";
        public decimal WeightKg { get; set; }
        public decimal MatchedMinWeightKg { get; set; }
        public decimal? MatchedMaxWeightKg { get; set; }
        public decimal TierFlatAmount { get; set; }
        public decimal MinCharge { get; set; }
        public decimal FinalCharge { get; set; }
    }
}
