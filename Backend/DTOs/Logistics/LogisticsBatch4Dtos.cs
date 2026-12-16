using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    // ================= STEP 10: WAREHOUSE & GRN =================

    public sealed class CreateWarehouseDto
    {
        public int? LocationId { get; set; }

        [Required, MaxLength(40)]
        public string WarehouseCode { get; set; } = string.Empty;

        [Required, MaxLength(120)]
        public string WarehouseName { get; set; } = string.Empty;

        [MaxLength(300)]
        public string? Address { get; set; }

        [MaxLength(80)]
        public string? City { get; set; }
    }

    public sealed class CreateWarehouseZoneDto
    {
        [Required, MaxLength(40)]
        public string ZoneCode { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string ZoneName { get; set; } = string.Empty;
    }

    public sealed class CreateWarehouseRackDto
    {
        [Required, MaxLength(40)]
        public string RackCode { get; set; } = string.Empty;
    }

    public sealed class CreateWarehouseBinDto
    {
        [Required, MaxLength(40)]
        public string BinCode { get; set; } = string.Empty;
    }

    public sealed class CreateLogisticsItemDto
    {
        [Required, MaxLength(60)]
        public string ItemCode { get; set; } = string.Empty;

        [Required, MaxLength(200)]
        public string ItemName { get; set; } = string.Empty;

        [Required, MaxLength(20)]
        public string UnitOfMeasure { get; set; } = "PCS";
    }

    public sealed class GrnLineInputDto
    {
        [Required]
        public int ItemId { get; set; }

        [Required]
        public int BinId { get; set; }

        public decimal ReceivedQuantity { get; set; }
        public decimal AcceptedQuantity { get; set; }
        public decimal DamagedQuantity { get; set; }
        public decimal RejectedQuantity { get; set; }

        [MaxLength(300)]
        public string? Remarks { get; set; }
    }

    public sealed class CreateGrnDto
    {
        [Required]
        public int WarehouseId { get; set; }

        public int? BookingId { get; set; }
        public int? ConsignmentId { get; set; }

        [MaxLength(80)]
        public string? ReferenceNumber { get; set; }

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        [Required, MinLength(1)]
        public List<GrnLineInputDto> Lines { get; set; } = new();
    }

    public sealed class UpdateGrnDto
    {
        [MaxLength(80)]
        public string? ReferenceNumber { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        [Required, MinLength(1)]
        public List<GrnLineInputDto> Lines { get; set; } = new();
    }

    public sealed class ReverseDocumentDto
    {
        [Required, MaxLength(500)]
        public string Reason { get; set; } = string.Empty;
    }

    // ================= STEP 11: OUTBOUND & INVENTORY CONTROL =================

    public sealed class StockAdjustmentLineInputDto
    {
        [Required]
        public int ItemId { get; set; }

        [Required]
        public int BinId { get; set; }

        public decimal QuantityDelta { get; set; }

        [MaxLength(300)]
        public string? Remarks { get; set; }
    }

    public sealed class CreateStockAdjustmentDto
    {
        [Required]
        public int WarehouseId { get; set; }

        [Required, MaxLength(60)]
        public string ReasonCode { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? Notes { get; set; }

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [Required, MinLength(1)]
        public List<StockAdjustmentLineInputDto> Lines { get; set; } = new();
    }

    public sealed class StockTransferLineInputDto
    {
        [Required]
        public int ItemId { get; set; }

        [Required]
        public int SourceBinId { get; set; }

        [Required]
        public int DestinationBinId { get; set; }

        public decimal Quantity { get; set; }
    }

    public sealed class CreateStockTransferDto
    {
        [Required]
        public int SourceWarehouseId { get; set; }

        [Required]
        public int DestinationWarehouseId { get; set; }

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        [Required, MinLength(1)]
        public List<StockTransferLineInputDto> Lines { get; set; } = new();
    }

    public sealed class PickListLineInputDto
    {
        [Required]
        public int ItemId { get; set; }

        [Required]
        public int BinId { get; set; }

        public decimal RequestedQuantity { get; set; }
    }

    public sealed class CreatePickListDto
    {
        [Required]
        public int WarehouseId { get; set; }

        public int? BookingId { get; set; }
        public int? ConsignmentId { get; set; }

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [Required, MinLength(1)]
        public List<PickListLineInputDto> Lines { get; set; } = new();
    }

    public sealed class CompletePickLineDto
    {
        [Required]
        public int PickListLineId { get; set; }

        public decimal PickedQuantity { get; set; }
    }

    public sealed class CompletePickListDto
    {
        [Required, MinLength(1)]
        public List<CompletePickLineDto> Lines { get; set; } = new();
    }

    public sealed class CreatePackingDto
    {
        [Required]
        public int PickListId { get; set; }

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        public int PackageCount { get; set; } = 1;

        [MaxLength(100)]
        public string? PackageReference { get; set; }
    }

    public sealed class CreateOutwardDto
    {
        [Required]
        public int PackingRecordId { get; set; }

        public int? BookingId { get; set; }
        public int? ConsignmentId { get; set; }
        public int? TripId { get; set; }

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }
    }

    public sealed class StockAuditLineInputDto
    {
        [Required]
        public int ItemId { get; set; }

        [Required]
        public int BinId { get; set; }

        public decimal CountedQuantity { get; set; }
    }

    public sealed class CreateStockAuditDto
    {
        [Required]
        public int WarehouseId { get; set; }

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        [Required, MinLength(1)]
        public List<StockAuditLineInputDto> Lines { get; set; } = new();
    }

    // ================= STEP 12: DOCUMENTS & READ-ONLY QUERY CONTRACTS =================

    public sealed class LogisticsDocumentPdfDto
    {
        public string DocumentType { get; set; } = string.Empty;
        public string DocumentNumber { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public byte[] Content { get; set; } = Array.Empty<byte>();
    }

    public sealed class OpsShipmentSummaryDto
    {
        public int ConsignmentId { get; set; }
        public string LrNumber { get; set; } = string.Empty;
        public string BookingNumber { get; set; } = string.Empty;
        public string ConsignmentStatus { get; set; } = string.Empty;
        public string ConsignorName { get; set; } = string.Empty;
        public string OriginCity { get; set; } = string.Empty;
        public string DestinationCity { get; set; } = string.Empty;
        public decimal TotalWeightKg { get; set; }
        public int TotalPackages { get; set; }
        public decimal FreightAmount { get; set; }
        public string CurrencyCode { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
    }

    public sealed class OpsWarehouseSummaryDto
    {
        public int WarehouseId { get; set; }
        public string WarehouseCode { get; set; } = string.Empty;
        public string WarehouseName { get; set; } = string.Empty;
        public string? City { get; set; }
        public bool IsActive { get; set; }
        public int DistinctItemCount { get; set; }
        public decimal TotalAvailableQuantity { get; set; }
        public decimal TotalReservedQuantity { get; set; }
        public decimal TotalInTransitQuantity { get; set; }
    }

    public sealed class OpsStockBalanceDto
    {
        public int WarehouseId { get; set; }
        public string WarehouseCode { get; set; } = string.Empty;
        public int BinId { get; set; }
        public string BinCode { get; set; } = string.Empty;
        public int ItemId { get; set; }
        public string ItemCode { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string UnitOfMeasure { get; set; } = string.Empty;
        public decimal AvailableQuantity { get; set; }
        public decimal ReservedQuantity { get; set; }
        public decimal InTransitQuantity { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    public sealed class OpsStockLedgerDto
    {
        public int Id { get; set; }
        public int WarehouseId { get; set; }
        public int BinId { get; set; }
        public int ItemId { get; set; }
        public string MovementType { get; set; } = string.Empty;
        public decimal QuantityDelta { get; set; }
        public decimal ReservedDelta { get; set; }
        public decimal InTransitDelta { get; set; }
        public decimal BalanceAfterAvailable { get; set; }
        public string SourceDocumentType { get; set; } = string.Empty;
        public int SourceDocumentId { get; set; }
        public string SourceDocumentNumber { get; set; } = string.Empty;
        public int? RelatedLedgerEntryId { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }
}
