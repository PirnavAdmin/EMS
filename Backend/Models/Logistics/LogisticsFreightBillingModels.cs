using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_invoice_items")]
    public class LogisticsInvoiceItem : LogisticsSoftDeletableEntity
    {
        public int InvoiceId { get; set; }

        [Required]
        [MaxLength(300)]
        public string Description { get; set; } = string.Empty;

        [Required]
        [MaxLength(32)]
        public string ChargeType { get; set; } = "FREIGHT"; // FREIGHT, LOADING, UNLOADING, DETENTION, HANDLING, PACKAGING, OTHER

        public int? ShipmentId { get; set; }
        public int? TripId { get; set; }

        public decimal Quantity { get; set; } = 1m;

        [MaxLength(32)]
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

        public LogisticsInvoice? Invoice { get; set; }
        public LogisticsShipment? Shipment { get; set; }
        public LogisticsTrip? Trip { get; set; }
    }

    [Table("logistics_customer_payments")]
    public class LogisticsCustomerPayment : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string ReceiptNumber { get; set; } = string.Empty;

        public int CustomerId { get; set; }
        public int? BranchId { get; set; }
        public DateTime PaymentDate { get; set; } = DateTime.UtcNow;

        [Required]
        [MaxLength(32)]
        public string PaymentMethod { get; set; } = "BANK_TRANSFER"; // BANK_TRANSFER, UPI, CHEQUE, CASH, CARD, NEFT, RTGS

        [MaxLength(120)]
        public string? TransactionReference { get; set; }

        [MaxLength(150)]
        public string? BankName { get; set; }

        public decimal AmountReceived { get; set; }
        public decimal AllocatedAmount { get; set; }
        public decimal UnallocatedAmount { get; set; }

        [Required]
        [MaxLength(32)]
        public string Status { get; set; } = "POSTED"; // DRAFT, POSTED, PARTIALLY_ALLOCATED, ALLOCATED, REVERSED

        [MaxLength(500)]
        public string? Remarks { get; set; }

        [MaxLength(500)]
        public string? ReversalReason { get; set; }

        public DateTime? ReversedAt { get; set; }

        [MaxLength(150)]
        public string? ReversedBy { get; set; }

        public LogisticsCustomer? Customer { get; set; }
        public ICollection<LogisticsCustomerPaymentAllocation> Allocations { get; set; } = new List<LogisticsCustomerPaymentAllocation>();
    }

    [Table("logistics_customer_payment_allocations")]
    public class LogisticsCustomerPaymentAllocation : LogisticsBaseEntity
    {
        public int CustomerPaymentId { get; set; }
        public int InvoiceId { get; set; }
        public decimal AllocatedAmount { get; set; }
        public DateTime AllocationDate { get; set; } = DateTime.UtcNow;
        public int? LinkedInvoicePaymentId { get; set; }
        public bool IsReversed { get; set; }
        public DateTime? ReversedAt { get; set; }

        [MaxLength(150)]
        public string? ReversedBy { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public LogisticsCustomerPayment? CustomerPayment { get; set; }
        public LogisticsInvoice? Invoice { get; set; }
    }

    [Table("logistics_transporter_payments")]
    public class LogisticsTransporterPayment : LogisticsSoftDeletableEntity
    {
        [Required]
        [MaxLength(64)]
        public string VoucherNumber { get; set; } = string.Empty;

        public int TransporterId { get; set; }
        public int? BranchId { get; set; }
        public DateTime PaymentDate { get; set; } = DateTime.UtcNow;

        [Required]
        [MaxLength(32)]
        public string PaymentMethod { get; set; } = "BANK_TRANSFER";

        [MaxLength(120)]
        public string? TransactionReference { get; set; }

        [MaxLength(150)]
        public string? BankName { get; set; }

        public decimal AmountPaid { get; set; }
        public decimal AllocatedAmount { get; set; }
        public decimal UnallocatedAmount { get; set; }

        [Required]
        [MaxLength(32)]
        public string Status { get; set; } = "POSTED"; // POSTED, PARTIALLY_ALLOCATED, ALLOCATED, REVERSED

        [MaxLength(500)]
        public string? Remarks { get; set; }

        [MaxLength(500)]
        public string? ReversalReason { get; set; }

        public DateTime? ReversedAt { get; set; }

        [MaxLength(150)]
        public string? ReversedBy { get; set; }

        public Transporter? Transporter { get; set; }
        public ICollection<LogisticsTransporterPaymentAllocation> Allocations { get; set; } = new List<LogisticsTransporterPaymentAllocation>();
    }

    [Table("logistics_transporter_payment_allocations")]
    public class LogisticsTransporterPaymentAllocation : LogisticsBaseEntity
    {
        public int TransporterPaymentId { get; set; }
        public int TransporterBillId { get; set; }
        public decimal AllocatedAmount { get; set; }
        public DateTime AllocationDate { get; set; } = DateTime.UtcNow;
        public bool IsReversed { get; set; }
        public DateTime? ReversedAt { get; set; }

        [MaxLength(150)]
        public string? ReversedBy { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public LogisticsTransporterPayment? TransporterPayment { get; set; }
        public TransporterSettlement? TransporterBill { get; set; }
    }

    [Table("logistics_billing_audit_logs")]
    public class LogisticsBillingAuditLog : LogisticsBaseEntity
    {
        [Required]
        [MaxLength(64)]
        public string EntityType { get; set; } = string.Empty; // INVOICE, TRANSPORTER_BILL, CUSTOMER_PAYMENT, TRANSPORTER_PAYMENT, CREDIT_NOTE, DEBIT_NOTE

        public int EntityId { get; set; }

        [MaxLength(64)]
        public string? EntityNumber { get; set; }

        [Required]
        [MaxLength(64)]
        public string Action { get; set; } = string.Empty; // CREATED, UPDATED, SUBMITTED, APPROVED, REJECTED, POSTED, CANCELLED, ALLOCATED, REVERSED, DELETED

        [MaxLength(32)]
        public string? PreviousStatus { get; set; }

        [MaxLength(32)]
        public string? NewStatus { get; set; }

        [Required]
        [MaxLength(150)]
        public string Actor { get; set; } = string.Empty;

        public DateTime OccurredAt { get; set; } = DateTime.UtcNow;

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public string? PayloadJson { get; set; }
    }
}
