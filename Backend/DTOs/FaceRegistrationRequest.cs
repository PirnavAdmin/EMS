using System;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.DTOs
{
    public class FaceRegistrationRequest
    {
        public Guid? SessionId { get; set; }

        [Required]
        public bool ConsentAccepted { get; set; }

        [MaxLength(50)]
        public string? ConsentVersion { get; set; }

        public bool BlinkVerified { get; set; }

        public int BlinkCount { get; set; }

        public IFormFile? ApprovedImage { get; set; }
    }
}
