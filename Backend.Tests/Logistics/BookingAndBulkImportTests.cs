using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Services.Logistics;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class BookingAndBulkImportTests
    {
        private static void SeedOrg1Masters(LogisticsOpsDbContext db)
        {
            db.Customers.Add(new LogisticsCustomer
            {
                Id = 1,
                OrganizationId = 1,
                CustomerCode = "CUST1",
                CustomerName = "Acme Logistics",
                PhoneNumber = "9999999999",
                BillingAddress = "Pune",
                IsActive = true
            });
            db.Locations.AddRange(
                new LogisticsLocation
                {
                    Id = 1,
                    OrganizationId = 1,
                    LocationCode = "PNQ",
                    LocationName = "Pune Hub",
                    Address = "Pune",
                    City = "Pune",
                    IsActive = true
                },
                new LogisticsLocation
                {
                    Id = 2,
                    OrganizationId = 1,
                    LocationCode = "BOM",
                    LocationName = "Mumbai Hub",
                    Address = "Mumbai",
                    City = "Mumbai",
                    IsActive = true
                },
                new LogisticsLocation
                {
                    Id = 99,
                    OrganizationId = 2,
                    LocationCode = "DEL2",
                    LocationName = "Org2 Location",
                    Address = "Delhi",
                    City = "Delhi",
                    IsActive = true
                });
            db.RateCards.Add(new LogisticsRateCard
            {
                Id = 1,
                OrganizationId = 1,
                RateCardCode = "RC-STD",
                RateCardName = "Standard",
                MinCharge = 500m,
                CurrencyCode = "INR",
                EffectiveFromUtc = DateTime.UtcNow.AddDays(-1),
                IsActive = true,
                Slabs = new List<LogisticsRateCardSlab>
                {
                    new() { OrganizationId = 1, MinWeightKg = 0m, MaxWeightKg = 50m, FlatAmount = 800m },
                    new() { OrganizationId = 1, MinWeightKg = 50m, MaxWeightKg = null, FlatAmount = 1500m }
                }
            });
        }

        [Fact]
        public async Task CreateBooking_PersistsPricingSnapshotAndStaysStableAfterRateCardEdit()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            SeedOrg1Masters(db);
            await db.SaveChangesAsync();

            var resolver = new LogisticsTestFixture.StubConnectionResolver(1, "ORG1");
            var flag = new LogisticsTestFixture.StubFeatureFlagService(true);
            var accessor = LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1"));
            var rateCardService = new LogisticsRateCardService(db, resolver, flag, accessor);
            var bookingService = new BookingService(db, rateCardService, resolver, flag, accessor);

            var booking = await bookingService.CreateAsync(new CreateBookingDto
            {
                ExternalReference = "EXT-001",
                CustomerId = 1,
                PickupLocationId = 1,
                DeliveryLocationId = 2,
                Items = new List<BookingItemDto>
                {
                    new() { ItemDescription = "Boxes", Quantity = 2, WeightKg = 25m }
                }
            });

            Assert.Equal(800m, booking.CalculatedFreightAmount);
            Assert.Equal("RC-STD", booking.RateCardCodeSnapshot);

            // Edit rate card slab price later -> existing booking price must remain 800m
            await rateCardService.UpdateAsync(1, new UpdateLogisticsRateCardDto
            {
                RateCardName = "Standard Updated",
                MinCharge = 1000m,
                CurrencyCode = "INR",
                EffectiveFromUtc = DateTime.UtcNow.AddDays(-1),
                IsActive = true,
                Slabs = new List<LogisticsRateCardSlabDto>
                {
                    new() { MinWeightKg = 0m, MaxWeightKg = null, FlatAmount = 2200m }
                }
            });

            var reloaded = await bookingService.GetByIdAsync(booking.Id);
            Assert.NotNull(reloaded);
            Assert.Equal(800m, reloaded!.CalculatedFreightAmount);
            Assert.Equal(800m, reloaded.TierFlatAmountSnapshot);
        }

        [Fact]
        public async Task CreateBooking_RejectsCrossTenantLocationReference()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            SeedOrg1Masters(db);
            await db.SaveChangesAsync();

            var resolver = new LogisticsTestFixture.StubConnectionResolver(1, "ORG1");
            var flag = new LogisticsTestFixture.StubFeatureFlagService(true);
            var accessor = LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1"));
            var rateCardService = new LogisticsRateCardService(db, resolver, flag, accessor);
            var bookingService = new BookingService(db, rateCardService, resolver, flag, accessor);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                bookingService.CreateAsync(new CreateBookingDto
                {
                    CustomerId = 1,
                    PickupLocationId = 1,
                    DeliveryLocationId = 99, // belongs to Org 2
                    Items = new List<BookingItemDto>
                    {
                        new() { ItemDescription = "Boxes", Quantity = 1, WeightKg = 10m }
                    }
                }));
        }

        [Fact]
        public async Task BulkImport_SupportsPartialSuccessAndIdempotentReplayAndRejectsPayloadMismatch()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            SeedOrg1Masters(db);
            await db.SaveChangesAsync();

            var resolver = new LogisticsTestFixture.StubConnectionResolver(1, "ORG1");
            var flag = new LogisticsTestFixture.StubFeatureFlagService(true);
            var accessor = LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1"));
            var rateCardService = new LogisticsRateCardService(db, resolver, flag, accessor);
            var bookingService = new BookingService(db, rateCardService, resolver, flag, accessor);
            var bulkService = new BulkBookingImportService(db, bookingService, resolver, flag, accessor);

            var request = new BulkImportJsonRequestDto
            {
                ClientBatchId = "BATCH-001",
                Rows = new List<BulkImportRowDto>
                {
                    new()
                    {
                        RowNumber = 1,
                        ExternalReference = "IMP-1",
                        CustomerCode = "CUST1",
                        PickupLocationCode = "PNQ",
                        DeliveryLocationCode = "BOM",
                        ItemDescription = "Valid Cargo",
                        Quantity = 2,
                        WeightKg = 20m
                    },
                    new()
                    {
                        RowNumber = 2,
                        ExternalReference = "IMP-2",
                        CustomerCode = "UNKNOWN",
                        PickupLocationCode = "PNQ",
                        DeliveryLocationCode = "BOM",
                        ItemDescription = "Invalid Customer",
                        Quantity = 1,
                        WeightKg = 10m
                    }
                }
            };

            var first = await bulkService.ImportRowsAsync(request);
            Assert.Equal("PartialSuccess", first.Status);
            Assert.Equal(1, first.SuccessCount);
            Assert.Equal(1, first.FailureCount);
            Assert.Single(first.RowErrors);

            // Safe retry with same ClientBatchId + same payload replays batch without duplicate bookings
            var replay = await bulkService.ImportRowsAsync(request);
            Assert.Equal(first.Id, replay.Id);
            Assert.Equal(1, db.Bookings.Count(b => b.OrganizationId == 1));

            // Reuse same ClientBatchId with different payload -> rejected
            request.Rows[0].WeightKg = 30m;
            await Assert.ThrowsAsync<InvalidOperationException>(() => bulkService.ImportRowsAsync(request));
        }

        [Fact]
        public async Task BulkImport_IsolatesRowFailureSoSubsequentValidRowStillCommits()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            SeedOrg1Masters(db);
            await db.SaveChangesAsync();

            var resolver = new LogisticsTestFixture.StubConnectionResolver(1, "ORG1");
            var flag = new LogisticsTestFixture.StubFeatureFlagService(true);
            var accessor = LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1"));
            var rateCardService = new LogisticsRateCardService(db, resolver, flag, accessor);
            var bookingService = new BookingService(db, rateCardService, resolver, flag, accessor);
            var bulkService = new BulkBookingImportService(db, bookingService, resolver, flag, accessor);

            // Row 1 succeeds (EXT-DUP), Row 2 fails on duplicate ExternalReference (EXT-DUP), Row 3 must still succeed!
            var request = new BulkImportJsonRequestDto
            {
                ClientBatchId = "BATCH-ISOLATION",
                Rows = new List<BulkImportRowDto>
                {
                    new() { RowNumber = 1, ExternalReference = "EXT-DUP", CustomerCode = "CUST1", PickupLocationCode = "PNQ", DeliveryLocationCode = "BOM", ItemDescription = "Valid 1", Quantity = 1, WeightKg = 10m },
                    new() { RowNumber = 2, ExternalReference = "EXT-DUP", CustomerCode = "CUST1", PickupLocationCode = "PNQ", DeliveryLocationCode = "BOM", ItemDescription = "Duplicate Ref", Quantity = 1, WeightKg = 10m },
                    new() { RowNumber = 3, ExternalReference = "EXT-OK-3", CustomerCode = "CUST1", PickupLocationCode = "PNQ", DeliveryLocationCode = "BOM", ItemDescription = "Valid 3", Quantity = 2, WeightKg = 20m }
                }
            };

            var result = await bulkService.ImportRowsAsync(request);

            Assert.Equal("PartialSuccess", result.Status);
            Assert.Equal(2, result.SuccessCount);
            Assert.Equal(1, result.FailureCount);
            Assert.Single(result.RowErrors);
            Assert.Equal(2, result.RowErrors.First().RowNumber);
            Assert.Equal(2, db.Bookings.Count(b => b.OrganizationId == 1));
        }

        [Fact]
        public void ParseCsvRows_HandlesQuotedCommasAndEscapedQuotesAndRejectsMalformedCsv()
        {
            var csv = "ExtRef,Customer,Pickup,Delivery,Route,Vehicle,Description,Qty,WeightKg,Notes\r\n" +
                      "REF-1,CUST1,PNQ,BOM,,,\"Widgets, \"\"Large\"\"\",3,12.5,\"Handle, carefully\"";

            var rows = BulkBookingImportService.ParseCsvRows(Encoding.UTF8.GetBytes(csv));
            Assert.Single(rows);
            Assert.Equal("Widgets, \"Large\"", rows[0].ItemDescription);
            Assert.Equal("Handle, carefully", rows[0].Notes);
            Assert.Equal(3, rows[0].Quantity);
            Assert.Equal(12.5m, rows[0].WeightKg);

            var badCsv = "ExtRef,Customer\r\n\"unclosed,CUST1";
            Assert.Throws<ArgumentException>(() => BulkBookingImportService.ParseCsvRows(Encoding.UTF8.GetBytes(badCsv)));
        }

        [Fact]
        public async Task CreateBooking_RejectsReuseOfSoftDeletedExternalReference()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            SeedOrg1Masters(db);
            db.Bookings.Add(new Booking
            {
                OrganizationId = 1,
                BookingNumber = "BK-DEL-1",
                ExternalReference = "EXT-DELETED",
                CustomerId = 1,
                PickupLocationId = 1,
                DeliveryLocationId = 2,
                TotalWeightKg = 10m,
                TotalPackages = 1,
                CalculatedFreightAmount = 800m,
                IsDeleted = true
            });
            await db.SaveChangesAsync();

            var resolver = new LogisticsTestFixture.StubConnectionResolver(1, "ORG1");
            var flag = new LogisticsTestFixture.StubFeatureFlagService(true);
            var accessor = LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1"));
            var bookingService = new BookingService(db, new LogisticsRateCardService(db, resolver, flag, accessor), resolver, flag, accessor);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                bookingService.CreateAsync(new CreateBookingDto
                {
                    ExternalReference = "EXT-DELETED",
                    CustomerId = 1,
                    PickupLocationId = 1,
                    DeliveryLocationId = 2,
                    Items = new List<BookingItemDto> { new() { ItemDescription = "Item", Quantity = 1, WeightKg = 5m } }
                }));
        }
    }
}
