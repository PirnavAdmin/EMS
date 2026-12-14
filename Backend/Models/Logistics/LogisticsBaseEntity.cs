
using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    public abstract class LogisticsBaseEntity
    {
        public int Id { get; set; }

        public int OrganizationId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        [NotMapped]
        public string? CreatedBy { get; set; }

        [NotMapped]
        public string? UpdatedBy { get; set; }
    }

    public abstract class LogisticsSoftDeletableEntity : LogisticsBaseEntity
    {
        public bool IsActive { get; set; } = true;

        public bool IsDeleted { get; set; } = false;
    }
}
