using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs

{

    public class RegisterDto

    {

        public int? OrganizationId { get; set; }

        [Required]

        public string FirstName { get; set; } = string.Empty;

        [Required]

        public string LastName { get; set; } = string.Empty;

        [Required]

        [EmailAddress]

        public string Email { get; set; } = string.Empty;

        [Required]

        [MinLength(6)]

        public string Password { get; set; } = string.Empty;

        [Required]

        [Compare("Password", ErrorMessage = "Passwords do not match")]

        public string ConfirmPassword { get; set; } = string.Empty;

        public string? OnboardingId { get; set; } // varsha - Optional onboarding id to enforce exact onboarding email match

 
        //public int? RoleId { get; set; }

    }

}
