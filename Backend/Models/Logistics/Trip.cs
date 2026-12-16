using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_trips")]
    public class Trip
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Required, MaxLength(50)]
        public string TripNumber { get; set; } = string.Empty;

        public int? RouteId { get; set; }
        public int? VehicleId { get; set; }
        public int? DriverProfileId { get; set; }

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Planned";

        public DateTime? PlannedStartUtc { get; set; }
        public DateTime? ActualStartUtc { get; set; }
        public DateTime? CompletedAtUtc { get; set; }
        public DateTime? CancelledAtUtc { get; set; }

        [MaxLength(500)]
        public string? CancellationReason { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public bool IsDeleted { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        public DateTime? UpdatedAtUtc { get; set; }

        [MaxLength(100)]
        public string? UpdatedBy { get; set; }

        public LogisticsRoute? Route { get; set; }
        public LogisticsVehicle? Vehicle { get; set; }
        public LogisticsDriverProfile? DriverProfile { get; set; }
        public ICollection<TripStop> Stops { get; set; } = new List<TripStop>();
        public ICollection<TripConsignment> Consignments { get; set; } = new List<TripConsignment>();
        public ICollection<TripStatusHistory> StatusHistory { get; set; } = new List<TripStatusHistory>();
        public ICollection<PreTripInspection> PreTripInspections { get; set; } = new List<PreTripInspection>();
    }

    [Table("logistics_trip_stops")]
    public class TripStop
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Required]
        public int TripId { get; set; }

        [Required]
        public int LocationId { get; set; }

        public int StopOrder { get; set; }

        [Required, MaxLength(30)]
        public string StopType { get; set; } = "Waypoint";

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Pending";

        public DateTime? PlannedArrivalUtc { get; set; }
        public DateTime? ActualArrivalUtc { get; set; }
        public DateTime? PickupConfirmedAtUtc { get; set; }

        [MaxLength(500)]
        public string? PickupNotes { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public Trip? Trip { get; set; }
        public LogisticsLocation? Location { get; set; }
    }

    [Table("logistics_trip_consignments")]
    public class TripConsignment
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Required]
        public int TripId { get; set; }

        [Required]
        public int ConsignmentId { get; set; }

        public DateTime AssignedAtUtc { get; set; } = DateTime.UtcNow;

        public bool IsActive { get; set; } = true;

        public Trip? Trip { get; set; }
        public Consignment? Consignment { get; set; }
    }

    [Table("logistics_trip_status_histories")]
    public class TripStatusHistory
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Required]
        public int TripId { get; set; }

        [MaxLength(30)]
        public string? FromStatus { get; set; }

        [Required, MaxLength(30)]
        public string ToStatus { get; set; } = string.Empty;

        public DateTime ChangedAtUtc { get; set; } = DateTime.UtcNow;

        [MaxLength(100)]
        public string? ChangedBy { get; set; }

        [MaxLength(40)]
        public string? ActorRole { get; set; }

        [MaxLength(500)]
        public string? Reason { get; set; }

        public Trip? Trip { get; set; }
    }

    [Table("logistics_pre_trip_inspections")]
    public class PreTripInspection
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Required]
        public int TripId { get; set; }

        [Required]
        public int DriverProfileId { get; set; }

        [Required]
        public int VehicleId { get; set; }

        [Required, MaxLength(20)]
        public string Outcome { get; set; } = "Failed";

        public bool TiresOk { get; set; }
        public bool BrakesOk { get; set; }
        public bool LightsOk { get; set; }
        public bool DocumentsOk { get; set; }

        [Column(TypeName = "decimal(12,2)")]
        public decimal? OdometerReadingKm { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public DateTime InspectedAtUtc { get; set; } = DateTime.UtcNow;

        [MaxLength(100)]
        public string? InspectedBy { get; set; }

        public Trip? Trip { get; set; }
        public LogisticsDriverProfile? DriverProfile { get; set; }
        public LogisticsVehicle? Vehicle { get; set; }
    }
}
