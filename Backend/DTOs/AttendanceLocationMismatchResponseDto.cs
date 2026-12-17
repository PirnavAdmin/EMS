namespace EmployeeManagementSystem.DTOs // varsha
{ // varsha
    // varsha - Response DTO for Admin Leave Management attendance location mismatch records
    public class AttendanceLocationMismatchResponseDto // varsha
    { // varsha
        public int Id { get; set; } // varsha
        public string EmployeeName { get; set; } = string.Empty; // varsha
        public string EmployeeId { get; set; } = string.Empty; // varsha
        public string? Reason { get; set; } // varsha
        public string Date { get; set; } = string.Empty; // varsha
        public string? Distance { get; set; } // varsha
        public bool WarningSent { get; set; } // varsha
        public string Status { get; set; } = "Pending";
        public string? RejectionReason { get; set; }
        public bool IsFirstMismatch { get; set; }
        public bool EmployeeWarningSent { get; set; }
        public bool CanSendWarning { get; set; }
    } // varsha
} // varsha
