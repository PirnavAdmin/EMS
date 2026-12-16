using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.Models.Logistics
{
    public class LogisticsWarehouse
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int? LocationId { get; set; }

        [Required, MaxLength(40)]
        public string WarehouseCode { get; set; } = string.Empty;

        [Required, MaxLength(120)]
        public string WarehouseName { get; set; } = string.Empty;

        [MaxLength(300)]
        public string? Address { get; set; }

        [MaxLength(80)]
        public string? City { get; set; }

        public bool IsActive { get; set; } = true;
        public bool IsDeleted { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        [MaxLength(100)]
        public string? CreatedBy { get; set; }
        public DateTime? UpdatedAtUtc { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public LogisticsLocation? Location { get; set; }
        public ICollection<WarehouseZone> Zones { get; set; } = new List<WarehouseZone>();
    }

    public class WarehouseZone
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int WarehouseId { get; set; }

        [Required, MaxLength(40)]
        public string ZoneCode { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string ZoneName { get; set; } = string.Empty;

        public bool IsActive { get; set; } = true;
        public bool IsDeleted { get; set; }
        public DateTime CreatedAtUtc { get; set; }

        public LogisticsWarehouse? Warehouse { get; set; }
        public ICollection<WarehouseRack> Racks { get; set; } = new List<WarehouseRack>();
    }

    public class WarehouseRack
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int ZoneId { get; set; }

        [Required, MaxLength(40)]
        public string RackCode { get; set; } = string.Empty;

        public bool IsActive { get; set; } = true;
        public bool IsDeleted { get; set; }
        public DateTime CreatedAtUtc { get; set; }

        public WarehouseZone? Zone { get; set; }
        public ICollection<WarehouseBin> Bins { get; set; } = new List<WarehouseBin>();
    }

    public class WarehouseBin
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int WarehouseId { get; set; }
        public int RackId { get; set; }

        [Required, MaxLength(40)]
        public string BinCode { get; set; } = string.Empty;

        public bool IsActive { get; set; } = true;
        public bool IsDeleted { get; set; }
        public DateTime CreatedAtUtc { get; set; }

        public LogisticsWarehouse? Warehouse { get; set; }
        public WarehouseRack? Rack { get; set; }
    }

    public class LogisticsItemMaster
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }

        [Required, MaxLength(60)]
        public string ItemCode { get; set; } = string.Empty;

        [Required, MaxLength(200)]
        public string ItemName { get; set; } = string.Empty;

        [Required, MaxLength(20)]
        public string UnitOfMeasure { get; set; } = "PCS";

        public bool IsActive { get; set; } = true;
        public bool IsDeleted { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }

    public class LogisticsDocumentSequence
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }

        [Required, MaxLength(30)]
        public string DocumentType { get; set; } = string.Empty;

        public int SequenceYear { get; set; }
        public int LastNumber { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    public class GoodsReceiptNote
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int WarehouseId { get; set; }
        public int? BookingId { get; set; }
        public int? ConsignmentId { get; set; }

        [Required, MaxLength(50)]
        public string GrnNumber { get; set; } = string.Empty;

        [MaxLength(80)]
        public string? ReferenceNumber { get; set; }

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Draft"; // Draft | Posted | Reversed

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public DateTime? PostedAtUtc { get; set; }
        [MaxLength(100)]
        public string? PostedBy { get; set; }
        public DateTime? ReversedAtUtc { get; set; }
        [MaxLength(100)]
        public string? ReversedBy { get; set; }
        [MaxLength(500)]
        public string? ReversalReason { get; set; }

        public bool IsDeleted { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public LogisticsWarehouse? Warehouse { get; set; }
        public Booking? Booking { get; set; }
        public Consignment? Consignment { get; set; }
        public ICollection<GoodsReceiptNoteLine> Lines { get; set; } = new List<GoodsReceiptNoteLine>();
    }

    public class GoodsReceiptNoteLine
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int GrnId { get; set; }
        public int LineNumber { get; set; }
        public int ItemId { get; set; }
        public int BinId { get; set; }
        public decimal ReceivedQuantity { get; set; }
        public decimal AcceptedQuantity { get; set; }
        public decimal DamagedQuantity { get; set; }
        public decimal RejectedQuantity { get; set; }

        [MaxLength(300)]
        public string? Remarks { get; set; }

        public GoodsReceiptNote? Grn { get; set; }
        public LogisticsItemMaster? Item { get; set; }
        public WarehouseBin? Bin { get; set; }
    }

    public class StockBalance
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int WarehouseId { get; set; }
        public int BinId { get; set; }
        public int ItemId { get; set; }
        public decimal AvailableQuantity { get; set; }
        public decimal ReservedQuantity { get; set; }
        public decimal InTransitQuantity { get; set; }
        public DateTime UpdatedAtUtc { get; set; }

        [ConcurrencyCheck]
        public int RowVersion { get; set; } = 1;

        public LogisticsWarehouse? Warehouse { get; set; }
        public WarehouseBin? Bin { get; set; }
        public LogisticsItemMaster? Item { get; set; }
    }

    public class StockLedgerEntry
    {
        public int Id { get; set; }
        public int OrganizationId { get; set; }
        public int WarehouseId { get; set; }
        public int BinId { get; set; }
        public int ItemId { get; set; }

        [Required, MaxLength(40)]
        public string MovementType { get; set; } = string.Empty;

        public decimal QuantityDelta { get; set; }
        public decimal ReservedDelta { get; set; }
        public decimal InTransitDelta { get; set; }
        public decimal BalanceAfterAvailable { get; set; }

        [Required, MaxLength(40)]
        public string SourceDocumentType { get; set; } = string.Empty;

        public int SourceDocumentId { get; set; }

        [Required, MaxLength(64)]
        public string SourceDocumentNumber { get; set; } = string.Empty;

        public int? RelatedLedgerEntryId { get; set; }

        [MaxLength(64)]
        public string? ClientOperationId { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public DateTime CreatedAtUtc { get; set; }
        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        public LogisticsWarehouse? Warehouse { get; set; }
        public WarehouseBin? Bin { get; set; }
        public LogisticsItemMaster? Item { get; set; }
    }
}
