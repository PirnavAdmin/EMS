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

        // Attendance Security attempt + single-use opaque authorization token
        public Guid? SecurityAttemptId { get; set; }

        public string? SecurityAuthorizationToken { get; set; }

        // Optional client-generated operation idempotency key for safe timeout retries
        public string? IdempotencyKey { get; set; }
    }
}
