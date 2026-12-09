using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models
{
    [Table("rolepermissions")]
    public class RolePermission
    {
        public int Id { get; set; }

        public int RoleId { get; set; }

        public int? OrganizationId { get; set; }

        public int ModuleId { get; set; }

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
       

        public Role Role { get; set; }

        public Module Module { get; set; }
    }
}

