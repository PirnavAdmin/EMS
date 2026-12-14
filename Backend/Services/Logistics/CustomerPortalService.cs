using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class CustomerPortalService : ICustomerPortalService
    {
        private readonly AppDbContext _context;
        private readonly MasterDbContext _masterDb;
        private readonly ITenantProvider _tenantProvider;
        private readonly IConfiguration _config;
        private readonly INumberSequenceService _sequenceService;
        private readonly IRateCalculationService _rateCalculationService;
        private readonly IAuditLogService _auditLogService;

        public CustomerPortalService(
            AppDbContext context,
            MasterDbContext masterDb,
            ITenantProvider tenantProvider,
            IConfiguration config,
            INumberSequenceService sequenceService,
            IRateCalculationService rateCalculationService,
            IAuditLogService auditLogService)
        {
            _context = context;
            _masterDb = masterDb;
            _tenantProvider = tenantProvider;
            _config = config;
            _sequenceService = sequenceService;
            _rateCalculationService = rateCalculationService;
            _auditLogService = auditLogService;
        }

        public async Task<CustomerPortalLoginResponseDto> LoginAsync(CustomerPortalLoginDto request, CancellationToken ct = default)
        {
            var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(request.Password))
                throw new UnauthorizedAccessException("Email and password are required.");

            string orgCode = (request.OrganizationCode ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(orgCode))
            {
                var org = await _masterDb.Organizations
                    .AsNoTracking()
                    .FirstOrDefaultAsync(o => !o.IsDeleted && o.OrganizationCode.ToLower() == orgCode.ToLower(), ct);
                if (org == null)
                    throw new UnauthorizedAccessException("Invalid organization or credentials.");

                _tenantProvider.SetCurrentTenant(org.OrganizationCode);
                orgCode = org.OrganizationCode;
            }

            var portalUser = await _context.LogisticsCustomerPortalUsers
                .FirstOrDefaultAsync(u => !u.IsDeleted && u.Email.ToLower() == email, ct);

            if (portalUser == null || !portalUser.IsActive)
                throw new UnauthorizedAccessException("Invalid credentials or inactive portal account.");

            if (!BCrypt.Net.BCrypt.Verify(request.Password, portalUser.PasswordHash))
                throw new UnauthorizedAccessException("Invalid credentials.");

            var customer = await _context.LogisticsCustomers
                .AsNoTracking()
                .FirstOrDefaultAsync(c =>
                    c.Id == portalUser.CustomerId &&
                    c.OrganizationId == portalUser.OrganizationId &&
                    !c.IsDeleted &&
                    c.IsActive, ct);

            if (customer == null)
                throw new UnauthorizedAccessException("Customer account is inactive.");

            if (string.IsNullOrWhiteSpace(orgCode))
            {
                var org = await _masterDb.Organizations
                    .AsNoTracking()
                    .FirstOrDefaultAsync(o => o.Id == portalUser.OrganizationId && !o.IsDeleted, ct);
                orgCode = org?.OrganizationCode ?? string.Empty;
            }

            portalUser.LastLoginAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);

            var token = GeneratePortalJwt(portalUser, customer, orgCode);

            return new CustomerPortalLoginResponseDto
            {
                Status = true,
                Message = "Login successful.",
                Token = token,
                AccountType = "CustomerPortal",
                CustomerUserId = portalUser.Id,
                CustomerId = customer.Id,
                OrganizationId = portalUser.OrganizationId,
                OrganizationCode = orgCode,
                CustomerName = customer.CustomerName,
                Email = portalUser.Email
            };
        }

        public async Task<PortalProfileDto> RegisterPortalUserAsync(
            int organizationId,
            RegisterCustomerPortalUserDto request,
            string actor,
            CancellationToken ct = default)
        {
            var customer = await _context.LogisticsCustomers
                .AsNoTracking()
                .FirstOrDefaultAsync(c =>
                    c.Id == request.CustomerId &&
                    c.OrganizationId == organizationId &&
                    !c.IsDeleted &&
                    c.IsActive, ct)
                ?? throw new KeyNotFoundException("Customer not found in your organization.");

            var email = request.Email.Trim().ToLowerInvariant();
            bool exists = await _context.LogisticsCustomerPortalUsers
                .AsNoTracking()
                .AnyAsync(u => u.OrganizationId == organizationId && !u.IsDeleted && u.Email.ToLower() == email, ct);

            if (exists)
                throw new InvalidOperationException($"Portal user with email '{email}' already exists in this organization.");

            var entity = new CustomerPortalUser
            {
                OrganizationId = organizationId,
                CustomerId = customer.Id,
                Email = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
                FullName = request.FullName.Trim(),
                Phone = request.Phone?.Trim(),
                IsActive = true,
                IsDeleted = false,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsCustomerPortalUsers.Add(entity);
            await _context.SaveChangesAsync(ct);

            await _auditLogService.LogActionAsync("PORTAL_USER_CREATED", "CustomerPortal", "CustomerPortalUser", entity.Id.ToString(), $"Created portal login for Customer #{customer.Id} by {actor}");

            return new PortalProfileDto
            {
                CustomerId = customer.Id,
                CustomerCode = customer.CustomerCode,
                CustomerName = customer.CustomerName,
                CustomerType = customer.CustomerType,
                ContactPerson = customer.ContactPerson,
                Phone = customer.Phone,
                Email = customer.Email,
                BillingAddress = customer.BillingAddress,
                PortalUserFullName = entity.FullName,
                PortalUserEmail = entity.Email
            };
        }

        public async Task<PortalDashboardDto> GetDashboardAsync(PortalIdentityContext ctx, CancellationToken ct = default)
        {
            var activeBookings = await _context.LogisticsBookings
                .AsNoTracking()
                .CountAsync(b => b.OrganizationId == ctx.OrganizationId && b.CustomerId == ctx.CustomerId && !b.IsDeleted && b.BookingStatus != "CANCELLED", ct);

            var shipments = _context.LogisticsShipments
                .AsNoTracking()
                .Where(s => s.OrganizationId == ctx.OrganizationId && s.CustomerId == ctx.CustomerId && !s.IsDeleted);

            var activeConsignments = await shipments.CountAsync(s => s.ShipmentStatus != "DELIVERED" && s.ShipmentStatus != "CANCELLED", ct);
            var inTransit = await shipments.CountAsync(s => s.ShipmentStatus == "IN_TRANSIT" || s.ShipmentStatus == "DISPATCHED", ct);
            var delivered = await shipments.CountAsync(s => s.ShipmentStatus == "DELIVERED", ct);

            var openInvoicesQuery = _context.LogisticsInvoices
                .AsNoTracking()
                .Where(i => i.OrganizationId == ctx.OrganizationId && i.CustomerId == ctx.CustomerId && !i.IsDeleted && i.OutstandingAmount > 0m && i.InvoiceStatus != "CANCELLED");

            var openInvoices = await openInvoicesQuery.CountAsync(ct);
            var totalOutstanding = await openInvoicesQuery.SumAsync(i => (decimal?)i.OutstandingAmount, ct) ?? 0m;

            var recentCutoff = DateTime.UtcNow.AddDays(-30);
            var recentPaymentsTotal = await _context.LogisticsCustomerPayments
                .AsNoTracking()
                .Where(p => p.OrganizationId == ctx.OrganizationId && p.CustomerId == ctx.CustomerId && !p.IsDeleted && p.Status != "REVERSED" && p.PaymentDate >= recentCutoff)
                .SumAsync(p => (decimal?)p.AmountReceived, ct) ?? 0m;

            return new PortalDashboardDto
            {
                ActiveBookings = activeBookings,
                ActiveConsignments = activeConsignments,
                InTransitShipments = inTransit,
                DeliveredShipments = delivered,
                OpenInvoices = openInvoices,
                TotalOutstandingAmount = Math.Round(totalOutstanding, 2, MidpointRounding.AwayFromZero),
                RecentPaymentsTotal = Math.Round(recentPaymentsTotal, 2, MidpointRounding.AwayFromZero)
            };
        }

        public async Task<PortalBookingDto> CreateBookingAsync(PortalIdentityContext ctx, PortalCreateBookingDto request, CancellationToken ct = default)
        {
            if (request.BranchId.HasValue)
            {
                bool branchValid = await _context.Branches
                    .AsNoTracking()
                    .AnyAsync(b => b.Id == request.BranchId.Value && b.OrganizationId == ctx.OrganizationId, ct);
                if (!branchValid)
                    throw new InvalidOperationException("Selected branch does not belong to your organization.");
            }

            decimal quotedAmount = 0m;
            if (request.RouteId.HasValue || request.MaterialCategoryId.HasValue)
            {
                var quote = await _rateCalculationService.CalculateQuoteAsync(ctx.OrganizationId, ctx.Email, new QuoteCalculationRequestDto
                {
                    CustomerId = ctx.CustomerId,
                    RouteId = request.RouteId,
                    MaterialCategoryId = request.MaterialCategoryId,
                    WeightKg = request.WeightKg
                });
                quotedAmount = quote.FinalTotal;
            }

            var bookingNumber = await _sequenceService.GenerateNextCodeAsync(ctx.OrganizationId, "BKG", ctx.Email, "BKG-");
            var now = DateTime.UtcNow;

            var booking = new LogisticsBooking
            {
                OrganizationId = ctx.OrganizationId,
                CustomerId = ctx.CustomerId, // Strictly forced from authenticated portal context
                BranchId = request.BranchId,
                OriginLocationId = request.OriginLocationId,
                DestinationLocationId = request.DestinationLocationId,
                RouteId = request.RouteId,
                MaterialCategoryId = request.MaterialCategoryId,
                BookingNumber = bookingNumber,
                BookingDate = now,
                OriginAddress = request.OriginAddress.Trim(),
                DestinationAddress = request.DestinationAddress.Trim(),
                WeightKg = request.WeightKg,
                VolumeCbm = request.VolumeCbm,
                QuotedAmount = quotedAmount,
                AgreedFreightAmount = quotedAmount,
                BookingStatus = "PENDING_REVIEW",
                ExpectedPickupDate = request.ExpectedPickupDate,
                ExpectedDeliveryDate = request.ExpectedDeliveryDate,
                Notes = request.Notes?.Trim(),
                IsActive = true,
                IsDeleted = false,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.LogisticsBookings.Add(booking);
            await _context.SaveChangesAsync(ct);

            return MapBooking(booking);
        }

        public async Task<(List<PortalBookingDto> Items, int Total)> GetBookingsAsync(PortalIdentityContext ctx, int pageNumber, int pageSize, string? status, CancellationToken ct = default)
        {
            var page = Math.Max(1, pageNumber);
            var size = Math.Clamp(pageSize, 1, 100);

            var query = _context.LogisticsBookings
                .AsNoTracking()
                .Where(b => b.OrganizationId == ctx.OrganizationId && b.CustomerId == ctx.CustomerId && !b.IsDeleted);

            if (!string.IsNullOrWhiteSpace(status))
            {
                var st = status.Trim().ToUpperInvariant();
                query = query.Where(b => b.BookingStatus == st);
            }

            var total = await query.CountAsync(ct);
            var rows = await query
                .OrderByDescending(b => b.BookingDate)
                .ThenByDescending(b => b.Id)
                .Skip((page - 1) * size)
                .Take(size)
                .ToListAsync(ct);

            return (rows.Select(MapBooking).ToList(), total);
        }

        public async Task<PortalBookingDto?> GetBookingByIdAsync(PortalIdentityContext ctx, int bookingId, CancellationToken ct = default)
        {
            var booking = await _context.LogisticsBookings
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.Id == bookingId && b.OrganizationId == ctx.OrganizationId && b.CustomerId == ctx.CustomerId && !b.IsDeleted, ct);
            return booking == null ? null : MapBooking(booking);
        }

        public async Task<(List<PortalConsignmentDto> Items, int Total)> GetConsignmentsAsync(PortalIdentityContext ctx, int pageNumber, int pageSize, string? status, CancellationToken ct = default)
        {
            var page = Math.Max(1, pageNumber);
            var size = Math.Clamp(pageSize, 1, 100);

            var query = _context.LogisticsShipments
                .AsNoTracking()
                .Where(s => s.OrganizationId == ctx.OrganizationId && s.CustomerId == ctx.CustomerId && !s.IsDeleted);

            if (!string.IsNullOrWhiteSpace(status))
            {
                var st = status.Trim().ToUpperInvariant();
                query = query.Where(s => s.ShipmentStatus == st);
            }

            var total = await query.CountAsync(ct);
            var rows = await query
                .OrderByDescending(s => s.BookingDate)
                .ThenByDescending(s => s.Id)
                .Skip((page - 1) * size)
                .Take(size)
                .ToListAsync(ct);

            return (rows.Select(MapConsignment).ToList(), total);
        }

        public async Task<PortalConsignmentDto?> GetConsignmentByIdAsync(PortalIdentityContext ctx, int shipmentId, CancellationToken ct = default)
        {
            var ship = await _context.LogisticsShipments
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == shipmentId && s.OrganizationId == ctx.OrganizationId && s.CustomerId == ctx.CustomerId && !s.IsDeleted, ct);
            return ship == null ? null : MapConsignment(ship);
        }

        public async Task<PortalTrackingDto?> GetTrackingAsync(PortalIdentityContext ctx, int shipmentId, CancellationToken ct = default)
        {
            var ship = await _context.LogisticsShipments
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == shipmentId && s.OrganizationId == ctx.OrganizationId && s.CustomerId == ctx.CustomerId && !s.IsDeleted, ct);
            if (ship == null) return null;

            var events = await _context.LogisticsShipmentStatusHistory
                .AsNoTracking()
                .Where(h => h.ShipmentId == ship.Id && h.OrganizationId == ctx.OrganizationId)
                .OrderBy(h => h.ChangedAt)
                .Select(h => new PortalTrackingEventDto
                {
                    Status = h.NewStatus,
                    LocationName = h.LocationName,
                    EventAt = h.ChangedAt,
                    Remarks = h.Remarks
                })
                .ToListAsync(ct);

            return new PortalTrackingDto
            {
                ShipmentId = ship.Id,
                ShipmentNumber = ship.ShipmentNumber,
                ShipmentStatus = ship.ShipmentStatus,
                DeliveryStatus = ship.DeliveryStatus,
                OriginName = ship.OriginName,
                DestinationName = ship.DestinationName,
                ExpectedDeliveryDate = ship.ExpectedDeliveryDate,
                ActualDeliveryDate = ship.ActualDeliveryDate,
                Timeline = events
            };
        }

        public async Task<PortalDocumentResult?> DownloadLrAsync(PortalIdentityContext ctx, int shipmentId, CancellationToken ct = default)
        {
            var ship = await _context.LogisticsShipments
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == shipmentId && s.OrganizationId == ctx.OrganizationId && s.CustomerId == ctx.CustomerId && !s.IsDeleted, ct);
            if (ship == null) return null;

            var bytes = GenerateSimplePdf($"Lorry Receipt (LR) - {ship.ShipmentNumber}", new[]
            {
                $"Shipment Number: {ship.ShipmentNumber}",
                $"Customer: {ctx.CustomerName}",
                $"Origin: {ship.OriginName ?? "N/A"}",
                $"Destination: {ship.DestinationName ?? "N/A"}",
                $"Booking Date: {ship.BookingDate:yyyy-MM-dd}",
                $"Weight (kg): {ship.WeightKg:0.00}",
                $"Status: {ship.ShipmentStatus}"
            });

            return new PortalDocumentResult { Content = bytes, FileName = $"LR-{ship.ShipmentNumber}.pdf" };
        }

        public async Task<PortalDocumentResult?> DownloadPodAsync(PortalIdentityContext ctx, int shipmentId, CancellationToken ct = default)
        {
            var ship = await _context.LogisticsShipments
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == shipmentId && s.OrganizationId == ctx.OrganizationId && s.CustomerId == ctx.CustomerId && !s.IsDeleted, ct);
            if (ship == null) return null;

            var delivery = await _context.LogisticsDeliveryRecords
                .AsNoTracking()
                .Where(d => d.ShipmentId == ship.Id && d.OrganizationId == ctx.OrganizationId && !d.IsDeleted)
                .OrderByDescending(d => d.DeliveredAt)
                .FirstOrDefaultAsync(ct);

            if (delivery == null)
                throw new InvalidOperationException("Proof of Delivery is not available yet for this shipment.");

            var bytes = GenerateSimplePdf($"Proof of Delivery (POD) - {ship.ShipmentNumber}", new[]
            {
                $"Shipment Number: {ship.ShipmentNumber}",
                $"Customer: {ctx.CustomerName}",
                $"Delivered At: {delivery.DeliveredAt:yyyy-MM-dd HH:mm} UTC",
                $"Received By: {delivery.ReceivedByName ?? "N/A"}",
                $"Outcome: {delivery.DeliveryOutcome}",
                $"Remarks: {delivery.Remarks ?? "-"}"
            });

            return new PortalDocumentResult { Content = bytes, FileName = $"POD-{ship.ShipmentNumber}.pdf" };
        }

        public async Task<PortalDocumentResult?> DownloadInvoiceAsync(PortalIdentityContext ctx, int invoiceId, CancellationToken ct = default)
        {
            var inv = await _context.LogisticsInvoices
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.Id == invoiceId && i.OrganizationId == ctx.OrganizationId && i.CustomerId == ctx.CustomerId && !i.IsDeleted, ct);
            if (inv == null) return null;

            var bytes = GenerateSimplePdf($"Freight Invoice - {inv.InvoiceNumber}", new[]
            {
                $"Invoice Number: {inv.InvoiceNumber}",
                $"Customer: {ctx.CustomerName}",
                $"Invoice Date: {inv.InvoiceDate:yyyy-MM-dd}",
                $"Due Date: {inv.DueDate:yyyy-MM-dd}",
                $"Subtotal: {inv.SubTotal:0.00}",
                $"Discount: {inv.DiscountAmount:0.00}",
                $"CGST: {inv.CgstAmount:0.00} | SGST: {inv.SgstAmount:0.00} | IGST: {inv.IgstAmount:0.00}",
                $"Total Amount: {inv.TotalAmount:0.00}",
                $"Paid: {inv.PaidAmount:0.00} | Outstanding: {inv.OutstandingAmount:0.00}",
                $"Status: {inv.InvoiceStatus}"
            });

            return new PortalDocumentResult { Content = bytes, FileName = $"Invoice-{inv.InvoiceNumber}.pdf" };
        }

        public async Task<(List<PortalPaymentDto> Items, int Total)> GetPaymentsAsync(PortalIdentityContext ctx, int pageNumber, int pageSize, CancellationToken ct = default)
        {
            var page = Math.Max(1, pageNumber);
            var size = Math.Clamp(pageSize, 1, 100);

            var query = _context.LogisticsCustomerPayments
                .AsNoTracking()
                .Where(p => p.OrganizationId == ctx.OrganizationId && p.CustomerId == ctx.CustomerId && !p.IsDeleted);

            var total = await query.CountAsync(ct);
            var rows = await query
                .OrderByDescending(p => p.PaymentDate)
                .ThenByDescending(p => p.Id)
                .Skip((page - 1) * size)
                .Take(size)
                .Select(p => new PortalPaymentDto
                {
                    Id = p.Id,
                    ReceiptNumber = p.ReceiptNumber,
                    PaymentDate = p.PaymentDate,
                    PaymentMode = p.PaymentMethod,
                    TransactionReference = p.TransactionReference,
                    AmountReceived = p.AmountReceived,
                    AllocatedAmount = p.AllocatedAmount,
                    UnallocatedAmount = p.UnallocatedAmount,
                    Status = p.Status
                })
                .ToListAsync(ct);

            return (rows, total);
        }

        public async Task<PortalProfileDto> GetProfileAsync(PortalIdentityContext ctx, CancellationToken ct = default)
        {
            var customer = await _context.LogisticsCustomers
                .AsNoTracking()
                .FirstAsync(c => c.Id == ctx.CustomerId && c.OrganizationId == ctx.OrganizationId, ct);

            var user = await _context.LogisticsCustomerPortalUsers
                .AsNoTracking()
                .FirstAsync(u => u.Id == ctx.CustomerUserId && u.OrganizationId == ctx.OrganizationId, ct);

            return MapProfile(customer, user);
        }

        public async Task<PortalProfileDto> UpdateProfileAsync(PortalIdentityContext ctx, UpdatePortalProfileDto request, CancellationToken ct = default)
        {
            var customer = await _context.LogisticsCustomers
                .FirstAsync(c => c.Id == ctx.CustomerId && c.OrganizationId == ctx.OrganizationId, ct);

            var user = await _context.LogisticsCustomerPortalUsers
                .FirstAsync(u => u.Id == ctx.CustomerUserId && u.OrganizationId == ctx.OrganizationId, ct);

            // Strictly update only safe profile fields; never OrganizationId, CustomerId, CreditLimit, or roles
            if (!string.IsNullOrWhiteSpace(request.FullName))
                user.FullName = request.FullName.Trim();
            if (request.ContactPerson != null)
                customer.ContactPerson = request.ContactPerson.Trim();
            if (request.Phone != null)
            {
                customer.Phone = request.Phone.Trim();
                user.Phone = request.Phone.Trim();
            }
            if (request.BillingAddress != null)
                customer.BillingAddress = request.BillingAddress.Trim();

            customer.UpdatedAt = DateTime.UtcNow;
            user.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);

            return MapProfile(customer, user);
        }

        private string GeneratePortalJwt(CustomerPortalUser user, LogisticsCustomer customer, string orgCode)
        {
            var key = _config["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
            var creds = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                new("AccountType", "CustomerPortal"),
                new("SubjectType", "CustomerPortal"),
                new(ClaimTypes.Role, "Customer"),
                new(ClaimTypes.Email, user.Email),
                new("CustomerUserId", user.Id.ToString()),
                new("CustomerId", customer.Id.ToString()),
                new("OrganizationId", user.OrganizationId.ToString()),
                new("OrganizationCode", orgCode)
            };

            var token = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Audience"],
                claims: claims,
                expires: DateTime.UtcNow.AddHours(2),
                signingCredentials: creds);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        private static byte[] GenerateSimplePdf(string title, IEnumerable<string> lines)
        {
            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24);
                    page.Header().Text(title).SemiBold().FontSize(16);
                    page.Content().Column(col =>
                    {
                        col.Spacing(6);
                        foreach (var line in lines)
                            col.Item().Text(line).FontSize(11);
                    });
                });
            }).GeneratePdf();
        }

        private static PortalBookingDto MapBooking(LogisticsBooking b) => new()
        {
            Id = b.Id,
            BookingNumber = b.BookingNumber,
            BookingDate = b.BookingDate,
            OriginAddress = b.OriginAddress,
            DestinationAddress = b.DestinationAddress,
            WeightKg = b.WeightKg,
            VolumeCbm = b.VolumeCbm ?? 0m,
            QuotedAmount = b.QuotedAmount,
            AgreedFreightAmount = b.AgreedFreightAmount,
            BookingStatus = b.BookingStatus,
            ExpectedPickupDate = b.ExpectedPickupDate,
            ExpectedDeliveryDate = b.ExpectedDeliveryDate,
            Notes = b.Notes
        };

        private static PortalConsignmentDto MapConsignment(LogisticsShipment s) => new()
        {
            Id = s.Id,
            ShipmentNumber = s.ShipmentNumber,
            BookingId = s.BookingId,
            OriginName = s.OriginName,
            DestinationName = s.DestinationName,
            BookingDate = s.BookingDate,
            DispatchedAt = s.DispatchedAt,
            ExpectedDeliveryDate = s.ExpectedDeliveryDate,
            ActualDeliveryDate = s.ActualDeliveryDate,
            ShipmentStatus = s.ShipmentStatus,
            DeliveryStatus = s.DeliveryStatus,
            WeightKg = s.WeightKg
        };

        private static PortalProfileDto MapProfile(LogisticsCustomer c, CustomerPortalUser u) => new()
        {
            CustomerId = c.Id,
            CustomerCode = c.CustomerCode,
            CustomerName = c.CustomerName,
            CustomerType = c.CustomerType,
            ContactPerson = c.ContactPerson,
            Phone = c.Phone,
            Email = c.Email,
            BillingAddress = c.BillingAddress,
            PortalUserFullName = u.FullName,
            PortalUserEmail = u.Email
        };
    }
}
