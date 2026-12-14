using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    // ================= A. EXPENSE CATEGORIES =================

    public class ExpenseCategoryDto
    {
        public int Id { get; set; }
        public string CategoryCode { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string ExpenseType { get; set; } = "OTHER";
        public bool IsSystemDefined { get; set; }
        public bool IsActive { get; set; }
        public bool RequiresReceipt { get; set; }
        public bool RequiresApproval { get; set; }
        public decimal? DefaultApprovalLimit { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class SaveExpenseCategoryDto
    {
        [Required]
        [MaxLength(64)]
        public string CategoryCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        public string CategoryName { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? Description { get; set; }

        [Required]
        [MaxLength(32)]
        public string ExpenseType { get; set; } = "OTHER"; // FUEL, TOLL, PARKING, LOADING, FOOD, ACCOMMODATION, MAINTENANCE, DRIVER, OTHER

        public bool IsActive { get; set; } = true;
        public bool RequiresReceipt { get; set; }
        public bool RequiresApproval { get; set; } = true;

        [Range(0, 999999999)]
        public decimal? DefaultApprovalLimit { get; set; }
    }

    public class ToggleExpenseCategoryStatusDto
    {
        public bool IsActive { get; set; }
    }

    // ================= B. TRIP EXPENSES =================

    public class CreateTripExpenseDto
    {
        [Required]
        [Range(1, int.MaxValue)]
        public int TripId { get; set; }

        public int? DriverId { get; set; }
        public int? VehicleId { get; set; }
        public int? BranchId { get; set; }
        public int? ExpenseCategoryId { get; set; }

        [MaxLength(32)]
        public string? ExpenseCategory { get; set; }

        public DateTime? ExpenseDate { get; set; }

        [MaxLength(300)]
        public string? Description { get; set; }

        [Required]
        [Range(0.01, 999999999)]
        public decimal Amount { get; set; }

        [Range(0, 999999999)]
        public decimal TaxAmount { get; set; }

        [MaxLength(16)]
        public string? CurrencyCode { get; set; }

        [Required]
        [MaxLength(32)]
        public string PaymentMode { get; set; } = "CASH"; // CASH, UPI, CARD, BANK_TRANSFER, PETRO_CARD, ADVANCE

        [Required]
        [MaxLength(32)]
        public string PaidBy { get; set; } = "DRIVER"; // DRIVER, COMPANY

        [MaxLength(150)]
        public string? VendorName { get; set; }

        [MaxLength(120)]
        public string? ReferenceNumber { get; set; }

        [MaxLength(120)]
        public string? ReceiptNumber { get; set; }

        public int? ReceiptDocumentId { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public bool SubmitImmediately { get; set; } = false;
    }

    public class UpdateTripExpenseDto : CreateTripExpenseDto
    {
    }

    public class TripExpenseDetailDto
    {
        public int Id { get; set; }
        public string ExpenseNumber { get; set; } = string.Empty;
        public int TripId { get; set; }
        public string TripNumber { get; set; } = string.Empty;
        public int? DriverId { get; set; }
        public string? DriverName { get; set; }
        public int? VehicleId { get; set; }
        public string? VehicleNumber { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public int? ExpenseCategoryId { get; set; }
        public string? CategoryName { get; set; }
        public string ExpenseCategory { get; set; } = string.Empty;
        public DateTime ExpenseDate { get; set; }
        public string? Description { get; set; }
        public decimal Amount { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal TotalAmount { get; set; }
        public string CurrencyCode { get; set; } = "INR";
        public string PaymentMode { get; set; } = "CASH";
        public string PaidBy { get; set; } = "DRIVER";
        public string? VendorName { get; set; }
        public string? ReferenceNumber { get; set; }
        public string? ReceiptNumber { get; set; }
        public int? ReceiptDocumentId { get; set; }
        public string ApprovalStatus { get; set; } = string.Empty;
        public string SettlementStatus { get; set; } = string.Empty;
        public int? ActiveSettlementId { get; set; }
        public string? SubmittedBy { get; set; }
        public DateTime? SubmittedAt { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? RejectedBy { get; set; }
        public DateTime? RejectedAt { get; set; }
        public string? RejectionReason { get; set; }
        public string? Remarks { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class ExpenseApprovalHistoryDto
    {
        public int Id { get; set; }
        public int ExpenseId { get; set; }
        public string Action { get; set; } = string.Empty;
        public string? PreviousStatus { get; set; }
        public string? NewStatus { get; set; }
        public string ActionBy { get; set; } = string.Empty;
        public DateTime ActionAt { get; set; }
        public string? Comments { get; set; }
        public string? Remarks { get; set; }
    }

    public class ExpenseStatisticsDto
    {
        public int TotalCount { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal ApprovedAmount { get; set; }
        public decimal PendingApprovalAmount { get; set; }
        public decimal RejectedAmount { get; set; }
        public decimal DraftAmount { get; set; }
        public decimal DriverPaidAmount { get; set; }
        public decimal CompanyPaidAmount { get; set; }
        public List<ExpenseCategoryReportDto> ByCategory { get; set; } = new();
    }
}
