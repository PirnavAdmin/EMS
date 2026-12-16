using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Services.Logistics;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class TripWorkflowAndDriverMobileTests
    {
        private static async Task<(int VehicleId, int Driver1Id, int Driver2Id, int Loc1Id, int Loc2Id)> SeedTripMastersAsync(LogisticsOpsDbContext db)
        {
            var v = new LogisticsVehicle { OrganizationId = 1, RegistrationNumber = "MH12TR01", VehicleType = "Truck", CapacityKg = 5000m, OperationalStatus = "Active" };
            var d1 = new LogisticsDriverProfile { OrganizationId = 1, DriverCode = "D1", IsExternalDriver = false, HrmsEmployeeId = "EMP-D1", FullName = "Driver One", PhoneNumber = "9000000001", LicenseNumber = "DL1", OperationalStatus = "Active" };
            var d2 = new LogisticsDriverProfile { OrganizationId = 1, DriverCode = "D2", IsExternalDriver = false, HrmsEmployeeId = "EMP-D2", FullName = "Driver Two", PhoneNumber = "9000000002", LicenseNumber = "DL2", OperationalStatus = "Active" };
            var l1 = new LogisticsLocation { OrganizationId = 1, LocationCode = "L1", LocationName = "Stop 1", Address = "A", City = "Pune", IsActive = true };
            var l2 = new LogisticsLocation { OrganizationId = 1, LocationCode = "L2", LocationName = "Stop 2", Address = "B", City = "Mumbai", IsActive = true };

            db.Vehicles.Add(v);
            db.DriverProfiles.AddRange(d1, d2);
            db.Locations.AddRange(l1, l2);
            await db.SaveChangesAsync();

            return (v.Id, d1.Id, d2.Id, l1.Id, l2.Id);
        }

        [Fact]
        public async Task TripWorkflow_RequiresPassedInspectionBeforeStartAndEnforcesDriverOwnership()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            var (vehicleId, driver1Id, _, loc1Id, loc2Id) = await SeedTripMastersAsync(db);

            var resolver = new LogisticsTestFixture.StubConnectionResolver(1, "ORG1");
            var flag = new LogisticsTestFixture.StubFeatureFlagService(true);
            var dispatcherAccessor = LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1"));
            var workflow = new TripStatusWorkflow(db);
            var tripService = new TripService(db, workflow, resolver, flag, dispatcherAccessor);

            var trip = await tripService.CreateAsync(new CreateTripDto
            {
                Stops = new List<TripStopInputDto>
                {
                    new() { LocationId = loc1Id, StopOrder = 1, StopType = "Origin" },
                    new() { LocationId = loc2Id, StopOrder = 2, StopType = "Destination" }
                }
            });

            await tripService.AssignResourcesAsync(trip.Id, new AssignTripResourcesDto
            {
                VehicleId = vehicleId,
                DriverProfileId = driver1Id
            });

            var driver1Service = new DriverMobileService(
                db,
                workflow,
                resolver,
                flag,
                LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1", "Employee", "EMP-D1")));

            // Cannot start without inspection
            await Assert.ThrowsAsync<InvalidOperationException>(() => driver1Service.StartTripAsync(trip.Id));

            // Failed inspection blocks trip start
            var failed = await driver1Service.SubmitPreTripInspectionAsync(trip.Id, new SubmitPreTripInspectionDto
            {
                TiresOk = true,
                BrakesOk = false,
                LightsOk = true,
                DocumentsOk = true,
                Remarks = "Brakes need check"
            });
            Assert.Equal("Failed", failed.Outcome);
            await Assert.ThrowsAsync<InvalidOperationException>(() => driver1Service.StartTripAsync(trip.Id));

            // Another driver cannot view or operate driver 1's trip
            var driver2Service = new DriverMobileService(
                db,
                workflow,
                resolver,
                flag,
                LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1", "Employee", "EMP-D2")));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => driver2Service.GetMyTripByIdAsync(trip.Id));

            // Passed reinspection allows start
            var passed = await driver1Service.SubmitPreTripInspectionAsync(trip.Id, new SubmitPreTripInspectionDto
            {
                TiresOk = true,
                BrakesOk = true,
                LightsOk = true,
                DocumentsOk = true
            });
            Assert.Equal("Passed", passed.Outcome);

            var started = await driver1Service.StartTripAsync(trip.Id);
            Assert.Equal("InTransit", started.Status);

            var stops = db.TripStops.Where(s => s.TripId == trip.Id).OrderBy(s => s.StopOrder).ToList();
            // Out-of-order stop 2 arrival is rejected while stop 1 is Pending
            await Assert.ThrowsAsync<InvalidOperationException>(() => driver1Service.MarkStopArrivedAsync(trip.Id, stops[1].Id));
            // Pickup before arrival is rejected
            await Assert.ThrowsAsync<InvalidOperationException>(() => driver1Service.ConfirmStopPickupAsync(trip.Id, stops[0].Id));

            var arrived1 = await driver1Service.MarkStopArrivedAsync(trip.Id, stops[0].Id);
            Assert.Equal("Arrived", arrived1.Status);
            Assert.Equal(2, arrived1.RowVersion);

            // Idempotent retry on MarkStopArrivedAsync
            var arrived1Retry = await driver1Service.MarkStopArrivedAsync(trip.Id, stops[0].Id);
            Assert.Equal("Arrived", arrived1Retry.Status);
            Assert.Equal(2, arrived1Retry.RowVersion);

            var pickedUp1 = await driver1Service.ConfirmStopPickupAsync(trip.Id, stops[0].Id);
            Assert.Equal("PickedUp", pickedUp1.Status);
            Assert.Equal(3, pickedUp1.RowVersion);
        }

        [Fact]
        public async Task TripService_PreventsConflictingActiveVehicleOrDriverAssignmentsAndStaleRowVersion()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            var (vehicleId, driver1Id, driver2Id, loc1Id, loc2Id) = await SeedTripMastersAsync(db);
            var vehicle2 = new LogisticsVehicle { OrganizationId = 1, RegistrationNumber = "MH12TR02", VehicleType = "Truck", CapacityKg = 5000m, OperationalStatus = "Active" };
            db.Vehicles.Add(vehicle2);
            await db.SaveChangesAsync();

            var resolver = new LogisticsTestFixture.StubConnectionResolver(1, "ORG1");
            var flag = new LogisticsTestFixture.StubFeatureFlagService(true);
            var accessor = LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1"));
            var workflow = new TripStatusWorkflow(db);
            var tripService = new TripService(db, workflow, resolver, flag, accessor);

            var trip1 = await tripService.CreateAsync(new CreateTripDto
            {
                Stops = new List<TripStopInputDto>
                {
                    new() { LocationId = loc1Id, StopOrder = 1, StopType = "Origin" },
                    new() { LocationId = loc2Id, StopOrder = 2, StopType = "Destination" }
                }
            });
            var trip2 = await tripService.CreateAsync(new CreateTripDto
            {
                Stops = new List<TripStopInputDto>
                {
                    new() { LocationId = loc1Id, StopOrder = 1, StopType = "Origin" },
                    new() { LocationId = loc2Id, StopOrder = 2, StopType = "Destination" }
                }
            });

            await tripService.AssignResourcesAsync(trip1.Id, new AssignTripResourcesDto { VehicleId = vehicleId, DriverProfileId = driver1Id });

            // Conflicting vehicle
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                tripService.AssignResourcesAsync(trip2.Id, new AssignTripResourcesDto { VehicleId = vehicleId, DriverProfileId = driver2Id }));

            // Conflicting driver
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                tripService.AssignResourcesAsync(trip2.Id, new AssignTripResourcesDto { VehicleId = vehicle2.Id, DriverProfileId = driver1Id }));

            // Stale ExpectedRowVersion
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                tripService.AssignResourcesAsync(trip2.Id, new AssignTripResourcesDto { VehicleId = vehicle2.Id, DriverProfileId = driver2Id, ExpectedRowVersion = 999 }));
        }

        [Fact]
        public async Task DriverMobileService_BlocksExternalDriversWithoutEmployeeIdentity()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            db.DriverProfiles.Add(new LogisticsDriverProfile
            {
                OrganizationId = 1,
                DriverCode = "EXT-01",
                IsExternalDriver = true,
                HrmsEmployeeId = null,
                FullName = "External",
                PhoneNumber = "9000000099",
                LicenseNumber = "DL99",
                OperationalStatus = "Active",
                CanAuthenticate = false
            });
            await db.SaveChangesAsync();

            var noEmpDriverService = new DriverMobileService(
                db,
                new TripStatusWorkflow(db),
                new LogisticsTestFixture.StubConnectionResolver(1, "ORG1"),
                new LogisticsTestFixture.StubFeatureFlagService(true),
                LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1", "Driver", employeeId: null)));

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => noEmpDriverService.GetMyTripsAsync());
        }
    }
}
