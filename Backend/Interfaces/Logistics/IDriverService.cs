using System.Security.Claims;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface IDriverService
    {
        Task<List<EligibleDriverEmployeeDto>> GetEligibleEmployeesAsync(int organizationId);
        Task<List<DriverProfileDto>> GetDriversAsync(int organizationId);
        Task<DriverProfileDto?> GetDriverByIdAsync(int organizationId, int id);
        Task<DriverProfileDto> CreateDriverAsync(int organizationId, string actor, SaveDriverProfileDto dto, ClaimsPrincipal? user = null);
        Task<DriverProfileDto> UpdateDriverAsync(int organizationId, int id, string actor, SaveDriverProfileDto dto, ClaimsPrincipal? user = null);
        Task<DriverProfileDto> UpdateDriverStatusAsync(int organizationId, int id, string actor, string status, string? notes = null, ClaimsPrincipal? user = null);
        Task DeleteDriverAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null);

        Task<List<DriverLicenceDto>> GetLicencesAsync(int organizationId, int driverProfileId);
        Task<DriverLicenceDto> AddLicenceAsync(int organizationId, int driverProfileId, string actor, SaveDriverLicenceDto dto, ClaimsPrincipal? user = null);
        Task<DriverLicenceDto> VerifyLicenceAsync(int organizationId, int licenceId, string actor, VerifyDocumentDto dto, ClaimsPrincipal? user = null);
        Task DeleteLicenceAsync(int organizationId, int licenceId, string actor, ClaimsPrincipal? user = null);

        Task<List<DriverVehicleAssignmentDto>> GetAssignmentsAsync(int organizationId, int driverProfileId);
        Task<DriverVehicleAssignmentDto> AssignVehicleAsync(int organizationId, int driverProfileId, string actor, CreateDriverAssignmentDto dto, ClaimsPrincipal? user = null);
        Task<DriverVehicleAssignmentDto> ReleaseAssignmentAsync(int organizationId, int assignmentId, string actor, ClaimsPrincipal? user = null);

        Task<List<DriverDutyLogDto>> GetDutyLogsAsync(int organizationId, int driverProfileId);
        Task<DriverDutyLogDto> StartDutyAsync(int organizationId, int driverProfileId, string actor, StartDriverDutyDto dto, ClaimsPrincipal? user = null);
        Task<DriverDutyLogDto> EndDutyAsync(int organizationId, int dutyLogId, string actor, EndDriverDutyDto dto, ClaimsPrincipal? user = null);
    }
}
