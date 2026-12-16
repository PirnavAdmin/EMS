using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagementSystem.Models.Logistics
{
    [Table("logistics_bulk_import_batches")]
    public class BulkImportBatch
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Required, MaxLength(100)]
        public string ClientBatchId { get; set; } = string.Empty;

        [Required, MaxLength(64)]
        public string PayloadSha256 { get; set; } = string.Empty;

        [Required, MaxLength(255)]
        public string OriginalFileName { get; set; } = string.Empty;

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Processing";

        public int TotalRows { get; set; }
        public int SuccessCount { get; set; }
        public int FailureCount { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? CompletedAtUtc { get; set; }

        [MaxLength(100)]
        public string? CreatedBy { get; set; }

        public ICollection<BulkImportRowError> RowErrors { get; set; } = new List<BulkImportRowError>();
    }

    [Table("logistics_bulk_import_row_errors")]
    public class BulkImportRowError
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrganizationId { get; set; }

        [Required]
        public int BulkImportBatchId { get; set; }

        public int RowNumber { get; set; }

        [MaxLength(80)]
        public string? ExternalReference { get; set; }

        [Required, MaxLength(60)]
        public string ErrorCode { get; set; } = string.Empty;

        [Required, MaxLength(500)]
        public string ErrorMessage { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? RawRowSummary { get; set; }

        public BulkImportBatch? BulkImportBatch { get; set; }
    }
}
