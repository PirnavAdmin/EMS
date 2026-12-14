namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class FilterOptionDto
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int? BranchId { get; set; }
    }

    public class LogisticsReportFiltersMasterDto
    {
        public List<FilterOptionDto> Branches { get; set; } = new();
        public List<FilterOptionDto> Locations { get; set; } = new();
        public List<FilterOptionDto> Transporters { get; set; } = new();
        public List<FilterOptionDto> Vehicles { get; set; } = new();
        public List<FilterOptionDto> Drivers { get; set; } = new();
        public List<FilterOptionDto> Customers { get; set; } = new();
        public List<string> ShipmentStatuses { get; set; } = new();
        public List<string> PaymentStatuses { get; set; } = new();
        public List<string> DeliveryStatuses { get; set; } = new();
        public bool HasFinancialAccess { get; set; }
        public int? RestrictedBranchId { get; set; }
    }
}
