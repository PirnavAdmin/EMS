using System;
using System.Collections.Concurrent;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace EmployeeManagementSystem.Services.Logistics
{
    internal static class LogisticsInventoryAccountingHelper
    {
        private static readonly ConcurrentDictionary<(int OrganizationId, string DocType, int Year), SemaphoreSlim> InMemorySeqLocks = new();

        public static async Task<string> AllocateDocumentNumberAsync(
            LogisticsOpsDbContext db,
            int organizationId,
            string docType,
            string prefix,
            CancellationToken cancellationToken)
        {
            var year = DateTime.UtcNow.Year;
            if (db.Database.IsRelational())
            {
                var conn = db.Database.GetDbConnection();
                if (conn.State != ConnectionState.Open)
                {
                    await conn.OpenAsync(cancellationToken);
                }

                await using var cmd = conn.CreateCommand();
                cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
                cmd.CommandText = @"
INSERT INTO logistics_document_sequences (OrganizationId, DocumentType, SequenceYear, LastNumber, UpdatedAtUtc)
VALUES (@orgId, @docType, @seqYear, 0, UTC_TIMESTAMP(6))
ON DUPLICATE KEY UPDATE
    UpdatedAtUtc = UTC_TIMESTAMP(6);
UPDATE logistics_document_sequences
SET LastNumber = LAST_INSERT_ID(LastNumber + 1),
    UpdatedAtUtc = UTC_TIMESTAMP(6)
WHERE OrganizationId = @orgId AND DocumentType = @docType AND SequenceYear = @seqYear;
SELECT LAST_INSERT_ID();";

                var p1 = cmd.CreateParameter(); p1.ParameterName = "@orgId"; p1.Value = organizationId; cmd.Parameters.Add(p1);
                var p2 = cmd.CreateParameter(); p2.ParameterName = "@docType"; p2.Value = docType; cmd.Parameters.Add(p2);
                var p3 = cmd.CreateParameter(); p3.ParameterName = "@seqYear"; p3.Value = year; cmd.Parameters.Add(p3);

                var allocated = Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken));
                return $"{prefix}-{year}-{allocated:D6}";
            }

            var gate = InMemorySeqLocks.GetOrAdd((organizationId, docType, year), _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken);
            try
            {
                var seq = await db.DocumentSequences
                    .FirstOrDefaultAsync(s => s.OrganizationId == organizationId && s.DocumentType == docType && s.SequenceYear == year, cancellationToken);
                if (seq == null)
                {
                    seq = new LogisticsDocumentSequence
                    {
                        OrganizationId = organizationId,
                        DocumentType = docType,
                        SequenceYear = year,
                        LastNumber = 1,
                        UpdatedAtUtc = DateTime.UtcNow
                    };
                    db.DocumentSequences.Add(seq);
                }
                else
                {
                    seq.LastNumber += 1;
                    seq.UpdatedAtUtc = DateTime.UtcNow;
                }

                await db.SaveChangesAsync(cancellationToken);
                return $"{prefix}-{year}-{seq.LastNumber:D6}";
            }
            finally
            {
                gate.Release();
            }
        }

        public static async Task<StockBalance> LockAndGetOrCreateBalanceAsync(
            LogisticsOpsDbContext db,
            int organizationId,
            int warehouseId,
            int binId,
            int itemId,
            CancellationToken cancellationToken)
        {
            var isRelational = db.Database.IsRelational();
            if (isRelational)
            {
                // Detach any stale Unchanged entry BEFORE FOR UPDATE so EF materializes the locked row directly
                var preTracked = db.ChangeTracker.Entries<StockBalance>()
                    .FirstOrDefault(e =>
                        e.State == EntityState.Unchanged &&
                        e.Entity.OrganizationId == organizationId &&
                        e.Entity.WarehouseId == warehouseId &&
                        e.Entity.BinId == binId &&
                        e.Entity.ItemId == itemId);
                if (preTracked != null)
                {
                    preTracked.State = EntityState.Detached;
                }
            }

            var existing = isRelational
                ? await db.StockBalances
                    .FromSqlInterpolated($"SELECT * FROM logistics_stock_balances WHERE OrganizationId = {organizationId} AND WarehouseId = {warehouseId} AND BinId = {binId} AND ItemId = {itemId} FOR UPDATE")
                    .FirstOrDefaultAsync(cancellationToken)
                : await db.StockBalances
                    .FirstOrDefaultAsync(b =>
                        b.OrganizationId == organizationId &&
                        b.WarehouseId == warehouseId &&
                        b.BinId == binId &&
                        b.ItemId == itemId,
                        cancellationToken);

            if (existing != null)
            {
                return existing;
            }

            var created = new StockBalance
            {
                OrganizationId = organizationId,
                WarehouseId = warehouseId,
                BinId = binId,
                ItemId = itemId,
                AvailableQuantity = 0m,
                ReservedQuantity = 0m,
                InTransitQuantity = 0m,
                UpdatedAtUtc = DateTime.UtcNow,
                RowVersion = 1
            };

            db.StockBalances.Add(created);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return created;
            }
            catch (DbUpdateException) when (isRelational)
            {
                db.Entry(created).State = EntityState.Detached;
                return await db.StockBalances
                    .FromSqlInterpolated($"SELECT * FROM logistics_stock_balances WHERE OrganizationId = {organizationId} AND WarehouseId = {warehouseId} AND BinId = {binId} AND ItemId = {itemId} FOR UPDATE")
                    .FirstAsync(cancellationToken);
            }
        }

        public static StockLedgerEntry ApplyMovement(
            LogisticsOpsDbContext db,
            StockBalance balance,
            string movementType,
            decimal availableDelta,
            decimal reservedDelta,
            decimal inTransitDelta,
            string sourceDocumentType,
            int sourceDocumentId,
            string sourceDocumentNumber,
            string? actor,
            string? notes = null,
            int? relatedLedgerEntryId = null,
            string? clientOperationId = null)
        {
            var nextAvailable = balance.AvailableQuantity + availableDelta;
            var nextReserved = balance.ReservedQuantity + reservedDelta;
            var nextInTransit = balance.InTransitQuantity + inTransitDelta;

            if (nextAvailable < 0m)
                throw new InvalidOperationException($"Insufficient available stock for Item #{balance.ItemId} in Bin #{balance.BinId} (available: {balance.AvailableQuantity}, delta: {availableDelta}).");
            if (nextReserved < 0m)
                throw new InvalidOperationException($"Insufficient reserved stock for Item #{balance.ItemId} in Bin #{balance.BinId}.");
            if (nextInTransit < 0m)
                throw new InvalidOperationException($"Insufficient in-transit stock for Item #{balance.ItemId} in Bin #{balance.BinId}.");

            balance.AvailableQuantity = decimal.Round(nextAvailable, 3);
            balance.ReservedQuantity = decimal.Round(nextReserved, 3);
            balance.InTransitQuantity = decimal.Round(nextInTransit, 3);
            balance.UpdatedAtUtc = DateTime.UtcNow;
            balance.RowVersion += 1;

            var entry = new StockLedgerEntry
            {
                OrganizationId = balance.OrganizationId,
                WarehouseId = balance.WarehouseId,
                BinId = balance.BinId,
                ItemId = balance.ItemId,
                MovementType = movementType,
                QuantityDelta = decimal.Round(availableDelta, 3),
                ReservedDelta = decimal.Round(reservedDelta, 3),
                InTransitDelta = decimal.Round(inTransitDelta, 3),
                BalanceAfterAvailable = balance.AvailableQuantity,
                SourceDocumentType = sourceDocumentType,
                SourceDocumentId = sourceDocumentId,
                SourceDocumentNumber = sourceDocumentNumber,
                RelatedLedgerEntryId = relatedLedgerEntryId,
                ClientOperationId = clientOperationId,
                Notes = notes,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = actor
            };

            db.StockLedgerEntries.Add(entry);
            return entry;
        }
    }
}
