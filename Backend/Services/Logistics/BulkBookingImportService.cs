using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class BulkBookingImportService : LogisticsServiceBase, IBulkBookingImportService
    {
        public const long MaxFileSizeBytes = 5 * 1024 * 1024; // 5 MB
        public const int MaxRowCount = 500;

        private readonly LogisticsOpsDbContext _logisticsDb;
        private readonly BookingService _bookingService;

        public BulkBookingImportService(
            LogisticsOpsDbContext logisticsDb,
            BookingService bookingService,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
            _bookingService = bookingService;
        }

        public async Task<BulkImportBatch> ImportFileAsync(
            string clientBatchId,
            IFormFile file,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            if (string.IsNullOrWhiteSpace(clientBatchId))
            {
                throw new ArgumentException("ClientBatchId is required for idempotent bulk import.");
            }

            if (file == null || file.Length == 0)
            {
                throw new ArgumentException("A non-empty .xlsx or .csv file is required.");
            }

            if (file.Length > MaxFileSizeBytes)
            {
                throw new ArgumentException($"Import file exceeds maximum size of {MaxFileSizeBytes / (1024 * 1024)} MB.");
            }

            var safeFileName = Path.GetFileName(file.FileName ?? "import.csv");
            var ext = Path.GetExtension(safeFileName).ToLowerInvariant();
            if (ext != ".xlsx" && ext != ".csv")
            {
                throw new ArgumentException("Only .xlsx and .csv files are supported.");
            }

            byte[] fileBytes;
            using (var ms = new MemoryStream())
            {
                await file.CopyToAsync(ms, cancellationToken);
                fileBytes = ms.ToArray();
            }

            var payloadHash = ComputeSha256Hex(fileBytes);

            var existing = await CheckIdempotencyAsync(tenant.OrganizationId, clientBatchId.Trim(), payloadHash, cancellationToken);
            if (existing != null)
            {
                return existing;
            }

            var rows = ext == ".xlsx"
                ? ParseExcelRows(fileBytes)
                : ParseCsvRows(fileBytes);

            return await ProcessBatchAsync(
                tenant.OrganizationId,
                clientBatchId.Trim(),
                payloadHash,
                safeFileName,
                rows,
                cancellationToken);
        }

        public async Task<BulkImportBatch> ImportRowsAsync(
            BulkImportJsonRequestDto request,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            if (string.IsNullOrWhiteSpace(request.ClientBatchId))
            {
                throw new ArgumentException("ClientBatchId is required.");
            }

            if (request.Rows == null || request.Rows.Count == 0)
            {
                throw new ArgumentException("At least one import row is required.");
            }

            if (request.Rows.Count > MaxRowCount)
            {
                throw new ArgumentException($"Bulk import is limited to {MaxRowCount} rows per batch.");
            }

            var canonicalJson = JsonSerializer.Serialize(request.Rows);
            var payloadHash = ComputeSha256Hex(Encoding.UTF8.GetBytes(canonicalJson));
            var safeFileName = Path.GetFileName(string.IsNullOrWhiteSpace(request.OriginalFileName) ? "bulk-import.json" : request.OriginalFileName);

            var existing = await CheckIdempotencyAsync(tenant.OrganizationId, request.ClientBatchId.Trim(), payloadHash, cancellationToken);
            if (existing != null)
            {
                return existing;
            }

            return await ProcessBatchAsync(
                tenant.OrganizationId,
                request.ClientBatchId.Trim(),
                payloadHash,
                safeFileName,
                request.Rows,
                cancellationToken);
        }

        public async Task<BulkImportBatch?> GetBatchByIdAsync(int batchId, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await _logisticsDb.BulkImportBatches
                .AsNoTracking()
                .Include(b => b.RowErrors.OrderBy(e => e.RowNumber))
                .FirstOrDefaultAsync(b => b.OrganizationId == tenant.OrganizationId && b.Id == batchId, cancellationToken);
        }

        public async Task<LogisticsPagedResult<BulkImportBatch>> GetBatchesAsync(
            int page = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query = _logisticsDb.BulkImportBatches
                .AsNoTracking()
                .Where(b => b.OrganizationId == tenant.OrganizationId);

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(b => b.CreatedAtUtc)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<BulkImportBatch>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        private async Task<BulkImportBatch?> CheckIdempotencyAsync(
            int organizationId,
            string clientBatchId,
            string payloadHash,
            CancellationToken cancellationToken)
        {
            var existing = await _logisticsDb.BulkImportBatches
                .AsNoTracking()
                .Include(b => b.RowErrors.OrderBy(e => e.RowNumber))
                .FirstOrDefaultAsync(b =>
                    b.OrganizationId == organizationId &&
                    b.ClientBatchId == clientBatchId,
                    cancellationToken);

            if (existing == null)
            {
                return null;
            }

            if (!string.Equals(existing.PayloadSha256, payloadHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"ClientBatchId '{clientBatchId}' was already used with a different payload.");
            }

            if (string.Equals(existing.Status, "Processing", StringComparison.OrdinalIgnoreCase))
            {
                if (existing.CreatedAtUtc > DateTime.UtcNow.AddMinutes(-5))
                {
                    throw new InvalidOperationException(
                        $"Batch '{clientBatchId}' is currently processing; please retry shortly.");
                }

                // Stale Processing batch (>5m old without completion): allow controlled recovery
                return null;
            }

            return existing;
        }

        private async Task<BulkImportBatch> ProcessBatchAsync(
            int organizationId,
            string clientBatchId,
            string payloadHash,
            string safeFileName,
            List<BulkImportRowDto> rows,
            CancellationToken cancellationToken)
        {
            if (rows.Count > MaxRowCount)
            {
                throw new ArgumentException($"Bulk import is limited to {MaxRowCount} rows per batch.");
            }

            BulkImportBatch? batch = await _logisticsDb.BulkImportBatches
                .Include(b => b.RowErrors)
                .FirstOrDefaultAsync(b =>
                    b.OrganizationId == organizationId &&
                    b.ClientBatchId == clientBatchId &&
                    b.PayloadSha256 == payloadHash &&
                    b.Status == "Processing",
                    cancellationToken);

            var committedExternalRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int existingCommittedCount = 0;

            if (batch == null)
            {
                batch = new BulkImportBatch
                {
                    OrganizationId = organizationId,
                    ClientBatchId = clientBatchId,
                    PayloadSha256 = payloadHash,
                    OriginalFileName = safeFileName,
                    Status = "Processing",
                    TotalRows = rows.Count,
                    CreatedAtUtc = DateTime.UtcNow,
                    CreatedBy = GetCurrentActorIdentifier()
                };

                _logisticsDb.BulkImportBatches.Add(batch);
                try
                {
                    await _logisticsDb.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException)
                {
                    // Concurrent duplicate ClientBatchId race recovery
                    _logisticsDb.Entry(batch).State = EntityState.Detached;
                    var raced = await CheckIdempotencyAsync(organizationId, clientBatchId, payloadHash, cancellationToken);
                    if (raced != null)
                    {
                        return raced;
                    }

                    throw;
                }
            }
            else
            {
                // Resuming a stale Processing batch: inspect already committed bookings for this batch
                var committedBookings = await _logisticsDb.Bookings
                    .AsNoTracking()
                    .Where(b => b.OrganizationId == organizationId && b.BulkImportBatchId == batch.Id)
                    .Select(b => b.ExternalReference)
                    .ToListAsync(cancellationToken);

                existingCommittedCount = committedBookings.Count;
                foreach (var ext in committedBookings)
                {
                    if (!string.IsNullOrWhiteSpace(ext))
                    {
                        committedExternalRefs.Add(ext.Trim());
                    }
                }
            }

            var customers = await _logisticsDb.Customers
                .AsNoTracking()
                .Where(c => c.OrganizationId == organizationId && !c.IsDeleted && c.IsActive)
                .ToDictionaryAsync(c => c.CustomerCode.ToUpperInvariant(), c => c.Id, cancellationToken);

            var locations = await _logisticsDb.Locations
                .AsNoTracking()
                .Where(l => l.OrganizationId == organizationId && !l.IsDeleted && l.IsActive)
                .ToDictionaryAsync(l => l.LocationCode.ToUpperInvariant(), l => l.Id, cancellationToken);

            var routes = await _logisticsDb.Routes
                .AsNoTracking()
                .Where(r => r.OrganizationId == organizationId && !r.IsDeleted && r.IsActive)
                .ToDictionaryAsync(r => r.RouteCode.ToUpperInvariant(), r => r.Id, cancellationToken);

            int successCount = existingCommittedCount;
            var errors = new List<BulkImportRowError>();

            for (int idx = 0; idx < rows.Count; idx++)
            {
                var row = rows[idx];
                var rowNum = row.RowNumber > 0 ? row.RowNumber : idx + 1;
                var trimmedExt = string.IsNullOrWhiteSpace(row.ExternalReference) ? null : row.ExternalReference.Trim();

                if (trimmedExt != null && committedExternalRefs.Contains(trimmedExt))
                {
                    // Already committed before crash/interruption during stale recovery
                    continue;
                }

                if (trimmedExt == null && existingCommittedCount > 0)
                {
                    errors.Add(new BulkImportRowError
                    {
                        OrganizationId = organizationId,
                        BulkImportBatchId = batch.Id,
                        RowNumber = rowNum,
                        ExternalReference = null,
                        ErrorCode = "RECOVERY_AMBIGUOUS_NO_REF",
                        ErrorMessage = "Cannot safely replay row without ExternalReference after partial batch interruption.",
                        RawRowSummary = $"{row.CustomerCode}|{row.PickupLocationCode}->{row.DeliveryLocationCode}|{row.WeightKg}kg"
                    });
                    continue;
                }

                try
                {
                    if (string.IsNullOrWhiteSpace(row.CustomerCode) ||
                        !customers.TryGetValue(row.CustomerCode.Trim().ToUpperInvariant(), out var customerId))
                    {
                        throw new InvalidOperationException($"CustomerCode '{row.CustomerCode}' not found or inactive.");
                    }

                    if (string.IsNullOrWhiteSpace(row.PickupLocationCode) ||
                        !locations.TryGetValue(row.PickupLocationCode.Trim().ToUpperInvariant(), out var pickupId))
                    {
                        throw new InvalidOperationException($"PickupLocationCode '{row.PickupLocationCode}' not found or inactive.");
                    }

                    if (string.IsNullOrWhiteSpace(row.DeliveryLocationCode) ||
                        !locations.TryGetValue(row.DeliveryLocationCode.Trim().ToUpperInvariant(), out var deliveryId))
                    {
                        throw new InvalidOperationException($"DeliveryLocationCode '{row.DeliveryLocationCode}' not found or inactive.");
                    }

                    int? routeId = null;
                    if (!string.IsNullOrWhiteSpace(row.RouteCode))
                    {
                        if (!routes.TryGetValue(row.RouteCode.Trim().ToUpperInvariant(), out var parsedRouteId))
                        {
                            throw new InvalidOperationException($"RouteCode '{row.RouteCode}' not found or inactive.");
                        }

                        routeId = parsedRouteId;
                    }

                    await _bookingService.CreateInternalAsync(
                        organizationId,
                        new CreateBookingDto
                        {
                            ExternalReference = row.ExternalReference,
                            CustomerId = customerId,
                            RouteId = routeId,
                            PickupLocationId = pickupId,
                            DeliveryLocationId = deliveryId,
                            VehicleType = row.VehicleType,
                            Notes = row.Notes,
                            Items = new List<BookingItemDto>
                            {
                                new()
                                {
                                    ItemDescription = row.ItemDescription ?? string.Empty,
                                    Quantity = row.Quantity,
                                    WeightKg = row.WeightKg,
                                    VolumeCbm = row.VolumeCbm,
                                    PackageType = row.PackageType,
                                    DeclaredValue = row.DeclaredValue
                                }
                            }
                        },
                        batch.Id,
                        cancellationToken);

                    successCount++;
                }
                catch (Exception ex)
                {
                    DetachFailedBookingEntries();
                    errors.Add(new BulkImportRowError
                    {
                        OrganizationId = organizationId,
                        BulkImportBatchId = batch.Id,
                        RowNumber = rowNum,
                        ExternalReference = string.IsNullOrWhiteSpace(row.ExternalReference) ? null : row.ExternalReference.Trim(),
                        ErrorCode = ex is ArgumentException ? "VALIDATION_ERROR" : "BUSINESS_ERROR",
                        ErrorMessage = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message,
                        RawRowSummary = $"{row.CustomerCode}|{row.PickupLocationCode}->{row.DeliveryLocationCode}|{row.WeightKg}kg"
                    });
                }
            }

            batch.SuccessCount = successCount;
            batch.FailureCount = errors.Count;
            batch.CompletedAtUtc = DateTime.UtcNow;
            batch.Status = errors.Count == 0
                ? "Completed"
                : (successCount > 0 ? "PartialSuccess" : "Failed");

            if (errors.Count > 0)
            {
                _logisticsDb.BulkImportRowErrors.AddRange(errors);
            }

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            batch.RowErrors = errors;
            return batch;
        }

        private static List<BulkImportRowDto> ParseExcelRows(byte[] bytes)
        {
            using var ms = new MemoryStream(bytes);
            using var workbook = new XLWorkbook(ms);
            var ws = workbook.Worksheets.FirstOrDefault()
                ?? throw new ArgumentException("Excel workbook contains no worksheets.");

            var rows = new List<BulkImportRowDto>();
            var usedRows = ws.RowsUsed().Skip(1); // Skip header row
            foreach (var r in usedRows)
            {
                rows.Add(new BulkImportRowDto
                {
                    RowNumber = r.RowNumber(),
                    ExternalReference = r.Cell(1).GetString(),
                    CustomerCode = r.Cell(2).GetString(),
                    PickupLocationCode = r.Cell(3).GetString(),
                    DeliveryLocationCode = r.Cell(4).GetString(),
                    RouteCode = r.Cell(5).GetString(),
                    VehicleType = r.Cell(6).GetString(),
                    ItemDescription = r.Cell(7).GetString(),
                    Quantity = int.TryParse(r.Cell(8).GetString(), out var q) ? q : 0,
                    WeightKg = decimal.TryParse(r.Cell(9).GetString(), out var w) ? w : 0m,
                    Notes = r.Cell(10).GetString()
                });
            }

            return rows;
        }

        private void DetachFailedBookingEntries()
        {
            foreach (var entry in _logisticsDb.ChangeTracker.Entries().ToList())
            {
                if ((entry.Entity is Booking || entry.Entity is BookingItem) &&
                    (entry.State == EntityState.Added || entry.State == EntityState.Modified))
                {
                    entry.State = EntityState.Detached;
                }
            }
        }

        public static List<BulkImportRowDto> ParseCsvRows(byte[] bytes)
        {
            var text = Encoding.UTF8.GetString(bytes);
            var records = ParseCsvRecords(text);
            var rows = new List<BulkImportRowDto>();

            // Skip header row (index 0)
            for (int i = 1; i < records.Count; i++)
            {
                var cols = records[i];
                if (cols.Count == 1 && string.IsNullOrWhiteSpace(cols[0]))
                {
                    continue;
                }

                string Col(int idx) => idx < cols.Count ? cols[idx].Trim() : string.Empty;

                rows.Add(new BulkImportRowDto
                {
                    RowNumber = i + 1,
                    ExternalReference = Col(0),
                    CustomerCode = Col(1),
                    PickupLocationCode = Col(2),
                    DeliveryLocationCode = Col(3),
                    RouteCode = Col(4),
                    VehicleType = Col(5),
                    ItemDescription = Col(6),
                    Quantity = int.TryParse(Col(7), out var q) ? q : 0,
                    WeightKg = decimal.TryParse(Col(8), out var w) ? w : 0m,
                    Notes = Col(9)
                });
            }

            return rows;
        }

        private static List<List<string>> ParseCsvRecords(string text)
        {
            var records = new List<List<string>>();
            var currentRecord = new List<string>();
            var field = new StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];

                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            field.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        field.Append(c);
                    }
                }
                else
                {
                    if (c == '"')
                    {
                        inQuotes = true;
                    }
                    else if (c == ',')
                    {
                        currentRecord.Add(field.ToString());
                        field.Clear();
                    }
                    else if (c == '\r' || c == '\n')
                    {
                        if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                        {
                            i++;
                        }

                        currentRecord.Add(field.ToString());
                        field.Clear();
                        records.Add(currentRecord);
                        currentRecord = new List<string>();
                    }
                    else
                    {
                        field.Append(c);
                    }
                }
            }

            if (inQuotes)
            {
                throw new ArgumentException("Malformed CSV: unclosed quoted field.");
            }

            if (field.Length > 0 || currentRecord.Count > 0)
            {
                currentRecord.Add(field.ToString());
                records.Add(currentRecord);
            }

            return records;
        }

        private static string ComputeSha256Hex(byte[] data)
        {
            var hash = SHA256.HashData(data);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
    }
}
