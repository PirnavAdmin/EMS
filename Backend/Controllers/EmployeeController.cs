// varsha - Employee management audit logging
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Services;
using Microsoft.AspNetCore.Mvc;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class EmployeesController : ControllerBase
    {
        private readonly IEmployeeService _employeeService;
        private readonly AppDbContext _context;
        private readonly IAuditLogService _auditLogService; // varsha - Audit logging service

        public EmployeesController(
            IEmployeeService employeeService,
            AppDbContext context,
            IAuditLogService auditLogService) // varsha
        {
            _employeeService = employeeService;
            _context = context;
            _auditLogService = auditLogService; // varsha
        }

        // ADD EMPLOYEE

        [HttpPost]

        public async Task<IActionResult> AddEmployee(EmployeeDto dto)

        {
            try
            {
                var result = await _employeeService.AddEmployee(User, dto);

                return Ok(new

                {

                    message = "Employee added successfully",

                    data = result

                });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Unauthorized(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                return BadRequest(new { message = ex.Message });
            }

        }

        // GET ROLES FILTERED BY DEPARTMENT
        [HttpGet("roles-by-department")]
        public async Task<IActionResult> GetRolesByDepartment(
            [FromQuery] int? departmentId = null,
            [FromQuery] string? departmentName = null)
        {
            var roles = await _employeeService.GetRolesByDepartmentAsync(User, departmentId, departmentName);
            return Ok(roles);
        }

        // GET ALL EMPLOYEES
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var employees = await _employeeService.GetAllEmployees(User);
            return Ok(employees);
        }

        // UPDATE EMPLOYEE

        [HttpPut("{employeeId}")]

        public async Task<IActionResult> UpdateEmployee(string employeeId, EmployeeDto dto)

        {
            try
            {
                var employee = await _employeeService.UpdateEmployee(User, employeeId, dto);

                if (employee == null)

                    return NotFound("Employee not found");

                return Ok(employee);
            }
            catch (UnauthorizedAccessException ex)
            {
                return Unauthorized(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                return BadRequest(new { message = ex.Message });
            }

        }

        // DELETE EMPLOYEE

        [HttpDelete("{employeeId}")]

        public async Task<IActionResult> Delete(string employeeId)

        {

            var result = await _employeeService.DeleteEmployee(User, employeeId);

            if (result == "Employee not found")

                return NotFound(result);

            return Ok(result);

        }

        [HttpPost("change-password")]

        public async Task<IActionResult> ChangePassword(UserChangePasswordDto dto)

        {

            try

            {

                var user = await _context.Users

     .FirstOrDefaultAsync(u =>

         u.Email.Trim().ToLower() ==

         dto.Email.Trim().ToLower());

                Console.WriteLine("DTO EMAIL: " + dto.Email);

                if (user == null)

                {

                    return NotFound("User not found");

                }

                bool isPasswordValid = BCrypt.Net.BCrypt.Verify(

                    dto.OldPassword,

                    user.Password);

                if (!isPasswordValid)

                {

                    return BadRequest("Old password is incorrect");

                }

                if (dto.NewPassword != dto.ConfirmPassword)

                {

                    return BadRequest("Passwords do not match");

                }

                user.Password = BCrypt.Net.BCrypt.HashPassword(dto.NewPassword);

                await _context.SaveChangesAsync();

                // varsha - Audit employee password change
                await _auditLogService.LogActionAsync(
                    action: "PasswordChange",
                    module: "Authentication",
                    entityName: "Employee",
                    entityId: user.Email,
                    description: $"Employee {user.Email} changed password successfully.",
                    statusCode: 200);

                return Ok("Password changed successfully");

            }

            catch (Exception ex)

            {

                return StatusCode(500, ex.Message);

            }

        }

        [HttpGet("download-full-master")]

        public async Task<IActionResult> DownloadFullMaster()

        {

            var fileBytes =

                await _employeeService.ExportFullEmployeeMaster(User);

            return File(

                fileBytes,

                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",

                $"Employee_Master_{DateTime.Now:dd_MMM_yyyy}.xlsx");

        }

        //[HttpPost("create-from-onboarding")]
        //public async Task<IActionResult> CreateEmployeeFromOnboarding(CreateEmployeeFromOnboardingDto dto)
        //{
        //    var result = await _employeeService.CreateEmployeeFromOnboardingAsync(dto);

        //    if (!result.Success)
        //        return BadRequest(result);

        //    return Ok(result);
        //}


        [HttpGet("onboarding-candidates")]
        public async Task<IActionResult> GetOnboardingCandidates()
        {
            var result = await _employeeService.GetOnboardingCandidatesAsync();

            return Ok(result);
        }
       

        [HttpGet("onboarding-details/{onboardingId}")]
        public async Task<IActionResult> GetOnboardingDetails(string onboardingId)
        {
            var result = await _employeeService.GetOnboardingDetailsAsync(onboardingId);

            if (result == null)
                return NotFound();

            return Ok(result);
        }
        [HttpGet("export-profile-pdf/{employeeId}")]
        public async Task<IActionResult> ExportEmployeeProfilePdf(string employeeId)
        {
            var pdf = await _employeeService
                .ExportEmployeeProfilePdf(User, employeeId);

            return File(
                pdf,
                "application/pdf",
                $"EmployeeProfile_{employeeId}.pdf");
        }
        [HttpPost("bulk-upload")]

        public async Task<IActionResult> BulkUploadEmployees(IFormFile file)

        {

            var result = await _employeeService.BulkUploadEmployees(User, file);

            return Ok(result);

        }
        [HttpGet("download-employee-template")]
        public async Task<IActionResult> DownloadEmployeeTemplate()
        {
            var fileBytes = await _employeeService.DownloadEmployeeUploadTemplate();

            return File(
                fileBytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "Employee_Upload_Template.xlsx");
        }

        [HttpGet("upcoming-birthdays")]
        public async Task<IActionResult> GetUpcomingBirthdays()
        {
            var result = await _employeeService.GetUpcomingBirthdays(User);
            return Ok(result);
        }

    }

}

