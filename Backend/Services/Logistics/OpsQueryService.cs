using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class OpsQueryService : LogisticsServiceBase, IOpsQueryService
    {
        private readonly LogisticsOpsDbContext _logisticsDb;

        public OpsQueryService(
            LogisticsOpsDbContext logisticsDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
        }

        public async Task<LogisticsPagedResult<OpsShipmentSummaryDto>> GetShipmentSummariesAsync(
            int page = 1,
            int pageSize = 20,
            string? status = null,
            string? search = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query =
                from c in _logisticsDb.Consignments.AsNoTracking()
                join b in _logisticsDb.Bookings.AsNoTracking() on new { c.OrganizationId, c.BookingId } equals new { b.OrganizationId, BookingId = b.Id }
                where c.OrganizationId == tenant.OrganizationId && !c.IsDeleted && b.OrganizationId == tenant.OrganizationId && !b.IsDeleted
                select new OpsShipmentSummaryDto
                {
                    ConsignmentId = c.Id,
                    LrNumber = c.LrNumber,
                    BookingNumber = b.BookingNumber,
                    ConsignmentStatus = c.Status,
                    ConsignorName = c.ConsignorNameSnapshot,
                    OriginCity = c.OriginCitySnapshot,
                    DestinationCity = c.DestinationCitySnapshot,
                    TotalWeightKg = c.TotalWeightKg,
                    TotalPackages = c.TotalPackages,
                    FreightAmount = c.FreightAmount,
                    CurrencyCode = c.CurrencyCode,
                    CreatedAtUtc = c.CreatedAtUtc
                };

            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim().ToLower();
                query = query.Where(x => x.ConsignmentStatus.ToLower() == s);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(x =>
                    x.LrNumber.ToLower().Contains(term) ||
                    x.BookingNumber.ToLower().Contains(term) ||
                    x.ConsignorName.ToLower().Contains(term));
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(x => x.CreatedAtUtc)
                .ThenByDescending(x => x.ConsignmentId)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<OpsShipmentSummaryDto>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        public async Task<List<OpsWarehouseSummaryDto>> GetWarehouseSummariesAsync(CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            var warehouses = await _logisticsDb.Warehouses
                .AsNoTracking()
                .Where(w => w.OrganizationId == tenant.OrganizationId && !w.IsDeleted)
                .OrderBy(w => w.WarehouseCode)
                .ToListAsync(cancellationToken);

            var balances = await _logisticsDb.StockBalances
                .AsNoTracking()
                .Where(b => b.OrganizationId == tenant.OrganizationId)
                .ToListAsync(cancellationToken);

            return warehouses.Select(w =>
            {
                var whBal = balances.Where(b => b.WarehouseId == w.Id).ToList();
                return new OpsWarehouseSummaryDto
                {
                    WarehouseId = w.Id,
                    WarehouseCode = w.WarehouseCode,
                    WarehouseName = w.WarehouseName,
                    City = w.City,
                    IsActive = w.IsActive,
                    DistinctItemCount = whBal.Where(b => b.AvailableQuantity > 0m || b.ReservedQuantity > 0m || b.InTransitQuantity > 0m)
                        .Select(b => b.ItemId)
                        .Distinct()
                        .Count(),
                    TotalAvailableQuantity = whBal.Sum(b => b.AvailableQuantity),
                    TotalReservedQuantity = whBal.Sum(b => b.ReservedQuantity),
                    TotalInTransitQuantity = whBal.Sum(b => b.InTransitQuantity)
                };
            }).ToList();
        }

        public async Task<LogisticsPagedResult<OpsStockBalanceDto>> GetStockBalancesAsync(
            int page = 1,
            int pageSize = 20,
            int? warehouseId = null,
            int? itemId = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query =
                from b in _logisticsDb.StockBalances.AsNoTracking()
                join w in _logisticsDb.Warehouses.AsNoTracking() on new { b.OrganizationId, b.WarehouseId } equals new { w.OrganizationId, WarehouseId = w.Id }
                join bin in _logisticsDb.WarehouseBins.AsNoTracking() on new { b.OrganizationId, b.BinId } equals new { bin.OrganizationId, BinId = bin.Id }
                join item in _logisticsDb.Items.AsNoTracking() on new { b.OrganizationId, b.ItemId } equals new { item.OrganizationId, ItemId = item.Id }
                where b.OrganizationId == tenant.OrganizationId
                select new OpsStockBalanceDto
                {
                    WarehouseId = b.WarehouseId,
                    WarehouseCode = w.WarehouseCode,
                    BinId = b.BinId,
                    BinCode = bin.BinCode,
                    ItemId = b.ItemId,
                    ItemCode = item.ItemCode,
                    ItemName = item.ItemName,
                    UnitOfMeasure = item.UnitOfMeasure,
                    AvailableQuantity = b.AvailableQuantity,
                    ReservedQuantity = b.ReservedQuantity,
                    InTransitQuantity = b.InTransitQuantity,
                    UpdatedAtUtc = b.UpdatedAtUtc
                };

            if (warehouseId.HasValue)
                query = query.Where(x => x.WarehouseId == warehouseId.Value);
            if (itemId.HasValue)
                query = query.Where(x => x.ItemId == itemId.Value);

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderBy(x => x.WarehouseCode)
                .ThenBy(x => x.BinCode)
                .ThenBy(x => x.ItemCode)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<OpsStockBalanceDto>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        public async Task<LogisticsPagedResult<OpsStockLedgerDto>> GetStockLedgerAsync(
            int page = 1,
            int pageSize = 20,
            int? warehouseId = null,
            int? itemId = null,
            string? movementType = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query = _logisticsDb.StockLedgerEntries
                .AsNoTracking()
                .Where(l => l.OrganizationId == tenant.OrganizationId);

            if (warehouseId.HasValue)
                query = query.Where(l => l.WarehouseId == warehouseId.Value);
            if (itemId.HasValue)
                query = query.Where(l => l.ItemId == itemId.Value);
            if (!string.IsNullOrWhiteSpace(movementType))
            {
                var m = movementType.Trim().ToLower();
                query = query.Where(l => l.MovementType.ToLower() == m);
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(l => l.CreatedAtUtc)
                .ThenByDescending(l => l.Id)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .Select(l => new OpsStockLedgerDto
                {
                    Id = l.Id,
                    WarehouseId = l.WarehouseId,
                    BinId = l.BinId,
                    ItemId = l.ItemId,
                    MovementType = l.MovementType,
                    QuantityDelta = l.QuantityDelta,
                    ReservedDelta = l.ReservedDelta,
                    InTransitDelta = l.InTransitDelta,
                    BalanceAfterAvailable = l.BalanceAfterAvailable,
                    SourceDocumentType = l.SourceDocumentType,
                    SourceDocumentId = l.SourceDocumentId,
                    SourceDocumentNumber = l.SourceDocumentNumber,
                    RelatedLedgerEntryId = l.RelatedLedgerEntryId,
                    CreatedAtUtc = l.CreatedAtUtc
                })
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<OpsStockLedgerDto>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }
    }
}
