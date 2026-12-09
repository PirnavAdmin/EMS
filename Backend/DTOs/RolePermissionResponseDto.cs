namespace EmployeeManagementSystem.DTOs
{
    public class RolePermissionResponseDto
    {
        public int ModuleId { get; set; }
        public string ModuleName { get; set; }
        public string? Type { get; set; }
        public string Suite { get; set; } = "HRMS";
        public string? Category { get; set; }
        public int DisplayOrder { get; set; }
        public bool CanView { get; set; }

        public bool CanAdd { get; set; }

        public bool CanEdit { get; set; }

        public bool CanDelete { get; set; }
        public bool CanAccess { get; set; }
        public bool CanApprove { get; set; }
        public bool CanReject { get; set; }
        public bool CanAssign { get; set; }
        public bool CanDispatch { get; set; }
        public bool CanClose { get; set; }
        public bool CanExport { get; set; }
        public bool CanDownload { get; set; }
    }
}
