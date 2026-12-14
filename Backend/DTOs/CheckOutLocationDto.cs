using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.DTOs
{
    public class CheckOutLocationDto
    {
        public IFormFile? Selfie { get; set; }

        public decimal Latitude { get; set; }
        public decimal Longitude { get; set; }

        public string? Address { get; set; }

        public string? LocationChangeReason { get; set; }

        // Returned by the backend after successful liveness verification
        public string? LivenessVerificationToken { get; set; }

        // Single-use server-issued verification ticket ID
        public Guid? VerificationId { get; set; }
    }
}
