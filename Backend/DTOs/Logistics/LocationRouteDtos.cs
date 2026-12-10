using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class LocationDto
    {
        public int Id { get; set; }
        public string LocationCode { get; set; } = string.Empty;
        public string LocationName { get; set; } = string.Empty;
        public string LocationType { get; set; } = "HUB";
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string? AddressLine1 { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        public string? PostalCode { get; set; }
        public string? Country { get; set; }
        public decimal? Latitude { get; set; }
        public decimal? Longitude { get; set; }
        public decimal GeofenceRadiusMeters { get; set; }
        public string? ContactPerson { get; set; }
        public string? ContactPhone { get; set; }
        public bool IsActive { get; set; }
    }

    public class SaveLocationDto
    {
        [MaxLength(64)]
        public string? LocationCode { get; set; }

        [Required, MaxLength(200)]
        public string LocationName { get; set; } = string.Empty;

        [Required, MaxLength(64)]
        public string LocationType { get; set; } = "HUB";

        public int? BranchId { get; set; }
        public string? AddressLine1 { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        public string? PostalCode { get; set; }
        public string? Country { get; set; } = "India";
        public decimal? Latitude { get; set; }
        public decimal? Longitude { get; set; }

        [Range(10, 100000)]
        public decimal GeofenceRadiusMeters { get; set; } = 250m;

        public string? ContactPerson { get; set; }
        public string? ContactPhone { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class GeofenceCheckRequestDto
    {
        [Required]
        public decimal Latitude { get; set; }

        [Required]
        public decimal Longitude { get; set; }
    }

    public class GeofenceCheckResponseDto
    {
        public int LocationId { get; set; }
        public string LocationName { get; set; } = string.Empty;
        public double DistanceMeters { get; set; }
        public decimal GeofenceRadiusMeters { get; set; }
        public bool IsWithinGeofence { get; set; }
    }

    public class RouteStopDto
    {
        public int Id { get; set; }
        public int LocationId { get; set; }
        public string? LocationName { get; set; }
        public string? LocationCode { get; set; }
        public int StopOrder { get; set; }
        public decimal DistanceFromPreviousKm { get; set; }
        public int EstimatedMinutesFromPrevious { get; set; }
        public string StopType { get; set; } = "TRANSIT";
        public int DwellMinutes { get; set; }
        public string? Notes { get; set; }
    }

    public class SaveRouteStopDto
    {
        [Required]
        public int LocationId { get; set; }

        [Range(1, 1000)]
        public int StopOrder { get; set; }

        [Range(0, 100000)]
        public decimal DistanceFromPreviousKm { get; set; }

        [Range(0, 100000)]
        public int EstimatedMinutesFromPrevious { get; set; }

        [Required, MaxLength(32)]
        public string StopType { get; set; } = "TRANSIT";

        [Range(0, 10000)]
        public int DwellMinutes { get; set; }

        public string? Notes { get; set; }
    }

    public class RouteDto
    {
        public int Id { get; set; }
        public string RouteCode { get; set; } = string.Empty;
        public string RouteName { get; set; } = string.Empty;
        public int OriginLocationId { get; set; }
        public string? OriginLocationName { get; set; }
        public int DestinationLocationId { get; set; }
        public string? DestinationLocationName { get; set; }
        public decimal TotalDistanceKm { get; set; }
        public int EstimatedDurationMinutes { get; set; }
        public string RouteType { get; set; } = "STANDARD";
        public string? Notes { get; set; }
        public bool IsActive { get; set; }
        public List<RouteStopDto> Stops { get; set; } = new();
    }

    public class SaveRouteDto
    {
        [MaxLength(64)]
        public string? RouteCode { get; set; }

        [Required, MaxLength(200)]
        public string RouteName { get; set; } = string.Empty;

        [Required]
        public int OriginLocationId { get; set; }

        [Required]
        public int DestinationLocationId { get; set; }

        public decimal TotalDistanceKm { get; set; }
        public int EstimatedDurationMinutes { get; set; }
        public string RouteType { get; set; } = "STANDARD";
        public string? Notes { get; set; }
        public bool IsActive { get; set; } = true;
        public List<SaveRouteStopDto> Stops { get; set; } = new();
    }
}
