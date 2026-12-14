using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class LogisticsDashboardFilterDto : IValidatableObject
    {
        public const int DefaultPageSize = 20;
        public const int MaxPageSize = 100;
        public const int MaxExportPageSize = 10_000;

        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public int? BranchId { get; set; }

        [MaxLength(32)]
        public string? TripStatus { get; set; }

        [MaxLength(32)]
        public string? DispatchStatus { get; set; }

        [MaxLength(32)]
        public string? DeliveryStatus { get; set; }

        public int? DriverId { get; set; }
        public int? VehicleId { get; set; }
        public int? CustomerId { get; set; }

        [MaxLength(150)]
        public string? Search { get; set; }

        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = DefaultPageSize;

        [BindNever]
        internal bool AllowExportPageSize { get; set; }

        [MaxLength(64)]
        public string? SortBy { get; set; }

        [MaxLength(8)]
        public string? SortDirection { get; set; } = "desc";

        [MaxLength(16)]
        public string? Format { get; set; } = "excel";

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (FromDate.HasValue && ToDate.HasValue && FromDate.Value.Date > ToDate.Value.Date)
            {
                yield return new ValidationResult(
                    "FromDate cannot be greater than ToDate.",
                    new[] { nameof(FromDate), nameof(ToDate) });
            }

            if (BranchId.HasValue && BranchId.Value <= 0)
                yield return new ValidationResult("BranchId must be a positive integer.", new[] { nameof(BranchId) });

            if (DriverId.HasValue && DriverId.Value <= 0)
                yield return new ValidationResult("DriverId must be a positive integer.", new[] { nameof(DriverId) });

            if (VehicleId.HasValue && VehicleId.Value <= 0)
                yield return new ValidationResult("VehicleId must be a positive integer.", new[] { nameof(VehicleId) });

            if (CustomerId.HasValue && CustomerId.Value <= 0)
                yield return new ValidationResult("CustomerId must be a positive integer.", new[] { nameof(CustomerId) });

            if (PageNumber < 1)
                yield return new ValidationResult("PageNumber must be at least 1.", new[] { nameof(PageNumber) });

            int maxAllowedPage = AllowExportPageSize ? MaxExportPageSize : MaxPageSize;
            if (PageSize < 1 || PageSize > maxAllowedPage)
            {
                yield return new ValidationResult(
                    $"PageSize must be between 1 and {maxAllowedPage}.",
                    new[] { nameof(PageSize) });
            }

            if (!string.IsNullOrWhiteSpace(SortDirection))
            {
                var dir = SortDirection.Trim().ToLowerInvariant();
                if (dir != "asc" && dir != "desc")
                {
                    yield return new ValidationResult(
                        "SortDirection must be 'asc' or 'desc'.",
                        new[] { nameof(SortDirection) });
                }
            }
        }
    }
}
