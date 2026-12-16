using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.Models.Logistics
{
    public class StockAdjustment
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int WarehouseId { get; set; }

        [Required, MaxLength(50)]
        public string AdjustmentNumber { get; set; } = string.Empty;

        [Required, MaxLength(60)]
        public string ReasonCode { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? Notes { get; set; }

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Draft"; // Draft | Posted | Reversed

        public DateTime? PostedAtUtc { get; set; }
        [MaxLength(100)]
        public string? PostedBy { get; set; }
        public DateTime? ReversedAtUtc { get; set; }
        [MaxLength(100)]
        public string? ReversedBy { get; set; }
        [MaxLength(500)]
        public string? ReversalReason { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public LogisticsWarehouse? Warehouse { get; set; }
        public ICollection<StockAdjustmentLine> Lines { get; set; } = new List<StockAdjustmentLine>();
    }

    public class StockAdjustmentLine
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int AdjustmentId { get; set; }
        public int ItemId { get; set; }
        public int BinId { get; set; }
        public decimal QuantityDelta { get; set; }

        [MaxLength(300)]
        public string? Remarks { get; set; }

        public StockAdjustment? Adjustment { get; set; }
        public LogisticsItemMaster? Item { get; set; }
        public WarehouseBin? Bin { get; set; }
    }

    public class StockTransfer
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int SourceWarehouseId { get; set; }
        public int DestinationWarehouseId { get; set; }

        [Required, MaxLength(50)]
        public string TransferNumber { get; set; } = string.Empty;

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Draft"; // Draft | InTransit | Received | Cancelled

        [MaxLength(500)]
        public string? Notes { get; set; }

        public DateTime? DispatchedAtUtc { get; set; }
        [MaxLength(100)]
        public string? DispatchedBy { get; set; }
        public DateTime? ReceivedAtUtc { get; set; }
        [MaxLength(100)]
        public string? ReceivedBy { get; set; }
        public DateTime? CancelledAtUtc { get; set; }
        [MaxLength(100)]
        public string? CancelledBy { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public LogisticsWarehouse? SourceWarehouse { get; set; }
        public LogisticsWarehouse? DestinationWarehouse { get; set; }
        public ICollection<StockTransferLine> Lines { get; set; } = new List<StockTransferLine>();
    }

    public class StockTransferLine
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int TransferId { get; set; }
        public int ItemId { get; set; }
        public int SourceBinId { get; set; }
        public int DestinationBinId { get; set; }
        public decimal Quantity { get; set; }

        public StockTransfer? Transfer { get; set; }
        public LogisticsItemMaster? Item { get; set; }
        public WarehouseBin? SourceBin { get; set; }
        public WarehouseBin? DestinationBin { get; set; }
    }

    public class PickList
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int WarehouseId { get; set; }
        public int? BookingId { get; set; }
        public int? ConsignmentId { get; set; }

        [Required, MaxLength(50)]
        public string PickListNumber { get; set; } = string.Empty;

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Draft"; // Draft | Completed | Cancelled

        public DateTime? CompletedAtUtc { get; set; }
        [MaxLength(100)]
        public string? CompletedBy { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public LogisticsWarehouse? Warehouse { get; set; }
        public Booking? Booking { get; set; }
        public Consignment? Consignment { get; set; }
        public ICollection<PickListLine> Lines { get; set; } = new List<PickListLine>();
    }

    public class PickListLine
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int PickListId { get; set; }
        public int ItemId { get; set; }
        public int BinId { get; set; }
        public decimal RequestedQuantity { get; set; }
        public decimal PickedQuantity { get; set; }
        public decimal ShortQuantity { get; set; }

        public PickList? PickList { get; set; }
        public LogisticsItemMaster? Item { get; set; }
        public WarehouseBin? Bin { get; set; }
    }

    public class PackingRecord
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int WarehouseId { get; set; }
        public int PickListId { get; set; }

        [Required, MaxLength(50)]
        public string PackingNumber { get; set; } = string.Empty;

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        public int PackageCount { get; set; } = 1;

        [MaxLength(100)]
        public string? PackageReference { get; set; }

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Packed"; // Packed | Dispatched

        public DateTime PackedAtUtc { get; set; }
        [MaxLength(100)]
        public string? PackedBy { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public LogisticsWarehouse? Warehouse { get; set; }
        public PickList? PickList { get; set; }
        public ICollection<PackingRecordLine> Lines { get; set; } = new List<PackingRecordLine>();
    }

    public class PackingRecordLine
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int PackingRecordId { get; set; }
        public int ItemId { get; set; }
        public int BinId { get; set; }
        public decimal PackedQuantity { get; set; }

        public PackingRecord? PackingRecord { get; set; }
        public LogisticsItemMaster? Item { get; set; }
        public WarehouseBin? Bin { get; set; }
    }

    public class OutwardDispatch
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int WarehouseId { get; set; }
        public int PackingRecordId { get; set; }
        public int? BookingId { get; set; }
        public int? ConsignmentId { get; set; }
        public int? TripId { get; set; }

        [Required, MaxLength(50)]
        public string OutwardNumber { get; set; } = string.Empty;

        [Required, MaxLength(50)]
        public string GatePassNumber { get; set; } = string.Empty;

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Posted"; // Posted | Reversed

        [MaxLength(500)]
        public string? Notes { get; set; }

        public DateTime DispatchedAtUtc { get; set; }
        [MaxLength(100)]
        public string? DispatchedBy { get; set; }
        public DateTime? ReversedAtUtc { get; set; }
        [MaxLength(100)]
        public string? ReversedBy { get; set; }
        [MaxLength(500)]
        public string? ReversalReason { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public LogisticsWarehouse? Warehouse { get; set; }
        public PackingRecord? PackingRecord { get; set; }
        public Booking? Booking { get; set; }
        public Consignment? Consignment { get; set; }
        public Trip? Trip { get; set; }
        public ICollection<OutwardDispatchLine> Lines { get; set; } = new List<OutwardDispatchLine>();
    }

    public class OutwardDispatchLine
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int OutwardDispatchId { get; set; }
        public int ItemId { get; set; }
        public int BinId { get; set; }
        public decimal DispatchedQuantity { get; set; }

        public OutwardDispatch? OutwardDispatch { get; set; }
        public LogisticsItemMaster? Item { get; set; }
        public WarehouseBin? Bin { get; set; }
    }

    public class StockAuditSession
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int WarehouseId { get; set; }

        [Required, MaxLength(50)]
        public string AuditNumber { get; set; } = string.Empty;

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Draft"; // Draft | Posted

        [MaxLength(500)]
        public string? Notes { get; set; }

        public DateTime? PostedAtUtc { get; set; }
        [MaxLength(100)]
        public string? PostedBy { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public LogisticsWarehouse? Warehouse { get; set; }
        public ICollection<StockAuditLine> Lines { get; set; } = new List<StockAuditLine>();
    }

    public class StockAuditLine
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int AuditSessionId { get; set; }
        public int ItemId { get; set; }
        public int BinId { get; set; }
        public decimal SystemQuantity { get; set; }
        public decimal CountedQuantity { get; set; }
        public decimal VarianceQuantity { get; set; }

        public StockAuditSession? AuditSession { get; set; }
        public LogisticsItemMaster? Item { get; set; }
        public WarehouseBin? Bin { get; set; }
    }
}
