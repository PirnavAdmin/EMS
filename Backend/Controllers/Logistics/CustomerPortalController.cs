using System;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagementSystem.Controllers.Logistics
{
    [Authorize]
    [ServiceFilter(typeof(CustomerIsolationFilter))]
    [ApiController]
    [Route("api/portal")]
    public class CustomerPortalController : ControllerBase
    {
        private readonly ICustomerPortalService _portalService;
        private readonly ITicketService _ticketService;

        public CustomerPortalController(ICustomerPortalService portalService, ITicketService ticketService)
        {
            _portalService = portalService;
            _ticketService = ticketService;
        }

        private PortalIdentityContext PortalCtx =>
            (PortalIdentityContext)HttpContext.Items[CustomerIsolationFilter.HttpContextItemKey]!;

        [HttpGet("dashboard")]
        public async Task<IActionResult> GetDashboard(CancellationToken ct = default) =>
            Ok(new { success = true, data = await _portalService.GetDashboardAsync(PortalCtx, ct) });

        [HttpPost("bookings")]
        public async Task<IActionResult> CreateBooking([FromBody] PortalCreateBookingDto request, CancellationToken ct = default)
        {
            try
            {
                var result = await _portalService.CreateBookingAsync(PortalCtx, request, ct);
                return Ok(new { success = true, data = result });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
        }

        [HttpGet("bookings")]
        public async Task<IActionResult> GetBookings([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, [FromQuery] string? status = null, CancellationToken ct = default)
        {
            var (items, total) = await _portalService.GetBookingsAsync(PortalCtx, pageNumber, pageSize, status, ct);
            return Ok(new { success = true, data = items, totalRecords = total, pageNumber, pageSize });
        }

        [HttpGet("bookings/{id:int}")]
        public async Task<IActionResult> GetBookingById(int id, CancellationToken ct = default)
        {
            var item = await _portalService.GetBookingByIdAsync(PortalCtx, id, ct);
            return item == null ? NotFound(new { success = false, message = "Booking not found." }) : Ok(new { success = true, data = item });
        }

        [HttpGet("consignments")]
        public async Task<IActionResult> GetConsignments([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, [FromQuery] string? status = null, CancellationToken ct = default)
        {
            var (items, total) = await _portalService.GetConsignmentsAsync(PortalCtx, pageNumber, pageSize, status, ct);
            return Ok(new { success = true, data = items, totalRecords = total, pageNumber, pageSize });
        }

        [HttpGet("consignments/{id:int}")]
        public async Task<IActionResult> GetConsignmentById(int id, CancellationToken ct = default)
        {
            var item = await _portalService.GetConsignmentByIdAsync(PortalCtx, id, ct);
            return item == null ? NotFound(new { success = false, message = "Consignment not found." }) : Ok(new { success = true, data = item });
        }

        [HttpGet("tracking/{shipmentId:int}")]
        public async Task<IActionResult> GetTracking(int shipmentId, CancellationToken ct = default)
        {
            var tracking = await _portalService.GetTrackingAsync(PortalCtx, shipmentId, ct);
            return tracking == null ? NotFound(new { success = false, message = "Shipment tracking not found." }) : Ok(new { success = true, data = tracking });
        }

        [HttpGet("documents/lr/{shipmentId:int}")]
        public async Task<IActionResult> DownloadLr(int shipmentId, CancellationToken ct = default)
        {
            var doc = await _portalService.DownloadLrAsync(PortalCtx, shipmentId, ct);
            return doc == null ? NotFound(new { success = false, message = "LR document not found." }) : File(doc.Content, doc.ContentType, doc.FileName);
        }

        [HttpGet("documents/pod/{shipmentId:int}")]
        public async Task<IActionResult> DownloadPod(int shipmentId, CancellationToken ct = default)
        {
            try
            {
                var doc = await _portalService.DownloadPodAsync(PortalCtx, shipmentId, ct);
                return doc == null ? NotFound(new { success = false, message = "POD document not found." }) : File(doc.Content, doc.ContentType, doc.FileName);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
        }

        [HttpGet("documents/invoice/{invoiceId:int}")]
        public async Task<IActionResult> DownloadInvoice(int invoiceId, CancellationToken ct = default)
        {
            var doc = await _portalService.DownloadInvoiceAsync(PortalCtx, invoiceId, ct);
            return doc == null ? NotFound(new { success = false, message = "Invoice not found." }) : File(doc.Content, doc.ContentType, doc.FileName);
        }

        [HttpGet("payments")]
        public async Task<IActionResult> GetPayments([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        {
            var (items, total) = await _portalService.GetPaymentsAsync(PortalCtx, pageNumber, pageSize, ct);
            return Ok(new { success = true, data = items, totalRecords = total, pageNumber, pageSize });
        }

        [HttpGet("support-queries")]
        public async Task<IActionResult> GetSupportQueries([FromQuery] string? status = null)
        {
            var items = await _ticketService.GetCustomerTicketsAsync(PortalCtx.OrganizationId, PortalCtx.CustomerId, status);
            return Ok(new { success = true, data = items });
        }

        [HttpGet("support-queries/{id:int}")]
        public async Task<IActionResult> GetSupportQueryById(int id)
        {
            var item = await _ticketService.GetCustomerTicketByIdAsync(PortalCtx.OrganizationId, PortalCtx.CustomerId, id);
            return item == null ? NotFound(new { success = false, message = "Support query not found." }) : Ok(new { success = true, data = item });
        }

        [HttpPost("support-queries")]
        public async Task<IActionResult> CreateSupportQuery([FromBody] CreateCustomerSupportTicketDto request)
        {
            var created = await _ticketService.CreateCustomerTicketAsync(
                PortalCtx.OrganizationId,
                PortalCtx.CustomerId,
                PortalCtx.CustomerName,
                PortalCtx.Email,
                request);
            return Ok(new { success = true, data = created });
        }

        [HttpGet("profile")]
        public async Task<IActionResult> GetProfile(CancellationToken ct = default) =>
            Ok(new { success = true, data = await _portalService.GetProfileAsync(PortalCtx, ct) });

        [HttpPut("profile")]
        public async Task<IActionResult> UpdateProfile([FromBody] UpdatePortalProfileDto request, CancellationToken ct = default) =>
            Ok(new { success = true, data = await _portalService.UpdateProfileAsync(PortalCtx, request, ct) });
    }
}
