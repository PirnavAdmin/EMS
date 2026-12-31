using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class LeaveBalanceController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IEmployeeLeaveService _service;
    private readonly ILeaveBalanceService _leaveBalanceService;

    public LeaveBalanceController(
        AppDbContext context,
        IEmployeeLeaveService service,
        ILeaveBalanceService leaveBalanceService)
    {
        _context = context;
        _service = service;
        _leaveBalanceService = leaveBalanceService;
    }

    private async Task<string?> ResolveCurrentEmployeeIdAsync()
    {
        var empIdClaim = AuthClaims.EmployeeId(User);
        if (!string.IsNullOrWhiteSpace(empIdClaim))
            return empIdClaim;

        var email = User.FindFirst(ClaimTypes.Email)?.Value?.Trim().ToLower();
        if (string.IsNullOrWhiteSpace(email))
            return null;

        return await _context.Employees
            .AsNoTracking()
            .Where(e => e.Email != null && e.Email.ToLower() == email)
            .Select(e => e.Employee_Id)
            .FirstOrDefaultAsync();
    }

    [HttpGet("balance/{employeeId}")]
    public async Task<IActionResult> GetLeaveBalanceByEmployeeId(string employeeId)
    {
        var denied = await this.GuardEmployeeAsync(employeeId, AccessGuard.Leave, PermissionAction.View, allowSelf: true);
        if (denied != null)
            return denied;

        var result = await _leaveBalanceService.GetLeaveBalanceByEmployeeId(employeeId);

        if (result == null)
        {
            return NotFound(new
            {
                message = "Employee not found"
            });
        }

        return Ok(result);
    }

    [HttpGet("my-leave-balance")]
    public async Task<IActionResult> GetMyLeaveBalance()
    {
        var result = await _leaveBalanceService.GetMyLeaveBalance(User);

        if (result == null)
        {
            return Unauthorized(new
            {
                message = "Employee not found or invalid token"
            });
        }

        return Ok(result);
    }

    /// <summary>
    /// Returns the authenticated employee's automatic attendance leave deduction and reversal history.
    /// </summary>
    [HttpGet("my-transactions")]
    [ProducesResponseType(typeof(List<LeaveBalanceTransactionDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyLeaveTransactions([FromQuery] int? year = null)
    {
        var employeeId = await ResolveCurrentEmployeeIdAsync();
        if (string.IsNullOrWhiteSpace(employeeId))
        {
            return Unauthorized(new
            {
                message = "Employee not found or invalid token"
            });
        }

        var transactions = await _leaveBalanceService.GetLeaveTransactionsAsync(employeeId, year);
        return Ok(transactions);
    }

    /// <summary>
    /// Returns automatic attendance leave deduction and reversal history for an employee
    /// (restricted to the employee themself, same-tenant authorized HR/Admin, or platform SuperAdmin).
    /// </summary>
    [HttpGet("transactions/{employeeId}")]
    [ProducesResponseType(typeof(List<LeaveBalanceTransactionDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetEmployeeLeaveTransactions(
        string employeeId,
        [FromQuery] int? year = null)
    {
        var denied = await this.GuardEmployeeAsync(employeeId, AccessGuard.Leave, PermissionAction.View, allowSelf: true);
        if (denied != null)
            return denied;

        var transactions = await _leaveBalanceService.GetLeaveTransactionsAsync(employeeId, year);
        return Ok(transactions);
    }
}
