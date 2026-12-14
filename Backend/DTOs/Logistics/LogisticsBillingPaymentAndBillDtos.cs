using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    // ================= CUSTOMER PAYMENTS =================
    public class CustomerPaymentAllocationLineDto
    {
        [Required]
        [Range(1, int.MaxValue)]
        public int InvoiceId { get; set; }

        [Required]
        [Range(0.01, 999999999)]
        public decimal AllocatedAmount { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }
    }

    public class AllocateCustomerPaymentDto
    {
        [Required]
        [MinLength(1)]
        public List<CustomerPaymentAllocationLineDto> Allocations { get; set; } = new();
    }

    public class CreateCustomerPaymentDto
    {
        [Required]
        [Range(1, int.MaxValue)]
        public int CustomerId { get; set; }

        public int? BranchId { get; set; }
        public DateTime? PaymentDate { get; set; }

        [Required]
        [MaxLength(32)]
        public string PaymentMethod { get; set; } = "BANK_TRANSFER";

        [MaxLength(120)]
        public string? TransactionReference { get; set; }

        [MaxLength(150)]
        public string? BankName { get; set; }

        [Required]
        [Range(0.01, 999999999)]
        public decimal AmountReceived { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public bool SaveAsDraft { get; set; } = false;

        public List<CustomerPaymentAllocationLineDto> Allocations { get; set; } = new();
    }

    public class UpdateCustomerPaymentDto
    {
        public int? BranchId { get; set; }
        public DateTime PaymentDate { get; set; }

        [Required]
        [MaxLength(32)]
        public string PaymentMethod { get; set; } = "BANK_TRANSFER";

        [MaxLength(120)]
        public string? TransactionReference { get; set; }

        [MaxLength(150)]
        public string? BankName { get; set; }

        [Required]
        [Range(0.01, 999999999)]
        public decimal AmountReceived { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public bool PostImmediately { get; set; } = false;
    }

    public class CustomerPaymentAllocationDto
    {
        public int Id { get; set; }
        public int CustomerPaymentId { get; set; }
        public int InvoiceId { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public DateTime InvoiceDate { get; set; }
        public decimal InvoiceGrandTotal { get; set; }
        public decimal AllocatedAmount { get; set; }
        public DateTime AllocationDate { get; set; }
        public bool IsReversed { get; set; }
        public string? Notes { get; set; }
    }

    public class CustomerPaymentDto
    {
        public int Id { get; set; }
        public string ReceiptNumber { get; set; } = string.Empty;
        public int CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public DateTime PaymentDate { get; set; }
        public string PaymentMethod { get; set; } = string.Empty;
        public string? TransactionReference { get; set; }
        public string? BankName { get; set; }
        public decimal AmountReceived { get; set; }
        public decimal AllocatedAmount { get; set; }
        public decimal UnallocatedAmount { get; set; }
        public string Status { get; set; } = string.Empty;
        public string? Remarks { get; set; }
        public string? ReversalReason { get; set; }
        public DateTime? ReversedAt { get; set; }
        public string? ReversedBy { get; set; }
        public List<CustomerPaymentAllocationDto> Allocations { get; set; } = new();
    }

    // ================= TRANSPORTER BILLS =================
    public class CreateTransporterBillDto
    {
        [Required]
        [Range(1, int.MaxValue)]
        public int TransporterId { get; set; }

        public int? VehicleId { get; set; }
        public int? DriverId { get; set; }
        public int? TripId { get; set; }
        public int? ShipmentId { get; set; }
        public int? BranchId { get; set; }

        [MaxLength(80)]
        public string? LRNumber { get; set; }

        public DateTime? BillDate { get; set; }
        public DateTime? DueDate { get; set; }

        [Range(0, 999999999)]
        public decimal FreightAmount { get; set; }

        [Range(0, 999999999)]
        public decimal AdditionalCharges { get; set; }

        [Range(0, 999999999)]
        public decimal Deductions { get; set; }

        [Range(0, 100)]
        public decimal? TaxRate { get; set; }

        [Range(0, 999999999)]
        public decimal? TaxAmount { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public bool SubmitImmediately { get; set; } = false;
    }

    public class UpdateTransporterBillDto : CreateTransporterBillDto
    {
    }

    public class TransporterBillDto
    {
        public int Id { get; set; }
        public int TransporterId { get; set; }
        public string TransporterName { get; set; } = string.Empty;
        public int? VehicleId { get; set; }
        public string? VehicleNumber { get; set; }
        public int? DriverId { get; set; }
        public string? DriverName { get; set; }
        public int? TripId { get; set; }
        public string? TripNumber { get; set; }
        public int? ShipmentId { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string? LRNumber { get; set; }
        public string BillNumber { get; set; } = string.Empty;
        public DateTime BillDate { get; set; }
        public DateTime? DueDate { get; set; }
        public decimal FreightAmount { get; set; }
        public decimal AdditionalCharges { get; set; }
        public decimal Deductions { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal TotalPayable { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal OutstandingAmount { get; set; }
        public string Status { get; set; } = string.Empty;
        public string ApprovalStatus { get; set; } = string.Empty;
        public string? Notes { get; set; }
        public string? RejectionReason { get; set; }
        public string? CancellationReason { get; set; }
        public DateTime? SubmittedAt { get; set; }
        public string? SubmittedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? PostedAt { get; set; }
        public string? PostedBy { get; set; }
        public DateTime? CancelledAt { get; set; }
        public string? CancelledBy { get; set; }
    }

    // ================= TRANSPORTER PAYMENTS =================
    public class TransporterPaymentAllocationLineDto
    {
        [Required]
        [Range(1, int.MaxValue)]
        public int TransporterBillId { get; set; }

        [Required]
        [Range(0.01, 999999999)]
        public decimal AllocatedAmount { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }
    }

    public class AllocateTransporterPaymentDto
    {
        [Required]
        [MinLength(1)]
        public List<TransporterPaymentAllocationLineDto> Allocations { get; set; } = new();
    }

    public class CreateTransporterPaymentDto
    {
        [Required]
        [Range(1, int.MaxValue)]
        public int TransporterId { get; set; }

        public int? BranchId { get; set; }
        public DateTime? PaymentDate { get; set; }

        [Required]
        [MaxLength(32)]
        public string PaymentMethod { get; set; } = "BANK_TRANSFER";

        [MaxLength(120)]
        public string? TransactionReference { get; set; }

        [MaxLength(150)]
        public string? BankName { get; set; }

        [Required]
        [Range(0.01, 999999999)]
        public decimal AmountPaid { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public List<TransporterPaymentAllocationLineDto> Allocations { get; set; } = new();
    }

    public class TransporterPaymentAllocationDto
    {
        public int Id { get; set; }
        public int TransporterPaymentId { get; set; }
        public int TransporterBillId { get; set; }
        public string BillNumber { get; set; } = string.Empty;
        public DateTime BillDate { get; set; }
        public decimal BillTotalPayable { get; set; }
        public decimal AllocatedAmount { get; set; }
        public DateTime AllocationDate { get; set; }
        public bool IsReversed { get; set; }
        public string? Notes { get; set; }
    }

    public class TransporterPaymentDto
    {
        public int Id { get; set; }
        public string VoucherNumber { get; set; } = string.Empty;
        public int TransporterId { get; set; }
        public string TransporterName { get; set; } = string.Empty;
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public DateTime PaymentDate { get; set; }
        public string PaymentMethod { get; set; } = string.Empty;
        public string? TransactionReference { get; set; }
        public string? BankName { get; set; }
        public decimal AmountPaid { get; set; }
        public decimal AllocatedAmount { get; set; }
        public decimal UnallocatedAmount { get; set; }
        public string Status { get; set; } = string.Empty;
        public string? Remarks { get; set; }
        public string? ReversalReason { get; set; }
        public DateTime? ReversedAt { get; set; }
        public string? ReversedBy { get; set; }
        public List<TransporterPaymentAllocationDto> Allocations { get; set; } = new();
    }

    // ================= CREDIT & DEBIT NOTES =================
    public class CreateBillingNoteDto
    {
        [Required]
        [Range(1, int.MaxValue)]
        public int InvoiceId { get; set; }

        public DateTime? NoteDate { get; set; }

        [Required]
        [Range(0.01, 999999999)]
        public decimal SubTotal { get; set; }

        [Range(0, 100)]
        public decimal? TaxRate { get; set; }

        [Required]
        [MaxLength(500)]
        public string Reason { get; set; } = string.Empty;

        public bool SubmitImmediately { get; set; } = false;
    }

    public class BillingNoteDto
    {
        public int Id { get; set; }
        public string NoteNumber { get; set; } = string.Empty;
        public string NoteType { get; set; } = string.Empty; // CREDIT_NOTE, DEBIT_NOTE
        public int InvoiceId { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public int CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public int? BranchId { get; set; }
        public DateTime NoteDate { get; set; }
        public decimal SubTotal { get; set; }
        public decimal TaxRate { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
        public decimal IgstAmount { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal TotalAmount { get; set; }
        public string WorkflowStatus { get; set; } = string.Empty;
        public string ApprovalStatus { get; set; } = string.Empty;
        public string? Reason { get; set; }
        public DateTime? SubmittedAt { get; set; }
        public string? SubmittedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? PostedAt { get; set; }
        public string? PostedBy { get; set; }
    }

    // ================= RECEIVABLES, PAYABLES, STATEMENTS =================
    public class ReceivableInvoiceDto
    {
        public int InvoiceId { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public int CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public DateTime InvoiceDate { get; set; }
        public DateTime? DueDate { get; set; }
        public decimal NetAmount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal OutstandingAmount { get; set; }
        public int OverdueDays { get; set; }
        public string AgeingBucket { get; set; } = string.Empty;
        public string PaymentStatus { get; set; } = string.Empty;
    }

    public class CustomerStatementLineDto
    {
        public DateTime Date { get; set; }
        public string DocumentType { get; set; } = string.Empty;
        public string DocumentNumber { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public decimal Debit { get; set; }
        public decimal Credit { get; set; }
        public decimal RunningBalance { get; set; }
    }

    public class CustomerStatementDto
    {
        public int CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string? CustomerGstin { get; set; }
        public string Currency { get; set; } = "INR";
        public decimal TotalInvoiced { get; set; }
        public decimal TotalDebitNotes { get; set; }
        public decimal TotalCreditNotes { get; set; }
        public decimal TotalPayments { get; set; }
        public decimal ClosingBalance { get; set; }
        public List<CustomerStatementLineDto> Lines { get; set; } = new();
    }

    public class PayableBillDto
    {
        public int BillId { get; set; }
        public string BillNumber { get; set; } = string.Empty;
        public int TransporterId { get; set; }
        public string TransporterName { get; set; } = string.Empty;
        public int? TripId { get; set; }
        public string? TripNumber { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public DateTime BillDate { get; set; }
        public DateTime? DueDate { get; set; }
        public decimal TotalPayable { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal OutstandingAmount { get; set; }
        public int OverdueDays { get; set; }
        public string AgeingBucket { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }

    public class TransporterStatementLineDto
    {
        public DateTime Date { get; set; }
        public string DocumentType { get; set; } = string.Empty;
        public string DocumentNumber { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public decimal BillAmount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal RunningBalance { get; set; }
    }

    public class TransporterStatementDto
    {
        public int TransporterId { get; set; }
        public string TransporterName { get; set; } = string.Empty;
        public string? TaxNumber { get; set; }
        public string Currency { get; set; } = "INR";
        public decimal TotalBilled { get; set; }
        public decimal TotalPaid { get; set; }
        public decimal ClosingPayable { get; set; }
        public List<TransporterStatementLineDto> Lines { get; set; } = new();
    }

    // ================= TAX & GST & BILLING REPORTS =================
    public class BillingTaxSummaryDto
    {
        public int InvoiceCount { get; set; }
        public decimal TaxableAmount { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
        public decimal IgstAmount { get; set; }
        public decimal TotalTaxAmount { get; set; }
        public decimal CreditNoteTaxAmount { get; set; }
        public decimal DebitNoteTaxAmount { get; set; }
        public decimal NetTaxLiability { get; set; }
        public decimal TransporterInputTaxAmount { get; set; }
    }

    public class BillingMonthlyTaxDto
    {
        public string Period { get; set; } = string.Empty;
        public int InvoiceCount { get; set; }
        public decimal TaxableAmount { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
        public decimal IgstAmount { get; set; }
        public decimal TotalTax { get; set; }
    }

    public class BillingCustomerTaxDto
    {
        public int CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string? CustomerGstin { get; set; }
        public int InvoiceCount { get; set; }
        public decimal TaxableAmount { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
        public decimal IgstAmount { get; set; }
        public decimal TotalTax { get; set; }
    }

    public class BillingInvoiceTaxDto
    {
        public int InvoiceId { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public DateTime InvoiceDate { get; set; }
        public int CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string? CustomerGstin { get; set; }
        public string GstSupplyType { get; set; } = string.Empty;
        public decimal TaxableAmount { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
        public decimal IgstAmount { get; set; }
        public decimal TotalTax { get; set; }
        public decimal GrandTotal { get; set; }
    }

    public class ShipmentRevenueReportDto
    {
        public int ShipmentId { get; set; }
        public string ShipmentNumber { get; set; } = string.Empty;
        public DateTime BookingDate { get; set; }
        public int CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string Origin { get; set; } = string.Empty;
        public string Destination { get; set; } = string.Empty;
        public decimal QuotedFreight { get; set; }
        public decimal InvoicedAmount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal OutstandingAmount { get; set; }
        public int InvoiceCount { get; set; }
    }

    public class TripRevenueReportDto
    {
        public int TripId { get; set; }
        public string TripNumber { get; set; } = string.Empty;
        public DateTime TripDate { get; set; }
        public string? VehicleNumber { get; set; }
        public string? TransporterName { get; set; }
        public decimal InvoicedRevenue { get; set; }
        public decimal TransporterCost { get; set; }
        public decimal NetMargin { get; set; }
        public int InvoiceCount { get; set; }
    }
}
