using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_trip_expenses")]
    public class TripExpense : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string ExpenseCode { get; set; } = string.Empty;

        public int TripId { get; set; }
        public int? VehicleId { get; set; }
        public int? DriverProfileId { get; set; }
        public int? BranchId { get; set; }
        public int? ExpenseCategoryId { get; set; }

        public DateTime ExpenseDate { get; set; } = DateTime.UtcNow;

        [Required]
        [MaxLength(32)]
        public string ExpenseCategory { get; set; } = "OTHER"; // FUEL, TOLL, PARKING, LOADING, FOOD, ACCOMMODATION, MAINTENANCE, DRIVER, OTHER

        [MaxLength(300)]
        public string? Description { get; set; }

        public decimal BaseAmount { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal Amount { get; set; } // TotalAmount = BaseAmount + TaxAmount (also preserved for #1013 Reports)

        [MaxLength(16)]
        public string CurrencyCode { get; set; } = "INR";

        [MaxLength(32)]
        public string PaymentMode { get; set; } = "CASH"; // CASH, UPI, CARD, BANK_TRANSFER, PETRO_CARD, ADVANCE

        [MaxLength(32)]
        public string PaidBy { get; set; } = "DRIVER"; // DRIVER, COMPANY

        [Required]
        [MaxLength(32)]
        public string ApprovalStatus { get; set; } = "APPROVED"; // DRAFT, SUBMITTED, APPROVED, REJECTED, CANCELLED

        [Required]
        [MaxLength(32)]
        public string SettlementStatus { get; set; } = "UNSETTLED"; // UNSETTLED, INCLUDED_IN_SETTLEMENT, SETTLED

        public int? ActiveSettlementId { get; set; }

        [MaxLength(120)]
        public string? SourceReferenceKey { get; set; }

        public int? FuelLogId { get; set; }
        public int? MaintenanceId { get; set; }

        [MaxLength(150)]
        public string? VendorName { get; set; }

        [MaxLength(120)]
        public string? ReceiptNumber { get; set; }

        [MaxLength(120)]
        public string? ReferenceNumber { get; set; }

        public int? ReceiptDocumentId { get; set; }

        public bool IsVoid { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        [MaxLength(150)]
        public string? SubmittedBy { get; set; }
        public DateTime? SubmittedAt { get; set; }

        [MaxLength(150)]
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }

        [MaxLength(150)]
        public string? RejectedBy { get; set; }
        public DateTime? RejectedAt { get; set; }

        [MaxLength(500)]
        public string? RejectionReason { get; set; }

        public LogisticsTrip? Trip { get; set; }
        public LogisticsExpenseCategory? Category { get; set; }
    }

    [Table("logistics_invoices")]
    public class LogisticsInvoice : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string InvoiceNumber { get; set; } = string.Empty;

        public DateTime InvoiceDate { get; set; } = DateTime.UtcNow;
        public DateTime? DueDate { get; set; }

        public int CustomerId { get; set; }
        public int? ShipmentId { get; set; }
        public int? TripId { get; set; }
        public int? BookingId { get; set; }
        public int? BranchId { get; set; }

        public decimal SubTotal { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal TotalAmount { get; set; }

        public decimal TaxableAmount { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
        public decimal IgstAmount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal OutstandingAmount { get; set; }

        [MaxLength(16)]
        public string Currency { get; set; } = "INR";

        [MaxLength(500)]
        public string? BillingAddress { get; set; }

        [MaxLength(64)]
        public string? CustomerGstin { get; set; }

        [MaxLength(64)]
        public string? CompanyGstin { get; set; }

        [MaxLength(80)]
        public string? LRNumber { get; set; }

        [MaxLength(80)]
        public string? PurchaseOrderNumber { get; set; }

        [MaxLength(120)]
        public string? PaymentTerms { get; set; }

        [MaxLength(32)]
        public string GstSupplyType { get; set; } = "INTRA_STATE"; // INTRA_STATE, INTER_STATE

        [Required]
        [MaxLength(32)]
        public string InvoiceStatus { get; set; } = "DRAFT"; // DRAFT, SUBMITTED, APPROVED, REJECTED, POSTED, ISSUED, PARTIALLY_PAID, PAID, OVERDUE, CANCELLED, VOID

        [Required]
        [MaxLength(32)]
        public string PaymentStatus { get; set; } = "UNPAID"; // UNPAID, PARTIAL, PAID, OVERDUE, CANCELLED, VOID

        [MaxLength(500)]
        public string? Notes { get; set; }

        [MaxLength(500)]
        public string? RejectionReason { get; set; }

        [MaxLength(500)]
        public string? CancellationReason { get; set; }

        public DateTime? SubmittedAt { get; set; }
        [MaxLength(150)]
        public string? SubmittedBy { get; set; }

        public DateTime? ApprovedAt { get; set; }
        [MaxLength(150)]
        public string? ApprovedBy { get; set; }

        public DateTime? PostedAt { get; set; }
        [MaxLength(150)]
        public string? PostedBy { get; set; }

        public DateTime? CancelledAt { get; set; }
        [MaxLength(150)]
        public string? CancelledBy { get; set; }

        public LogisticsCustomer? Customer { get; set; }
        public LogisticsShipment? Shipment { get; set; }
        public LogisticsTrip? Trip { get; set; }
        public ICollection<LogisticsInvoiceItem> Items { get; set; } = new List<LogisticsInvoiceItem>();
        public ICollection<LogisticsInvoicePayment> Payments { get; set; } = new List<LogisticsInvoicePayment>();
        public ICollection<LogisticsInvoiceAdjustment> Adjustments { get; set; } = new List<LogisticsInvoiceAdjustment>();
    }

    [Table("logistics_invoice_payments")]
    public class LogisticsInvoicePayment : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string PaymentReference { get; set; } = string.Empty;

        public int InvoiceId { get; set; }
        public int CustomerId { get; set; }
        public DateTime PaymentDate { get; set; } = DateTime.UtcNow;
        public decimal Amount { get; set; }

        [MaxLength(32)]
        public string PaymentMethod { get; set; } = "BANK_TRANSFER"; // BANK_TRANSFER, UPI, CHEQUE, CASH, CARD

        [Required]
        [MaxLength(32)]
        public string PaymentStatus { get; set; } = "SETTLED"; // PENDING, SETTLED, BOUNCED, CANCELLED, VOID

        [MaxLength(120)]
        public string? ExternalTransactionRef { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public LogisticsInvoice? Invoice { get; set; }
    }

    [Table("logistics_invoice_adjustments")]
    public class LogisticsInvoiceAdjustment : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string AdjustmentNumber { get; set; } = string.Empty;

        public int InvoiceId { get; set; }
        public int? CustomerId { get; set; }
        public int? BranchId { get; set; }

        [Required]
        [MaxLength(32)]
        public string AdjustmentType { get; set; } = "CREDIT_NOTE"; // CREDIT_NOTE, DEBIT_NOTE, DISCOUNT, WRITE_OFF

        public DateTime AdjustmentDate { get; set; } = DateTime.UtcNow;
        public decimal SubTotal { get; set; }
        public decimal TaxRate { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
        public decimal IgstAmount { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal Amount { get; set; }

        [Required]
        [MaxLength(32)]
        public string ApprovalStatus { get; set; } = "APPROVED"; // PENDING, APPROVED_UNPOSTED, APPROVED, REJECTED, VOID

        [Required]
        [MaxLength(32)]
        public string WorkflowStatus { get; set; } = "POSTED"; // DRAFT, SUBMITTED, APPROVED, POSTED, REJECTED, CANCELLED

        [MaxLength(500)]
        public string? Reason { get; set; }

        [MaxLength(500)]
        public string? RejectionReason { get; set; }

        public DateTime? SubmittedAt { get; set; }
        [MaxLength(150)]
        public string? SubmittedBy { get; set; }

        public DateTime? ApprovedAt { get; set; }
        [MaxLength(150)]
        public string? ApprovedBy { get; set; }

        public DateTime? PostedAt { get; set; }
        [MaxLength(150)]
        public string? PostedBy { get; set; }

        public LogisticsInvoice? Invoice { get; set; }
    }

    [Table("logistics_transporter_settlements")]
    public class TransporterSettlement : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string SettlementNumber { get; set; } = string.Empty;

        public int TransporterId { get; set; }
        public int? TripId { get; set; }
        public int? ShipmentId { get; set; }
        public int? VehicleId { get; set; }
        public int? DriverProfileId { get; set; }
        public int? BranchId { get; set; }

        [MaxLength(80)]
        public string? LRNumber { get; set; }

        public DateTime SettlementDate { get; set; } = DateTime.UtcNow;
        public DateTime? DueDate { get; set; }
        public decimal FreightAmount { get; set; }
        public decimal AdditionalCharges { get; set; }
        public decimal DeductionAmount { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal TotalPayable { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal OutstandingAmount { get; set; }

        [Required]
        [MaxLength(32)]
        public string Status { get; set; } = "PENDING"; // DRAFT, SUBMITTED, APPROVED, REJECTED, POSTED, PENDING, PARTIAL, SETTLED, CANCELLED, VOID

        [Required]
        [MaxLength(32)]
        public string ApprovalStatus { get; set; } = "POSTED"; // DRAFT, SUBMITTED, APPROVED, POSTED, REJECTED, CANCELLED

        [MaxLength(500)]
        public string? Notes { get; set; }

        [MaxLength(500)]
        public string? RejectionReason { get; set; }

        [MaxLength(500)]
        public string? CancellationReason { get; set; }

        public DateTime? SubmittedAt { get; set; }
        [MaxLength(150)]
        public string? SubmittedBy { get; set; }

        public DateTime? ApprovedAt { get; set; }
        [MaxLength(150)]
        public string? ApprovedBy { get; set; }

        public DateTime? PostedAt { get; set; }
        [MaxLength(150)]
        public string? PostedBy { get; set; }

        public DateTime? CancelledAt { get; set; }
        [MaxLength(150)]
        public string? CancelledBy { get; set; }

        public Transporter? Transporter { get; set; }
        public LogisticsTrip? Trip { get; set; }
        public LogisticsShipment? Shipment { get; set; }
        public Vehicle? Vehicle { get; set; }
        public DriverProfile? DriverProfile { get; set; }
    }
}
