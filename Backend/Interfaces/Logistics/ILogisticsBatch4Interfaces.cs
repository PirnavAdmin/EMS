using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface IWarehouseInboundService
    {
        Task<LogisticsWarehouse> CreateWarehouseAsync(CreateWarehouseDto dto, CancellationToken cancellationToken = default);
        Task<List<LogisticsWarehouse>> GetWarehousesAsync(CancellationToken cancellationToken = default);
        Task<LogisticsWarehouse> SetWarehouseActiveAsync(int warehouseId, bool isActive, CancellationToken cancellationToken = default);
        Task<WarehouseZone> CreateZoneAsync(int warehouseId, CreateWarehouseZoneDto dto, CancellationToken cancellationToken = default);
        Task<WarehouseRack> CreateRackAsync(int zoneId, CreateWarehouseRackDto dto, CancellationToken cancellationToken = default);
        Task<WarehouseBin> CreateBinAsync(int rackId, CreateWarehouseBinDto dto, CancellationToken cancellationToken = default);
        Task<LogisticsItemMaster> CreateItemAsync(CreateLogisticsItemDto dto, CancellationToken cancellationToken = default);
        Task<List<LogisticsItemMaster>> GetItemsAsync(CancellationToken cancellationToken = default);

        Task<GoodsReceiptNote> CreateGrnDraftAsync(CreateGrnDto dto, CancellationToken cancellationToken = default);
        Task<GoodsReceiptNote> UpdateGrnDraftAsync(int grnId, UpdateGrnDto dto, CancellationToken cancellationToken = default);
        Task<GoodsReceiptNote> PostGrnAsync(int grnId, CancellationToken cancellationToken = default);
        Task<GoodsReceiptNote> ReverseGrnAsync(int grnId, ReverseDocumentDto dto, CancellationToken cancellationToken = default);
        Task<GoodsReceiptNote?> GetGrnByIdAsync(int grnId, CancellationToken cancellationToken = default);
        Task<LogisticsPagedResult<GoodsReceiptNote>> GetGrnsAsync(int page = 1, int pageSize = 20, string? status = null, CancellationToken cancellationToken = default);
    }

    public interface IInventoryControlService
    {
        Task<StockAdjustment> CreateAdjustmentDraftAsync(CreateStockAdjustmentDto dto, CancellationToken cancellationToken = default);
        Task<StockAdjustment> PostAdjustmentAsync(int adjustmentId, CancellationToken cancellationToken = default);
        Task<StockAdjustment> ReverseAdjustmentAsync(int adjustmentId, ReverseDocumentDto dto, CancellationToken cancellationToken = default);

        Task<StockTransfer> CreateTransferDraftAsync(CreateStockTransferDto dto, CancellationToken cancellationToken = default);
        Task<StockTransfer> DispatchTransferAsync(int transferId, CancellationToken cancellationToken = default);
        Task<StockTransfer> ReceiveTransferAsync(int transferId, CancellationToken cancellationToken = default);
        Task<StockTransfer> CancelTransferAsync(int transferId, ReverseDocumentDto dto, CancellationToken cancellationToken = default);

        Task<PickList> CreatePickListDraftAsync(CreatePickListDto dto, CancellationToken cancellationToken = default);
        Task<PickList> CompletePickListAsync(int pickListId, CompletePickListDto dto, CancellationToken cancellationToken = default);
        Task<PackingRecord> CreatePackingAsync(CreatePackingDto dto, CancellationToken cancellationToken = default);
        Task<OutwardDispatch> PostOutwardAsync(CreateOutwardDto dto, CancellationToken cancellationToken = default);
        Task<OutwardDispatch> ReverseOutwardAsync(int outwardId, ReverseDocumentDto dto, CancellationToken cancellationToken = default);

        Task<StockAuditSession> CreateStockAuditDraftAsync(CreateStockAuditDto dto, CancellationToken cancellationToken = default);
        Task<StockAuditSession> PostStockAuditAsync(int auditId, CancellationToken cancellationToken = default);
    }

    public interface ILogisticsDocumentService
    {
        Task<LogisticsDocumentPdfDto> GenerateLrPdfAsync(int consignmentId, CancellationToken cancellationToken = default);
        Task<LogisticsDocumentPdfDto> GenerateTripSheetPdfAsync(int tripId, CancellationToken cancellationToken = default);
        Task<LogisticsDocumentPdfDto> GenerateGrnPdfAsync(int grnId, CancellationToken cancellationToken = default);
        Task<LogisticsDocumentPdfDto> GeneratePackingLabelPdfAsync(int packingId, CancellationToken cancellationToken = default);
        Task<LogisticsDocumentPdfDto> GenerateGatePassPdfAsync(int outwardId, CancellationToken cancellationToken = default);
    }

    public interface IOpsQueryService
    {
        Task<LogisticsPagedResult<OpsShipmentSummaryDto>> GetShipmentSummariesAsync(
            int page = 1,
            int pageSize = 20,
            string? status = null,
            string? search = null,
            CancellationToken cancellationToken = default);

        Task<List<OpsWarehouseSummaryDto>> GetWarehouseSummariesAsync(CancellationToken cancellationToken = default);

        Task<LogisticsPagedResult<OpsStockBalanceDto>> GetStockBalancesAsync(
            int page = 1,
            int pageSize = 20,
            int? warehouseId = null,
            int? itemId = null,
            CancellationToken cancellationToken = default);

        Task<LogisticsPagedResult<OpsStockLedgerDto>> GetStockLedgerAsync(
            int page = 1,
            int pageSize = 20,
            int? warehouseId = null,
            int? itemId = null,
            string? movementType = null,
            CancellationToken cancellationToken = default);
    }
}
