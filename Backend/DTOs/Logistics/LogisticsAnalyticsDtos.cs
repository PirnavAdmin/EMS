namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class ShipmentTrendDto
    {
        public string Period { get; set; } = string.Empty;
        public int TotalShipments { get; set; }
        public int CompletedShipments { get; set; }
        public int PendingShipments { get; set; }
        public int InTransitShipments { get; set; }
        public int CancelledShipments { get; set; }
    }

    public class RevenueExpenseDto
    {
        public string Period { get; set; } = string.Empty;
        public decimal Revenue { get; set; }
        public decimal Expenses { get; set; }
        public decimal GrossProfit { get; set; }
        public decimal ProfitMarginPercentage { get; set; }
    }

    public class ShipmentStatusDto
    {
        public string Status { get; set; } = string.Empty;
        public int ShipmentCount { get; set; }
        public decimal Percentage { get; set; }
    }

    public class VehicleUtilizationDto
    {
        public int VehicleId { get; set; }
        public string VehicleNumber { get; set; } = string.Empty;
        public string VehicleType { get; set; } = string.Empty;
        public int TotalTrips { get; set; }
        public decimal TotalDistance { get; set; }
        public int ActiveDays { get; set; }
        public int IdleDays { get; set; }
        public decimal? UtilizationPercentage { get; set; }
        public string? UtilizationFormula { get; set; }
    }

    public class DriverPerformanceDto
    {
        public int DriverId { get; set; }
        public string DriverName { get; set; } = string.Empty;
        public int TotalTrips { get; set; }
        public int CompletedTrips { get; set; }
        public int DelayedTrips { get; set; }
        public int CancelledTrips { get; set; }
        public decimal TotalDistance { get; set; }
        public int OnTimeDeliveries { get; set; }
        public decimal OnTimeDeliveryPercentage { get; set; }
    }

    public class DeliveryPerformanceDto
    {
        public string Period { get; set; } = string.Empty;
        public int OnTimeDeliveries { get; set; }
        public int DelayedDeliveries { get; set; }
        public decimal? AverageDeliveryDuration { get; set; }
        public int TotalCompletedDeliveries { get; set; }
    }

    public class CustomerPerformanceDto
    {
        public int CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public int TotalShipments { get; set; }
        public int CompletedShipments { get; set; }
        public int PendingShipments { get; set; }
        public decimal TotalRevenue { get; set; }
        public decimal OutstandingAmount { get; set; }
    }

    public class TransporterPerformanceDto
    {
        public int TransporterId { get; set; }
        public string TransporterName { get; set; } = string.Empty;
        public int TotalTrips { get; set; }
        public int CompletedTrips { get; set; }
        public int PendingTrips { get; set; }
        public int DelayedTrips { get; set; }
        public decimal TotalFreight { get; set; }
        public decimal TotalPaid { get; set; }
        public decimal OutstandingAmount { get; set; }
    }
}
