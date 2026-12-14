namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class BillingDashboardKpiDto
    {
        public int TotalInvoices { get; set; }
        public decimal TotalInvoiceValue { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal OutstandingAmount { get; set; }
        public decimal OverdueAmount { get; set; }
        public int TotalTransporterBills { get; set; }
        public decimal TotalTransporterPayable { get; set; }
        public decimal TotalTransporterPaid { get; set; }
        public decimal PendingTransporterPayments { get; set; }
        public decimal TotalTaxAmount { get; set; }
        public decimal CgstTotal { get; set; }
        public decimal SgstTotal { get; set; }
        public decimal IgstTotal { get; set; }
        public string Currency { get; set; } = "INR";
    }

    public class BillingMonthlyTrendDto
    {
        public string Period { get; set; } = string.Empty;
        public int InvoiceCount { get; set; }
        public decimal TotalBilled { get; set; }
        public decimal TotalCollected { get; set; }
        public decimal TransporterBilled { get; set; }
        public decimal TransporterPaid { get; set; }
        public decimal TotalTax { get; set; }
    }

    public class BillingPaymentStatusDto
    {
        public string PaymentStatus { get; set; } = string.Empty;
        public int InvoiceCount { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal OutstandingAmount { get; set; }
        public decimal Percentage { get; set; }
    }

    public class BillingCustomerSummaryDto
    {
        public int CustomerId { get; set; }
        public string CustomerCode { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public int InvoiceCount { get; set; }
        public decimal TotalBilled { get; set; }
        public decimal CreditAdjustments { get; set; }
        public decimal DebitAdjustments { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal OutstandingAmount { get; set; }
        public decimal OverdueAmount { get; set; }
    }

    public class BillingTransporterSummaryDto
    {
        public int TransporterId { get; set; }
        public string TransporterCode { get; set; } = string.Empty;
        public string TransporterName { get; set; } = string.Empty;
        public int BillCount { get; set; }
        public decimal TotalPayable { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal OutstandingAmount { get; set; }
        public decimal OverdueAmount { get; set; }
    }

    public class BillingAgeingSummaryDto
    {
        public decimal NotDue { get; set; }
        public decimal Bucket0To30Days { get; set; }
        public decimal Bucket31To60Days { get; set; }
        public decimal Bucket61To90Days { get; set; }
        public decimal BucketAbove90Days { get; set; }
        public decimal TotalOutstanding { get; set; }
        public int NotDueCount { get; set; }
        public int Bucket0To30Count { get; set; }
        public int Bucket31To60Count { get; set; }
        public int Bucket61To90Count { get; set; }
        public int BucketAbove90Count { get; set; }
    }
}
