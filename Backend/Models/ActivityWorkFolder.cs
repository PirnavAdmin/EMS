

namespace EmployeeManagementSystem.Models

{

    public class ActivityWorkFolder

    {

        public long FolderId { get; set; }

        public string ScopeKey { get; set; } = "global";

        public int? OrganizationId { get; set; }

        public int? AdminId { get; set; }

        public string FolderPath { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; }

        public string? UpdatedBy { get; set; }

    }

}

