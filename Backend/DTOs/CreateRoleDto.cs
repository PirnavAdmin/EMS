namespace EmployeeManagementSystem.DTOs
{
    public class CreateRoleDto
    {
        public string Name { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
        public int? DepartmentId { get; set; }
        public string SuiteType { get; set; } = "HRMS";
    }
}

