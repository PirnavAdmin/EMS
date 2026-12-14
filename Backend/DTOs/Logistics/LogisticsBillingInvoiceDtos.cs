using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class LogisticsInvoiceItemDto
    {
        public int Id { get; set; }
        public int InvoiceId { get; set; }
        public string Description { get; set; } = string.Empty;
        public string ChargeType { get; set; } = "FREIGHT";
        public int? ShipmentId { get; set; }
        public string? ShipmentNumber { get; set; }
        public int? TripId { get; set; }
        public string? TripNumber { get; set; }
        public decimal Quantity { get; set; }
        public string Unit { get; set; } = "TRIP";
        public decimal Rate { get; set; }
        public int? TaxConfigId { get; set; }
        public decimal TaxRate { get; set; }
        public decimal CgstRate { get; set; }
        public decimal SgstRate { get; set; }
        public decimal IgstRate { get; set; }
        public decimal TaxableAmount { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
        public decimal IgstAmount { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal TotalAmount { get; set; }
    }

    public class SaveInvoiceItemDto
    {
        [Required]
        [MaxLength(300)]
        public string Description { get; set; } = string.Empty;

        [Required]
        [MaxLength(32)]
        public string ChargeType { get; set; } = "FREIGHT"; // FREIGHT, LOADING, UNLOADING, DETENTION, HANDLING, PACKAGING, OTHER

        public int? ShipmentId { get; set; }
        public int? TripId { get; set; }

        [Range(0.001, 99999999)]
        public decimal Quantity { get; set; } = 1m;

        [MaxLength(32)]
        public string Unit { get; set; } = "TRIP";

        [Range(0, 999999999)]
        public decimal Rate { get; set; }

        public int? TaxConfigId { get; set; }

        [Range(0, 100)]
        public decimal? TaxRate { get; set; }
    }

    public class CreateLogisticsInvoiceDto
    {
        [Required]
        [Range(1, int.MaxValue)]
        public int CustomerId { get; set; }

        public int? BranchId { get; set; }
        public DateTime? InvoiceDate { get; set; }
        public DateTime? DueDate { get; set; }

        [MaxLength(500)]
        public string? BillingAddress { get; set; }

        [MaxLength(64)]
        public string? GSTIN { get; set; }

        [MaxLength(64)]
        public string? CompanyGstin { get; set; }

        [MaxLength(32)]
        public string? GstSupplyType { get; set; } = "INTRA_STATE"; // INTRA_STATE or INTER_STATE

        public int? ShipmentId { get; set; }
        public int? TripId { get; set; }
        public int? BookingId { get; set; }

        [MaxLength(80)]
        public string? LRNumber { get; set; }

        [MaxLength(80)]
        public string? PurchaseOrderNumber { get; set; }

        [MaxLength(120)]
        public string? PaymentTerms { get; set; }

        [Range(0, 999999999)]
        public decimal DiscountAmount { get; set; }

        [MaxLength(16)]
        public string? Currency { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public bool SubmitImmediately { get; set; } = false;

        public List<SaveInvoiceItemDto> Items { get; set; } = new();
    }

    public class UpdateLogisticsInvoiceDto
    {
        [Required]
        [Range(1, int.MaxValue)]
        public int CustomerId { get; set; }

        public int? BranchId { get; set; }
        public DateTime InvoiceDate { get; set; }
        public DateTime? DueDate { get; set; }

        [MaxLength(500)]
        public string? BillingAddress { get; set; }

        [MaxLength(64)]
        public string? GSTIN { get; set; }

        [MaxLength(64)]
        public string? CompanyGstin { get; set; }

        [MaxLength(32)]
        public string? GstSupplyType { get; set; } = "INTRA_STATE";

        public int? ShipmentId { get; set; }
        public int? TripId { get; set; }
        public int? BookingId { get; set; }

        [MaxLength(80)]
        public string? LRNumber { get; set; }

        [MaxLength(80)]
        public string? PurchaseOrderNumber { get; set; }

        [MaxLength(120)]
        public string? PaymentTerms { get; set; }

        [Range(0, 999999999)]
        public decimal DiscountAmount { get; set; }

        [MaxLength(16)]
        public string? Currency { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public List<SaveInvoiceItemDto>? Items { get; set; }
    }

    public class LogisticsInvoiceListDto
    {
        public int Id { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public int CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public DateTime InvoiceDate { get; set; }
        public DateTime? DueDate { get; set; }
        public string? BillingAddress { get; set; }
        public string? GSTIN { get; set; }
        public int? ShipmentId { get; set; }
        public string? ShipmentNumber { get; set; }
        public int? TripId { get; set; }
        public string? TripNumber { get; set; }
        public string? LRNumber { get; set; }
        public string? PurchaseOrderNumber { get; set; }
        public string? PaymentTerms { get; set; }
        public decimal SubTotal { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal TaxableAmount { get; set; }
        public decimal CGST { get; set; }
        public decimal SGST { get; set; }
        public decimal IGST { get; set; }
        public decimal TotalTax { get; set; }
        public decimal GrandTotal { get; set; }
        public decimal NetAmount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal OutstandingAmount { get; set; }
        public string Currency { get; set; } = "INR";
        public string InvoiceStatus { get; set; } = string.Empty;
        public string PaymentStatus { get; set; } = string.Empty;
        public string? Remarks { get; set; }
    }

    public class LogisticsInvoiceDetailDto : LogisticsInvoiceListDto
    {
        public string? CompanyGstin { get; set; }
        public string GstSupplyType { get; set; } = "INTRA_STATE";
        public int? BookingId { get; set; }
        public decimal CreditAdjustmentAmount { get; set; }
        public decimal DebitAdjustmentAmount { get; set; }
        public string? RejectionReason { get; set; }
        public string? CancellationReason { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? SubmittedAt { get; set; }
        public string? SubmittedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? PostedAt { get; set; }
        public string? PostedBy { get; set; }
        public DateTime? CancelledAt { get; set; }
        public string? CancelledBy { get; set; }
        public List<LogisticsInvoiceItemDto> Items { get; set; } = new();
        public List<BillingNoteDto> Adjustments { get; set; } = new();
    }
}
