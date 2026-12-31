using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Models;
using System.Security.Claims;

namespace EmployeeManagementSystem.Interfaces
{
    public interface ILeaveBalanceService
    {
        Task<(int PaidLeaves, int LopDays)> ApproveLeaveAsync(EmployeeLeave leave);

        Task RestoreLeaveAsync(EmployeeLeave leave);
        Task<object?> GetLeaveBalanceByEmployeeId(string employeeId);
        Task<object?> GetMyLeaveBalance(ClaimsPrincipal user);

        Task<AutoLeaveDeductionResultDto> ReconcileAutoHalfDayLeaveAsync(
            string employeeId,
            DateTime attendanceDateUtc,
            int? attendanceId,
            string? previousStatus,
            string? newStatus,
            string? actor = null,
            bool saveChanges = true);

        Task<List<LeaveBalanceTransactionDto>> GetLeaveTransactionsAsync(
            string employeeId,
            int? year = null);
    }
}
