using System;

namespace EmployeeManagementSystem.DTOs
{
    public class EmployeeDto
    {
        public string? OnboardingId { get; set; }
        public string Employee_Id { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string Department { get; set; } = string.Empty;
        public int? DepartmentId { get; set; }

        public string RoleName { get; set; } = string.Empty;
        public int? RoleId { get; set; }
        public string Email {  get; set; }
       public decimal CTC {  get; set; }

        public string Status { get; set; } = string.Empty;

       

        public DateTime JoiningDate { get; set; }

        
    }
}
