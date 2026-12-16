using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    [Trait("Category", "MySqlIntegration")]
    public class MySqlIntegrationTests
    {
        private static (LogisticsTestFixture.StubConnectionResolver Resolver, LogisticsTestFixture.StubFeatureFlagService Flag, Microsoft.AspNetCore.Http.IHttpContextAccessor Accessor) CreateDeps(
            int orgId,
            string orgCode,
            string role = "Admin",
            string? employeeId = null)
        {
            return (
                new LogisticsTestFixture.StubConnectionResolver(orgId, orgCode),
                new LogisticsTestFixture.StubFeatureFlagService(true),
                LogisticsTestFixture.CreateHttpContextAccessor(
                    LogisticsTestFixture.CreateAuthenticatedUser(orgId, orgCode, role, employeeId)));
        }

        [Fact]
        public async Task A_MySql_ConcurrentTripResourceAssignment_PreventsDoubleBookingAndRollsBackCleanly()
        {
            const int orgId = 9101;
            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9101");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);

            try
            {
                var vehicle = new LogisticsVehicle { OrganizationId = orgId, RegistrationNumber = "MY9101V1", VehicleType = "Truck", CapacityKg = 5000m, OperationalStatus = "Active" };
                var driver = new LogisticsDriverProfile { OrganizationId = orgId, DriverCode = "MY9101D1", IsExternalDriver = false, HrmsEmployeeId = "EMP9101", FullName = "Driver 9101", PhoneNumber = "9000009101", LicenseNumber = "DL9101", OperationalStatus = "Active" };
                var loc1 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "L9101A", LocationName = "Origin", Address = "A", City = "Pune", IsActive = true };
                var loc2 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "L9101B", LocationName = "Dest", Address = "B", City = "Mumbai", IsActive = true };

                setupDb.Vehicles.Add(vehicle);
                setupDb.DriverProfiles.Add(driver);
                setupDb.Locations.AddRange(loc1, loc2);
                await setupDb.SaveChangesAsync();

                var (r, f, a) = CreateDeps(orgId, "ORG9101");
                var setupTripSvc = new TripService(setupDb, new TripStatusWorkflow(setupDb), r, f, a);
                var trip1 = await setupTripSvc.CreateAsync(new CreateTripDto
                {
                    Stops = new List<TripStopInputDto>
                    {
                        new() { LocationId = loc1.Id, StopOrder = 1, StopType = "Origin" },
                        new() { LocationId = loc2.Id, StopOrder = 2, StopType = "Destination" }
                    }
                });
                var trip2 = await setupTripSvc.CreateAsync(new CreateTripDto
                {
                    Stops = new List<TripStopInputDto>
                    {
                        new() { LocationId = loc1.Id, StopOrder = 1, StopType = "Origin" },
                        new() { LocationId = loc2.Id, StopOrder = 2, StopType = "Destination" }
                    }
                });

                async Task<bool> TryAssignAsync(int tripId)
                {
                    using var db = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9101");
                    var (res, flg, acc) = CreateDeps(orgId, "ORG9101");
                    var svc = new TripService(db, new TripStatusWorkflow(db), res, flg, acc);
                    try
                    {
                        await svc.AssignResourcesAsync(tripId, new AssignTripResourcesDto
                        {
                            VehicleId = vehicle.Id,
                            DriverProfileId = driver.Id
                        });
                        return true;
                    }
                    catch (InvalidOperationException)
                    {
                        return false;
                    }
                }

                var results = await Task.WhenAll(TryAssignAsync(trip1.Id), TryAssignAsync(trip2.Id));
                Assert.Equal(1, results.Count(x => x));
                Assert.Equal(1, results.Count(x => !x));
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);
            }
        }

        [Fact]
        public async Task B_MySql_ConcurrentLrSequenceAllocation_ProducesUniqueNumbersFromColdStart()
        {
            const int orgId = 9102;
            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9102");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);

            try
            {
                var cust = new LogisticsCustomer { OrganizationId = orgId, CustomerCode = "C9102", CustomerName = "Cust 9102", PhoneNumber = "9000009102", BillingAddress = "Addr", IsActive = true };
                var loc1 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "L9102A", LocationName = "A", Address = "A", City = "Pune", IsActive = true };
                var loc2 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "L9102B", LocationName = "B", Address = "B", City = "Mumbai", IsActive = true };
                setupDb.Customers.Add(cust);
                setupDb.Locations.AddRange(loc1, loc2);
                await setupDb.SaveChangesAsync();

                var bookingIds = new List<int>();
                for (int i = 1; i <= 5; i++)
                {
                    var b = new Booking
                    {
                        OrganizationId = orgId,
                        BookingNumber = $"BK-9102-{i}",
                        ExternalReference = $"EXT-9102-{i}",
                        CustomerId = cust.Id,
                        PickupLocationId = loc1.Id,
                        DeliveryLocationId = loc2.Id,
                        Status = "Confirmed",
                        TotalWeightKg = 10m,
                        TotalPackages = 1,
                        CalculatedFreightAmount = 500m,
                        CurrencyCode = "INR"
                    };
                    setupDb.Bookings.Add(b);
                    await setupDb.SaveChangesAsync();
                    bookingIds.Add(b.Id);
                }

                var tasks = bookingIds.Select(async bId =>
                {
                    using var db = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9102");
                    var (res, flg, acc) = CreateDeps(orgId, "ORG9102");
                    var svc = new ConsignmentService(db, res, flg, acc);
                    return await svc.CreateFromBookingAsync(new CreateConsignmentDto { BookingId = bId });
                });

                var consignments = await Task.WhenAll(tasks);
                var lrNumbers = consignments.Select(c => c.LrNumber).ToHashSet();
                Assert.Equal(5, lrNumbers.Count);
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);
            }
        }

        [Fact]
        public async Task C_MySql_DuplicateConsignmentRetryAndSoftDeletedExternalRefAndCompositeFk()
        {
            const int orgId = 9103;
            const int otherOrgId = 9104;
            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9103");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, otherOrgId);

            try
            {
                var cust = new LogisticsCustomer { OrganizationId = orgId, CustomerCode = "C9103", CustomerName = "Cust 9103", PhoneNumber = "9000009103", BillingAddress = "Addr", IsActive = true };
                var loc1 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "L9103A", LocationName = "A", Address = "A", City = "Pune", IsActive = true };
                var loc2 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "L9103B", LocationName = "B", Address = "B", City = "Mumbai", IsActive = true };
                var otherLoc = new LogisticsLocation { OrganizationId = otherOrgId, LocationCode = "L9104A", LocationName = "Other", Address = "C", City = "Delhi", IsActive = true };
                setupDb.Customers.Add(cust);
                setupDb.Locations.AddRange(loc1, loc2, otherLoc);
                await setupDb.SaveChangesAsync();

                var booking = new Booking
                {
                    OrganizationId = orgId,
                    BookingNumber = "BK-9103-1",
                    ExternalReference = "EXT-9103-UNIQUE",
                    CustomerId = cust.Id,
                    PickupLocationId = loc1.Id,
                    DeliveryLocationId = loc2.Id,
                    Status = "Confirmed",
                    TotalWeightKg = 10m,
                    TotalPackages = 1,
                    CalculatedFreightAmount = 500m,
                    CurrencyCode = "INR"
                };
                setupDb.Bookings.Add(booking);
                await setupDb.SaveChangesAsync();

                // Concurrent consignment creation on the SAME booking -> both return the same winning Consignment
                var t1 = Task.Run(async () =>
                {
                    using var db = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9103");
                    var (res, flg, acc) = CreateDeps(orgId, "ORG9103");
                    return await new ConsignmentService(db, res, flg, acc).CreateFromBookingAsync(new CreateConsignmentDto { BookingId = booking.Id });
                });
                var t2 = Task.Run(async () =>
                {
                    using var db = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9103");
                    var (res, flg, acc) = CreateDeps(orgId, "ORG9103");
                    return await new ConsignmentService(db, res, flg, acc).CreateFromBookingAsync(new CreateConsignmentDto { BookingId = booking.Id });
                });
                var cons = await Task.WhenAll(t1, t2);
                Assert.Equal(cons[0].Id, cons[1].Id);
                Assert.Equal(cons[0].LrNumber, cons[1].LrNumber);

                // Soft-deleted ExternalReference cannot be reused at DB level
                booking.IsDeleted = true;
                await setupDb.SaveChangesAsync();

                setupDb.Bookings.Add(new Booking
                {
                    OrganizationId = orgId,
                    BookingNumber = "BK-9103-2",
                    ExternalReference = "EXT-9103-UNIQUE",
                    CustomerId = cust.Id,
                    PickupLocationId = loc1.Id,
                    DeliveryLocationId = loc2.Id,
                    Status = "Confirmed",
                    TotalWeightKg = 10m,
                    TotalPackages = 1,
                    CalculatedFreightAmount = 500m,
                    CurrencyCode = "INR"
                });
                await Assert.ThrowsAsync<DbUpdateException>(() => setupDb.SaveChangesAsync());
                setupDb.ChangeTracker.Clear();

                // Composite FK rejects cross-tenant parent reference directly in MySQL
                setupDb.Routes.Add(new LogisticsRoute
                {
                    OrganizationId = orgId,
                    RouteCode = "R-CROSS",
                    RouteName = "Cross",
                    OriginLocationId = loc1.Id,
                    DestinationLocationId = otherLoc.Id // belongs to otherOrgId
                });
                await Assert.ThrowsAsync<DbUpdateException>(() => setupDb.SaveChangesAsync());
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, otherOrgId);
            }
        }

        [Fact]
        public async Task D_MySql_TripStopRowVersion_DetectsStaleConcurrentUpdate()
        {
            const int orgId = 9105;
            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9105");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);

            try
            {
                var vehicle = new LogisticsVehicle { OrganizationId = orgId, RegistrationNumber = "MY9105V1", VehicleType = "Truck", CapacityKg = 5000m, OperationalStatus = "Active" };
                var driver = new LogisticsDriverProfile { OrganizationId = orgId, DriverCode = "MY9105D1", IsExternalDriver = false, HrmsEmployeeId = "EMP9105", FullName = "Driver 9105", PhoneNumber = "9000009105", LicenseNumber = "DL9105", OperationalStatus = "Active" };
                var loc1 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "L9105A", LocationName = "Origin", Address = "A", City = "Pune", IsActive = true };
                var loc2 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "L9105B", LocationName = "Dest", Address = "B", City = "Mumbai", IsActive = true };
                setupDb.Vehicles.Add(vehicle);
                setupDb.DriverProfiles.Add(driver);
                setupDb.Locations.AddRange(loc1, loc2);
                await setupDb.SaveChangesAsync();

                var trip = new Trip
                {
                    OrganizationId = orgId,
                    TripNumber = "TRP-9105-1",
                    VehicleId = vehicle.Id,
                    DriverProfileId = driver.Id,
                    Status = "InTransit",
                    Stops = new List<TripStop>
                    {
                        new() { OrganizationId = orgId, LocationId = loc1.Id, StopOrder = 1, StopType = "Origin", Status = "Pending", RowVersion = 1 }
                    }
                };
                setupDb.Trips.Add(trip);
                await setupDb.SaveChangesAsync();
                var stopId = trip.Stops.First().Id;

                using var db1 = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9105");
                using var db2 = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9105");

                var s1 = await db1.TripStops.FirstAsync(s => s.Id == stopId);
                var s2 = await db2.TripStops.FirstAsync(s => s.Id == stopId);

                s1.Status = "Arrived";
                s1.RowVersion += 1;
                await db1.SaveChangesAsync();

                s2.Status = "Arrived";
                s2.RowVersion += 1;
                await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db2.SaveChangesAsync());
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);
            }
        }

        [Fact]
        public async Task E_MySql_BulkImportIsolationAndStaleRecoveryAndQuotedCsv()
        {
            const int orgId = 9106;
            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9106");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);

            try
            {
                var cust = new LogisticsCustomer { OrganizationId = orgId, CustomerCode = "C9106", CustomerName = "Cust 9106", PhoneNumber = "9000009106", BillingAddress = "Addr", IsActive = true };
                var loc1 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "PNQ", LocationName = "Pune", Address = "A", City = "Pune", IsActive = true };
                var loc2 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "BOM", LocationName = "Mumbai", Address = "B", City = "Mumbai", IsActive = true };
                var rc = new LogisticsRateCard
                {
                    OrganizationId = orgId,
                    RateCardCode = "RC9106",
                    RateCardName = "Standard",
                    MinCharge = 400m,
                    CurrencyCode = "INR",
                    EffectiveFromUtc = DateTime.UtcNow.AddDays(-1),
                    IsActive = true,
                    Slabs = new List<LogisticsRateCardSlab>
                    {
                        new() { OrganizationId = orgId, MinWeightKg = 0m, MaxWeightKg = null, FlatAmount = 750m }
                    }
                };
                setupDb.Customers.Add(cust);
                setupDb.Locations.AddRange(loc1, loc2);
                setupDb.RateCards.Add(rc);
                await setupDb.SaveChangesAsync();

                var csv = "ExtRef,Customer,Pickup,Delivery,Route,Vehicle,Description,Qty,WeightKg,Notes\r\n" +
                          "CSV-1,C9106,PNQ,BOM,,,\"Steel, \"\"Heavy\"\"\nLine2\",2,15,\"Note, 1\"\r\n" +
                          "CSV-1,C9106,PNQ,BOM,,,Duplicate ExtRef,1,10,Should fail\r\n" +
                          "CSV-2,C9106,PNQ,BOM,,,Valid After Failure,3,25,Should succeed";

                var parsedRows = BulkBookingImportService.ParseCsvRows(Encoding.UTF8.GetBytes(csv));
                Assert.Equal(3, parsedRows.Count);
                Assert.Contains("Steel, \"Heavy\"", parsedRows[0].ItemDescription);

                var (res, flg, acc) = CreateDeps(orgId, "ORG9106");
                var bookingSvc = new BookingService(setupDb, new LogisticsRateCardService(setupDb, res, flg, acc), res, flg, acc);
                var bulkSvc = new BulkBookingImportService(setupDb, bookingSvc, res, flg, acc);

                var result = await bulkSvc.ImportRowsAsync(new BulkImportJsonRequestDto
                {
                    ClientBatchId = "MY-BATCH-9106",
                    OriginalFileName = "test.csv",
                    Rows = parsedRows
                });

                Assert.Equal("PartialSuccess", result.Status);
                Assert.Equal(2, result.SuccessCount);
                Assert.Equal(1, result.FailureCount);
                Assert.Equal(2, await setupDb.Bookings.CountAsync(b => b.OrganizationId == orgId));
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);
            }
        }

        [Fact]
        public async Task F_MySql_TenantIsolationAndFeatureGating_FailsClosed()
        {
            const int orgA = 9107;
            const int orgB = 9108;
            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgA, "ORG9107");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgA);
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgB);

            try
            {
                var custA = new LogisticsCustomer { OrganizationId = orgA, CustomerCode = "C9107", CustomerName = "Cust 9107", PhoneNumber = "9000009107", BillingAddress = "Addr", IsActive = true };
                var locA1 = new LogisticsLocation { OrganizationId = orgA, LocationCode = "L9107A", LocationName = "A", Address = "A", City = "Pune", IsActive = true };
                var locA2 = new LogisticsLocation { OrganizationId = orgA, LocationCode = "L9107B", LocationName = "B", Address = "B", City = "Mumbai", IsActive = true };
                var bookingA = new Booking
                {
                    OrganizationId = orgA,
                    BookingNumber = "BK-9107-1",
                    ExternalReference = "EXT-9107-1",
                    Customer = custA,
                    PickupLocation = locA1,
                    DeliveryLocation = locA2,
                    Status = "Draft",
                    TotalWeightKg = 10m,
                    TotalPackages = 1,
                    CalculatedFreightAmount = 500m,
                    CurrencyCode = "INR"
                };
                setupDb.Customers.Add(custA);
                setupDb.Locations.AddRange(locA1, locA2);
                setupDb.Bookings.Add(bookingA);
                await setupDb.SaveChangesAsync();

                // 1. Cross-tenant isolation on real MySQL: Org 9108 cannot see or mutate Org 9107's booking
                using var dbB = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgB, "ORG9108");
                var (resB, flgB, accB) = CreateDeps(orgB, "ORG9108");
                var bookingSvcB = new BookingService(dbB, new LogisticsRateCardService(dbB, resB, flgB, accB), resB, flgB, accB);

                var crossRead = await bookingSvcB.GetByIdAsync(bookingA.Id);
                Assert.Null(crossRead);

                var listB = await bookingSvcB.GetAllAsync(1, 20, null, null);
                Assert.Empty(listB.Items);

                // 2. Feature flag disabled fails closed before DB mutation
                var disabledFlag = new DisabledFeatureFlagStub();
                var gatedSvc = new BookingService(dbB, new LogisticsRateCardService(dbB, resB, disabledFlag, accB), resB, disabledFlag, accB);
                await Assert.ThrowsAsync<UnauthorizedAccessException>(() => gatedSvc.GetAllAsync(1, 20, null, null));

                // 3. Missing tenant context fails closed (unauthenticated HttpContext + failing resolver)
                var emptyAccessor = LogisticsTestFixture.CreateHttpContextAccessor();
                var failingResolver = new UnauthenticatedResolverStub();
                var noTenantSvc = new BookingService(dbB, new LogisticsRateCardService(dbB, failingResolver, flgB, emptyAccessor), failingResolver, flgB, emptyAccessor);
                await Assert.ThrowsAsync<UnauthorizedAccessException>(() => noTenantSvc.GetAllAsync(1, 20, null, null));
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgA);
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgB);
            }
        }

        [Fact]
        public async Task G_MySql_TripAssignmentRollbackAndTrackerIsolationAndConcurrentConsignmentAssignment()
        {
            const int orgId = 9109;
            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9109");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);

            try
            {
                var v1 = new LogisticsVehicle { OrganizationId = orgId, RegistrationNumber = "MY9109V1", VehicleType = "Truck", CapacityKg = 5000m, OperationalStatus = "Active" };
                var v2 = new LogisticsVehicle { OrganizationId = orgId, RegistrationNumber = "MY9109V2", VehicleType = "Truck", CapacityKg = 5000m, OperationalStatus = "Active" };
                var d1 = new LogisticsDriverProfile { OrganizationId = orgId, DriverCode = "MY9109D1", IsExternalDriver = false, HrmsEmployeeId = "EMP9109A", FullName = "Driver A", PhoneNumber = "9000009108", LicenseNumber = "DL9109A", OperationalStatus = "Active" };
                var d2 = new LogisticsDriverProfile { OrganizationId = orgId, DriverCode = "MY9109D2", IsExternalDriver = false, HrmsEmployeeId = "EMP9109B", FullName = "Driver B", PhoneNumber = "9000009109", LicenseNumber = "DL9109B", OperationalStatus = "Active" };
                var cust = new LogisticsCustomer { OrganizationId = orgId, CustomerCode = "C9109", CustomerName = "Cust 9109", PhoneNumber = "9000009109", BillingAddress = "Addr", IsActive = true };
                var loc1 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "L9109A", LocationName = "Origin", Address = "A", City = "Pune", IsActive = true };
                var loc2 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "L9109B", LocationName = "Dest", Address = "B", City = "Mumbai", IsActive = true };

                setupDb.Vehicles.AddRange(v1, v2);
                setupDb.DriverProfiles.AddRange(d1, d2);
                setupDb.Customers.Add(cust);
                setupDb.Locations.AddRange(loc1, loc2);
                await setupDb.SaveChangesAsync();

                var (r, f, a) = CreateDeps(orgId, "ORG9109");
                var setupTripSvc = new TripService(setupDb, new TripStatusWorkflow(setupDb), r, f, a);
                var tripA = await setupTripSvc.CreateAsync(new CreateTripDto
                {
                    Stops = new List<TripStopInputDto>
                    {
                        new() { LocationId = loc1.Id, StopOrder = 1, StopType = "Origin" },
                        new() { LocationId = loc2.Id, StopOrder = 2, StopType = "Destination" }
                    }
                });
                var tripB = await setupTripSvc.CreateAsync(new CreateTripDto
                {
                    Stops = new List<TripStopInputDto>
                    {
                        new() { LocationId = loc1.Id, StopOrder = 1, StopType = "Origin" },
                        new() { LocationId = loc2.Id, StopOrder = 2, StopType = "Destination" }
                    }
                });

                // Assign tripA to v1/d1 so v1 is occupied
                await setupTripSvc.AssignResourcesAsync(tripA.Id, new AssignTripResourcesDto { VehicleId = v1.Id, DriverProfileId = d1.Id });

                // 1. Single scoped DbContext: failed AssignResourcesAsync (stale ExpectedRowVersion) leaves no poisoned tracker state
                using var svcDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9109");
                var svc = new TripService(svcDb, new TripStatusWorkflow(svcDb), r, f, a);

                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    svc.AssignResourcesAsync(tripB.Id, new AssignTripResourcesDto
                    {
                        VehicleId = v2.Id,
                        DriverProfileId = d2.Id,
                        ExpectedRowVersion = 999
                    }));

                Assert.Empty(svcDb.ChangeTracker.Entries<TripStatusHistory>().Where(e => e.State == EntityState.Added));
                Assert.Empty(svcDb.ChangeTracker.Entries<Trip>().Where(e => e.State != EntityState.Unchanged));

                // Subsequent valid AssignResourcesAsync on the SAME DbContext succeeds cleanly with exactly 1 Assigned history row
                var assignedB = await svc.AssignResourcesAsync(tripB.Id, new AssignTripResourcesDto
                {
                    VehicleId = v2.Id,
                    DriverProfileId = d2.Id
                });
                Assert.Equal("Assigned", assignedB.Status);
                var assignedHistories = await setupDb.TripStatusHistories
                    .AsNoTracking()
                    .CountAsync(h => h.OrganizationId == orgId && h.TripId == tripB.Id && h.ToStatus == "Assigned");
                Assert.Equal(1, assignedHistories);

                // 2. Failed AssignConsignmentsAsync rolls back & detaches added TripConsignment / modified Consignment
                var b1 = new Booking { OrganizationId = orgId, BookingNumber = "BK-9109-1", ExternalReference = "EXT-9109-1", CustomerId = cust.Id, PickupLocationId = loc1.Id, DeliveryLocationId = loc2.Id, Status = "Confirmed", TotalWeightKg = 10m, TotalPackages = 1, CalculatedFreightAmount = 500m, CurrencyCode = "INR" };
                var b2 = new Booking { OrganizationId = orgId, BookingNumber = "BK-9109-2", ExternalReference = "EXT-9109-2", CustomerId = cust.Id, PickupLocationId = loc1.Id, DeliveryLocationId = loc2.Id, Status = "Confirmed", TotalWeightKg = 10m, TotalPackages = 1, CalculatedFreightAmount = 500m, CurrencyCode = "INR" };
                setupDb.Bookings.AddRange(b1, b2);
                await setupDb.SaveChangesAsync();

                var consSvc = new ConsignmentService(setupDb, r, f, a);
                var c1 = await consSvc.CreateFromBookingAsync(new CreateConsignmentDto { BookingId = b1.Id });
                var c2 = await consSvc.CreateFromBookingAsync(new CreateConsignmentDto { BookingId = b2.Id });

                // Assign c2 to tripA first
                await setupTripSvc.AssignConsignmentsAsync(tripA.Id, new AssignTripConsignmentsDto { ConsignmentIds = new List<int> { c2.Id } });

                // Now attempt to assign [c1, c2] to tripB on svcDb -> fails because c2 is already on tripA
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    svc.AssignConsignmentsAsync(tripB.Id, new AssignTripConsignmentsDto { ConsignmentIds = new List<int> { c1.Id, c2.Id } }));

                Assert.Empty(svcDb.ChangeTracker.Entries<TripConsignment>().Where(e => e.State == EntityState.Added));
                Assert.Empty(svcDb.ChangeTracker.Entries<Consignment>().Where(e => e.State == EntityState.Modified));

                // Verify c1 is still Created in DB and not leaked to tripB
                var c1Db = await setupDb.Consignments.AsNoTracking().FirstAsync(c => c.Id == c1.Id);
                Assert.Equal("Created", c1Db.Status);

                // 3. Concurrent AssignConsignmentsAsync for the SAME consignment c1 across tripA & tripB -> exactly 1 wins
                async Task<bool> TryAssignConsignmentAsync(int targetTripId)
                {
                    using var db = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9109");
                    var (res, flg, acc) = CreateDeps(orgId, "ORG9109");
                    var tripSvc = new TripService(db, new TripStatusWorkflow(db), res, flg, acc);
                    try
                    {
                        await tripSvc.AssignConsignmentsAsync(targetTripId, new AssignTripConsignmentsDto { ConsignmentIds = new List<int> { c1.Id } });
                        return true;
                    }
                    catch (InvalidOperationException)
                    {
                        return false;
                    }
                }

                var raceResults = await Task.WhenAll(TryAssignConsignmentAsync(tripA.Id), TryAssignConsignmentAsync(tripB.Id));
                Assert.Equal(1, raceResults.Count(x => x));
                Assert.Equal(1, raceResults.Count(x => !x));
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);
            }
        }

        private sealed class UnauthenticatedResolverStub : ILogisticsConnectionResolver
        {
            public Task<LogisticsTenantContext> ResolveCurrentTenantAsync(CancellationToken cancellationToken = default)
                => throw new UnauthorizedAccessException("Missing authenticated tenant context.");

            public Task<LogisticsTenantContext> ResolveFromPrincipalAsync(ClaimsPrincipal? principal, CancellationToken cancellationToken = default)
                => throw new UnauthorizedAccessException("Missing authenticated tenant context.");

            public Task<LogisticsTenantContext> ResolveForOrganizationAsync(int organizationId, CancellationToken cancellationToken = default)
                => throw new UnauthorizedAccessException("Missing authenticated tenant context.");
        }

        private sealed class DisabledFeatureFlagStub : ILogisticsFeatureFlagService
        {
            public Task<bool> IsLogisticsEnabledAsync(int organizationId, CancellationToken cancellationToken = default)
                => Task.FromResult(false);

            public Task EnsureLogisticsEnabledAsync(int organizationId, CancellationToken cancellationToken = default)
                => throw new UnauthorizedAccessException("Logistics module is disabled for this organization.");
        }
    }
}
