using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class LogisticsStatusUpdateDto
    {
        [Required, MaxLength(32)]
        public string Status { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? Reason { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }
    }

    public class VerifyDocumentDto
    {
        [Required, MaxLength(32)]
        public string VerificationStatus { get; set; } = "VERIFIED"; // VERIFIED or REJECTED

        [MaxLength(500)]
        public string? RejectionReason { get; set; }
    }
}
