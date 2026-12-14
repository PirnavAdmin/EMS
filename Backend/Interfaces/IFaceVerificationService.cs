using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Models;

namespace EmployeeManagementSystem.Interfaces
{
    public class AttendanceTicketValidationResult
    {
        public bool IsAllowed { get; set; }
        public bool UsedAlternativeProcedure { get; set; }
        public Guid? VerificationSessionId { get; set; }
        public string? ReferenceImageKey { get; set; }
        public string? ErrorMessage { get; set; }
        public int StatusCode { get; set; } = 200;
    }

    public interface IFaceVerificationService
    {
        Task<FaceVerificationResponseDto> VerifyAsync(
            ClaimsPrincipal user,
            AttendanceVerificationRequest request,
            CancellationToken cancellationToken = default);

        Task<AttendanceTicketValidationResult> ValidateTicketForAttendanceAsync(
            Employee employee,
            int organizationId,
            Guid? verificationId,
            string? fallbackToken,
            string attendanceType,
            bool extendForCheckoutContinuation = false,
            CancellationToken cancellationToken = default);

        Task<bool> ConsumeTicketAtomicallyAsync(
            Guid verificationSessionId,
            string employeeId,
            int organizationId,
            string attendanceType,
            CancellationToken cancellationToken = default);

        Task<byte[]?> GetTrustedReferenceImageBytesAsync(
            string? storageKey,
            CancellationToken cancellationToken = default);
    }
}
