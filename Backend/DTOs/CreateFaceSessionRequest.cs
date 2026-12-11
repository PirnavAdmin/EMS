using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs
{
    public class CreateFaceSessionRequest
    {
        [Required]
        [MaxLength(32)]
        public string AttendanceType { get; set; } = string.Empty; // Registration, CheckIn, CheckOut

        public bool BlinkVerified { get; set; }

        public int BlinkCount { get; set; }
    }
}
