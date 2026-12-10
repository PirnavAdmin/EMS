namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class EligibilityVehicleSummaryDto
    {
        public int Id { get; set; }
        public string VehicleCode { get; set; } = string.Empty;
        public string RegistrationNumber { get; set; } = string.Empty;
        public string CurrentStatus { get; set; } = string.Empty;
        public string? RequiresSpecialLicenseClass { get; set; }
        public decimal OdometerKm { get; set; }
    }

    public class EligibilityDriverSummaryDto
    {
        public int Id { get; set; }
        public string EmployeeId { get; set; } = string.Empty;
        public string DriverCode { get; set; } = string.Empty;
        public string DriverName { get; set; } = string.Empty;
        public string AvailabilityStatus { get; set; } = string.Empty;
        public bool IsHazmatCertified { get; set; }
        public bool HasOpenDutyLog { get; set; }
    }

    public class DispatchEligibilityResponseDto
    {
        public bool IsEligible { get; set; }
        public List<string> BlockReasons { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public EligibilityVehicleSummaryDto? VehicleSummary { get; set; }
        public EligibilityDriverSummaryDto? DriverSummary { get; set; }
    }
}
