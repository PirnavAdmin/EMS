using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class CustomerPortalLoginDto
    {
        [Required, EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        public string Password { get; set; } = string.Empty;

        [MaxLength(64)]
        public string? OrganizationCode { get; set; }
    }

    public class RegisterCustomerPortalUserDto
    {
        [Range(1, int.MaxValue)]
        public int CustomerId { get; set; }

        [Required, EmailAddress, MaxLength(150)]
        public string Email { get; set; } = string.Empty;

        [Required, MinLength(6), MaxLength(100)]
        public string Password { get; set; } = string.Empty;

        [Required, MaxLength(150)]
        public string FullName { get; set; } = string.Empty;

        [MaxLength(32)]
        public string? Phone { get; set; }
    }

    public class CustomerPortalLoginResponseDto
    {
        public bool Status { get; set; } = true;
        public string Message { get; set; } = "Login successful.";
        public string Token { get; set; } = string.Empty;
        public string AccountType { get; set; } = "CustomerPortal";
        public int CustomerUserId { get; set; }
        public int CustomerId { get; set; }
        public int OrganizationId { get; set; }
        public string OrganizationCode { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
    }

    public class PortalDashboardDto
    {
        public int ActiveBookings { get; set; }
        public int ActiveConsignments { get; set; }
        public int InTransitShipments { get; set; }
        public int DeliveredShipments { get; set; }
        public int OpenInvoices { get; set; }
        public decimal TotalOutstandingAmount { get; set; }
        public decimal RecentPaymentsTotal { get; set; }
    }

    public class PortalCreateBookingDto
    {
        public int? BranchId { get; set; }
        public int? OriginLocationId { get; set; }
        public int? DestinationLocationId { get; set; }
        public int? RouteId { get; set; }
        public int? MaterialCategoryId { get; set; }
        [Required, MaxLength(300)]
        public string OriginAddress { get; set; } = string.Empty;
        [Required, MaxLength(300)]
        public string DestinationAddress { get; set; } = string.Empty;
        [Range(0.01, 1000000)]
        public decimal WeightKg { get; set; }
        [Range(0, 1000000)]
        public decimal VolumeCbm { get; set; }
        public DateTime? ExpectedPickupDate { get; set; }
        public DateTime? ExpectedDeliveryDate { get; set; }
        [MaxLength(500)]
        public string? Notes { get; set; }
    }

    public class PortalBookingDto
    {
        public int Id { get; set; }
        public string BookingNumber { get; set; } = string.Empty;
        public DateTime BookingDate { get; set; }
        public string OriginAddress { get; set; } = string.Empty;
        public string DestinationAddress { get; set; } = string.Empty;
        public decimal WeightKg { get; set; }
        public decimal VolumeCbm { get; set; }
        public decimal QuotedAmount { get; set; }
        public decimal AgreedFreightAmount { get; set; }
        public string BookingStatus { get; set; } = string.Empty;
        public DateTime? ExpectedPickupDate { get; set; }
        public DateTime? ExpectedDeliveryDate { get; set; }
        public string? Notes { get; set; }
    }

    public class PortalConsignmentDto
    {
        public int Id { get; set; }
        public string ShipmentNumber { get; set; } = string.Empty;
        public int? BookingId { get; set; }
        public string? OriginName { get; set; }
        public string? DestinationName { get; set; }
        public DateTime BookingDate { get; set; }
        public DateTime? DispatchedAt { get; set; }
        public DateTime? ExpectedDeliveryDate { get; set; }
        public DateTime? ActualDeliveryDate { get; set; }
        public string ShipmentStatus { get; set; } = string.Empty;
        public string DeliveryStatus { get; set; } = string.Empty;
        public decimal WeightKg { get; set; }
    }

    public class PortalTrackingEventDto
    {
        public string Status { get; set; } = string.Empty;
        public string? LocationName { get; set; }
        public DateTime EventAt { get; set; }
        public string? Remarks { get; set; }
    }

    public class PortalTrackingDto
    {
        public int ShipmentId { get; set; }
        public string ShipmentNumber { get; set; } = string.Empty;
        public string ShipmentStatus { get; set; } = string.Empty;
        public string DeliveryStatus { get; set; } = string.Empty;
        public string? OriginName { get; set; }
        public string? DestinationName { get; set; }
        public DateTime? ExpectedDeliveryDate { get; set; }
        public DateTime? ActualDeliveryDate { get; set; }
        public List<PortalTrackingEventDto> Timeline { get; set; } = new();
    }

    public class PortalPaymentDto
    {
        public int Id { get; set; }
        public string ReceiptNumber { get; set; } = string.Empty;
        public DateTime PaymentDate { get; set; }
        public string PaymentMode { get; set; } = string.Empty;
        public string? TransactionReference { get; set; }
        public decimal AmountReceived { get; set; }
        public decimal AllocatedAmount { get; set; }
        public decimal UnallocatedAmount { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    public class PortalProfileDto
    {
        public int CustomerId { get; set; }
        public string CustomerCode { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerType { get; set; } = string.Empty;
        public string? ContactPerson { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? BillingAddress { get; set; }
        public string PortalUserFullName { get; set; } = string.Empty;
        public string PortalUserEmail { get; set; } = string.Empty;
    }

    public class UpdatePortalProfileDto
    {
        [MaxLength(150)]
        public string? FullName { get; set; }
        [MaxLength(150)]
        public string? ContactPerson { get; set; }
        [MaxLength(32)]
        public string? Phone { get; set; }
        [MaxLength(500)]
        public string? BillingAddress { get; set; }
    }

    public class CreateCustomerSupportTicketDto
    {
        [Required, MaxLength(200)]
        public string Title { get; set; } = string.Empty;
        [MaxLength(2000)]
        public string? Description { get; set; }
        [MaxLength(64)]
        public string Category { get; set; } = "GENERAL";
        [MaxLength(32)]
        public string Priority { get; set; } = "Medium";
    }

    public class CustomerSupportTicketDto
    {
        public int Id { get; set; }
        public string TicketNumber { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? Category { get; set; }
        public string Priority { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }

    public class PortalDocumentResult
    {
        public byte[] Content { get; set; } = Array.Empty<byte>();
        public string ContentType { get; set; } = "application/pdf";
        public string FileName { get; set; } = "document.pdf";
    }
}
