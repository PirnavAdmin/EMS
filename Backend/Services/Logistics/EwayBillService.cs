using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class EwayBillOptions
    {
        public string Provider { get; set; } = "MOCK";
        public string BaseUrl { get; set; } = string.Empty;
        public string ClientId { get; set; } = string.Empty;
        public string ClientSecret { get; set; } = string.Empty;
        public int MaxRetries { get; set; } = 3;
        public int TimeoutSeconds { get; set; } = 20;
    }

    public class MockEwayBillProvider : IEwayBillProvider
    {
        public string ProviderName => "MOCK";

        public Task<EwayBillProviderResult> GenerateAsync(EwayBillProviderRequest request, CancellationToken ct = default)
        {
            var now = DateTime.UtcNow;
            var suffix = Math.Abs(request.RequestReference.GetHashCode()) % 100000000;
            var ewb = $"EWB{now:yyMMdd}{suffix:00000000}";
            return Task.FromResult(new EwayBillProviderResult
            {
                Outcome = EwayBillProviderOutcome.Success,
                StatusCode = 200,
                EwayBillNumber = ewb,
                GeneratedAt = now,
                ValidFrom = now,
                ValidUntil = now.AddDays(3),
                SanitizedResponseSummary = $"Mock EWB generated: {ewb}"
            });
        }

        public Task<EwayBillProviderResult> GetStatusAsync(string ewayBillNumber, CancellationToken ct = default)
        {
            return Task.FromResult(new EwayBillProviderResult
            {
                Outcome = EwayBillProviderOutcome.Success,
                StatusCode = 200,
                EwayBillNumber = ewayBillNumber,
                SanitizedResponseSummary = "Mock EWB active"
            });
        }

        public Task<EwayBillProviderResult> CancelAsync(string ewayBillNumber, string reason, CancellationToken ct = default)
        {
            return Task.FromResult(new EwayBillProviderResult
            {
                Outcome = EwayBillProviderOutcome.Success,
                StatusCode = 200,
                EwayBillNumber = ewayBillNumber,
                SanitizedResponseSummary = "Mock EWB cancelled"
            });
        }
    }

    public class GspEwayBillProvider : IEwayBillProvider
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly EwayBillOptions _options;

        public GspEwayBillProvider(IHttpClientFactory httpClientFactory, IOptions<EwayBillOptions> options)
        {
            _httpClientFactory = httpClientFactory;
            _options = options.Value;
        }

        public string ProviderName => string.IsNullOrWhiteSpace(_options.Provider) ? "GSP" : _options.Provider.Trim().ToUpperInvariant();

        public async Task<EwayBillProviderResult> GenerateAsync(EwayBillProviderRequest request, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(_options.BaseUrl) ||
                string.IsNullOrWhiteSpace(_options.ClientId) ||
                string.IsNullOrWhiteSpace(_options.ClientSecret))
            {
                return new EwayBillProviderResult
                {
                    Outcome = EwayBillProviderOutcome.AuthOrConfigurationError,
                    StatusCode = 500,
                    FailureCode = "EWB_CONFIG_MISSING",
                    FailureReason = "GSP E-Way Bill provider configuration is incomplete."
                };
            }

            try
            {
                var client = _httpClientFactory.CreateClient("EwayBillGsp");
                client.Timeout = TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 5, 60));
                using var httpReq = new HttpRequestMessage(HttpMethod.Post, $"{_options.BaseUrl.TrimEnd('/')}/ewaybill/generate")
                {
                    Content = JsonContent.Create(new
                    {
                        request.RequestReference,
                        request.DocumentType,
                        request.DocumentNumber,
                        request.DocumentAmount,
                        request.VehicleNumber,
                        request.DistanceKm
                    })
                };
                httpReq.Headers.TryAddWithoutValidation("X-Client-Id", _options.ClientId);
                httpReq.Headers.TryAddWithoutValidation("X-Client-Secret", _options.ClientSecret);

                using var resp = await client.SendAsync(httpReq, ct);
                var code = (int)resp.StatusCode;
                if (resp.IsSuccessStatusCode)
                {
                    var now = DateTime.UtcNow;
                    return new EwayBillProviderResult
                    {
                        Outcome = EwayBillProviderOutcome.Success,
                        StatusCode = code,
                        EwayBillNumber = $"GSP{now:yyyyMMddHHmmss}",
                        GeneratedAt = now,
                        ValidFrom = now,
                        ValidUntil = now.AddDays(3),
                        SanitizedResponseSummary = $"HTTP {code} generated"
                    };
                }

                return new EwayBillProviderResult
                {
                    Outcome = code is 401 or 403 ? EwayBillProviderOutcome.AuthOrConfigurationError :
                              code >= 500 || code == 429 ? EwayBillProviderOutcome.TemporaryError :
                              EwayBillProviderOutcome.PermanentValidationError,
                    StatusCode = code,
                    FailureCode = $"HTTP_{code}",
                    FailureReason = $"GSP provider returned HTTP {code}."
                };
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
            {
                return new EwayBillProviderResult
                {
                    Outcome = EwayBillProviderOutcome.TemporaryError,
                    StatusCode = 503,
                    FailureCode = "GSP_UNREACHABLE",
                    FailureReason = "Temporary network error communicating with GSP provider."
                };
            }
        }

        public Task<EwayBillProviderResult> GetStatusAsync(string ewayBillNumber, CancellationToken ct = default) =>
            Task.FromResult(new EwayBillProviderResult
            {
                Outcome = string.IsNullOrWhiteSpace(_options.BaseUrl)
                    ? EwayBillProviderOutcome.AuthOrConfigurationError
                    : EwayBillProviderOutcome.TemporaryError,
                StatusCode = string.IsNullOrWhiteSpace(_options.BaseUrl) ? 500 : 503,
                FailureCode = "GSP_NOT_CONFIGURED",
                FailureReason = "Live GSP status endpoint requires configured credentials."
            });

        public Task<EwayBillProviderResult> CancelAsync(string ewayBillNumber, string reason, CancellationToken ct = default) =>
            Task.FromResult(new EwayBillProviderResult
            {
                Outcome = string.IsNullOrWhiteSpace(_options.BaseUrl)
                    ? EwayBillProviderOutcome.AuthOrConfigurationError
                    : EwayBillProviderOutcome.TemporaryError,
                StatusCode = string.IsNullOrWhiteSpace(_options.BaseUrl) ? 500 : 503,
                FailureCode = "GSP_NOT_CONFIGURED",
                FailureReason = "Live GSP cancellation endpoint requires configured credentials."
            });
    }

    public class EwayBillService : IEwayBillService
    {
        private readonly AppDbContext _context;
        private readonly ILogisticsBillingAccessResolver _accessResolver;
        private readonly IEwayBillProvider _provider;
        private readonly EwayBillOptions _options;
        private readonly IAuditLogService _auditLogService;
        private readonly ILogger<EwayBillService> _logger;

        public EwayBillService(
            AppDbContext context,
            ILogisticsBillingAccessResolver accessResolver,
            IEwayBillProvider provider,
            IOptions<EwayBillOptions> options,
            IAuditLogService auditLogService,
            ILogger<EwayBillService> logger)
        {
            _context = context;
            _accessResolver = accessResolver;
            _provider = provider;
            _options = options.Value;
            _auditLogService = auditLogService;
            _logger = logger;
        }

        public async Task<EwayBillRecordDto> GenerateAsync(ClaimsPrincipal user, GenerateEwayBillRequestDto request, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var docType = NormalizeDocumentType(request.DocumentType);

            var (docNumber, amount, bookingId, tripId, shipmentId, invoiceId, branchId) =
                await ResolveDocumentAsync(access, docType, request.DocumentId, ct);

            _accessResolver.EnsureBranchAccess(access, branchId, docType);

            await using var tx = _context.Database.IsRelational() && _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync(ct)
                : null;

            var existingActive = await _context.LogisticsEwayBills
                .FirstOrDefaultAsync(x =>
                    x.OrganizationId == access.OrganizationId &&
                    !x.IsDeleted &&
                    x.IsActive &&
                    x.DocumentType == docType &&
                    x.DocumentId == request.DocumentId &&
                    x.Status != "CANCELLED", ct);

            if (existingActive != null && existingActive.Status == "GENERATED")
            {
                if (tx != null) await tx.CommitAsync(ct);
                return MapDto(existingActive);
            }

            var record = existingActive ?? new EwayBillRecord
            {
                OrganizationId = access.OrganizationId,
                DocumentType = docType,
                DocumentId = request.DocumentId,
                BookingId = bookingId,
                TripId = tripId,
                ShipmentId = shipmentId,
                InvoiceId = invoiceId,
                Provider = _provider.ProviderName,
                RequestReference = $"EWB-{access.OrganizationId}-{docType[..3]}-{request.DocumentId}-{DateTime.UtcNow:yyyyMMddHHmmss}",
                Status = "PENDING",
                MaxRetries = Math.Clamp(_options.MaxRetries, 1, 5),
                SanitizedRequestSummary = $"Doc={docType}:{docNumber}, Amount={amount:0.00}, Vehicle={request.VehicleNumber ?? "N/A"}",
                IsActive = true,
                IsDeleted = false,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            if (existingActive == null)
            {
                _context.LogisticsEwayBills.Add(record);
                await _context.SaveChangesAsync(ct);
            }

            await ExecuteProviderGenerateWithRetryAsync(record, new EwayBillProviderRequest
            {
                RequestReference = record.RequestReference,
                OrganizationId = access.OrganizationId,
                DocumentType = docType,
                DocumentId = request.DocumentId,
                DocumentNumber = docNumber,
                DocumentAmount = amount,
                VehicleNumber = request.VehicleNumber,
                DistanceKm = request.DistanceKm
            }, ct);

            await _context.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);

            await _auditLogService.LogActionAsync(
                action: "EWAYBILL_GENERATE",
                module: "FreightAndBilling",
                entityName: "EwayBillRecord",
                entityId: record.Id.ToString(),
                description: $"Ref={record.RequestReference}, Provider={record.Provider}, Status={record.Status}, EWB={record.EwayBillNumber ?? "NONE"}");

            return MapDto(record);
        }

        public async Task<EwayBillRecordDto> RetryAsync(ClaimsPrincipal user, int ewayBillId, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var record = await _context.LogisticsEwayBills
                .FirstOrDefaultAsync(x => x.Id == ewayBillId && x.OrganizationId == access.OrganizationId && !x.IsDeleted, ct)
                ?? throw new KeyNotFoundException("E-Way Bill record not found.");

            if (record.Status == "GENERATED")
                return MapDto(record);

            if (record.Status == "CANCELLED")
                throw new InvalidOperationException("Cancelled E-Way Bill cannot be retried.");

            if (record.RetryCount >= record.MaxRetries)
                throw new InvalidOperationException($"Retry limit ({record.MaxRetries}) reached for E-Way Bill '{record.RequestReference}'.");

            var (docNumber, amount, _, _, _, _, branchId) =
                await ResolveDocumentAsync(access, record.DocumentType, record.DocumentId, ct);
            _accessResolver.EnsureBranchAccess(access, branchId, record.DocumentType);

            await ExecuteProviderGenerateWithRetryAsync(record, new EwayBillProviderRequest
            {
                RequestReference = record.RequestReference,
                OrganizationId = access.OrganizationId,
                DocumentType = record.DocumentType,
                DocumentId = record.DocumentId,
                DocumentNumber = docNumber,
                DocumentAmount = amount
            }, ct);

            await _context.SaveChangesAsync(ct);
            return MapDto(record);
        }

        public async Task<EwayBillRecordDto> RefreshStatusAsync(ClaimsPrincipal user, int ewayBillId, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var record = await _context.LogisticsEwayBills
                .FirstOrDefaultAsync(x => x.Id == ewayBillId && x.OrganizationId == access.OrganizationId && !x.IsDeleted, ct)
                ?? throw new KeyNotFoundException("E-Way Bill record not found.");

            if (string.IsNullOrWhiteSpace(record.EwayBillNumber))
                throw new InvalidOperationException("E-Way Bill number has not been generated yet.");

            var res = await _provider.GetStatusAsync(record.EwayBillNumber, ct);
            record.LastAttemptAt = DateTime.UtcNow;
            record.LastStatusCode = res.StatusCode;
            record.SanitizedResponseSummary = res.SanitizedResponseSummary ?? record.SanitizedResponseSummary;
            record.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);
            return MapDto(record);
        }

        public async Task<EwayBillRecordDto> CancelAsync(ClaimsPrincipal user, int ewayBillId, CancelEwayBillRequestDto request, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var record = await _context.LogisticsEwayBills
                .FirstOrDefaultAsync(x => x.Id == ewayBillId && x.OrganizationId == access.OrganizationId && !x.IsDeleted, ct)
                ?? throw new KeyNotFoundException("E-Way Bill record not found.");

            if (record.Status == "CANCELLED")
                return MapDto(record);

            if (!string.IsNullOrWhiteSpace(record.EwayBillNumber))
            {
                var res = await _provider.CancelAsync(record.EwayBillNumber, request.Reason.Trim(), ct);
                record.LastStatusCode = res.StatusCode;
                if (res.Outcome != EwayBillProviderOutcome.Success)
                {
                    record.FailureCode = res.FailureCode;
                    record.FailureReason = res.FailureReason;
                    await _context.SaveChangesAsync(ct);
                    throw new InvalidOperationException(res.FailureReason ?? "Provider rejected E-Way Bill cancellation.");
                }
            }

            record.Status = "CANCELLED";
            record.IsActive = false;
            record.CancelledAt = DateTime.UtcNow;
            record.CancellationReason = request.Reason.Trim();
            record.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);

            await _auditLogService.LogActionAsync("EWAYBILL_CANCEL", "FreightAndBilling", "EwayBillRecord", record.Id.ToString(), $"Cancelled {record.RequestReference}");
            return MapDto(record);
        }

        public async Task<List<EwayBillRecordDto>> GetListAsync(ClaimsPrincipal user, string? documentType = null, int? documentId = null, CancellationToken ct = default)
        {
            var access = await _accessResolver.ResolveAsync(user, null, ct);
            var query = _context.LogisticsEwayBills
                .AsNoTracking()
                .Where(x => x.OrganizationId == access.OrganizationId && !x.IsDeleted);

            if (!string.IsNullOrWhiteSpace(documentType))
            {
                var dt = NormalizeDocumentType(documentType);
                query = query.Where(x => x.DocumentType == dt);
            }
            if (documentId.HasValue)
            {
                query = query.Where(x => x.DocumentId == documentId.Value);
            }

            var rows = await query.OrderByDescending(x => x.Id).Take(200).ToListAsync(ct);
            return rows.Select(MapDto).ToList();
        }

        private async Task ExecuteProviderGenerateWithRetryAsync(EwayBillRecord record, EwayBillProviderRequest providerRequest, CancellationToken ct)
        {
            while (true)
            {
                record.LastAttemptAt = DateTime.UtcNow;
                record.UpdatedAt = DateTime.UtcNow;

                var result = await _provider.GenerateAsync(providerRequest, ct);
                record.LastStatusCode = result.StatusCode;
                record.SanitizedResponseSummary = result.SanitizedResponseSummary;

                _logger.LogInformation(
                    "E-Way Bill attempt Ref={Ref} Provider={Provider} Outcome={Outcome} StatusCode={Code} Retry={Retry}",
                    record.RequestReference, record.Provider, result.Outcome, result.StatusCode, record.RetryCount);

                if (result.Outcome == EwayBillProviderOutcome.Success ||
                    result.Outcome == EwayBillProviderOutcome.AlreadyGenerated)
                {
                    record.Status = "GENERATED";
                    record.EwayBillNumber = result.EwayBillNumber;
                    record.GeneratedAt = result.GeneratedAt ?? DateTime.UtcNow;
                    record.ValidFrom = result.ValidFrom ?? record.GeneratedAt;
                    record.ValidUntil = result.ValidUntil;
                    record.FailureCode = null;
                    record.FailureReason = null;
                    return;
                }

                record.FailureCode = result.FailureCode;
                record.FailureReason = result.FailureReason;
                record.Status = "FAILED";

                if (result.Outcome == EwayBillProviderOutcome.TemporaryError && record.RetryCount < record.MaxRetries)
                {
                    record.RetryCount += 1;
                    continue;
                }

                return;
            }
        }

        private async Task<(string DocNumber, decimal Amount, int? BookingId, int? TripId, int? ShipmentId, int? InvoiceId, int? BranchId)>
            ResolveDocumentAsync(LogisticsBillingAccessContext access, string docType, int docId, CancellationToken ct)
        {
            if (docType == "INVOICE")
            {
                var inv = await _context.LogisticsInvoices
                    .AsNoTracking()
                    .FirstOrDefaultAsync(i => i.Id == docId && i.OrganizationId == access.OrganizationId && !i.IsDeleted, ct)
                    ?? throw new KeyNotFoundException("Freight invoice not found in your organization.");
                return (inv.InvoiceNumber, inv.TotalAmount, inv.BookingId, inv.TripId, inv.ShipmentId, inv.Id, inv.BranchId);
            }

            if (docType == "SHIPMENT")
            {
                var ship = await _context.LogisticsShipments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s => s.Id == docId && s.OrganizationId == access.OrganizationId && !s.IsDeleted, ct)
                    ?? throw new KeyNotFoundException("Shipment not found in your organization.");
                return (ship.ShipmentNumber, ship.FreightAmount, ship.BookingId, ship.TripId, ship.Id, null, ship.BranchId);
            }

            var trip = await _context.LogisticsTrips
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == docId && t.OrganizationId == access.OrganizationId && !t.IsDeleted, ct)
                ?? throw new KeyNotFoundException("Trip not found in your organization.");
            return (trip.TripNumber, trip.TransporterFreightAmount, trip.BookingId, trip.Id, null, null, trip.BranchId);
        }

        private static string NormalizeDocumentType(string docType)
        {
            var val = (docType ?? string.Empty).Trim().ToUpperInvariant();
            if (val != "INVOICE" && val != "SHIPMENT" && val != "TRIP")
                throw new ArgumentException("DocumentType must be INVOICE, SHIPMENT, or TRIP.");
            return val;
        }

        private static EwayBillRecordDto MapDto(EwayBillRecord r) => new()
        {
            Id = r.Id,
            OrganizationId = r.OrganizationId,
            DocumentType = r.DocumentType,
            DocumentId = r.DocumentId,
            BookingId = r.BookingId,
            TripId = r.TripId,
            ShipmentId = r.ShipmentId,
            InvoiceId = r.InvoiceId,
            Provider = r.Provider,
            RequestReference = r.RequestReference,
            EwayBillNumber = r.EwayBillNumber,
            Status = r.Status,
            GeneratedAt = r.GeneratedAt,
            ValidFrom = r.ValidFrom,
            ValidUntil = r.ValidUntil,
            RetryCount = r.RetryCount,
            MaxRetries = r.MaxRetries,
            LastAttemptAt = r.LastAttemptAt,
            LastStatusCode = r.LastStatusCode,
            FailureCode = r.FailureCode,
            FailureReason = r.FailureReason,
            CancelledAt = r.CancelledAt,
            CancellationReason = r.CancellationReason
        };
    }
}
