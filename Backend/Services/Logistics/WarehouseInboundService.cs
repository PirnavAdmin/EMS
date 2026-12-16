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
    public sealed class WarehouseInboundService : LogisticsServiceBase, IWarehouseInboundService
    {
        private readonly LogisticsOpsDbContext _logisticsDb;

        public WarehouseInboundService(
            LogisticsOpsDbContext logisticsDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
        }

        public async Task<LogisticsWarehouse> CreateWarehouseAsync(CreateWarehouseDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var code = dto.WarehouseCode.Trim().ToUpperInvariant();

            var duplicate = await _logisticsDb.Warehouses
                .AsNoTracking()
                .AnyAsync(w => w.OrganizationId == tenant.OrganizationId && w.WarehouseCode == code, cancellationToken);
            if (duplicate)
                throw new InvalidOperationException($"WarehouseCode '{code}' already exists in this organization.");

            if (dto.LocationId.HasValue)
            {
                var locOk = await _logisticsDb.Locations
                    .AsNoTracking()
                    .AnyAsync(l => l.OrganizationId == tenant.OrganizationId && l.Id == dto.LocationId.Value && !l.IsDeleted, cancellationToken);
                if (!locOk)
                    throw new InvalidOperationException("Referenced LocationId was not found in this organization.");
            }

            var wh = new LogisticsWarehouse
            {
                OrganizationId = tenant.OrganizationId,
                LocationId = dto.LocationId,
                WarehouseCode = code,
                WarehouseName = dto.WarehouseName.Trim(),
                Address = string.IsNullOrWhiteSpace(dto.Address) ? null : dto.Address.Trim(),
                City = string.IsNullOrWhiteSpace(dto.City) ? null : dto.City.Trim(),
                IsActive = true,
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier(),
                RowVersion = 1
            };

            _logisticsDb.Warehouses.Add(wh);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return wh;
        }

        public async Task<List<LogisticsWarehouse>> GetWarehousesAsync(CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await _logisticsDb.Warehouses
                .AsNoTracking()
                .Include(w => w.Zones).ThenInclude(z => z.Racks).ThenInclude(r => r.Bins)
                .Where(w => w.OrganizationId == tenant.OrganizationId && !w.IsDeleted)
                .OrderBy(w => w.WarehouseCode)
                .ToListAsync(cancellationToken);
        }

        public async Task<LogisticsWarehouse> SetWarehouseActiveAsync(int warehouseId, bool isActive, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var wh = await _logisticsDb.Warehouses
                .FirstOrDefaultAsync(w => w.OrganizationId == tenant.OrganizationId && w.Id == warehouseId && !w.IsDeleted, cancellationToken)
                ?? throw new InvalidOperationException("Warehouse was not found in this organization.");

            if (!isActive)
            {
                var hasNonZeroStock = await _logisticsDb.StockBalances
                    .AsNoTracking()
                    .AnyAsync(b =>
                        b.OrganizationId == tenant.OrganizationId &&
                        b.WarehouseId == warehouseId &&
                        (b.AvailableQuantity > 0m || b.ReservedQuantity > 0m || b.InTransitQuantity > 0m),
                        cancellationToken);

                if (hasNonZeroStock)
                    throw new InvalidOperationException("Cannot deactivate warehouse while active, reserved, or in-transit inventory exists.");
            }

            wh.IsActive = isActive;
            wh.UpdatedAtUtc = DateTime.UtcNow;
            wh.RowVersion += 1;
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return wh;
        }

        public async Task<WarehouseZone> CreateZoneAsync(int warehouseId, CreateWarehouseZoneDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var whExists = await _logisticsDb.Warehouses
                .AsNoTracking()
                .AnyAsync(w => w.OrganizationId == tenant.OrganizationId && w.Id == warehouseId && !w.IsDeleted, cancellationToken);
            if (!whExists)
                throw new InvalidOperationException("Warehouse was not found in this organization.");

            var code = dto.ZoneCode.Trim().ToUpperInvariant();
            var dup = await _logisticsDb.WarehouseZones
                .AsNoTracking()
                .AnyAsync(z => z.OrganizationId == tenant.OrganizationId && z.WarehouseId == warehouseId && z.ZoneCode == code, cancellationToken);
            if (dup)
                throw new InvalidOperationException($"ZoneCode '{code}' already exists in this warehouse.");

            var zone = new WarehouseZone
            {
                OrganizationId = tenant.OrganizationId,
                WarehouseId = warehouseId,
                ZoneCode = code,
                ZoneName = dto.ZoneName.Trim(),
                IsActive = true,
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow
            };
            _logisticsDb.WarehouseZones.Add(zone);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return zone;
        }

        public async Task<WarehouseRack> CreateRackAsync(int zoneId, CreateWarehouseRackDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var zoneExists = await _logisticsDb.WarehouseZones
                .AsNoTracking()
                .AnyAsync(z => z.OrganizationId == tenant.OrganizationId && z.Id == zoneId && !z.IsDeleted, cancellationToken);
            if (!zoneExists)
                throw new InvalidOperationException("Warehouse zone was not found in this organization.");

            var code = dto.RackCode.Trim().ToUpperInvariant();
            var dup = await _logisticsDb.WarehouseRacks
                .AsNoTracking()
                .AnyAsync(r => r.OrganizationId == tenant.OrganizationId && r.ZoneId == zoneId && r.RackCode == code, cancellationToken);
            if (dup)
                throw new InvalidOperationException($"RackCode '{code}' already exists in this zone.");

            var rack = new WarehouseRack
            {
                OrganizationId = tenant.OrganizationId,
                ZoneId = zoneId,
                RackCode = code,
                IsActive = true,
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow
            };
            _logisticsDb.WarehouseRacks.Add(rack);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return rack;
        }

        public async Task<WarehouseBin> CreateBinAsync(int rackId, CreateWarehouseBinDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var rack = await _logisticsDb.WarehouseRacks
                .AsNoTracking()
                .Include(r => r.Zone)
                .FirstOrDefaultAsync(r => r.OrganizationId == tenant.OrganizationId && r.Id == rackId && !r.IsDeleted, cancellationToken)
                ?? throw new InvalidOperationException("Warehouse rack was not found in this organization.");

            var warehouseId = rack.Zone!.WarehouseId;
            var code = dto.BinCode.Trim().ToUpperInvariant();
            var dup = await _logisticsDb.WarehouseBins
                .AsNoTracking()
                .AnyAsync(b => b.OrganizationId == tenant.OrganizationId && b.WarehouseId == warehouseId && b.BinCode == code, cancellationToken);
            if (dup)
                throw new InvalidOperationException($"BinCode '{code}' already exists in this warehouse.");

            var bin = new WarehouseBin
            {
                OrganizationId = tenant.OrganizationId,
                WarehouseId = warehouseId,
                RackId = rackId,
                BinCode = code,
                IsActive = true,
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow
            };
            _logisticsDb.WarehouseBins.Add(bin);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return bin;
        }

        public async Task<LogisticsItemMaster> CreateItemAsync(CreateLogisticsItemDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var code = dto.ItemCode.Trim().ToUpperInvariant();

            var dup = await _logisticsDb.Items
                .AsNoTracking()
                .AnyAsync(i => i.OrganizationId == tenant.OrganizationId && i.ItemCode == code, cancellationToken);
            if (dup)
                throw new InvalidOperationException($"ItemCode '{code}' already exists in this organization.");

            var item = new LogisticsItemMaster
            {
                OrganizationId = tenant.OrganizationId,
                ItemCode = code,
                ItemName = dto.ItemName.Trim(),
                UnitOfMeasure = dto.UnitOfMeasure.Trim().ToUpperInvariant(),
                IsActive = true,
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow
            };
            _logisticsDb.Items.Add(item);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return item;
        }

        public async Task<List<LogisticsItemMaster>> GetItemsAsync(CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await _logisticsDb.Items
                .AsNoTracking()
                .Where(i => i.OrganizationId == tenant.OrganizationId && !i.IsDeleted)
                .OrderBy(i => i.ItemCode)
                .ToListAsync(cancellationToken);
        }

        public async Task<GoodsReceiptNote> CreateGrnDraftAsync(CreateGrnDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var opId = string.IsNullOrWhiteSpace(dto.ClientOperationId) ? null : dto.ClientOperationId.Trim();

            if (opId != null)
            {
                var existing = await _logisticsDb.GoodsReceiptNotes
                    .AsNoTracking()
                    .Include(g => g.Lines.OrderBy(l => l.LineNumber))
                    .FirstOrDefaultAsync(g => g.OrganizationId == tenant.OrganizationId && g.ClientOperationId == opId, cancellationToken);
                if (existing != null)
                    return existing;
            }

            await ValidateGrnHeaderAndLinesAsync(tenant.OrganizationId, dto.WarehouseId, dto.BookingId, dto.ConsignmentId, dto.Lines, cancellationToken);

            var grnNumber = await LogisticsInventoryAccountingHelper.AllocateDocumentNumberAsync(
                _logisticsDb, tenant.OrganizationId, "GRN", "GRN", cancellationToken);

            var grn = new GoodsReceiptNote
            {
                OrganizationId = tenant.OrganizationId,
                WarehouseId = dto.WarehouseId,
                BookingId = dto.BookingId,
                ConsignmentId = dto.ConsignmentId,
                GrnNumber = grnNumber,
                ReferenceNumber = string.IsNullOrWhiteSpace(dto.ReferenceNumber) ? null : dto.ReferenceNumber.Trim(),
                ClientOperationId = opId,
                Status = "Draft",
                Remarks = string.IsNullOrWhiteSpace(dto.Remarks) ? null : dto.Remarks.Trim(),
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier(),
                RowVersion = 1,
                Lines = dto.Lines.Select((l, idx) => new GoodsReceiptNoteLine
                {
                    OrganizationId = tenant.OrganizationId,
                    LineNumber = idx + 1,
                    ItemId = l.ItemId,
                    BinId = l.BinId,
                    ReceivedQuantity = decimal.Round(l.ReceivedQuantity, 3),
                    AcceptedQuantity = decimal.Round(l.AcceptedQuantity, 3),
                    DamagedQuantity = decimal.Round(l.DamagedQuantity, 3),
                    RejectedQuantity = decimal.Round(l.RejectedQuantity, 3),
                    Remarks = string.IsNullOrWhiteSpace(l.Remarks) ? null : l.Remarks.Trim()
                }).ToList()
            };

            _logisticsDb.GoodsReceiptNotes.Add(grn);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return grn;
        }

        public async Task<GoodsReceiptNote> UpdateGrnDraftAsync(int grnId, UpdateGrnDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var grn = await _logisticsDb.GoodsReceiptNotes
                .Include(g => g.Lines)
                .FirstOrDefaultAsync(g => g.OrganizationId == tenant.OrganizationId && g.Id == grnId && !g.IsDeleted, cancellationToken)
                ?? throw new InvalidOperationException("GRN was not found in this organization.");

            if (!string.Equals(grn.Status, "Draft", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Only Draft GRNs can be edited (current status: '{grn.Status}').");

            await ValidateGrnHeaderAndLinesAsync(tenant.OrganizationId, grn.WarehouseId, grn.BookingId, grn.ConsignmentId, dto.Lines, cancellationToken);

            _logisticsDb.GoodsReceiptNoteLines.RemoveRange(grn.Lines);
            grn.ReferenceNumber = string.IsNullOrWhiteSpace(dto.ReferenceNumber) ? null : dto.ReferenceNumber.Trim();
            grn.Remarks = string.IsNullOrWhiteSpace(dto.Remarks) ? null : dto.Remarks.Trim();
            grn.RowVersion += 1;
            grn.Lines = dto.Lines.Select((l, idx) => new GoodsReceiptNoteLine
            {
                OrganizationId = tenant.OrganizationId,
                GrnId = grn.Id,
                LineNumber = idx + 1,
                ItemId = l.ItemId,
                BinId = l.BinId,
                ReceivedQuantity = decimal.Round(l.ReceivedQuantity, 3),
                AcceptedQuantity = decimal.Round(l.AcceptedQuantity, 3),
                DamagedQuantity = decimal.Round(l.DamagedQuantity, 3),
                RejectedQuantity = decimal.Round(l.RejectedQuantity, 3),
                Remarks = string.IsNullOrWhiteSpace(l.Remarks) ? null : l.Remarks.Trim()
            }).ToList();

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return grn;
        }

        public async Task<GoodsReceiptNote> PostGrnAsync(int grnId, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var isRelational = _logisticsDb.Database.IsRelational();

            if (isRelational)
            {
                var strategy = _logisticsDb.Database.CreateExecutionStrategy();
                return await strategy.ExecuteAsync(async () =>
                {
                    await using var tx = await _logisticsDb.Database.BeginTransactionAsync(cancellationToken);
                    try
                    {
                        var grn = await PostGrnCoreAsync(tenant.OrganizationId, grnId, isRelational: true, cancellationToken);
                        await tx.CommitAsync(cancellationToken);
                        return grn;
                    }
                    catch
                    {
                        try { await tx.RollbackAsync(CancellationToken.None); } catch { }
                        throw;
                    }
                });
            }

            return await PostGrnCoreAsync(tenant.OrganizationId, grnId, isRelational: false, cancellationToken);
        }

        private async Task<GoodsReceiptNote> PostGrnCoreAsync(int organizationId, int grnId, bool isRelational, CancellationToken cancellationToken)
        {
            if (isRelational)
            {
                var tracked = _logisticsDb.ChangeTracker.Entries<GoodsReceiptNote>()
                    .FirstOrDefault(e => e.Entity.Id == grnId);
                if (tracked != null)
                {
                    foreach (var line in tracked.Entity.Lines.ToList())
                    {
                        _logisticsDb.Entry(line).State = EntityState.Detached;
                    }
                    tracked.State = EntityState.Detached;
                }
            }

            var grn = isRelational
                ? await _logisticsDb.GoodsReceiptNotes
                    .FromSqlInterpolated($"SELECT * FROM logistics_grns WHERE OrganizationId = {organizationId} AND Id = {grnId} AND IsDeleted = 0 FOR UPDATE")
                    .Include(g => g.Lines)
                    .FirstOrDefaultAsync(cancellationToken)
                : await _logisticsDb.GoodsReceiptNotes
                    .Include(g => g.Lines)
                    .FirstOrDefaultAsync(g => g.OrganizationId == organizationId && g.Id == grnId && !g.IsDeleted, cancellationToken);

            if (grn == null)
                throw new InvalidOperationException("GRN was not found in this organization.");

            if (!string.Equals(grn.Status, "Draft", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"GRN '{grn.GrnNumber}' cannot be posted from status '{grn.Status}'.");

            var actor = GetCurrentActorIdentifier();

            // Deterministic ordering by (BinId, ItemId) prevents deadlocks on concurrent stock receipts
            foreach (var line in grn.Lines.OrderBy(l => l.BinId).ThenBy(l => l.ItemId))
            {
                if (line.AcceptedQuantity <= 0m) continue;

                var balance = await LogisticsInventoryAccountingHelper.LockAndGetOrCreateBalanceAsync(
                    _logisticsDb, organizationId, grn.WarehouseId, line.BinId, line.ItemId, cancellationToken);

                LogisticsInventoryAccountingHelper.ApplyMovement(
                    _logisticsDb,
                    balance,
                    movementType: "GrnReceipt",
                    availableDelta: line.AcceptedQuantity,
                    reservedDelta: 0m,
                    inTransitDelta: 0m,
                    sourceDocumentType: "GRN",
                    sourceDocumentId: grn.Id,
                    sourceDocumentNumber: grn.GrnNumber,
                    actor: actor,
                    notes: $"GRN line #{line.LineNumber} accepted");
            }

            grn.Status = "Posted";
            grn.PostedAtUtc = DateTime.UtcNow;
            grn.PostedBy = actor;
            grn.RowVersion += 1;

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return grn;
        }

        public async Task<GoodsReceiptNote> ReverseGrnAsync(int grnId, ReverseDocumentDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var isRelational = _logisticsDb.Database.IsRelational();

            if (isRelational)
            {
                var strategy = _logisticsDb.Database.CreateExecutionStrategy();
                return await strategy.ExecuteAsync(async () =>
                {
                    await using var tx = await _logisticsDb.Database.BeginTransactionAsync(cancellationToken);
                    try
                    {
                        var grn = await ReverseGrnCoreAsync(tenant.OrganizationId, grnId, dto.Reason, isRelational: true, cancellationToken);
                        await tx.CommitAsync(cancellationToken);
                        return grn;
                    }
                    catch
                    {
                        try { await tx.RollbackAsync(CancellationToken.None); } catch { }
                        throw;
                    }
                });
            }

            return await ReverseGrnCoreAsync(tenant.OrganizationId, grnId, dto.Reason, isRelational: false, cancellationToken);
        }

        private async Task<GoodsReceiptNote> ReverseGrnCoreAsync(int organizationId, int grnId, string reason, bool isRelational, CancellationToken cancellationToken)
        {
            if (isRelational)
            {
                var tracked = _logisticsDb.ChangeTracker.Entries<GoodsReceiptNote>()
                    .FirstOrDefault(e => e.Entity.Id == grnId);
                if (tracked != null)
                {
                    foreach (var line in tracked.Entity.Lines.ToList())
                    {
                        _logisticsDb.Entry(line).State = EntityState.Detached;
                    }
                    tracked.State = EntityState.Detached;
                }
            }

            var grn = isRelational
                ? await _logisticsDb.GoodsReceiptNotes
                    .FromSqlInterpolated($"SELECT * FROM logistics_grns WHERE OrganizationId = {organizationId} AND Id = {grnId} AND IsDeleted = 0 FOR UPDATE")
                    .Include(g => g.Lines)
                    .FirstOrDefaultAsync(cancellationToken)
                : await _logisticsDb.GoodsReceiptNotes
                    .Include(g => g.Lines)
                    .FirstOrDefaultAsync(g => g.OrganizationId == organizationId && g.Id == grnId && !g.IsDeleted, cancellationToken);

            if (grn == null)
                throw new InvalidOperationException("GRN was not found in this organization.");

            if (!string.Equals(grn.Status, "Posted", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Only Posted GRNs can be reversed (current status: '{grn.Status}').");

            var actor = GetCurrentActorIdentifier();

            foreach (var line in grn.Lines.OrderBy(l => l.BinId).ThenBy(l => l.ItemId))
            {
                if (line.AcceptedQuantity <= 0m) continue;

                var balance = await LogisticsInventoryAccountingHelper.LockAndGetOrCreateBalanceAsync(
                    _logisticsDb, organizationId, grn.WarehouseId, line.BinId, line.ItemId, cancellationToken);

                LogisticsInventoryAccountingHelper.ApplyMovement(
                    _logisticsDb,
                    balance,
                    movementType: "GrnReversal",
                    availableDelta: -line.AcceptedQuantity,
                    reservedDelta: 0m,
                    inTransitDelta: 0m,
                    sourceDocumentType: "GRN",
                    sourceDocumentId: grn.Id,
                    sourceDocumentNumber: grn.GrnNumber,
                    actor: actor,
                    notes: $"GRN reversal: {reason.Trim()}");
            }

            grn.Status = "Reversed";
            grn.ReversedAtUtc = DateTime.UtcNow;
            grn.ReversedBy = actor;
            grn.ReversalReason = reason.Trim();
            grn.RowVersion += 1;

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return grn;
        }

        public async Task<GoodsReceiptNote?> GetGrnByIdAsync(int grnId, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await _logisticsDb.GoodsReceiptNotes
                .AsNoTracking()
                .Include(g => g.Lines.OrderBy(l => l.LineNumber))
                .FirstOrDefaultAsync(g => g.OrganizationId == tenant.OrganizationId && g.Id == grnId && !g.IsDeleted, cancellationToken);
        }

        public async Task<LogisticsPagedResult<GoodsReceiptNote>> GetGrnsAsync(
            int page = 1,
            int pageSize = 20,
            string? status = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query = _logisticsDb.GoodsReceiptNotes
                .AsNoTracking()
                .Include(g => g.Lines.OrderBy(l => l.LineNumber))
                .Where(g => g.OrganizationId == tenant.OrganizationId && !g.IsDeleted);

            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim().ToLower();
                query = query.Where(g => g.Status.ToLower() == s);
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(g => g.CreatedAtUtc)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<GoodsReceiptNote>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        private async Task ValidateGrnHeaderAndLinesAsync(
            int organizationId,
            int warehouseId,
            int? bookingId,
            int? consignmentId,
            List<GrnLineInputDto> lines,
            CancellationToken cancellationToken)
        {
            if (lines == null || lines.Count == 0)
                throw new ArgumentException("At least one GRN line is required.");

            var whActive = await _logisticsDb.Warehouses
                .AsNoTracking()
                .AnyAsync(w => w.OrganizationId == organizationId && w.Id == warehouseId && !w.IsDeleted && w.IsActive, cancellationToken);
            if (!whActive)
                throw new InvalidOperationException("Referenced WarehouseId does not exist or is inactive in this organization.");

            if (bookingId.HasValue)
            {
                var bookingOk = await _logisticsDb.Bookings
                    .AsNoTracking()
                    .AnyAsync(b => b.OrganizationId == organizationId && b.Id == bookingId.Value && !b.IsDeleted, cancellationToken);
                if (!bookingOk)
                    throw new InvalidOperationException("Referenced BookingId was not found in this organization.");
            }

            if (consignmentId.HasValue)
            {
                var consOk = await _logisticsDb.Consignments
                    .AsNoTracking()
                    .AnyAsync(c => c.OrganizationId == organizationId && c.Id == consignmentId.Value && !c.IsDeleted, cancellationToken);
                if (!consOk)
                    throw new InvalidOperationException("Referenced ConsignmentId was not found in this organization.");
            }

            var itemIds = lines.Select(l => l.ItemId).Distinct().ToList();
            var binIds = lines.Select(l => l.BinId).Distinct().ToList();

            var validItems = await _logisticsDb.Items
                .AsNoTracking()
                .CountAsync(i => i.OrganizationId == organizationId && !i.IsDeleted && i.IsActive && itemIds.Contains(i.Id), cancellationToken);
            if (validItems != itemIds.Count)
                throw new InvalidOperationException("One or more GRN ItemIds do not exist or are inactive in this organization.");

            var validBins = await _logisticsDb.WarehouseBins
                .AsNoTracking()
                .CountAsync(b => b.OrganizationId == organizationId && b.WarehouseId == warehouseId && !b.IsDeleted && b.IsActive && binIds.Contains(b.Id), cancellationToken);
            if (validBins != binIds.Count)
                throw new InvalidOperationException("One or more GRN BinIds do not belong to the selected warehouse in this organization.");

            foreach (var l in lines)
            {
                if (l.ReceivedQuantity <= 0m)
                    throw new ArgumentException("ReceivedQuantity must be positive.");
                if (l.AcceptedQuantity < 0m || l.DamagedQuantity < 0m || l.RejectedQuantity < 0m)
                    throw new ArgumentException("Accepted, Damaged, and Rejected quantities cannot be negative.");
                if (l.AcceptedQuantity + l.DamagedQuantity + l.RejectedQuantity != l.ReceivedQuantity)
                    throw new ArgumentException("Accepted + Damaged + Rejected must equal ReceivedQuantity.");
            }
        }
    }
}
