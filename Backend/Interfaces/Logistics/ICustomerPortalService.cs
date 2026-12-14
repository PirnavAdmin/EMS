using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;

namespace EmployeeManagementSystem.Interfaces.Logistics
{
    public interface ICustomerPortalService
    {
        Task<CustomerPortalLoginResponseDto> LoginAsync(CustomerPortalLoginDto request, CancellationToken ct = default);
        Task<PortalProfileDto> RegisterPortalUserAsync(int organizationId, RegisterCustomerPortalUserDto request, string actor, CancellationToken ct = default);
        Task<PortalDashboardDto> GetDashboardAsync(PortalIdentityContext ctx, CancellationToken ct = default);
        Task<PortalBookingDto> CreateBookingAsync(PortalIdentityContext ctx, PortalCreateBookingDto request, CancellationToken ct = default);
        Task<(List<PortalBookingDto> Items, int Total)> GetBookingsAsync(PortalIdentityContext ctx, int pageNumber, int pageSize, string? status, CancellationToken ct = default);
        Task<PortalBookingDto?> GetBookingByIdAsync(PortalIdentityContext ctx, int bookingId, CancellationToken ct = default);
        Task<(List<PortalConsignmentDto> Items, int Total)> GetConsignmentsAsync(PortalIdentityContext ctx, int pageNumber, int pageSize, string? status, CancellationToken ct = default);
        Task<PortalConsignmentDto?> GetConsignmentByIdAsync(PortalIdentityContext ctx, int shipmentId, CancellationToken ct = default);
        Task<PortalTrackingDto?> GetTrackingAsync(PortalIdentityContext ctx, int shipmentId, CancellationToken ct = default);
        Task<PortalDocumentResult?> DownloadLrAsync(PortalIdentityContext ctx, int shipmentId, CancellationToken ct = default);
        Task<PortalDocumentResult?> DownloadPodAsync(PortalIdentityContext ctx, int shipmentId, CancellationToken ct = default);
        Task<PortalDocumentResult?> DownloadInvoiceAsync(PortalIdentityContext ctx, int invoiceId, CancellationToken ct = default);
        Task<(List<PortalPaymentDto> Items, int Total)> GetPaymentsAsync(PortalIdentityContext ctx, int pageNumber, int pageSize, CancellationToken ct = default);
        Task<PortalProfileDto> GetProfileAsync(PortalIdentityContext ctx, CancellationToken ct = default);
        Task<PortalProfileDto> UpdateProfileAsync(PortalIdentityContext ctx, UpdatePortalProfileDto request, CancellationToken ct = default);
    }
}
