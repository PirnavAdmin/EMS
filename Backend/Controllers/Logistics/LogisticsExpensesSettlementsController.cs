using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Repositories.Logistics;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ApiController]
    [Route("api/LogisticsExpensesSettlements")]
    [Produces("application/json")]
    public class LogisticsExpensesSettlementsController : ControllerBase
    {
        private readonly ILogisticsExpensesSettlementsService _service;
        private readonly ILogisticsExpensesExportService _exportService;
        private readonly IPermissionService _permissionService;
        private readonly IPayrollBridgeService _payrollBridgeService;

        public LogisticsExpensesSettlementsController(
            ILogisticsExpensesSettlementsService service,
            ILogisticsExpensesExportService exportService,
            IPermissionService permissionService,
            IPayrollBridgeService payrollBridgeService)
        {
            _service = service;
            _exportService = exportService;
            _permissionService = permissionService;
            _payrollBridgeService = payrollBridgeService;
        }

        // ================= A. DASHBOARD =================

        [HttpGet("dashboard")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<ExpensesDashboardDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetDashboard([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetDashboardAsync(User, query, ct), "Expenses & settlements dashboard retrieved successfully")));

        [HttpGet("dashboard/expense-summary")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<ExpenseStatisticsDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetExpenseSummary([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetExpenseSummaryAsync(User, query, ct), "Expense summary retrieved successfully")));

        [HttpGet("dashboard/advance-summary")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<DriverAdvanceSummaryDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAdvanceSummary([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetAdvanceSummaryAsync(User, query, ct), "Advance summary retrieved successfully")));

        [HttpGet("dashboard/settlement-summary")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<SettlementSummaryMetricsDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetSettlementSummary([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetSettlementSummaryAsync(User, query, ct), "Settlement summary retrieved successfully")));

        [HttpGet("dashboard/pending-approvals")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<PendingApprovalsSummaryDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetPendingApprovalsSummary([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetPendingApprovalsSummaryAsync(User, query, ct), "Pending approvals summary retrieved successfully")));

        [HttpGet("dashboard/driver-balances")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<List<OutstandingDriverBalanceDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetDriverBalancesSummary([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetDriverPayableRecoverableSummaryAsync(User, query, ct), "Driver payable/recoverable summary retrieved successfully")));

        [HttpGet("dashboard/recent-expenses")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<List<TripExpenseDetailDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetRecentExpenses([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetRecentExpensesAsync(User, query, ct), "Recent expenses retrieved successfully")));

        [HttpGet("dashboard/recent-settlements")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<List<DriverSettlementDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetRecentSettlements([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetRecentSettlementsAsync(User, query, ct), "Recent settlements retrieved successfully")));

        // ================= B. EXPENSE CATEGORIES =================

        [HttpGet("categories")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        [ProducesResponseType(typeof(ExpensePagedResponseDto<ExpenseCategoryDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCategories([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetExpenseCategoriesAsync(User, query, ct)));

        [HttpGet("categories/{id:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<ExpenseCategoryDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCategoryById(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetExpenseCategoryByIdAsync(User, id, ct), "Expense category retrieved successfully")));

        [HttpPost("categories")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Add)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<ExpenseCategoryDto>), StatusCodes.Status201Created)]
        public async Task<IActionResult> CreateCategory([FromBody] SaveExpenseCategoryDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                var created = await _service.CreateExpenseCategoryAsync(User, dto, ct);
                return CreatedAtAction(nameof(GetCategoryById), new { id = created.Id }, Wrap(created, "Expense category created successfully"));
            });

        [HttpPut("categories/{id:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Edit)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<ExpenseCategoryDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdateCategory(int id, [FromBody] SaveExpenseCategoryDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.UpdateExpenseCategoryAsync(User, id, dto, ct), "Expense category updated successfully")));

        [HttpPatch("categories/{id:int}/status")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Edit)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<ExpenseCategoryDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ToggleCategoryStatus(int id, [FromBody] ToggleExpenseCategoryStatusDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.ToggleExpenseCategoryStatusAsync(User, id, dto.IsActive, ct), "Expense category status updated")));

        [HttpDelete("categories/{id:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteCategory(int id, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                await _service.DeleteExpenseCategoryAsync(User, id, ct);
                return Ok(Wrap<object>(new { id }, "Expense category deleted successfully"));
            });

        // ================= C. TRIP EXPENSES =================

        [HttpGet("expenses")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        [ProducesResponseType(typeof(ExpensePagedResponseDto<TripExpenseDetailDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetExpenses([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetExpensesAsync(User, query, ct)));

        [HttpGet("expenses/{id:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<TripExpenseDetailDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetExpenseById(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetExpenseByIdAsync(User, id, ct), "Trip expense retrieved successfully")));

        [HttpGet("expenses/trip/{tripId:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetExpensesByTrip(int tripId, [FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetExpensesByTripAsync(User, tripId, query, ct)));

        [HttpGet("expenses/driver/{driverId:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetExpensesByDriver(int driverId, [FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetExpensesByDriverAsync(User, driverId, query, ct)));

        [HttpGet("expenses/vehicle/{vehicleId:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetExpensesByVehicle(int vehicleId, [FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetExpensesByVehicleAsync(User, vehicleId, query, ct)));

        [HttpGet("expenses/branch/{branchId:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetExpensesByBranch(int branchId, [FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetExpensesByBranchAsync(User, branchId, query, ct)));

        [HttpPost("expenses")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Add)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<TripExpenseDetailDto>), StatusCodes.Status201Created)]
        public async Task<IActionResult> CreateExpense([FromBody] CreateTripExpenseDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                var created = await _service.CreateExpenseAsync(User, dto, ct);
                return CreatedAtAction(nameof(GetExpenseById), new { id = created.Id }, Wrap(created, "Trip expense created successfully"));
            });

        [HttpPut("expenses/{id:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateExpense(int id, [FromBody] UpdateTripExpenseDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.UpdateExpenseAsync(User, id, dto, ct), "Trip expense updated successfully")));

        [HttpDelete("expenses/{id:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Delete)]
        public async Task<IActionResult> DeleteExpense(int id, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                await _service.DeleteExpenseAsync(User, id, ct);
                return Ok(Wrap<object>(new { id }, "Draft trip expense deleted successfully"));
            });

        [HttpPost("expenses/{id:int}/submit")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Edit)]
        public async Task<IActionResult> SubmitExpense(int id, [FromBody] ExpenseWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.SubmitExpenseAsync(User, id, action, ct), "Expense submitted for approval")));

        [HttpPost("expenses/{id:int}/approve")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Approve)]
        public async Task<IActionResult> ApproveExpense(int id, [FromBody] ExpenseWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.ApproveExpenseAsync(User, id, action, ct), "Expense approved successfully")));

        [HttpPost("expenses/{id:int}/reject")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Reject)]
        public async Task<IActionResult> RejectExpense(int id, [FromBody] ExpenseWorkflowActionDto action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.RejectExpenseAsync(User, id, action, ct), "Expense rejected")));

        [HttpGet("expenses/{id:int}/history")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetExpenseHistory(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetExpenseHistoryAsync(User, id, ct), "Expense approval history retrieved successfully")));

        [HttpGet("expenses/statistics")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetExpenseStatistics([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetExpenseStatisticsAsync(User, query, ct), "Expense statistics retrieved successfully")));

        [HttpGet("expenses/{id:int}/attachments")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetExpenseAttachments(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetExpenseAttachmentsAsync(User, id, ct), "Expense attachments retrieved successfully")));

        [HttpPost("expenses/{id:int}/attachments")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Add)]
        public async Task<IActionResult> UploadExpenseReceipt(int id, IFormFile file, [FromQuery] string? category, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.UploadExpenseReceiptAsync(User, id, file, category, ct), "Expense receipt uploaded successfully")));

        [HttpGet("expenses/{id:int}/receipt")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Download)]
        public async Task<IActionResult> DownloadExpenseReceipt(int id, [FromQuery] int? fileId, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                var (fileName, contentType, bytes) = await _service.DownloadExpenseReceiptAsync(User, id, fileId, ct);
                return File(bytes, contentType, fileName);
            });

        // ================= D. DRIVER ADVANCES & ADJUSTMENTS =================

        [HttpGet("advances")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetAdvances([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetAdvancesAsync(User, query, ct)));

        [HttpGet("advances/{id:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetAdvanceById(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetAdvanceByIdAsync(User, id, ct), "Driver advance retrieved successfully")));

        [HttpGet("advances/driver/{driverId:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetAdvancesByDriver(int driverId, [FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetAdvancesByDriverAsync(User, driverId, query, ct)));

        [HttpGet("advances/trip/{tripId:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetAdvancesByTrip(int tripId, [FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetAdvancesByTripAsync(User, tripId, query, ct)));

        [HttpPost("advances")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Add)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<DriverAdvanceDto>), StatusCodes.Status201Created)]
        public async Task<IActionResult> RequestAdvance([FromBody] RequestDriverAdvanceDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                var created = await _service.RequestAdvanceAsync(User, dto, ct);
                return CreatedAtAction(nameof(GetAdvanceById), new { id = created.Id }, Wrap(created, "Driver advance requested successfully"));
            });

        [HttpPut("advances/{id:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateAdvance(int id, [FromBody] UpdateDriverAdvanceDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.UpdateAdvanceAsync(User, id, dto, ct), "Driver advance updated successfully")));

        [HttpPost("advances/{id:int}/approve")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Approve)]
        public async Task<IActionResult> ApproveAdvance(int id, [FromBody] ApproveDriverAdvanceDto? dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.ApproveAdvanceAsync(User, id, dto, ct), "Driver advance approved successfully")));

        [HttpPost("advances/{id:int}/reject")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Reject)]
        public async Task<IActionResult> RejectAdvance(int id, [FromBody] ExpenseWorkflowActionDto action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.RejectAdvanceAsync(User, id, action, ct), "Driver advance rejected")));

        [HttpPost("advances/{id:int}/issue")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Close)]
        public async Task<IActionResult> IssueAdvance(int id, [FromBody] IssueDriverAdvanceDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.IssueAdvanceAsync(User, id, dto, ct), "Driver advance issued successfully")));

        [HttpGet("advances/driver/{driverId:int}/balance")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetAdvanceBalance(int driverId, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetDriverAdvanceBalanceAsync(User, driverId, ct), "Driver advance balance retrieved successfully")));

        [HttpGet("advances/driver/{driverId:int}/history")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetAdvanceHistory(int driverId, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetAdvanceHistoryByDriverAsync(User, driverId, ct), "Driver advance history retrieved successfully")));

        [HttpGet("adjustments")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetAdvanceAdjustments([FromQuery] LogisticsExpenseQueryDto query, [FromQuery] int? advanceId, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetAdvanceAdjustmentsAsync(User, query, advanceId, ct)));

        [HttpPost("adjustments")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Add)]
        public async Task<IActionResult> CreateAdvanceAdjustment([FromBody] CreateAdvanceAdjustmentDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.CreateAdvanceAdjustmentAsync(User, dto, ct), "Advance adjusted against expense successfully")));

        [HttpPost("adjustments/{id:int}/reverse")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Close)]
        public async Task<IActionResult> ReverseAdvanceAdjustment(int id, [FromBody] ExpenseWorkflowActionDto action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.ReverseAdvanceAdjustmentAsync(User, id, action, ct), "Advance adjustment reversed successfully")));

        // ================= E. DRIVER SETTLEMENTS =================

        [HttpGet("settlements")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetSettlements([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetSettlementsAsync(User, query, ct)));

        [HttpGet("settlements/{id:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetSettlementById(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetSettlementByIdAsync(User, id, ct), "Driver settlement retrieved successfully")));

        [HttpGet("settlements/driver/{driverId:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetSettlementsByDriver(int driverId, [FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetSettlementsByDriverAsync(User, driverId, query, ct)));

        [HttpGet("settlements/trip/{tripId:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetSettlementsByTrip(int tripId, [FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetSettlementsByTripAsync(User, tripId, query, ct)));

        [HttpPost("settlements/preview")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> PreviewSettlement([FromBody] GenerateSettlementRequestDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.PreviewSettlementAsync(User, dto, ct), "Settlement preview calculated successfully")));

        [HttpPost("settlements/generate")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Add)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<DriverSettlementDto>), StatusCodes.Status201Created)]
        public async Task<IActionResult> GenerateSettlement([FromBody] GenerateSettlementRequestDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                var created = await _service.GenerateSettlementAsync(User, dto, ct);
                return CreatedAtAction(nameof(GetSettlementById), new { id = created.Id }, Wrap(created, "Driver settlement generated successfully"));
            });

        [HttpGet("settlements/{id:int}/breakdown")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetSettlementBreakdown(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetSettlementBreakdownAsync(User, id, ct), "Settlement calculation breakdown retrieved successfully")));

        [HttpPut("settlements/{id:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Edit)]
        public async Task<IActionResult> UpdateDraftSettlement(int id, [FromBody] UpdateDraftSettlementDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.UpdateDraftSettlementAsync(User, id, dto, ct), "Draft settlement updated successfully")));

        [HttpPost("settlements/{id:int}/submit")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Edit)]
        public async Task<IActionResult> SubmitSettlement(int id, [FromBody] ExpenseWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.SubmitSettlementAsync(User, id, action, ct), "Settlement submitted for approval")));

        [HttpPost("settlements/{id:int}/approve")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Approve)]
        public async Task<IActionResult> ApproveSettlement(int id, [FromBody] ExpenseWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.ApproveSettlementAsync(User, id, action, ct), "Settlement approved successfully")));

        [HttpPost("settlements/{id:int}/reject")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Reject)]
        public async Task<IActionResult> RejectSettlement(int id, [FromBody] ExpenseWorkflowActionDto action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.RejectSettlementAsync(User, id, action, ct), "Settlement rejected")));

        [HttpPost("settlements/{id:int}/close")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Close)]
        public async Task<IActionResult> CloseSettlement(int id, [FromBody] ExpenseWorkflowActionDto? action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.CloseSettlementAsync(User, id, action, ct), "Settlement closed successfully")));

        [HttpGet("settlements/{id:int}/history")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetSettlementHistory(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetSettlementHistoryAsync(User, id, ct), "Settlement approval history retrieved successfully")));

        [HttpGet("settlements/{id:int}/details")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetSettlementDetails(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetSettlementDetailsAsync(User, id, ct), "Settlement details retrieved successfully")));

        [HttpGet("settlements/{id:int}/statement")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetSettlementStatement(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetSettlementStatementAsync(User, id, ct), "Settlement statement retrieved successfully")));

        [HttpGet("settlements/{id:int}/statement/pdf")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Download)]
        public async Task<IActionResult> DownloadSettlementStatementPdf(int id, CancellationToken ct) =>
            await ExecuteFileAsync(() => _exportService.ExportSettlementStatementPdfAsync(User, id, ct));

        // ================= F. SETTLEMENT PAYMENTS & RECOVERIES =================

        [HttpGet("settlement-payments")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetSettlementPayments([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetSettlementPaymentsAsync(User, query, ct)));

        [HttpGet("settlement-payments/{id:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetSettlementPaymentById(int id, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetSettlementPaymentByIdAsync(User, id, ct), "Settlement payment retrieved successfully")));

        [HttpGet("settlement-payments/settlement/{settlementId:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetPaymentsBySettlement(int settlementId, [FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetPaymentsBySettlementAsync(User, settlementId, query, ct)));

        [HttpGet("settlement-payments/driver/{driverId:int}")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetPaymentsByDriver(int driverId, [FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetPaymentsByDriverAsync(User, driverId, query, ct)));

        [HttpPost("settlement-payments/pay-driver")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Add)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<SettlementPaymentDto>), StatusCodes.Status201Created)]
        public async Task<IActionResult> RecordDriverPayout([FromBody] RecordSettlementPaymentDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                var created = await _service.RecordDriverPayoutAsync(User, dto, ct);
                return CreatedAtAction(nameof(GetSettlementPaymentById), new { id = created.Id }, Wrap(created, "Driver payout recorded successfully"));
            });

        [HttpPost("settlement-payments/recover-driver")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Add)]
        [ProducesResponseType(typeof(ExpenseApiResponseDto<SettlementPaymentDto>), StatusCodes.Status201Created)]
        public async Task<IActionResult> RecordDriverRecovery([FromBody] RecordSettlementPaymentDto dto, CancellationToken ct) =>
            await ExecuteAsync(async () =>
            {
                var created = await _service.RecordDriverRecoveryAsync(User, dto, ct);
                return CreatedAtAction(nameof(GetSettlementPaymentById), new { id = created.Id }, Wrap(created, "Driver recovery recorded successfully"));
            });

        [HttpPost("settlement-payments/{id:int}/reverse")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Close)]
        public async Task<IActionResult> ReverseSettlementPayment(int id, [FromBody] ExpenseWorkflowActionDto action, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.ReverseSettlementPaymentAsync(User, id, action, ct), "Settlement payment reversed successfully")));

        [HttpGet("settlement-payments/history")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetPaymentHistory([FromQuery] int? settlementId, [FromQuery] int? driverId, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(Wrap(await _service.GetPaymentHistoryAsync(User, settlementId, driverId, ct), "Settlement payment history retrieved successfully")));

        [HttpGet("settlement-payments/outstanding-balances")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetOutstandingDriverBalances([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            await ExecuteAsync(async () => Ok(await _service.GetOutstandingDriverBalancesAsync(User, query, ct)));

        // ================= G. REPORTS & EXPORTS (EXCEL, CSV, PDF) =================

        [HttpGet("reports/trip-expenses")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public Task<IActionResult> GetTripExpenseReport([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            ExecuteReportOrExportAsync("trip-expenses", query, () => _service.GetTripExpenseReportAsync(User, query, ct), ct);

        [HttpGet("reports/driver-expenses")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public Task<IActionResult> GetDriverExpenseReport([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            ExecuteReportOrExportAsync("driver-expenses", query, () => _service.GetDriverExpenseReportAsync(User, query, ct), ct);

        [HttpGet("reports/categories")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public Task<IActionResult> GetCategoryReport([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            ExecuteReportOrExportAsync("categories", query, () => _service.GetExpenseCategoryReportAsync(User, query, ct), ct);

        [HttpGet("reports/pending-approvals")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public Task<IActionResult> GetPendingApprovalReport([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            ExecuteReportOrExportAsync("pending-approvals", query, () => _service.GetPendingExpenseApprovalReportAsync(User, query, ct), ct);

        [HttpGet("reports/driver-advances")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public Task<IActionResult> GetDriverAdvanceReport([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            ExecuteReportOrExportAsync("driver-advances", query, () => _service.GetDriverAdvanceReportAsync(User, query, ct), ct);

        [HttpGet("reports/advance-utilization")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public Task<IActionResult> GetAdvanceUtilizationReport([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            ExecuteReportOrExportAsync("advance-utilization", query, () => _service.GetAdvanceUtilizationReportAsync(User, query, ct), ct);

        [HttpGet("reports/settlements")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public Task<IActionResult> GetDriverSettlementReport([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            ExecuteReportOrExportAsync("settlements", query, () => _service.GetDriverSettlementReportAsync(User, query, ct), ct);

        [HttpGet("reports/driver-payable")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public Task<IActionResult> GetDriverPayableReport([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            ExecuteReportOrExportAsync("driver-payable", query, () => _service.GetDriverPayableReportAsync(User, query, ct), ct);

        [HttpGet("reports/driver-recoverable")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public Task<IActionResult> GetDriverRecoverableReport([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            ExecuteReportOrExportAsync("driver-recoverable", query, () => _service.GetDriverRecoverableReportAsync(User, query, ct), ct);

        [HttpGet("reports/settlement-payments")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public Task<IActionResult> GetSettlementPaymentReport([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            ExecuteReportOrExportAsync("settlement-payments", query, () => _service.GetSettlementPaymentReportAsync(User, query, ct), ct);

        [HttpGet("reports/branch-expenses")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public Task<IActionResult> GetBranchExpenseReport([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            ExecuteReportOrExportAsync("branch-expenses", query, () => _service.GetBranchExpenseReportAsync(User, query, ct), ct);

        [HttpGet("reports/monthly-expenses")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public Task<IActionResult> GetMonthlyExpenseReport([FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            ExecuteReportOrExportAsync("monthly-expenses", query, () => _service.GetMonthlyExpenseReportAsync(User, query, ct), ct);

        [HttpGet("reports/{reportKey}/export")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Export)]
        public Task<IActionResult> ExportReport(string reportKey, [FromQuery] LogisticsExpenseQueryDto query, CancellationToken ct) =>
            ExecuteFileAsync(() => _exportService.ExportReportAsync(User, reportKey, query, ct));

        // ================= HELPERS =================

        private async Task<IActionResult> ExecuteReportOrExportAsync<T>(
            string reportKey,
            LogisticsExpenseQueryDto query,
            Func<Task<ExpensePagedResponseDto<T>>> dataAction,
            CancellationToken ct)
        {
            if (!string.IsNullOrWhiteSpace(query.Export))
            {
                bool canExport = await _permissionService.HasPermission(User, ModuleIds.ExpensesAndSettlements, nameof(PermissionAction.Export));
                if (!canExport)
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Export permission is required for Expenses & Settlements." });
                }

                return await ExecuteFileAsync(() => _exportService.ExportReportAsync(User, reportKey, query, ct));
            }

            return await ExecuteAsync(async () => Ok(await dataAction()));
        }

        private async Task<IActionResult> ExecuteAsync(Func<Task<IActionResult>> action)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Validation failed",
                    errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList()
                });
            }

            try
            {
                return await action();
            }
            catch (UnauthorizedAccessException ex)
            {
                return Unauthorized(new { success = false, message = ex.Message });
            }
            catch (LogisticsReportForbiddenException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = ex.Message });
            }
            catch (LogisticsExpenseConflictException ex)
            {
                return Conflict(new { success = false, message = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { success = false, message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
        }

        // ================= H. PAYROLL BRIDGE TRANSFERS =================

        [HttpGet("payroll-transfers")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> GetPayrollTransfers([FromQuery] string? payrollPeriod = null, [FromQuery] string? employeeId = null, CancellationToken ct = default) =>
            await ExecuteAsync(async () => Ok(Wrap(await _payrollBridgeService.GetTransferHistoryAsync(User, payrollPeriod, employeeId, ct), "Payroll transfer history retrieved successfully")));

        [HttpPost("payroll-transfers/preview")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.View)]
        public async Task<IActionResult> PreviewPayrollTransfer([FromBody] PayrollTransferPreviewRequestDto request, CancellationToken ct = default) =>
            await ExecuteAsync(async () => Ok(Wrap(await _payrollBridgeService.PreviewTransferAsync(User, request, ct), "Payroll transfer preview generated")));

        [HttpPost("payroll-transfers")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Approve)]
        public async Task<IActionResult> ExecutePayrollTransfer([FromBody] PayrollTransferRequestDto request, CancellationToken ct = default) =>
            await ExecuteAsync(async () => Ok(Wrap(await _payrollBridgeService.TransferAsync(User, request, ct), "Payroll transfer processed")));

        [HttpPost("payroll-transfers/{id:int}/retry")]
        [Permission(ModuleIds.ExpensesAndSettlements, PermissionAction.Approve)]
        public async Task<IActionResult> RetryPayrollTransfer(int id, CancellationToken ct = default) =>
            await ExecuteAsync(async () => Ok(Wrap(await _payrollBridgeService.RetryFailedTransferAsync(User, id, ct), "Payroll transfer retried")));

        private async Task<IActionResult> ExecuteFileAsync(Func<Task<ExpenseExportResult>> action)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Validation failed",
                    errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList()
                });
            }

            try
            {
                var result = await action();
                return File(result.Content, result.ContentType, result.FileName);
            }
            catch (UnauthorizedAccessException ex)
            {
                return Unauthorized(new { success = false, message = ex.Message });
            }
            catch (LogisticsReportForbiddenException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = ex.Message });
            }
            catch (LogisticsExpenseConflictException ex)
            {
                return Conflict(new { success = false, message = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { success = false, message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
        }

        private static ExpenseApiResponseDto<T> Wrap<T>(T data, string message) => new()
        {
            Success = true,
            Message = message,
            Data = data
        };
    }
}
