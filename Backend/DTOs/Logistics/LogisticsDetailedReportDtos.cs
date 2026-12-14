namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class ShipmentReportDto
    {
        public int ShipmentId { get; set; }
        public string ShipmentNumber { get; set; } = string.Empty;
        public DateTime BookingDate { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string Origin { get; set; } = string.Empty;
        public string Destination { get; set; } = string.Empty;
        public string? VehicleNumber { get; set; }
        public string? DriverName { get; set; }
        public string? TransporterName { get; set; }
        public string ShipmentStatus { get; set; } = string.Empty;
        public DateTime? ExpectedDeliveryDate { get; set; }
        public DateTime? ActualDeliveryDate { get; set; }
        public string DeliveryPerformance { get; set; } = string.Empty;
    }

    public class TripExpenseReportDto
    {
        public int TripId { get; set; }
        public string TripNumber { get; set; } = string.Empty;
        public DateTime TripDate { get; set; }
        public string? VehicleNumber { get; set; }
        public string? DriverName { get; set; }
        public decimal FuelExpense { get; set; }
        public decimal TollExpense { get; set; }
        public decimal FoodExpense { get; set; }
        public decimal MaintenanceExpense { get; set; }
        public decimal OtherExpenses { get; set; }
        public decimal TotalExpense { get; set; }
    }

    public class VehicleReportDto
    {
        public int VehicleId { get; set; }
        public string VehicleNumber { get; set; } = string.Empty;
        public string VehicleType { get; set; } = string.Empty;
        public string RegistrationNumber { get; set; } = string.Empty;
        public int TotalTrips { get; set; }
        public decimal TotalDistance { get; set; }
        public int ActiveDays { get; set; }
        public decimal? UtilizationPercentage { get; set; }
        public string VehicleStatus { get; set; } = string.Empty;
    }

    public class CustomerReportDto
    {
        public int CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public int TotalShipments { get; set; }
        public int CompletedShipments { get; set; }
        public int PendingShipments { get; set; }
        public int CancelledShipments { get; set; }
        public decimal TotalRevenue { get; set; }
        public decimal TotalPayments { get; set; }
        public decimal OutstandingAmount { get; set; }
    }

    public class ProfitabilityReportDto
    {
        public string Period { get; set; } = string.Empty;
        public int TotalShipments { get; set; }
        public decimal TotalRevenue { get; set; }
        public decimal FuelExpenses { get; set; }
        public decimal TollExpenses { get; set; }
        public decimal DriverExpenses { get; set; }
        public decimal OtherExpenses { get; set; }
        public decimal TotalExpenses { get; set; }
        public decimal GrossProfit { get; set; }
        public decimal ProfitMarginPercentage { get; set; }
    }

    public class PendingDeliveryReportDto
    {
        public int ShipmentId { get; set; }
        public string ShipmentNumber { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string Origin { get; set; } = string.Empty;
        public string Destination { get; set; } = string.Empty;
        public string? VehicleNumber { get; set; }
        public string? DriverName { get; set; }
        public DateTime? ExpectedDelivery { get; set; }
        public string CurrentStatus { get; set; } = string.Empty;
        public decimal? DelayDuration { get; set; }
        public DateTime LastUpdated { get; set; }
    }

    public class PaymentReportDto
    {
        public int InvoiceId { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public DateTime InvoiceDate { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public int? ShipmentId { get; set; }
        public string? ShipmentNumber { get; set; }
        public decimal InvoiceAmount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal OutstandingAmount { get; set; }
        public DateTime? PaymentDueDate { get; set; }
        public string PaymentStatus { get; set; } = string.Empty;
    }

    public class FuelConsumptionReportDto
    {
        public int VehicleId { get; set; }
        public string VehicleNumber { get; set; } = string.Empty;
        public int? TripId { get; set; }
        public string? TripNumber { get; set; }
        public DateTime FuelDate { get; set; }
        public decimal FuelQuantity { get; set; }
        public decimal FuelAmount { get; set; }
        public decimal DistanceTravelled { get; set; }
        public decimal? FuelEfficiency { get; set; }
    }

    public class BranchPerformanceReportDto
    {
        public int BranchId { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public int TotalShipments { get; set; }
        public int CompletedShipments { get; set; }
        public int PendingShipments { get; set; }
        public decimal Revenue { get; set; }
        public decimal Expenses { get; set; }
        public decimal Profit { get; set; }
    }

    public class DeliveryDelayReportDto
    {
        public int ShipmentId { get; set; }
        public string ShipmentNumber { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string Origin { get; set; } = string.Empty;
        public string Destination { get; set; } = string.Empty;
        public DateTime? ExpectedDeliveryDate { get; set; }
        public DateTime? ActualDeliveryDate { get; set; }
        public decimal DelayDuration { get; set; }
        public string? DelayReason { get; set; }
        public string CurrentStatus { get; set; } = string.Empty;
    }
}
