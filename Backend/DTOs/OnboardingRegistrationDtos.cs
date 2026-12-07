// varsha - DTOs for onboarding-based employee registration and candidate initiation
using System.ComponentModel.DataAnnotations; // varsha

namespace EmployeeManagementSystem.DTOs // varsha
{ // varsha
    public class VerifyRegistrationEmailDto // varsha
    { // varsha
        public int? OrganizationId { get; set; } // varsha

        [Required] // varsha
        [EmailAddress] // varsha
        public string Email { get; set; } = string.Empty; // varsha
    } // varsha

    public class CreateOnboardingCandidateDto // varsha
    { // varsha
        [Required] // varsha
        [EmailAddress] // varsha
        public string Email { get; set; } = string.Empty; // varsha

        public string? FullName { get; set; } // varsha

        public string? Password { get; set; } // varsha - Optional; validated for min length only when non-empty

        public bool SendEmail { get; set; } = false; // varsha
    } // varsha

    public class CompleteOnboardingDto // varsha
    { // varsha
        public string? OnboardingId { get; set; } // varsha
    } // varsha
} // varsha
