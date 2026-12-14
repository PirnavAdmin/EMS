using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class LogisticsExpenseQueryDto : IValidatableObject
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

        public int? BranchId { get; set; }
        public int? TripId { get; set; }
        public int? DriverId { get; set; }
        public int? VehicleId { get; set; }

        [MaxLength(32)]
        public string? Status { get; set; }

        [MaxLength(32)]
        public string? Category { get; set; }

        [MaxLength(16)]
        public string? Export { get; set; } // excel, csv, pdf

        [BindNever]
        [JsonIgnore]
        public bool IsDescending =>
            !string.Equals(SortOrder?.Trim(), "asc", StringComparison.OrdinalIgnoreCase);

        [BindNever]
        [JsonIgnore]
        public DateTime? EffectiveFromUtc => FromDate?.Date;

        [BindNever]
        [JsonIgnore]
        public DateTime? EffectiveToExclusiveUtc => ToDate?.Date.AddDays(1);

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Page < 1)
                yield return new ValidationResult("Page must be at least 1.", new[] { nameof(Page) });

            if (PageSize < 1 || PageSize > MaxPageSize)
                yield return new ValidationResult($"PageSize must be between 1 and {MaxPageSize}.", new[] { nameof(PageSize) });

            if (FromDate.HasValue && ToDate.HasValue && FromDate.Value.Date > ToDate.Value.Date)
                yield return new ValidationResult("FromDate cannot be greater than ToDate.", new[] { nameof(FromDate), nameof(ToDate) });

            if (BranchId.HasValue && BranchId.Value <= 0)
                yield return new ValidationResult("BranchId must be a positive integer.", new[] { nameof(BranchId) });

            if (TripId.HasValue && TripId.Value <= 0)
                yield return new ValidationResult("TripId must be a positive integer.", new[] { nameof(TripId) });

            if (DriverId.HasValue && DriverId.Value <= 0)
                yield return new ValidationResult("DriverId must be a positive integer.", new[] { nameof(DriverId) });

            if (VehicleId.HasValue && VehicleId.Value <= 0)
                yield return new ValidationResult("VehicleId must be a positive integer.", new[] { nameof(VehicleId) });

            if (!string.IsNullOrWhiteSpace(SortOrder))
            {
                var dir = SortOrder.Trim().ToLowerInvariant();
                if (dir != "asc" && dir != "desc")
                    yield return new ValidationResult("SortOrder must be 'asc' or 'desc'.", new[] { nameof(SortOrder) });
            }

            if (!string.IsNullOrWhiteSpace(Export))
            {
                var exp = Export.Trim().ToLowerInvariant();
                if (exp != "excel" && exp != "xlsx" && exp != "csv" && exp != "pdf")
                    yield return new ValidationResult("Export must be 'excel', 'csv', or 'pdf'.", new[] { nameof(Export) });
            }
        }
    }

    public class ExpensePaginationMetaDto
    {
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalRecords { get; set; }
        public int TotalPages { get; set; }
    }

    public class ExpensePagedResponseDto<T>
    {
        public bool Success { get; set; } = true;
        public string Message { get; set; } = "Success";
        public List<T> Data { get; set; } = new();
        public ExpensePaginationMetaDto Pagination { get; set; } = new();
    }

    public class ExpenseApiResponseDto<T>
    {
        public bool Success { get; set; } = true;
        public string Message { get; set; } = "Success";
        public T? Data { get; set; }
    }

    public class ExpenseWorkflowActionDto
    {
        [MaxLength(500)]
        public string? Comments { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        [MaxLength(500)]
        public string? Reason { get; set; }
    }

    public class ExpenseAttachmentDto
    {
        public int FileId { get; set; }
        public string FileName { get; set; } = string.Empty;
        public string MimeType { get; set; } = string.Empty;
        public long FileSize { get; set; }
        public string FileCategory { get; set; } = string.Empty;
        public string UploadedBy { get; set; } = string.Empty;
        public DateTime UploadedDate { get; set; }
    }

    public sealed class ExpenseExportResult
    {
        public byte[] Content { get; init; } = Array.Empty<byte>();
        public string ContentType { get; init; } = string.Empty;
        public string FileName { get; init; } = string.Empty;
    }
}
