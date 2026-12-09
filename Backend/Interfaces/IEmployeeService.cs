using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Models;
using System.Security.Claims;

namespace EmployeeManagementSystem.Services
{
    public interface IEmployeeService
    {


        Task<List<Employee>> GetAllEmployees(ClaimsPrincipal user);

        Task<object> AddEmployee(
     ClaimsPrincipal user,
     EmployeeDto dto);

        Task<Employee?> UpdateEmployee(
            ClaimsPrincipal user,
            string employeeId,
            EmployeeDto dto);

        Task<string> DeleteEmployee(
            ClaimsPrincipal user,
            string employeeId);

        Task<object> BulkUploadEmployees(
            ClaimsPrincipal user,
            IFormFile file);
        Task<byte[]> ExportFullEmployeeMaster(ClaimsPrincipal user);
        Task<byte[]> DownloadEmployeeUploadTemplate();
        Task<Employee?> GetEmployeeByEmployeeId(ClaimsPrincipal user, string employeeId);
        Task SaveChanges();
        Task<byte[]> ExportEmployeeProfilePdf(ClaimsPrincipal user, string employeeId);

        Task<List<UpcomingBirthdayDto>> GetUpcomingBirthdays(ClaimsPrincipal user);


        Task<List<OnboardingCandidateDropdownDto>> GetOnboardingCandidatesAsync(ClaimsPrincipal? user = null);

        Task<OnboardingDetailsDto?> GetOnboardingDetailsAsync(string onboardingId, ClaimsPrincipal? user = null);

        Task<List<RoleResponseDto>> GetRolesByDepartmentAsync(ClaimsPrincipal user, int? departmentId = null, string? departmentName = null);

    }
}