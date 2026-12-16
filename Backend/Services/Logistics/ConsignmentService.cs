using System;
using System.Collections.Concurrent;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.Documents.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QuestPDF.Fluent;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class ConsignmentService : LogisticsServiceBase, IConsignmentService
    {
        private static readonly ConcurrentDictionary<(int OrganizationId, int Year), SemaphoreSlim> InMemorySequenceLocks = new();

        private readonly LogisticsOpsDbContext _logisticsDb;

        public ConsignmentService(
            LogisticsOpsDbContext logisticsDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
        }

        public async Task<LogisticsPagedResult<Consignment>> GetAllAsync(
            int page = 1,
            int pageSize = 20,
            string? search = null,
            string? status = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query = _logisticsDb.Consignments
                .AsNoTracking()
                .Where(c => c.OrganizationId == tenant.OrganizationId && !c.IsDeleted);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(c =>
                    c.LrNumber.ToLower().Contains(term) ||
                    c.ConsignorNameSnapshot.ToLower().Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim().ToLower();
                query = query.Where(c => c.Status.ToLower() == s);
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(c => c.CreatedAtUtc)
                .ThenByDescending(c => c.Id)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<Consignment>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        public async Task<Consignment?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await _logisticsDb.Consignments
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.OrganizationId == tenant.OrganizationId && c.Id == id && !c.IsDeleted, cancellationToken);
        }

        public async Task<Consignment> CreateFromBookingAsync(CreateConsignmentDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            // Idempotent retry: return existing consignment for this booking if already created
            var existing = await _logisticsDb.Consignments
                .AsNoTracking()
                .FirstOrDefaultAsync(c =>
                    c.OrganizationId == tenant.OrganizationId &&
                    c.BookingId == dto.BookingId &&
                    !c.IsDeleted,
                    cancellationToken);

            if (existing != null)
            {
                return existing;
            }

            var year = DateTime.UtcNow.Year;
            var isRelational = _logisticsDb.Database.IsRelational();

            if (isRelational)
            {
                var strategy = _logisticsDb.Database.CreateExecutionStrategy();
                return await strategy.ExecuteAsync(async () =>
                {
                    await using var tx = await _logisticsDb.Database.BeginTransactionAsync(cancellationToken);

                    // Lock the booking row inside the transaction to serialize concurrent LR creation for the same booking
                    var lockedBooking = await _logisticsDb.Bookings
                        .FromSqlInterpolated($"SELECT * FROM logistics_bookings WHERE OrganizationId = {tenant.OrganizationId} AND Id = {dto.BookingId} AND IsDeleted = 0 FOR UPDATE")
                        .Include(b => b.Customer)
                        .Include(b => b.PickupLocation)
                        .Include(b => b.DeliveryLocation)
                        .FirstOrDefaultAsync(cancellationToken);

                    if (lockedBooking == null)
                    {
                        throw new InvalidOperationException("Referenced Booking was not found in this organization.");
                    }

                    var racedInTx = await _logisticsDb.Consignments
                        .AsNoTracking()
                        .FirstOrDefaultAsync(c =>
                            c.OrganizationId == tenant.OrganizationId &&
                            c.BookingId == dto.BookingId &&
                            !c.IsDeleted,
                            cancellationToken);
                    if (racedInTx != null)
                    {
                        await tx.RollbackAsync(cancellationToken);
                        return racedInTx;
                    }

                    if (!string.Equals(lockedBooking.Status, "Confirmed", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException($"Booking '{lockedBooking.BookingNumber}' is in status '{lockedBooking.Status}' and cannot be converted to a consignment.");
                    }

                    var lrNumber = await AllocateRelationalLrNumberAsync(tenant.OrganizationId, year, cancellationToken);
                    var consignment = BuildConsignment(tenant.OrganizationId, lockedBooking, lrNumber);
                    lockedBooking.Status = "Consigned";
                    lockedBooking.UpdatedAtUtc = DateTime.UtcNow;
                    lockedBooking.UpdatedBy = GetCurrentActorIdentifier();

                    _logisticsDb.Consignments.Add(consignment);
                    try
                    {
                        await _logisticsDb.SaveChangesAsync(cancellationToken);
                        await tx.CommitAsync(cancellationToken);
                        return consignment;
                    }
                    catch (DbUpdateException)
                    {
                        _logisticsDb.Entry(consignment).State = EntityState.Detached;
                        _logisticsDb.Entry(lockedBooking).State = EntityState.Detached;
                        await tx.RollbackAsync(cancellationToken);

                        var winner = await _logisticsDb.Consignments
                            .AsNoTracking()
                            .FirstOrDefaultAsync(c =>
                                c.OrganizationId == tenant.OrganizationId &&
                                c.BookingId == dto.BookingId &&
                                !c.IsDeleted,
                                cancellationToken);
                        if (winner != null)
                        {
                            return winner;
                        }

                        throw;
                    }
                });
            }
            else
            {
                var booking = await _logisticsDb.Bookings
                    .Include(b => b.Customer)
                    .Include(b => b.PickupLocation)
                    .Include(b => b.DeliveryLocation)
                    .FirstOrDefaultAsync(b =>
                        b.OrganizationId == tenant.OrganizationId &&
                        b.Id == dto.BookingId &&
                        !b.IsDeleted,
                        cancellationToken);

                if (booking == null)
                {
                    throw new InvalidOperationException("Referenced Booking was not found in this organization.");
                }

                if (!string.Equals(booking.Status, "Confirmed", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Booking '{booking.BookingNumber}' is in status '{booking.Status}' and cannot be converted to a consignment.");
                }

                var gate = InMemorySequenceLocks.GetOrAdd((tenant.OrganizationId, year), _ => new SemaphoreSlim(1, 1));
                await gate.WaitAsync(cancellationToken);
                try
                {
                    // Re-check inside lock for concurrent InMemory retries
                    var raced = await _logisticsDb.Consignments
                        .AsNoTracking()
                        .FirstOrDefaultAsync(c =>
                            c.OrganizationId == tenant.OrganizationId &&
                            c.BookingId == dto.BookingId &&
                            !c.IsDeleted,
                            cancellationToken);
                    if (raced != null)
                    {
                        return raced;
                    }

                    var lrNumber = await AllocateInMemoryLrNumberAsync(tenant.OrganizationId, year, cancellationToken);
                    var consignment = BuildConsignment(tenant.OrganizationId, booking, lrNumber);
                    booking.Status = "Consigned";
                    booking.UpdatedAtUtc = DateTime.UtcNow;
                    booking.UpdatedBy = GetCurrentActorIdentifier();

                    _logisticsDb.Consignments.Add(consignment);
                    await _logisticsDb.SaveChangesAsync(cancellationToken);
                    return consignment;
                }
                finally
                {
                    gate.Release();
                }
            }
        }

        public async Task<LrPdfResultDto> GenerateLrPdfAsync(int consignmentId, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            var consignment = await _logisticsDb.Consignments
                .FirstOrDefaultAsync(c =>
                    c.OrganizationId == tenant.OrganizationId &&
                    c.Id == consignmentId &&
                    !c.IsDeleted,
                    cancellationToken);

            if (consignment == null)
            {
                throw new InvalidOperationException("Consignment was not found in this organization.");
            }

            var booking = await _logisticsDb.Bookings
                .AsNoTracking()
                .Include(b => b.Items.OrderBy(i => i.LineNumber))
                .FirstOrDefaultAsync(b =>
                    b.OrganizationId == tenant.OrganizationId &&
                    b.Id == consignment.BookingId &&
                    !b.IsDeleted,
                    cancellationToken);

            if (booking == null)
            {
                throw new InvalidOperationException("Associated booking was not found in this organization.");
            }

            try
            {
                var doc = new LorryReceiptDocument(consignment, booking, tenant.OrganizationCode);
                var pdfBytes = doc.GeneratePdf();

                consignment.PdfGenerationStatus = "Generated";
                consignment.LastPdfGeneratedAtUtc = DateTime.UtcNow;
                consignment.LastPdfError = null;
                consignment.UpdatedAtUtc = DateTime.UtcNow;
                consignment.UpdatedBy = GetCurrentActorIdentifier();
                await _logisticsDb.SaveChangesAsync(cancellationToken);

                return new LrPdfResultDto
                {
                    ConsignmentId = consignment.Id,
                    LrNumber = consignment.LrNumber,
                    FileName = $"{consignment.LrNumber}.pdf",
                    Content = pdfBytes
                };
            }
            catch (Exception ex)
            {
                consignment.PdfGenerationStatus = "Failed";
                consignment.LastPdfError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                consignment.UpdatedAtUtc = DateTime.UtcNow;
                await _logisticsDb.SaveChangesAsync(cancellationToken);
                throw;
            }
        }

        private Consignment BuildConsignment(int organizationId, Booking booking, string lrNumber)
        {
            return new Consignment
            {
                OrganizationId = organizationId,
                BookingId = booking.Id,
                LrNumber = lrNumber,
                Status = "Created",
                ConsignorNameSnapshot = booking.Customer?.CustomerName ?? $"Customer#{booking.CustomerId}",
                ConsigneeLocationSnapshot = booking.DeliveryLocation?.LocationName ?? $"Location#{booking.DeliveryLocationId}",
                OriginCitySnapshot = booking.PickupLocation?.City ?? "-",
                DestinationCitySnapshot = booking.DeliveryLocation?.City ?? "-",
                TotalWeightKg = booking.TotalWeightKg,
                TotalPackages = booking.TotalPackages,
                FreightAmount = booking.CalculatedFreightAmount,
                CurrencyCode = booking.CurrencyCode,
                PdfGenerationStatus = "Pending",
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier()
            };
        }

        private async Task<string> AllocateRelationalLrNumberAsync(int organizationId, int year, CancellationToken cancellationToken)
        {
            // Single-statement atomic upsert + LAST_INSERT_ID in MySQL within the active transaction.
            // Acquires an X-lock directly without S->X upgrade deadlocks and avoids snapshot-read staleness.
            var conn = _logisticsDb.Database.GetDbConnection();
            if (conn.State != ConnectionState.Open)
            {
                await conn.OpenAsync(cancellationToken);
            }

            await using var cmd = conn.CreateCommand();
            cmd.Transaction = _logisticsDb.Database.CurrentTransaction?.GetDbTransaction();
            cmd.CommandText = @"
INSERT INTO logistics_lr_sequences (OrganizationId, SequenceYear, LastNumber, UpdatedAtUtc)
VALUES (@orgId, @seqYear, 0, UTC_TIMESTAMP(6))
ON DUPLICATE KEY UPDATE
    UpdatedAtUtc = UTC_TIMESTAMP(6);
UPDATE logistics_lr_sequences
SET LastNumber = LAST_INSERT_ID(LastNumber + 1),
    UpdatedAtUtc = UTC_TIMESTAMP(6)
WHERE OrganizationId = @orgId AND SequenceYear = @seqYear;
SELECT LAST_INSERT_ID();";

            var pOrg = cmd.CreateParameter();
            pOrg.ParameterName = "@orgId";
            pOrg.Value = organizationId;
            cmd.Parameters.Add(pOrg);

            var pYear = cmd.CreateParameter();
            pYear.ParameterName = "@seqYear";
            pYear.Value = year;
            cmd.Parameters.Add(pYear);

            var scalar = await cmd.ExecuteScalarAsync(cancellationToken);
            var allocated = Convert.ToInt32(scalar);
            return $"LR-{year}-{allocated:D6}";
        }

        private async Task<string> AllocateInMemoryLrNumberAsync(int organizationId, int year, CancellationToken cancellationToken)
        {
            var seq = await _logisticsDb.LrSequences
                .FirstOrDefaultAsync(s => s.OrganizationId == organizationId && s.SequenceYear == year, cancellationToken);

            if (seq == null)
            {
                seq = new LogisticsLrSequence
                {
                    OrganizationId = organizationId,
                    SequenceYear = year,
                    LastNumber = 1,
                    UpdatedAtUtc = DateTime.UtcNow
                };
                _logisticsDb.LrSequences.Add(seq);
            }
            else
            {
                seq.LastNumber += 1;
                seq.UpdatedAtUtc = DateTime.UtcNow;
            }

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return $"LR-{year}-{seq.LastNumber:D6}";
        }
    }
}
