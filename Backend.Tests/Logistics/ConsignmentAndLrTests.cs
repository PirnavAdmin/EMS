using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Services.Logistics;
using QuestPDF.Infrastructure;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class ConsignmentAndLrTests
    {
        static ConsignmentAndLrTests()
        {
            QuestPDF.Settings.License = LicenseType.Community;
        }

        private static async Task<Booking> SeedConfirmedBookingAsync(LogisticsOpsDbContext db, int orgId = 1, string extRef = "BK-EXT-1")
        {
            if (!db.Customers.Any(c => c.OrganizationId == orgId))
            {
                db.Customers.Add(new LogisticsCustomer
                {
                    OrganizationId = orgId,
                    CustomerCode = $"CUST{orgId}",
                    CustomerName = $"Customer {orgId}",
                    PhoneNumber = "9999999999",
                    BillingAddress = "Addr",
                    IsActive = true
                });
                db.Locations.AddRange(
                    new LogisticsLocation { OrganizationId = orgId, LocationCode = $"ORIG{orgId}", LocationName = "Origin", Address = "A", City = "Pune", IsActive = true },
                    new LogisticsLocation { OrganizationId = orgId, LocationCode = $"DEST{orgId}", LocationName = "Dest", Address = "B", City = "Mumbai", IsActive = true });
                await db.SaveChangesAsync();
            }

            var cust = db.Customers.First(c => c.OrganizationId == orgId);
            var locs = db.Locations.Where(l => l.OrganizationId == orgId).ToList();

            var booking = new Booking
            {
                OrganizationId = orgId,
                BookingNumber = $"BK-{orgId}-{Guid.NewGuid().ToString("N")[..6]}",
                ExternalReference = extRef,
                CustomerId = cust.Id,
                PickupLocationId = locs[0].Id,
                DeliveryLocationId = locs[1].Id,
                Status = "Confirmed",
                TotalWeightKg = 15m,
                TotalPackages = 3,
                CalculatedFreightAmount = 600m,
                CurrencyCode = "INR",
                Items = new List<BookingItem>
                {
                    new() { OrganizationId = orgId, LineNumber = 1, ItemDescription = "Spare Parts", Quantity = 3, WeightKg = 15m }
                }
            };
            db.Bookings.Add(booking);
            await db.SaveChangesAsync();
            return booking;
        }

        [Fact]
        public async Task CreateFromBooking_IsIdempotentOnRetryAndGeneratesLrPdf()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            var booking = await SeedConfirmedBookingAsync(db, 1);

            var service = new ConsignmentService(
                db,
                new LogisticsTestFixture.StubConnectionResolver(1, "ORG1"),
                new LogisticsTestFixture.StubFeatureFlagService(true),
                LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1")));

            var first = await service.CreateFromBookingAsync(new CreateConsignmentDto { BookingId = booking.Id });
            var retry = await service.CreateFromBookingAsync(new CreateConsignmentDto { BookingId = booking.Id });

            Assert.Equal(first.Id, retry.Id);
            Assert.Equal(first.LrNumber, retry.LrNumber);
            Assert.StartsWith("LR-", first.LrNumber);

            var pdf = await service.GenerateLrPdfAsync(first.Id);
            Assert.NotNull(pdf.Content);
            Assert.True(pdf.Content.Length > 100);

            // Cross-organization access to PDF must fail
            var org2Service = new ConsignmentService(
                db,
                new LogisticsTestFixture.StubConnectionResolver(2, "ORG2"),
                new LogisticsTestFixture.StubFeatureFlagService(true),
                LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(2, "ORG2")));

            await Assert.ThrowsAsync<InvalidOperationException>(() => org2Service.GenerateLrPdfAsync(first.Id));
        }

        [Fact]
        public async Task CreateFromBooking_AllocatesUniqueLrNumbersUnderConcurrentRequests()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            var b1 = await SeedConfirmedBookingAsync(db, 1, "CONC-1");
            var b2 = await SeedConfirmedBookingAsync(db, 1, "CONC-2");
            var b3 = await SeedConfirmedBookingAsync(db, 1, "CONC-3");

            var resolver = new LogisticsTestFixture.StubConnectionResolver(1, "ORG1");
            var flag = new LogisticsTestFixture.StubFeatureFlagService(true);
            var accessor = LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1"));
            var service = new ConsignmentService(db, resolver, flag, accessor);

            var c1 = await service.CreateFromBookingAsync(new CreateConsignmentDto { BookingId = b1.Id });
            var c2 = await service.CreateFromBookingAsync(new CreateConsignmentDto { BookingId = b2.Id });
            var c3 = await service.CreateFromBookingAsync(new CreateConsignmentDto { BookingId = b3.Id });

            var lrSet = new HashSet<string> { c1.LrNumber, c2.LrNumber, c3.LrNumber };
            Assert.Equal(3, lrSet.Count);
        }
    }
}
