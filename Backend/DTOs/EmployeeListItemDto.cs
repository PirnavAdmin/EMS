using System;
using System.ComponentModel;

namespace EmployeeManagementSystem.DTOs
{
    /// <summary>
    /// Response DTO representing an employee record in the employee listing API.
    /// </summary>
    public class EmployeeListItemDto
    {
        public int Id { get; set; }

        public string Employee_Id { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string Department { get; set; } = string.Empty;

        public string RoleName { get; set; } = string.Empty;

        public int? RoleId { get; set; }

        public string Status { get; set; } = string.Empty;

        public string? Email { get; set; }

        public decimal CTC { get; set; }

        public DateTime JoiningDate { get; set; }

        /// <summary>
        /// UTC date/time when the employee became inactive; null for active employees or legacy records without a stored inactive date.
        /// </summary>
        [Description("Persisted UTC date/time when the employee became inactive; null for active employees.")]
        public DateTime? InactiveDate { get; set; }

        public string? Department_Id { get; set; }

        public string? Branch_Id { get; set; }

        public int? AdminId { get; set; }

        public int? OrganizationId { get; set; }
    }
}
