using System;
using System.Threading.Tasks;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Services.Logistics;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public class LogisticsTenantIsolationAndMasterTests
    {
        [Fact]
        public async Task VehicleService_EnforcesOrganizationIsolationOnReadsAndDeletes()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            db.Vehicles.Add(new LogisticsVehicle
            {
                Id = 10,
                OrganizationId = 2,
                RegistrationNumber = "MH12AB1234",
                VehicleType = "Truck",
                CapacityKg = 5000m,
                OperationalStatus = "Active"
            });
            await db.SaveChangesAsync();

            var org1Service = new LogisticsVehicleService(
                db,
                new LogisticsTestFixture.StubConnectionResolver(1, "ORG1"),
                new LogisticsTestFixture.StubFeatureFlagService(true),
                LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1")));

            Assert.Null(await org1Service.GetByIdAsync(10));
            Assert.False(await org1Service.SoftDeleteAsync(10));
            Assert.Empty((await org1Service.GetAllAsync()).Items);
        }

        [Fact]
        public async Task RouteService_RejectsCrossOrganizationLocationReferences()
        {
            using var db = LogisticsTestFixture.CreateLogisticsDbContext();
            db.Locations.AddRange(
                new LogisticsLocation
                {
                    Id = 1,
                    OrganizationId = 1,
                    LocationCode = "LOC1",
                    LocationName = "Org1 Origin",
                    Address = "Addr 1",
                    City = "Pune"
                },
                new LogisticsLocation
                {
                    Id = 2,
                    OrganizationId = 2,
                    LocationCode = "LOC2",
                    LocationName = "Org2 Dest",
                    Address = "Addr 2",
                    City = "Mumbai"
                });
            await db.SaveChangesAsync();

            var org1RouteService = new LogisticsRouteService(
                db,
                new LogisticsTestFixture.StubConnectionResolver(1, "ORG1"),
                new LogisticsTestFixture.StubFeatureFlagService(true),
                LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1")));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                org1RouteService.CreateAsync(new CreateLogisticsRouteDto
                {
                    RouteCode = "R1",
                    RouteName = "Cross Tenant Route",
                    OriginLocationId = 1,
                    DestinationLocationId = 2
                }));
        }

        [Fact]
        public async Task DriverProfileService_SupportsHrmsAndExternalDriversWithoutFabricatingEmployees()
        {
            using var logisticsDb = LogisticsTestFixture.CreateLogisticsDbContext();
            using var hrmsDb = LogisticsTestFixture.CreateAppDbContext();

            hrmsDb.Employees.Add(new Employee
            {
                Id = 1,
                Employee_Id = "EMP001",
                Name = "Ramesh Kumar",
                Department = "Logistics",
                RoleName = "Driver",
                Status = "Active",
                OrganizationId = 1
            });
            await hrmsDb.SaveChangesAsync();

            var service = new LogisticsDriverProfileService(
                logisticsDb,
                hrmsDb,
                new LogisticsTestFixture.StubConnectionResolver(1, "ORG1"),
                new LogisticsTestFixture.StubFeatureFlagService(true),
                LogisticsTestFixture.CreateHttpContextAccessor(LogisticsTestFixture.CreateAuthenticatedUser(1, "ORG1")));

            var hrmsDriver = await service.CreateAsync(new CreateLogisticsDriverProfileDto
            {
                DriverCode = "DRV-01",
                IsExternalDriver = false,
                HrmsEmployeeId = "EMP001",
                PhoneNumber = "9999999991",
                LicenseNumber = "DL-1001"
            });

            var extDriver = await service.CreateAsync(new CreateLogisticsDriverProfileDto
            {
                DriverCode = "DRV-EXT-01",
                IsExternalDriver = true,
                FullName = "External Driver",
                PhoneNumber = "9999999992",
                LicenseNumber = "DL-2002"
            });

            Assert.Equal("Ramesh Kumar", hrmsDriver.FullName);
            Assert.Equal("EMP001", hrmsDriver.HrmsEmployeeId);
            Assert.Null(extDriver.HrmsEmployeeId);
            Assert.False(extDriver.CanAuthenticate);
            Assert.Equal(1, hrmsDb.Employees.Count());
        }
    }
}
