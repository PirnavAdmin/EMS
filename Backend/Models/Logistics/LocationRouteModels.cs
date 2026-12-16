using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_locations")]
    public class LogisticsLocation : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string LocationCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string LocationName { get; set; } = string.Empty;

        [Required]
        [MaxLength(64)]
        public string LocationType { get; set; } = "HUB";

        public int? BranchId { get; set; }

        [MaxLength(300)]
        public string? AddressLine1 { get; set; }

        [MaxLength(120)]
        public string? City { get; set; }

        [MaxLength(120)]
        public string? State { get; set; }

        [Column("Pincode")]
        [MaxLength(32)]
        public string? PostalCode { get; set; }

        [MaxLength(120)]
        public string? Country { get; set; } = "India";

        public decimal? Latitude { get; set; }
        public decimal? Longitude { get; set; }
        public int GeofenceRadiusMeters { get; set; } = 250;
        public string? GeofencePolygonJson { get; set; }

        [MaxLength(150)]
        public string? ContactPerson { get; set; }

        [MaxLength(32)]
        public string? ContactPhone { get; set; }

        public int? CreatedByAdminId { get; set; }
        public int? UpdatedByAdminId { get; set; }

        [NotMapped]
        public string Address
        {
            get => AddressLine1 ?? string.Empty;
            set => AddressLine1 = value;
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
    }

    [Table("logistics_routes")]
    public class LogisticsRoute : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string RouteCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string RouteName { get; set; } = string.Empty;

        public int OriginLocationId { get; set; }
        public int DestinationLocationId { get; set; }
        public decimal TotalDistanceKm { get; set; }
        public int EstimatedDurationMinutes { get; set; }

        [MaxLength(500)]
        public string? Description { get; set; }

        [MaxLength(64)]
        public string RouteType { get; set; } = "STANDARD";

        [MaxLength(500)]
        public string? Notes { get; set; }

        public int? CreatedByAdminId { get; set; }
        public int? UpdatedByAdminId { get; set; }

        [NotMapped]
        public decimal? EstimatedDistanceKm
        {
            get => TotalDistanceKm;
            set => TotalDistanceKm = value ?? 0m;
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

        [ForeignKey(nameof(OriginLocationId))]
        public LogisticsLocation? OriginLocation { get; set; }

        [ForeignKey(nameof(DestinationLocationId))]
        public LogisticsLocation? DestinationLocation { get; set; }

        public ICollection<LogisticsRouteStop> Stops { get; set; } = new List<LogisticsRouteStop>();
    }

    [Table("logistics_route_stops")]
    public class LogisticsRouteStop : LogisticsBaseEntity
    {
        public int RouteId { get; set; }
        public int LocationId { get; set; }
        public int StopOrder { get; set; }
        public decimal DistanceFromPreviousKm { get; set; }
        public int EstimatedTransitMinutes { get; set; }
        public int EstimatedMinutesFromPrevious { get; set; }

        [Required]
        [MaxLength(32)]
        public string StopType { get; set; } = "TRANSIT";

        public int DwellMinutes { get; set; }
        public bool IsMandatory { get; set; } = true;

        [MaxLength(300)]
        public string? Notes { get; set; }

        [NotMapped]
        public int? EstimatedArrivalOffsetMinutes
        {
            get => EstimatedMinutesFromPrevious;
            set => EstimatedMinutesFromPrevious = value ?? 0;
        }

        public LogisticsRoute? Route { get; set; }

        [ForeignKey(nameof(LocationId))]
        public LogisticsLocation? Location { get; set; }
    }
}
