using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class LogisticsBillingQueryDto : IValidatableObject
    {
        public const int DefaultPageSize = 20;
        public const int MaxPageSize = 100;

        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = DefaultPageSize;

        [MaxLength(150)]
        public string? Search { get; set; }

        [MaxLength(64)]
        public string? SortBy { get; set; }

        [MaxLength(8)]
        public string? SortOrder { get; set; } = "desc";

        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }

        [MaxLength(32)]
        public string? Status { get; set; }

        [MaxLength(32)]
        public string? PaymentStatus { get; set; }

        public int? BranchId { get; set; }
        public int? CustomerId { get; set; }
        public int? TransporterId { get; set; }

        [MaxLength(16)]
        public string? FinancialYear { get; set; }

        [MaxLength(16)]
        public string? Export { get; set; }

        [BindNever]
        [JsonIgnore]
        public bool IsDescending =>
            !string.Equals(SortOrder?.Trim(), "asc", StringComparison.OrdinalIgnoreCase);

        [BindNever]
        [JsonIgnore]
        public DateTime? EffectiveFromUtc
        {
            get
            {
                if (FromDate.HasValue) return FromDate.Value.Date;
                if (TryParseFinancialYear(FinancialYear, out var fyStart, out _)) return fyStart;
                return null;
            }
        }

        [BindNever]
        [JsonIgnore]
        public DateTime? EffectiveToExclusiveUtc
        {
            get
            {
                if (ToDate.HasValue) return ToDate.Value.Date.AddDays(1);
                if (TryParseFinancialYear(FinancialYear, out _, out var fyEndExclusive)) return fyEndExclusive;
                return null;
            }
        }

        public static bool TryParseFinancialYear(string? fy, out DateTime startUtc, out DateTime endExclusiveUtc)
        {
            startUtc = default;
            endExclusiveUtc = default;
            if (string.IsNullOrWhiteSpace(fy)) return false;

            var cleaned = fy.Trim().ToUpperInvariant().Replace("FY", string.Empty).Trim();
            var parts = cleaned.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && int.TryParse(parts[0], out int startYear))
            {
                if (startYear < 100) startYear += 2000;
                int endYear = parts[1].Length == 2 && int.TryParse(parts[1], out int shortEnd)
                    ? (startYear / 100) * 100 + shortEnd
                    : (int.TryParse(parts[1], out int fullEnd) ? fullEnd : startYear + 1);

                if (startYear >= 2000 && startYear <= 2100 && endYear == startYear + 1)
                {
                    startUtc = new DateTime(startYear, 4, 1);
                    endExclusiveUtc = new DateTime(endYear, 4, 1);
                    return true;
                }
            }

            if (parts.Length == 1 && int.TryParse(parts[0], out int singleYear) && singleYear >= 2000 && singleYear <= 2100)
            {
                startUtc = new DateTime(singleYear, 4, 1);
                endExclusiveUtc = new DateTime(singleYear + 1, 4, 1);
                return true;
            }

            return false;
        }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Page < 1)
                yield return new ValidationResult("Page must be at least 1.", new[] { nameof(Page) });

            if (PageSize < 1 || PageSize > MaxPageSize)
                yield return new ValidationResult($"PageSize must be between 1 and {MaxPageSize}.", new[] { nameof(PageSize) });

            if (FromDate.HasValue && ToDate.HasValue && FromDate.Value.Date > ToDate.Value.Date)
                yield return new ValidationResult("FromDate cannot be greater than ToDate.", new[] { nameof(FromDate), nameof(ToDate) });

            if (!string.IsNullOrWhiteSpace(FinancialYear) && !TryParseFinancialYear(FinancialYear, out _, out _))
                yield return new ValidationResult("FinancialYear must be formatted like '2025-2026' or '2025-26'.", new[] { nameof(FinancialYear) });

            if (BranchId.HasValue && BranchId.Value <= 0)
                yield return new ValidationResult("BranchId must be a positive integer.", new[] { nameof(BranchId) });

            if (CustomerId.HasValue && CustomerId.Value <= 0)
                yield return new ValidationResult("CustomerId must be a positive integer.", new[] { nameof(CustomerId) });

            if (TransporterId.HasValue && TransporterId.Value <= 0)
                yield return new ValidationResult("TransporterId must be a positive integer.", new[] { nameof(TransporterId) });

            if (!string.IsNullOrWhiteSpace(SortOrder))
            {
                var dir = SortOrder.Trim().ToLowerInvariant();
                if (dir != "asc" && dir != "desc")
                    yield return new ValidationResult("SortOrder must be 'asc' or 'desc'.", new[] { nameof(SortOrder) });
            }

            if (!string.IsNullOrWhiteSpace(Export))
            {
                var exp = Export.Trim().ToLowerInvariant();
                if (exp != "excel" && exp != "xlsx" && exp != "pdf")
                    yield return new ValidationResult("Export format must be 'excel' or 'pdf'.", new[] { nameof(Export) });
            }
        }
    }

    public class BillingPaginationDto
    {
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalRecords { get; set; }
        public int TotalPages { get; set; }
    }

    public class LogisticsBillingPagedResponseDto<T>
    {
        public bool Success { get; set; } = true;
        public string Message { get; set; } = "Records retrieved successfully";
        public List<T> Data { get; set; } = new();
        public BillingPaginationDto Pagination { get; set; } = new();
    }

    public class LogisticsBillingApiResponseDto<T>
    {
        public bool Success { get; set; } = true;
        public string Message { get; set; } = "Success";
        public T? Data { get; set; }
    }

    public class BillingWorkflowActionDto
    {
        [MaxLength(500)]
        public string? Remarks { get; set; }

        [MaxLength(500)]
        public string? Reason { get; set; }
    }

    public class LogisticsBillingAuditHistoryDto
    {
        public int Id { get; set; }
        public string EntityType { get; set; } = string.Empty;
        public int EntityId { get; set; }
        public string? EntityNumber { get; set; }
        public string Action { get; set; } = string.Empty;
        public string? PreviousStatus { get; set; }
        public string? NewStatus { get; set; }
        public string Actor { get; set; } = string.Empty;
        public DateTime OccurredAt { get; set; }
        public string? Remarks { get; set; }
        public string? PayloadJson { get; set; }
    }

    public sealed class LogisticsBillingExportResult
    {
        public byte[] Content { get; init; } = Array.Empty<byte>();
        public string ContentType { get; init; } = string.Empty;
        public string FileName { get; init; } = string.Empty;
    }
}
