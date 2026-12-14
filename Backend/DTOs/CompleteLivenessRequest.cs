using System;
using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs
{
    public class CompleteLivenessRequest
    {
        [Required]
        public Guid SessionId { get; set; }

        public bool BlinkVerified { get; set; }

        public int BlinkCount { get; set; }
    }
}
