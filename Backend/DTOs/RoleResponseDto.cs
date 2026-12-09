namespace EmployeeManagementSystem.DTOs
{
    public class RoleResponseDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public int UsersCount { get; set; }
        public int? DepartmentId { get; set; }
        public string? DepartmentName { get; set; }
        public int? ParentDepartmentId { get; set; }
        public string? ParentDepartmentName { get; set; }
        public int? RootDepartmentId { get; set; }
        public string? RootDepartmentName { get; set; }
        public string SuiteType { get; set; } = "HRMS";
    }
}
