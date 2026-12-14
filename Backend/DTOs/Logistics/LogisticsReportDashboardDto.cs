namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class LogisticsReportKpiDto
    {
        public int TotalShipments { get; set; }
        public int CompletedShipments { get; set; }
        public int InTransitShipments { get; set; }
        public int PendingShipments { get; set; }
        public int CancelledShipments { get; set; }
        public decimal? TotalRevenue { get; set; }
        public decimal? TotalExpenses { get; set; }
        public decimal? GrossProfit { get; set; }
        public decimal? OutstandingPayments { get; set; }
        public decimal OnTimeDeliveryPercentage { get; set; }
    }

    public class LogisticsDashboardComparisonDto
    {
        public bool HasReliableHistoricalData { get; set; }
        public DateTime? PreviousFromDate { get; set; }
        public DateTime? PreviousToDate { get; set; }
        public int? PreviousTotalShipments { get; set; }
        public int? PreviousCompletedShipments { get; set; }
        public decimal? PreviousTotalRevenue { get; set; }
        public decimal? PreviousTotalExpenses { get; set; }
        public decimal? PreviousGrossProfit { get; set; }
        public decimal? PreviousOnTimeDeliveryPercentage { get; set; }

        public decimal? TotalShipmentsChangePercentage { get; set; }
        public decimal? CompletedShipmentsChangePercentage { get; set; }
        public decimal? RevenueChangePercentage { get; set; }
        public decimal? ExpensesChangePercentage { get; set; }
        public decimal? GrossProfitChangePercentage { get; set; }
        public decimal? OnTimeDeliveryChangePoints { get; set; }
    }

    public class LogisticsReportDashboardDto : LogisticsReportKpiDto
    {
        public bool HasFinancialAccess { get; set; }
        public string Currency { get; set; } = "INR";
        public LogisticsDashboardComparisonDto? PreviousPeriodComparison { get; set; }
    }
}
