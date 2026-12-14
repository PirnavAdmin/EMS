using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ApiController]
    [Route("api/logistics/eway-bills")]
    public class LogisticsEwayBillController : ControllerBase
    {
        private readonly IEwayBillService _ewayBillService;

        public LogisticsEwayBillController(IEwayBillService ewayBillService)
        {
            _ewayBillService = ewayBillService;
        }

        [HttpGet]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> GetAll([FromQuery] string? documentType = null, [FromQuery] int? documentId = null, CancellationToken ct = default)
        {
            try
            {
                var items = await _ewayBillService.GetListAsync(User, documentType, documentId, ct);
                return Ok(new { success = true, data = items });
            }
            catch (LogisticsReportForbiddenException ex) { return StatusCode(403, new { success = false, message = ex.Message }); }
            catch (UnauthorizedAccessException ex) { return Unauthorized(new { success = false, message = ex.Message }); }
        }

        [HttpPost("generate")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Add)]
        public async Task<IActionResult> Generate([FromBody] GenerateEwayBillRequestDto request, CancellationToken ct = default)
        {
            try
            {
                var result = await _ewayBillService.GenerateAsync(User, request, ct);
                return Ok(new { success = true, data = result });
            }
            catch (LogisticsReportForbiddenException ex) { return StatusCode(403, new { success = false, message = ex.Message }); }
            catch (UnauthorizedAccessException ex) { return Unauthorized(new { success = false, message = ex.Message }); }
            catch (KeyNotFoundException ex) { return NotFound(new { success = false, message = ex.Message }); }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
        }

        [HttpPost("{id:int}/retry")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Add)]
        public async Task<IActionResult> Retry(int id, CancellationToken ct = default)
        {
            try
            {
                var result = await _ewayBillService.RetryAsync(User, id, ct);
                return Ok(new { success = true, data = result });
            }
            catch (LogisticsReportForbiddenException ex) { return StatusCode(403, new { success = false, message = ex.Message }); }
            catch (UnauthorizedAccessException ex) { return Unauthorized(new { success = false, message = ex.Message }); }
            catch (KeyNotFoundException ex) { return NotFound(new { success = false, message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { success = false, message = ex.Message }); }
        }

        [HttpGet("{id:int}/status")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.View)]
        public async Task<IActionResult> RefreshStatus(int id, CancellationToken ct = default)
        {
            try
            {
                var result = await _ewayBillService.RefreshStatusAsync(User, id, ct);
                return Ok(new { success = true, data = result });
            }
            catch (LogisticsReportForbiddenException ex) { return StatusCode(403, new { success = false, message = ex.Message }); }
            catch (UnauthorizedAccessException ex) { return Unauthorized(new { success = false, message = ex.Message }); }
            catch (KeyNotFoundException ex) { return NotFound(new { success = false, message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { success = false, message = ex.Message }); }
        }

        [HttpPost("{id:int}/cancel")]
        [Permission(ModuleIds.FreightAndBilling, PermissionAction.Close)]
        public async Task<IActionResult> Cancel(int id, [FromBody] CancelEwayBillRequestDto request, CancellationToken ct = default)
        {
            try
            {
                var result = await _ewayBillService.CancelAsync(User, id, request, ct);
                return Ok(new { success = true, data = result });
            }
            catch (LogisticsReportForbiddenException ex) { return StatusCode(403, new { success = false, message = ex.Message }); }
            catch (UnauthorizedAccessException ex) { return Unauthorized(new { success = false, message = ex.Message }); }
            catch (KeyNotFoundException ex) { return NotFound(new { success = false, message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { success = false, message = ex.Message }); }
        }
    }
}
