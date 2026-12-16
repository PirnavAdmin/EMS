using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    // ==================== STEP 3: BOOKING & BULK IMPORT ====================
    public sealed class BookingItemDto
    {
        [Required, MaxLength(250)]
        public string ItemDescription { get; set; } = string.Empty;

        [MaxLength(80)]
        public string? SkuCode { get; set; }

        [Range(1, 1000000)]
        public int Quantity { get; set; }

        [Range(0.001, 10000000)]
        public decimal WeightKg { get; set; }

        [Range(0.001, 1000000)]
        public decimal? VolumeCbm { get; set; }

        [MaxLength(50)]
        public string? PackageType { get; set; }

        [Range(0, 1000000000)]
        public decimal? DeclaredValue { get; set; }
    }

    public sealed class CreateBookingDto
    {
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

        [MaxLength(500)]
        public string? Notes { get; set; }

        [Required, MinLength(1)]
        public List<BookingItemDto> Items { get; set; } = new();
    }

    public sealed class UpdateBookingDto
    {
        public int? RouteId { get; set; }

        [Required]
        public int PickupLocationId { get; set; }

        [Required]
        public int DeliveryLocationId { get; set; }

        [MaxLength(60)]
        public string? VehicleType { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        [Required, MinLength(1)]
        public List<BookingItemDto> Items { get; set; } = new();
    }

    public sealed class BulkImportRowDto
    {
        public int RowNumber { get; set; }
        public string? ExternalReference { get; set; }
        public string? CustomerCode { get; set; }
        public string? PickupLocationCode { get; set; }
        public string? DeliveryLocationCode { get; set; }
        public string? RouteCode { get; set; }
        public string? VehicleType { get; set; }
        public string? ItemDescription { get; set; }
        public int Quantity { get; set; }
        public decimal WeightKg { get; set; }
        public decimal? VolumeCbm { get; set; }
        public string? PackageType { get; set; }
        public decimal? DeclaredValue { get; set; }
        public string? Notes { get; set; }
    }

    public sealed class BulkImportJsonRequestDto
    {
        [Required, MaxLength(100)]
        public string ClientBatchId { get; set; } = string.Empty;

        [MaxLength(255)]
        public string OriginalFileName { get; set; } = "bulk-import.json";

        [Required, MinLength(1)]
        public List<BulkImportRowDto> Rows { get; set; } = new();
    }

    // ==================== STEP 4: CONSIGNMENT & LR ====================
    public sealed class CreateConsignmentDto
    {
        [Required]
        public int BookingId { get; set; }
    }

    public sealed class LrPdfResultDto
    {
        public int ConsignmentId { get; set; }
        public string LrNumber { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public byte[] Content { get; set; } = Array.Empty<byte>();
    }

    // ==================== STEP 5: DISPATCH & TRIP MANAGEMENT ====================
    public sealed class TripStopInputDto
    {
        [Required]
        public int LocationId { get; set; }

        [Range(1, 1000)]
        public int StopOrder { get; set; }

        [Required, MaxLength(30)]
        public string StopType { get; set; } = "Waypoint";

        public DateTime? PlannedArrivalUtc { get; set; }
    }

    public sealed class CreateTripDto
    {
        public int? RouteId { get; set; }
        public DateTime? PlannedStartUtc { get; set; }
        public List<TripStopInputDto> Stops { get; set; } = new();
    }

    public sealed class AssignTripResourcesDto
    {
        [Required]
        public int VehicleId { get; set; }

        [Required]
        public int DriverProfileId { get; set; }

        public int? ExpectedRowVersion { get; set; }
    }

    public sealed class AssignTripConsignmentsDto
    {
        [Required, MinLength(1)]
        public List<int> ConsignmentIds { get; set; } = new();
    }

    public sealed class CancelTripDto
    {
        [Required, MaxLength(500)]
        public string Reason { get; set; } = string.Empty;

        public int? ExpectedRowVersion { get; set; }
    }

    // ==================== STEP 6: DRIVER MOBILE BACKEND ====================
    public sealed class SubmitPreTripInspectionDto
    {
        public bool TiresOk { get; set; }
        public bool BrakesOk { get; set; }
        public bool LightsOk { get; set; }
        public bool DocumentsOk { get; set; }

        [Range(0, 10000000)]
        public decimal? OdometerReadingKm { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }
    }

    public sealed class StopArrivalDto
    {
        public DateTime? ArrivedAtUtc { get; set; }
    }

    public sealed class ConfirmStopPickupDto
    {
        [MaxLength(500)]
        public string? PickupNotes { get; set; }
    }
}
