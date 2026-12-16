using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class InventoryControlService : LogisticsServiceBase, IInventoryControlService
    {
        private readonly LogisticsOpsDbContext _logisticsDb;

        public InventoryControlService(
            LogisticsOpsDbContext logisticsDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
        }

        // ================= STOCK ADJUSTMENTS =================

        public async Task<StockAdjustment> CreateAdjustmentDraftAsync(CreateStockAdjustmentDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var opId = NormalizeOpId(dto.ClientOperationId);
            if (opId != null)
            {
                var existing = await _logisticsDb.StockAdjustments
                    .AsNoTracking()
                    .Include(a => a.Lines)
                    .FirstOrDefaultAsync(a => a.OrganizationId == tenant.OrganizationId && a.ClientOperationId == opId, cancellationToken);
                if (existing != null) return existing;
            }

            await ValidateWarehouseBinsAndItemsAsync(
                tenant.OrganizationId,
                dto.WarehouseId,
                dto.Lines.Select(l => (l.ItemId, l.BinId)),
                cancellationToken);

            if (dto.Lines.Any(l => l.QuantityDelta == 0m))
                throw new ArgumentException("Adjustment line QuantityDelta cannot be zero.");

            var number = await LogisticsInventoryAccountingHelper.AllocateDocumentNumberAsync(
                _logisticsDb, tenant.OrganizationId, "ADJ", "ADJ", cancellationToken);

            var adj = new StockAdjustment
            {
                OrganizationId = tenant.OrganizationId,
                WarehouseId = dto.WarehouseId,
                AdjustmentNumber = number,
                ReasonCode = dto.ReasonCode.Trim(),
                Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim(),
                ClientOperationId = opId,
                Status = "Draft",
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier(),
                RowVersion = 1,
                Lines = dto.Lines.Select(l => new StockAdjustmentLine
                {
                    OrganizationId = tenant.OrganizationId,
                    ItemId = l.ItemId,
                    BinId = l.BinId,
                    QuantityDelta = decimal.Round(l.QuantityDelta, 3),
                    Remarks = string.IsNullOrWhiteSpace(l.Remarks) ? null : l.Remarks.Trim()
                }).ToList()
            };

            _logisticsDb.StockAdjustments.Add(adj);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return adj;
        }

        public Task<StockAdjustment> PostAdjustmentAsync(int adjustmentId, CancellationToken cancellationToken = default) =>
            ExecuteInTransactionAsync(async orgId =>
            {
                var adj = await LockOrLoadAsync(
                    () => _logisticsDb.StockAdjustments.FromSqlInterpolated($"SELECT * FROM logistics_stock_adjustments WHERE OrganizationId = {orgId} AND Id = {adjustmentId} FOR UPDATE").Include(a => a.Lines).FirstOrDefaultAsync(cancellationToken),
                    () => _logisticsDb.StockAdjustments.Include(a => a.Lines).FirstOrDefaultAsync(a => a.OrganizationId == orgId && a.Id == adjustmentId, cancellationToken))
                    ?? throw new InvalidOperationException("Stock adjustment was not found.");

                if (!string.Equals(adj.Status, "Draft", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Adjustment '{adj.AdjustmentNumber}' cannot be posted from status '{adj.Status}'.");

                var actor = GetCurrentActorIdentifier();
                foreach (var line in adj.Lines.OrderBy(l => l.BinId).ThenBy(l => l.ItemId))
                {
                    var bal = await LogisticsInventoryAccountingHelper.LockAndGetOrCreateBalanceAsync(
                        _logisticsDb, orgId, adj.WarehouseId, line.BinId, line.ItemId, cancellationToken);

                    var moveType = line.QuantityDelta >= 0m ? "AdjustmentIn" : "AdjustmentOut";
                    LogisticsInventoryAccountingHelper.ApplyMovement(
                        _logisticsDb, bal, moveType, line.QuantityDelta, 0m, 0m,
                        "StockAdjustment", adj.Id, adj.AdjustmentNumber, actor, adj.ReasonCode);
                }

                adj.Status = "Posted";
                adj.PostedAtUtc = DateTime.UtcNow;
                adj.PostedBy = actor;
                adj.RowVersion += 1;
                await _logisticsDb.SaveChangesAsync(cancellationToken);
                return adj;
            }, cancellationToken);

        public Task<StockAdjustment> ReverseAdjustmentAsync(int adjustmentId, ReverseDocumentDto dto, CancellationToken cancellationToken = default) =>
            ExecuteInTransactionAsync(async orgId =>
            {
                var adj = await LockOrLoadAsync(
                    () => _logisticsDb.StockAdjustments.FromSqlInterpolated($"SELECT * FROM logistics_stock_adjustments WHERE OrganizationId = {orgId} AND Id = {adjustmentId} FOR UPDATE").Include(a => a.Lines).FirstOrDefaultAsync(cancellationToken),
                    () => _logisticsDb.StockAdjustments.Include(a => a.Lines).FirstOrDefaultAsync(a => a.OrganizationId == orgId && a.Id == adjustmentId, cancellationToken))
                    ?? throw new InvalidOperationException("Stock adjustment was not found.");

                if (!string.Equals(adj.Status, "Posted", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Only Posted adjustments can be reversed (current: '{adj.Status}').");

                var actor = GetCurrentActorIdentifier();
                foreach (var line in adj.Lines.OrderBy(l => l.BinId).ThenBy(l => l.ItemId))
                {
                    var bal = await LogisticsInventoryAccountingHelper.LockAndGetOrCreateBalanceAsync(
                        _logisticsDb, orgId, adj.WarehouseId, line.BinId, line.ItemId, cancellationToken);

                    LogisticsInventoryAccountingHelper.ApplyMovement(
                        _logisticsDb, bal, "AdjustmentReversal", -line.QuantityDelta, 0m, 0m,
                        "StockAdjustment", adj.Id, adj.AdjustmentNumber, actor, $"Reversal: {dto.Reason.Trim()}");
                }

                adj.Status = "Reversed";
                adj.ReversedAtUtc = DateTime.UtcNow;
                adj.ReversedBy = actor;
                adj.ReversalReason = dto.Reason.Trim();
                adj.RowVersion += 1;
                await _logisticsDb.SaveChangesAsync(cancellationToken);
                return adj;
            }, cancellationToken);

        // ================= STOCK TRANSFERS =================

        public async Task<StockTransfer> CreateTransferDraftAsync(CreateStockTransferDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var opId = NormalizeOpId(dto.ClientOperationId);
            if (opId != null)
            {
                var existing = await _logisticsDb.StockTransfers
                    .AsNoTracking()
                    .Include(t => t.Lines)
                    .FirstOrDefaultAsync(t => t.OrganizationId == tenant.OrganizationId && t.ClientOperationId == opId, cancellationToken);
                if (existing != null) return existing;
            }

            if (dto.Lines.Any(l => l.Quantity <= 0m || (dto.SourceWarehouseId == dto.DestinationWarehouseId && l.SourceBinId == l.DestinationBinId)))
                throw new ArgumentException("Transfer lines must have positive quantity and distinct source/destination bins.");

            await ValidateWarehouseBinsAndItemsAsync(
                tenant.OrganizationId, dto.SourceWarehouseId, dto.Lines.Select(l => (l.ItemId, l.SourceBinId)), cancellationToken);
            await ValidateWarehouseBinsAndItemsAsync(
                tenant.OrganizationId, dto.DestinationWarehouseId, dto.Lines.Select(l => (l.ItemId, l.DestinationBinId)), cancellationToken);

            var number = await LogisticsInventoryAccountingHelper.AllocateDocumentNumberAsync(
                _logisticsDb, tenant.OrganizationId, "TRF", "TRF", cancellationToken);

            var trf = new StockTransfer
            {
                OrganizationId = tenant.OrganizationId,
                SourceWarehouseId = dto.SourceWarehouseId,
                DestinationWarehouseId = dto.DestinationWarehouseId,
                TransferNumber = number,
                ClientOperationId = opId,
                Status = "Draft",
                Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim(),
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier(),
                RowVersion = 1,
                Lines = dto.Lines.Select(l => new StockTransferLine
                {
                    OrganizationId = tenant.OrganizationId,
                    ItemId = l.ItemId,
                    SourceBinId = l.SourceBinId,
                    DestinationBinId = l.DestinationBinId,
                    Quantity = decimal.Round(l.Quantity, 3)
                }).ToList()
            };

            _logisticsDb.StockTransfers.Add(trf);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return trf;
        }

        public Task<StockTransfer> DispatchTransferAsync(int transferId, CancellationToken cancellationToken = default) =>
            ExecuteInTransactionAsync(async orgId =>
            {
                var trf = await LockOrLoadAsync(
                    () => _logisticsDb.StockTransfers.FromSqlInterpolated($"SELECT * FROM logistics_stock_transfers WHERE OrganizationId = {orgId} AND Id = {transferId} FOR UPDATE").Include(t => t.Lines).FirstOrDefaultAsync(cancellationToken),
                    () => _logisticsDb.StockTransfers.Include(t => t.Lines).FirstOrDefaultAsync(t => t.OrganizationId == orgId && t.Id == transferId, cancellationToken))
                    ?? throw new InvalidOperationException("Stock transfer was not found.");

                if (!string.Equals(trf.Status, "Draft", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Transfer '{trf.TransferNumber}' cannot be dispatched from status '{trf.Status}'.");

                var actor = GetCurrentActorIdentifier();
                foreach (var line in trf.Lines.OrderBy(l => l.SourceBinId).ThenBy(l => l.ItemId))
                {
                    var srcBal = await LogisticsInventoryAccountingHelper.LockAndGetOrCreateBalanceAsync(
                        _logisticsDb, orgId, trf.SourceWarehouseId, line.SourceBinId, line.ItemId, cancellationToken);

                    // Deduct source Available and move into source InTransit so stock is never double-counted
                    LogisticsInventoryAccountingHelper.ApplyMovement(
                        _logisticsDb, srcBal, "TransferOut", -line.Quantity, 0m, line.Quantity,
                        "StockTransfer", trf.Id, trf.TransferNumber, actor, $"Dispatched to WH #{trf.DestinationWarehouseId}");
                }

                trf.Status = "InTransit";
                trf.DispatchedAtUtc = DateTime.UtcNow;
                trf.DispatchedBy = actor;
                trf.RowVersion += 1;
                await _logisticsDb.SaveChangesAsync(cancellationToken);
                return trf;
            }, cancellationToken);

        public Task<StockTransfer> ReceiveTransferAsync(int transferId, CancellationToken cancellationToken = default) =>
            ExecuteInTransactionAsync(async orgId =>
            {
                var trf = await LockOrLoadAsync(
                    () => _logisticsDb.StockTransfers.FromSqlInterpolated($"SELECT * FROM logistics_stock_transfers WHERE OrganizationId = {orgId} AND Id = {transferId} FOR UPDATE").Include(t => t.Lines).FirstOrDefaultAsync(cancellationToken),
                    () => _logisticsDb.StockTransfers.Include(t => t.Lines).FirstOrDefaultAsync(t => t.OrganizationId == orgId && t.Id == transferId, cancellationToken))
                    ?? throw new InvalidOperationException("Stock transfer was not found.");

                if (!string.Equals(trf.Status, "InTransit", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Transfer '{trf.TransferNumber}' must be InTransit before receiving (current: '{trf.Status}').");

                var actor = GetCurrentActorIdentifier();
                foreach (var line in trf.Lines.OrderBy(l => l.SourceBinId).ThenBy(l => l.DestinationBinId).ThenBy(l => l.ItemId))
                {
                    var srcBal = await LogisticsInventoryAccountingHelper.LockAndGetOrCreateBalanceAsync(
                        _logisticsDb, orgId, trf.SourceWarehouseId, line.SourceBinId, line.ItemId, cancellationToken);
                    var outEntry = LogisticsInventoryAccountingHelper.ApplyMovement(
                        _logisticsDb, srcBal, "TransferInTransit", 0m, 0m, -line.Quantity,
                        "StockTransfer", trf.Id, trf.TransferNumber, actor, "Cleared in-transit on receipt");
                    await _logisticsDb.SaveChangesAsync(cancellationToken);

                    var dstBal = await LogisticsInventoryAccountingHelper.LockAndGetOrCreateBalanceAsync(
                        _logisticsDb, orgId, trf.DestinationWarehouseId, line.DestinationBinId, line.ItemId, cancellationToken);
                    LogisticsInventoryAccountingHelper.ApplyMovement(
                        _logisticsDb, dstBal, "TransferIn", line.Quantity, 0m, 0m,
                        "StockTransfer", trf.Id, trf.TransferNumber, actor, $"Received from WH #{trf.SourceWarehouseId}",
                        relatedLedgerEntryId: outEntry.Id);
                }

                trf.Status = "Received";
                trf.ReceivedAtUtc = DateTime.UtcNow;
                trf.ReceivedBy = actor;
                trf.RowVersion += 1;
                await _logisticsDb.SaveChangesAsync(cancellationToken);
                return trf;
            }, cancellationToken);

        public Task<StockTransfer> CancelTransferAsync(int transferId, ReverseDocumentDto dto, CancellationToken cancellationToken = default) =>
            ExecuteInTransactionAsync(async orgId =>
            {
                var trf = await LockOrLoadAsync(
                    () => _logisticsDb.StockTransfers.FromSqlInterpolated($"SELECT * FROM logistics_stock_transfers WHERE OrganizationId = {orgId} AND Id = {transferId} FOR UPDATE").Include(t => t.Lines).FirstOrDefaultAsync(cancellationToken),
                    () => _logisticsDb.StockTransfers.Include(t => t.Lines).FirstOrDefaultAsync(t => t.OrganizationId == orgId && t.Id == transferId, cancellationToken))
                    ?? throw new InvalidOperationException("Stock transfer was not found.");

                if (string.Equals(trf.Status, "Received", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(trf.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Transfer '{trf.TransferNumber}' cannot be cancelled from status '{trf.Status}'.");
                }

                var actor = GetCurrentActorIdentifier();
                if (string.Equals(trf.Status, "InTransit", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var line in trf.Lines.OrderBy(l => l.SourceBinId).ThenBy(l => l.ItemId))
                    {
                        var srcBal = await LogisticsInventoryAccountingHelper.LockAndGetOrCreateBalanceAsync(
                            _logisticsDb, orgId, trf.SourceWarehouseId, line.SourceBinId, line.ItemId, cancellationToken);
                        LogisticsInventoryAccountingHelper.ApplyMovement(
                            _logisticsDb, srcBal, "TransferReversal", line.Quantity, 0m, -line.Quantity,
                            "StockTransfer", trf.Id, trf.TransferNumber, actor, $"Transfer cancelled: {dto.Reason.Trim()}");
                    }
                }

                trf.Status = "Cancelled";
                trf.CancelledAtUtc = DateTime.UtcNow;
                trf.CancelledBy = actor;
                trf.RowVersion += 1;
                await _logisticsDb.SaveChangesAsync(cancellationToken);
                return trf;
            }, cancellationToken);

        // ================= PICKING, PACKING, OUTWARD =================

        public async Task<PickList> CreatePickListDraftAsync(CreatePickListDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var opId = NormalizeOpId(dto.ClientOperationId);
            if (opId != null)
            {
                var existing = await _logisticsDb.PickLists
                    .AsNoTracking()
                    .Include(p => p.Lines)
                    .FirstOrDefaultAsync(p => p.OrganizationId == tenant.OrganizationId && p.ClientOperationId == opId, cancellationToken);
                if (existing != null) return existing;
            }

            if (dto.Lines.Any(l => l.RequestedQuantity <= 0m))
                throw new ArgumentException("RequestedQuantity must be positive.");

            await ValidateWarehouseBinsAndItemsAsync(
                tenant.OrganizationId, dto.WarehouseId, dto.Lines.Select(l => (l.ItemId, l.BinId)), cancellationToken);

            var number = await LogisticsInventoryAccountingHelper.AllocateDocumentNumberAsync(
                _logisticsDb, tenant.OrganizationId, "PCK", "PCK", cancellationToken);

            var pick = new PickList
            {
                OrganizationId = tenant.OrganizationId,
                WarehouseId = dto.WarehouseId,
                BookingId = dto.BookingId,
                ConsignmentId = dto.ConsignmentId,
                PickListNumber = number,
                ClientOperationId = opId,
                Status = "Draft",
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier(),
                RowVersion = 1,
                Lines = dto.Lines.Select(l => new PickListLine
                {
                    OrganizationId = tenant.OrganizationId,
                    ItemId = l.ItemId,
                    BinId = l.BinId,
                    RequestedQuantity = decimal.Round(l.RequestedQuantity, 3),
                    PickedQuantity = 0m,
                    ShortQuantity = 0m
                }).ToList()
            };

            _logisticsDb.PickLists.Add(pick);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return pick;
        }

        public Task<PickList> CompletePickListAsync(int pickListId, CompletePickListDto dto, CancellationToken cancellationToken = default) =>
            ExecuteInTransactionAsync(async orgId =>
            {
                var pick = await LockOrLoadAsync(
                    () => _logisticsDb.PickLists.FromSqlInterpolated($"SELECT * FROM logistics_pick_lists WHERE OrganizationId = {orgId} AND Id = {pickListId} FOR UPDATE").Include(p => p.Lines).FirstOrDefaultAsync(cancellationToken),
                    () => _logisticsDb.PickLists.Include(p => p.Lines).FirstOrDefaultAsync(p => p.OrganizationId == orgId && p.Id == pickListId, cancellationToken))
                    ?? throw new InvalidOperationException("PickList was not found.");

                if (!string.Equals(pick.Status, "Draft", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"PickList '{pick.PickListNumber}' cannot be completed from status '{pick.Status}'.");

                var pickedMap = dto.Lines.ToDictionary(l => l.PickListLineId, l => l.PickedQuantity);
                var actor = GetCurrentActorIdentifier();

                foreach (var line in pick.Lines.OrderBy(l => l.BinId).ThenBy(l => l.ItemId))
                {
                    if (!pickedMap.TryGetValue(line.Id, out var pickedQty))
                        throw new ArgumentException($"Missing PickedQuantity for PickListLine #{line.Id}.");
                    if (pickedQty < 0m || pickedQty > line.RequestedQuantity)
                        throw new ArgumentException($"PickedQuantity ({pickedQty}) must be between 0 and RequestedQuantity ({line.RequestedQuantity}).");

                    line.PickedQuantity = decimal.Round(pickedQty, 3);
                    line.ShortQuantity = decimal.Round(line.RequestedQuantity - line.PickedQuantity, 3);

                    if (line.PickedQuantity > 0m)
                    {
                        var bal = await LogisticsInventoryAccountingHelper.LockAndGetOrCreateBalanceAsync(
                            _logisticsDb, orgId, pick.WarehouseId, line.BinId, line.ItemId, cancellationToken);

                        // Reserve picked stock: Available -> Reserved (physical exit occurs at OutwardDispatch)
                        LogisticsInventoryAccountingHelper.ApplyMovement(
                            _logisticsDb, bal, "PickReserve", -line.PickedQuantity, line.PickedQuantity, 0m,
                            "PickList", pick.Id, pick.PickListNumber, actor, "Reserved on pick completion");
                    }
                }

                pick.Status = "Completed";
                pick.CompletedAtUtc = DateTime.UtcNow;
                pick.CompletedBy = actor;
                pick.RowVersion += 1;
                await _logisticsDb.SaveChangesAsync(cancellationToken);
                return pick;
            }, cancellationToken);

        public async Task<PackingRecord> CreatePackingAsync(CreatePackingDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var opId = NormalizeOpId(dto.ClientOperationId);
            if (opId != null)
            {
                var existing = await _logisticsDb.PackingRecords
                    .AsNoTracking()
                    .Include(p => p.Lines)
                    .FirstOrDefaultAsync(p => p.OrganizationId == tenant.OrganizationId && p.ClientOperationId == opId, cancellationToken);
                if (existing != null) return existing;
            }

            var existingByPick = await _logisticsDb.PackingRecords
                .AsNoTracking()
                .Include(p => p.Lines)
                .FirstOrDefaultAsync(p => p.OrganizationId == tenant.OrganizationId && p.PickListId == dto.PickListId, cancellationToken);
            if (existingByPick != null) return existingByPick;

            var pick = await _logisticsDb.PickLists
                .AsNoTracking()
                .Include(p => p.Lines)
                .FirstOrDefaultAsync(p => p.OrganizationId == tenant.OrganizationId && p.Id == dto.PickListId, cancellationToken)
                ?? throw new InvalidOperationException("PickList was not found.");

            if (!string.Equals(pick.Status, "Completed", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("PickList must be Completed before packing.");

            var pickedLines = pick.Lines.Where(l => l.PickedQuantity > 0m).ToList();
            if (pickedLines.Count == 0)
                throw new InvalidOperationException("PickList has zero picked quantity to pack.");

            var number = await LogisticsInventoryAccountingHelper.AllocateDocumentNumberAsync(
                _logisticsDb, tenant.OrganizationId, "PAK", "PAK", cancellationToken);

            var packing = new PackingRecord
            {
                OrganizationId = tenant.OrganizationId,
                WarehouseId = pick.WarehouseId,
                PickListId = pick.Id,
                PackingNumber = number,
                ClientOperationId = opId,
                PackageCount = Math.Max(1, dto.PackageCount),
                PackageReference = string.IsNullOrWhiteSpace(dto.PackageReference) ? null : dto.PackageReference.Trim(),
                Status = "Packed",
                PackedAtUtc = DateTime.UtcNow,
                PackedBy = GetCurrentActorIdentifier(),
                RowVersion = 1,
                Lines = pickedLines.Select(l => new PackingRecordLine
                {
                    OrganizationId = tenant.OrganizationId,
                    ItemId = l.ItemId,
                    BinId = l.BinId,
                    PackedQuantity = l.PickedQuantity
                }).ToList()
            };

            _logisticsDb.PackingRecords.Add(packing);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return packing;
        }

        public async Task<OutwardDispatch> PostOutwardAsync(CreateOutwardDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var opId = NormalizeOpId(dto.ClientOperationId);

            if (opId != null)
            {
                var existingByOp = await _logisticsDb.OutwardDispatches
                    .AsNoTracking()
                    .Include(o => o.Lines)
                    .FirstOrDefaultAsync(o => o.OrganizationId == tenant.OrganizationId && o.ClientOperationId == opId, cancellationToken);
                if (existingByOp != null) return existingByOp;
            }

            return await ExecuteInTransactionAsync(async orgId =>
            {
                var packing = await LockOrLoadAsync(
                    () => _logisticsDb.PackingRecords.FromSqlInterpolated($"SELECT * FROM logistics_packing_records WHERE OrganizationId = {orgId} AND Id = {dto.PackingRecordId} FOR UPDATE").Include(p => p.Lines).FirstOrDefaultAsync(cancellationToken),
                    () => _logisticsDb.PackingRecords.Include(p => p.Lines).FirstOrDefaultAsync(p => p.OrganizationId == orgId && p.Id == dto.PackingRecordId, cancellationToken))
                    ?? throw new InvalidOperationException("PackingRecord was not found.");

                var existingOutward = await _logisticsDb.OutwardDispatches
                    .AsNoTracking()
                    .Include(o => o.Lines)
                    .FirstOrDefaultAsync(o => o.OrganizationId == orgId && o.PackingRecordId == packing.Id, cancellationToken);
                if (existingOutward != null)
                {
                    if (opId != null && string.Equals(existingOutward.ClientOperationId, opId, StringComparison.OrdinalIgnoreCase))
                        return existingOutward;
                    throw new InvalidOperationException("PackingRecord has already been dispatched.");
                }

                if (!string.Equals(packing.Status, "Packed", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"PackingRecord '{packing.PackingNumber}' cannot be dispatched from status '{packing.Status}'.");

                var outNumber = await LogisticsInventoryAccountingHelper.AllocateDocumentNumberAsync(_logisticsDb, orgId, "OUT", "OUT", cancellationToken);
                var gatePassNumber = await LogisticsInventoryAccountingHelper.AllocateDocumentNumberAsync(_logisticsDb, orgId, "GPASS", "GP", cancellationToken);
                var actor = GetCurrentActorIdentifier();

                var outward = new OutwardDispatch
                {
                    OrganizationId = orgId,
                    WarehouseId = packing.WarehouseId,
                    PackingRecordId = packing.Id,
                    BookingId = dto.BookingId,
                    ConsignmentId = dto.ConsignmentId,
                    TripId = dto.TripId,
                    OutwardNumber = outNumber,
                    GatePassNumber = gatePassNumber,
                    ClientOperationId = opId,
                    Status = "Posted",
                    Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim(),
                    DispatchedAtUtc = DateTime.UtcNow,
                    DispatchedBy = actor,
                    RowVersion = 1,
                    Lines = packing.Lines.Select(l => new OutwardDispatchLine
                    {
                        OrganizationId = orgId,
                        ItemId = l.ItemId,
                        BinId = l.BinId,
                        DispatchedQuantity = l.PackedQuantity
                    }).ToList()
                };

                _logisticsDb.OutwardDispatches.Add(outward);
                await _logisticsDb.SaveChangesAsync(cancellationToken);

                foreach (var line in packing.Lines.OrderBy(l => l.BinId).ThenBy(l => l.ItemId))
                {
                    var bal = await LogisticsInventoryAccountingHelper.LockAndGetOrCreateBalanceAsync(
                        _logisticsDb, orgId, packing.WarehouseId, line.BinId, line.ItemId, cancellationToken);

                    // Clear ReservedQuantity on physical dispatch
                    LogisticsInventoryAccountingHelper.ApplyMovement(
                        _logisticsDb, bal, "OutwardDispatch", 0m, -line.PackedQuantity, 0m,
                        "OutwardDispatch", outward.Id, outward.OutwardNumber, actor, $"GatePass {outward.GatePassNumber}");
                }

                packing.Status = "Dispatched";
                packing.RowVersion += 1;
                await _logisticsDb.SaveChangesAsync(cancellationToken);
                return outward;
            }, cancellationToken);
        }

        public Task<OutwardDispatch> ReverseOutwardAsync(int outwardId, ReverseDocumentDto dto, CancellationToken cancellationToken = default) =>
            ExecuteInTransactionAsync(async orgId =>
            {
                var outward = await LockOrLoadAsync(
                    () => _logisticsDb.OutwardDispatches.FromSqlInterpolated($"SELECT * FROM logistics_outwards WHERE OrganizationId = {orgId} AND Id = {outwardId} FOR UPDATE").Include(o => o.Lines).FirstOrDefaultAsync(cancellationToken),
                    () => _logisticsDb.OutwardDispatches.Include(o => o.Lines).FirstOrDefaultAsync(o => o.OrganizationId == orgId && o.Id == outwardId, cancellationToken))
                    ?? throw new InvalidOperationException("OutwardDispatch was not found.");

                if (!string.Equals(outward.Status, "Posted", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Only Posted outward dispatches can be reversed (current: '{outward.Status}').");

                var actor = GetCurrentActorIdentifier();
                foreach (var line in outward.Lines.OrderBy(l => l.BinId).ThenBy(l => l.ItemId))
                {
                    var bal = await LogisticsInventoryAccountingHelper.LockAndGetOrCreateBalanceAsync(
                        _logisticsDb, orgId, outward.WarehouseId, line.BinId, line.ItemId, cancellationToken);

                    LogisticsInventoryAccountingHelper.ApplyMovement(
                        _logisticsDb, bal, "OutwardReversal", line.DispatchedQuantity, 0m, 0m,
                        "OutwardDispatch", outward.Id, outward.OutwardNumber, actor, $"Reversal: {dto.Reason.Trim()}");
                }

                outward.Status = "Reversed";
                outward.ReversedAtUtc = DateTime.UtcNow;
                outward.ReversedBy = actor;
                outward.ReversalReason = dto.Reason.Trim();
                outward.RowVersion += 1;
                await _logisticsDb.SaveChangesAsync(cancellationToken);
                return outward;
            }, cancellationToken);

        // ================= STOCK AUDIT =================

        public async Task<StockAuditSession> CreateStockAuditDraftAsync(CreateStockAuditDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var opId = NormalizeOpId(dto.ClientOperationId);
            if (opId != null)
            {
                var existing = await _logisticsDb.StockAuditSessions
                    .AsNoTracking()
                    .Include(a => a.Lines)
                    .FirstOrDefaultAsync(a => a.OrganizationId == tenant.OrganizationId && a.ClientOperationId == opId, cancellationToken);
                if (existing != null) return existing;
            }

            if (dto.Lines.Any(l => l.CountedQuantity < 0m))
                throw new ArgumentException("CountedQuantity cannot be negative.");

            await ValidateWarehouseBinsAndItemsAsync(
                tenant.OrganizationId, dto.WarehouseId, dto.Lines.Select(l => (l.ItemId, l.BinId)), cancellationToken);

            var balances = await _logisticsDb.StockBalances
                .AsNoTracking()
                .Where(b => b.OrganizationId == tenant.OrganizationId && b.WarehouseId == dto.WarehouseId)
                .ToListAsync(cancellationToken);

            var number = await LogisticsInventoryAccountingHelper.AllocateDocumentNumberAsync(
                _logisticsDb, tenant.OrganizationId, "AUD", "AUD", cancellationToken);

            var audit = new StockAuditSession
            {
                OrganizationId = tenant.OrganizationId,
                WarehouseId = dto.WarehouseId,
                AuditNumber = number,
                ClientOperationId = opId,
                Status = "Draft",
                Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim(),
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier(),
                RowVersion = 1,
                Lines = dto.Lines.Select(l =>
                {
                    var sysQty = balances.FirstOrDefault(b => b.BinId == l.BinId && b.ItemId == l.ItemId)?.AvailableQuantity ?? 0m;
                    var counted = decimal.Round(l.CountedQuantity, 3);
                    return new StockAuditLine
                    {
                        OrganizationId = tenant.OrganizationId,
                        ItemId = l.ItemId,
                        BinId = l.BinId,
                        SystemQuantity = sysQty,
                        CountedQuantity = counted,
                        VarianceQuantity = decimal.Round(counted - sysQty, 3)
                    };
                }).ToList()
            };

            _logisticsDb.StockAuditSessions.Add(audit);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return audit;
        }

        public Task<StockAuditSession> PostStockAuditAsync(int auditId, CancellationToken cancellationToken = default) =>
            ExecuteInTransactionAsync(async orgId =>
            {
                var audit = await LockOrLoadAsync(
                    () => _logisticsDb.StockAuditSessions.FromSqlInterpolated($"SELECT * FROM logistics_stock_audits WHERE OrganizationId = {orgId} AND Id = {auditId} FOR UPDATE").Include(a => a.Lines).FirstOrDefaultAsync(cancellationToken),
                    () => _logisticsDb.StockAuditSessions.Include(a => a.Lines).FirstOrDefaultAsync(a => a.OrganizationId == orgId && a.Id == auditId, cancellationToken))
                    ?? throw new InvalidOperationException("StockAuditSession was not found.");

                if (!string.Equals(audit.Status, "Draft", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"StockAuditSession '{audit.AuditNumber}' cannot be posted from status '{audit.Status}'.");

                var actor = GetCurrentActorIdentifier();
                foreach (var line in audit.Lines.OrderBy(l => l.BinId).ThenBy(l => l.ItemId))
                {
                    var bal = await LogisticsInventoryAccountingHelper.LockAndGetOrCreateBalanceAsync(
                        _logisticsDb, orgId, audit.WarehouseId, line.BinId, line.ItemId, cancellationToken);

                    var variance = decimal.Round(line.CountedQuantity - bal.AvailableQuantity, 3);
                    line.SystemQuantity = bal.AvailableQuantity;
                    line.VarianceQuantity = variance;

                    if (variance != 0m)
                    {
                        LogisticsInventoryAccountingHelper.ApplyMovement(
                            _logisticsDb, bal, "StockAuditVariance", variance, 0m, 0m,
                            "StockAudit", audit.Id, audit.AuditNumber, actor, "Approved stock audit variance");
                    }
                }

                audit.Status = "Posted";
                audit.PostedAtUtc = DateTime.UtcNow;
                audit.PostedBy = actor;
                audit.RowVersion += 1;
                await _logisticsDb.SaveChangesAsync(cancellationToken);
                return audit;
            }, cancellationToken);

        // ================= SHARED HELPERS =================

        private async Task<T> ExecuteInTransactionAsync<T>(Func<int, Task<T>> action, CancellationToken cancellationToken)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            if (_logisticsDb.Database.IsRelational())
            {
                var strategy = _logisticsDb.Database.CreateExecutionStrategy();
                return await strategy.ExecuteAsync(async () =>
                {
                    await using var tx = await _logisticsDb.Database.BeginTransactionAsync(cancellationToken);
                    try
                    {
                        var result = await action(tenant.OrganizationId);
                        await tx.CommitAsync(cancellationToken);
                        return result;
                    }
                    catch
                    {
                        try { await tx.RollbackAsync(CancellationToken.None); } catch { }
                        throw;
                    }
                });
            }

            return await action(tenant.OrganizationId);
        }

        private async Task<T?> LockOrLoadAsync<T>(Func<Task<T?>> relationalLockQuery, Func<Task<T?>> inMemoryQuery) where T : class
        {
            if (_logisticsDb.Database.IsRelational())
            {
                // Detach any stale Unchanged entities (and their Unchanged child navigations) BEFORE FOR UPDATE
                foreach (var entry in _logisticsDb.ChangeTracker.Entries<T>().Where(e => e.State == EntityState.Unchanged).ToList())
                {
                    foreach (var collection in entry.Collections)
                    {
                        if (collection.CurrentValue is System.Collections.IEnumerable children)
                        {
                            foreach (var child in children.Cast<object>().ToList())
                            {
                                var childEntry = _logisticsDb.Entry(child);
                                if (childEntry.State == EntityState.Unchanged)
                                {
                                    childEntry.State = EntityState.Detached;
                                }
                            }
                        }
                    }
                    entry.State = EntityState.Detached;
                }
                return await relationalLockQuery();
            }

            return await inMemoryQuery();
        }

        private async Task ValidateWarehouseBinsAndItemsAsync(
            int organizationId,
            int warehouseId,
            IEnumerable<(int ItemId, int BinId)> pairs,
            CancellationToken cancellationToken)
        {
            var whOk = await _logisticsDb.Warehouses
                .AsNoTracking()
                .AnyAsync(w => w.OrganizationId == organizationId && w.Id == warehouseId && !w.IsDeleted && w.IsActive, cancellationToken);
            if (!whOk)
                throw new InvalidOperationException("Referenced WarehouseId does not exist or is inactive in this organization.");

            var list = pairs.ToList();
            var itemIds = list.Select(x => x.ItemId).Distinct().ToList();
            var binIds = list.Select(x => x.BinId).Distinct().ToList();

            var validItems = await _logisticsDb.Items
                .AsNoTracking()
                .CountAsync(i => i.OrganizationId == organizationId && !i.IsDeleted && i.IsActive && itemIds.Contains(i.Id), cancellationToken);
            if (validItems != itemIds.Count)
                throw new InvalidOperationException("One or more ItemIds do not exist or are inactive in this organization.");

            var validBins = await _logisticsDb.WarehouseBins
                .AsNoTracking()
                .CountAsync(b => b.OrganizationId == organizationId && b.WarehouseId == warehouseId && !b.IsDeleted && b.IsActive && binIds.Contains(b.Id), cancellationToken);
            if (validBins != binIds.Count)
                throw new InvalidOperationException("One or more BinIds do not belong to the specified warehouse in this organization.");
        }

        private static string? NormalizeOpId(string? opId) =>
            string.IsNullOrWhiteSpace(opId) ? null : opId.Trim();
    }
}
