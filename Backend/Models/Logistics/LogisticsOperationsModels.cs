using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_transporters")]
    public class Transporter : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string TransporterCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string TransporterName { get; set; } = string.Empty;

        [MaxLength(150)]
        public string? ContactPerson { get; set; }

        [MaxLength(32)]
        public string? Phone { get; set; }

        [MaxLength(150)]
        public string? Email { get; set; }

        [MaxLength(64)]
        public string? TaxNumber { get; set; }

        [MaxLength(500)]
        public string? Address { get; set; }

        public int PaymentTermsDays { get; set; } = 30;

        [MaxLength(500)]
        public string? Notes { get; set; }
    }

    [Table("logistics_bookings")]
    public class LogisticsBooking : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string BookingNumber { get; set; } = string.Empty;

        public DateTime BookingDate { get; set; } = DateTime.UtcNow;

        public int CustomerId { get; set; }
        public int? BranchId { get; set; }
        public int? OriginLocationId { get; set; }
        public int? DestinationLocationId { get; set; }
        public int? RouteId { get; set; }
        public int? MaterialCategoryId { get; set; }

        [MaxLength(300)]
        public string? OriginAddress { get; set; }

        [MaxLength(300)]
        public string? DestinationAddress { get; set; }

        public decimal WeightKg { get; set; }
        public decimal? VolumeCbm { get; set; }
        public decimal QuotedAmount { get; set; }
        public decimal AgreedFreightAmount { get; set; }

        [Required]
        [MaxLength(32)]
        public string BookingStatus { get; set; } = "CONFIRMED"; // DRAFT, CONFIRMED, IN_PROGRESS, COMPLETED, CANCELLED

        public DateTime? ExpectedPickupDate { get; set; }
        public DateTime? ExpectedDeliveryDate { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public LogisticsCustomer? Customer { get; set; }
    }

    [Table("logistics_trips")]
    public class LogisticsTrip : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string TripNumber { get; set; } = string.Empty;

        public DateTime TripDate { get; set; } = DateTime.UtcNow;

        public int? BranchId { get; set; }
        public int? BookingId { get; set; }
        public int? RouteId { get; set; }
        public int? OriginLocationId { get; set; }
        public int? DestinationLocationId { get; set; }
        public int? VehicleId { get; set; }
        public int? DriverProfileId { get; set; }
        public int? TransporterId { get; set; }

        [Required]
        [MaxLength(32)]
        public string TripStatus { get; set; } = "PLANNED"; // PLANNED, DISPATCHED, IN_TRANSIT, DELAYED, COMPLETED, CANCELLED

        public DateTime? ScheduledStartDate { get; set; }
        public DateTime? ActualStartDate { get; set; }
        public DateTime? ExpectedArrivalDate { get; set; }
        public DateTime? ActualArrivalDate { get; set; }

        public decimal PlannedDistanceKm { get; set; }
        public decimal? ActualDistanceKm { get; set; }
        public decimal? StartOdometerKm { get; set; }
        public decimal? EndOdometerKm { get; set; }
        public decimal TransporterFreightAmount { get; set; }

        [MaxLength(500)]
        public string? DelayReason { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public Vehicle? Vehicle { get; set; }
        public DriverProfile? DriverProfile { get; set; }
        public Transporter? Transporter { get; set; }
        public LogisticsBooking? Booking { get; set; }
        public ICollection<TripExpense> Expenses { get; set; } = new List<TripExpense>();
    }

    [Table("logistics_shipments")]
    public class LogisticsShipment : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string ShipmentNumber { get; set; } = string.Empty;

        public int? BookingId { get; set; }
        public int? TripId { get; set; }
        public int CustomerId { get; set; }
        public int? BranchId { get; set; }
        public int? OriginLocationId { get; set; }
        public int? DestinationLocationId { get; set; }
        public int? VehicleId { get; set; }
        public int? DriverProfileId { get; set; }
        public int? TransporterId { get; set; }

        [MaxLength(200)]
        public string? OriginName { get; set; }

        [MaxLength(200)]
        public string? DestinationName { get; set; }

        public DateTime BookingDate { get; set; } = DateTime.UtcNow;
        public DateTime? DispatchedAt { get; set; }
        public DateTime? ExpectedDeliveryDate { get; set; }
        public DateTime? ActualDeliveryDate { get; set; }

        [Required]
        [MaxLength(32)]
        public string ShipmentStatus { get; set; } = "PENDING"; // PENDING, BOOKED, ASSIGNED, DISPATCHED, IN_TRANSIT, OUT_FOR_DELIVERY, DELIVERED, COMPLETED, CANCELLED

        [Required]
        [MaxLength(32)]
        public string DeliveryStatus { get; set; } = "PENDING"; // PENDING, IN_TRANSIT, ON_TIME, DELAYED, DELIVERED, FAILED, CANCELLED

        [MaxLength(500)]
        public string? DelayReason { get; set; }

        public decimal WeightKg { get; set; }
        public decimal FreightAmount { get; set; }
        public DateTime LastStatusUpdatedAt { get; set; } = DateTime.UtcNow;

        [MaxLength(500)]
        public string? Notes { get; set; }

        public LogisticsCustomer? Customer { get; set; }
        public LogisticsBooking? Booking { get; set; }
        public LogisticsTrip? Trip { get; set; }
        public Vehicle? Vehicle { get; set; }
        public DriverProfile? DriverProfile { get; set; }
        public Transporter? Transporter { get; set; }
        public ICollection<ShipmentStatusHistory> StatusHistory { get; set; } = new List<ShipmentStatusHistory>();
        public ICollection<DeliveryRecord> DeliveryRecords { get; set; } = new List<DeliveryRecord>();
    }

    [Table("logistics_shipment_status_history")]
    public class ShipmentStatusHistory : LogisticsBaseEntity
    {
        public int ShipmentId { get; set; }

        [MaxLength(32)]
        public string? PreviousStatus { get; set; }

        [Required]
        [MaxLength(32)]
        public string NewStatus { get; set; } = string.Empty;

        public DateTime ChangedAt { get; set; } = DateTime.UtcNow;

        [MaxLength(150)]
        public string? ChangedBy { get; set; }

        public int? LocationId { get; set; }

        [MaxLength(200)]
        public string? LocationName { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public LogisticsShipment? Shipment { get; set; }
    }

    [Table("logistics_delivery_records")]
    public class DeliveryRecord : LogisticsSoftDeletableEntity
    {
        public int ShipmentId { get; set; }
        public int? TripId { get; set; }
        public DateTime? DeliveredAt { get; set; }

        [MaxLength(150)]
        public string? ReceivedByName { get; set; }

        [MaxLength(32)]
        public string? ReceivedByPhone { get; set; }

        [MaxLength(500)]
        public string? PodDocumentPath { get; set; }

        [Required]
        [MaxLength(32)]
        public string DeliveryOutcome { get; set; } = "DELIVERED"; // DELIVERED, PARTIAL, FAILED, REJECTED

        public int? DelayMinutes { get; set; }

        [MaxLength(500)]
        public string? DelayReason { get; set; }

        public bool IsOnTime { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public LogisticsShipment? Shipment { get; set; }
        public LogisticsTrip? Trip { get; set; }
    }
}
