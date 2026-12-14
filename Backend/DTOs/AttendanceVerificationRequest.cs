using System;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace EmployeeManagementSystem.DTOs
{
    public class AttendanceVerificationRequest
    {
        public Guid? SessionId { get; set; }

        [MaxLength(32)]
        public string? AttendanceType { get; set; }

        public bool BlinkVerified { get; set; }

        public int BlinkCount { get; set; }

        public IFormFile? CapturedImage { get; set; }
    }
}
