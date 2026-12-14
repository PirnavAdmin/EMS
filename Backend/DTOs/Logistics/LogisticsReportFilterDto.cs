using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class LogisticsReportFilterDto : IValidatableObject
    {
        public const int DefaultPageSize = 20;
        public const int MaxPageSize = 100;

        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public int? BranchId { get; set; }
        public int? LocationId { get; set; }
        public int? TransporterId { get; set; }
        public int? VehicleId { get; set; }
        public int? DriverId { get; set; }
        public int? CustomerId { get; set; }

        [MaxLength(32)]
        public string? ShipmentStatus { get; set; }

        [MaxLength(32)]
        public string? PaymentStatus { get; set; }

        [MaxLength(32)]
        public string? DeliveryStatus { get; set; }

        [MaxLength(150)]
        public string? Search { get; set; }

        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = DefaultPageSize;

        [MaxLength(64)]
        public string? SortBy { get; set; }

        [MaxLength(8)]
        public string? SortDirection { get; set; } = "desc";

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (FromDate.HasValue && ToDate.HasValue && FromDate.Value.Date > ToDate.Value.Date)
            {
                yield return new ValidationResult(
                    "FromDate cannot be greater than ToDate.",
                    new[] { nameof(FromDate), nameof(ToDate) });
            }

            if (BranchId.HasValue && BranchId.Value <= 0)
            {
                yield return new ValidationResult("BranchId must be a positive integer.", new[] { nameof(BranchId) });
            }

            if (LocationId.HasValue && LocationId.Value <= 0)
            {
                yield return new ValidationResult("LocationId must be a positive integer.", new[] { nameof(LocationId) });
            }

            if (TransporterId.HasValue && TransporterId.Value <= 0)
            {
                yield return new ValidationResult("TransporterId must be a positive integer.", new[] { nameof(TransporterId) });
            }

            if (VehicleId.HasValue && VehicleId.Value <= 0)
            {
                yield return new ValidationResult("VehicleId must be a positive integer.", new[] { nameof(VehicleId) });
            }

            if (DriverId.HasValue && DriverId.Value <= 0)
            {
                yield return new ValidationResult("DriverId must be a positive integer.", new[] { nameof(DriverId) });
            }

            if (CustomerId.HasValue && CustomerId.Value <= 0)
            {
                yield return new ValidationResult("CustomerId must be a positive integer.", new[] { nameof(CustomerId) });
            }

            if (PageNumber < 1)
            {
                yield return new ValidationResult("PageNumber must be at least 1.", new[] { nameof(PageNumber) });
            }

            if (PageSize < 1 || PageSize > MaxPageSize)
            {
                yield return new ValidationResult(
                    $"PageSize must be between 1 and {MaxPageSize}.",
                    new[] { nameof(PageSize) });
            }

            if (!string.IsNullOrWhiteSpace(SortDirection))
            {
                var dir = SortDirection.Trim().ToLowerInvariant();
                if (dir != "asc" && dir != "desc")
                {
                    yield return new ValidationResult(
                        "SortDirection must be either 'asc' or 'desc'.",
                        new[] { nameof(SortDirection) });
                }
            }
        }

        public bool IsDescending =>
            !string.Equals(SortDirection?.Trim(), "asc", StringComparison.OrdinalIgnoreCase);

        public DateTime? EffectiveFromUtc => FromDate?.Date;

        public DateTime? EffectiveToExclusiveUtc => ToDate?.Date.AddDays(1);
    }
}
