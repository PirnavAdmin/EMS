using System;
using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.Models.Logistics
{
    public class TripGpsPoint
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int TripId { get; set; }
        public int DriverProfileId { get; set; }
        public int VehicleId { get; set; }

        [Required, MaxLength(64)]
        public string ClientOperationId { get; set; } = string.Empty;

        public decimal Latitude { get; set; }
        public decimal Longitude { get; set; }
        public decimal? SpeedKmh { get; set; }
        public decimal? HeadingDegrees { get; set; }
        public decimal? AccuracyMeters { get; set; }
        public DateTime RecordedAtUtc { get; set; }
        public DateTime ReceivedAtUtc { get; set; }
        public bool IsOutOfOrder { get; set; }

        public Trip? Trip { get; set; }
        public LogisticsDriverProfile? DriverProfile { get; set; }
        public LogisticsVehicle? Vehicle { get; set; }
    }

    public class TripLiveTrackingState
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int TripId { get; set; }
        public int? LatestGpsPointId { get; set; }
        public decimal? LatestLatitude { get; set; }
        public decimal? LatestLongitude { get; set; }
        public decimal? LatestSpeedKmh { get; set; }
        public DateTime? LatestRecordedAtUtc { get; set; }
        public DateTime? LastReceivedAtUtc { get; set; }

        [Required, MaxLength(30)]
        public string TrackingStatus { get; set; } = "Unknown"; // Unknown | Active | Stale

        public DateTime? MarkedStaleAtUtc { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public Trip? Trip { get; set; }
    }

    public class Geofence
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int? LocationId { get; set; }

        [Required, MaxLength(120)]
        public string Name { get; set; } = string.Empty;

        public decimal CenterLatitude { get; set; }
        public decimal CenterLongitude { get; set; }
        public decimal RadiusMeters { get; set; }
        public bool IsActive { get; set; } = true;
        public bool IsDeleted { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        public LogisticsLocation? Location { get; set; }
    }

    public class GeofenceEvent
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int TripId { get; set; }
        public int GeofenceId { get; set; }
        public int GpsPointId { get; set; }

        [Required, MaxLength(20)]
        public string EventType { get; set; } = string.Empty; // Enter | Exit

        public decimal DistanceMeters { get; set; }
        public DateTime OccurredAtUtc { get; set; }
        public DateTime CreatedAtUtc { get; set; }

        public Trip? Trip { get; set; }
        public Geofence? Geofence { get; set; }
        public TripGpsPoint? GpsPoint { get; set; }
    }
}
