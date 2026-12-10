using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface IDispatchEligibilityService
    {
        Task<DispatchEligibilityResponseDto> CheckEligibilityAsync(
            int organizationId,
            int? vehicleId,
            int? driverProfileId,
            int? materialCategoryId = null,
            string? requiredLicenceClass = null);
    }
}
