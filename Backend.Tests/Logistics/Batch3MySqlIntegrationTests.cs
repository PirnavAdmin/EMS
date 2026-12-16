using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EmployeeManagementSystem.Tests.Logistics
{
    [Trait("Category", "MySqlIntegration")]
    public class Batch3MySqlIntegrationTests
    {
        private static (
            LogisticsTestFixture.StubConnectionResolver Resolver,
            LogisticsTestFixture.StubFeatureFlagService Flag,
            IHttpContextAccessor Accessor) CreateDeps(int orgId, string orgCode, string role = "Employee", string? empId = null)
        {
            return (
                new LogisticsTestFixture.StubConnectionResolver(orgId, orgCode),
                new LogisticsTestFixture.StubFeatureFlagService(true),
                LogisticsTestFixture.CreateHttpContextAccessor(
                    LogisticsTestFixture.CreateAuthenticatedUser(orgId, orgCode, role, empId)));
        }

        [Fact]
        public async Task H_MySql_ConcurrentGpsBatchAndOrderingAndGeofenceEvents()
        {
            const int orgId = 9201;
            const string empId = "EMP9201";
            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9201");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);

            try
            {
                var vehicle = new LogisticsVehicle { OrganizationId = orgId, RegistrationNumber = "MY9201V1", VehicleType = "Truck", CapacityKg = 5000m, OperationalStatus = "Active" };
                var driver = new LogisticsDriverProfile { OrganizationId = orgId, DriverCode = "MY9201D1", IsExternalDriver = false, HrmsEmployeeId = empId, FullName = "Driver 9201", PhoneNumber = "9000009201", LicenseNumber = "DL9201", OperationalStatus = "Active" };
                var loc1 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "L9201A", LocationName = "A", Address = "A", City = "Pune", IsActive = true };
                setupDb.Vehicles.Add(vehicle);
                setupDb.DriverProfiles.Add(driver);
                setupDb.Locations.Add(loc1);
                await setupDb.SaveChangesAsync();

                var trip = new Trip
                {
                    OrganizationId = orgId,
                    TripNumber = "TRP-9201-1",
                    VehicleId = vehicle.Id,
                    DriverProfileId = driver.Id,
                    Status = TripStatusWorkflow.Statuses.InTransit,
                    Stops = new List<TripStop>
                    {
                        new() { OrganizationId = orgId, LocationId = loc1.Id, StopOrder = 1, StopType = "Origin", Status = "Arrived", RowVersion = 1 }
                    }
                };
                setupDb.Trips.Add(trip);
                setupDb.Geofences.Add(new Geofence
                {
                    OrganizationId = orgId,
                    LocationId = loc1.Id,
                    Name = "Pune Yard",
                    CenterLatitude = 18.5204m,
                    CenterLongitude = 73.8567m,
                    RadiusMeters = 500m,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });
                await setupDb.SaveChangesAsync();

                var baseTime = DateTime.UtcNow.AddMinutes(-10);

                // Two concurrent GPS batch submissions sharing an overlapping ClientOperationId
                async Task<BatchGpsIngestionResultDto> SendBatchAsync(string uniqueOp, DateTime ts, decimal lat, decimal lon)
                {
                    using var db = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9201");
                    var (res, flg, acc) = CreateDeps(orgId, "ORG9201", "Employee", empId);
                    var svc = new LiveTrackingService(db, res, flg, acc);
                    return await svc.IngestDriverGpsBatchAsync(trip.Id, new BatchGpsIngestionDto
                    {
                        Points = new List<GpsPointInputDto>
                        {
                            new() { ClientOperationId = "shared-gps-op", Latitude = 18.5204m, Longitude = 73.8567m, RecordedAtUtc = baseTime.AddMinutes(1) },
                            new() { ClientOperationId = uniqueOp, Latitude = lat, Longitude = lon, RecordedAtUtc = ts }
                        }
                    });
                }

                var results = await Task.WhenAll(
                    SendBatchAsync("unique-gps-newer", baseTime.AddMinutes(5), 19.0760m, 72.8777m),
                    SendBatchAsync("unique-gps-older", baseTime.AddMinutes(3), 18.6000m, 73.7000m));

                Assert.Equal(3, await setupDb.TripGpsPoints.CountAsync(p => p.OrganizationId == orgId && p.TripId == trip.Id));
                Assert.Equal(1, results.Sum(r => r.DuplicateCount));

                var state = await setupDb.TripLiveTrackingStates.AsNoTracking().FirstAsync(s => s.OrganizationId == orgId && s.TripId == trip.Id);
                Assert.Equal(19.0760m, state.LatestLatitude);
                Assert.Equal("Active", state.TrackingStatus);
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);
            }
        }

        [Fact]
        public async Task I_MySql_ConcurrentPodSyncAndTicketConfigRequiredAndConflict()
        {
            const int orgId = 9202;
            const string empId = "EMP9202";
            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9202");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);

            try
            {
                var vehicle = new LogisticsVehicle { OrganizationId = orgId, RegistrationNumber = "MY9202V1", VehicleType = "Truck", CapacityKg = 5000m, OperationalStatus = "Active" };
                var driver = new LogisticsDriverProfile { OrganizationId = orgId, DriverCode = "MY9202D1", IsExternalDriver = false, HrmsEmployeeId = empId, FullName = "Driver 9202", PhoneNumber = "9000009202", LicenseNumber = "DL9202", OperationalStatus = "Active" };
                var cust = new LogisticsCustomer { OrganizationId = orgId, CustomerCode = "C9202", CustomerName = "Cust", PhoneNumber = "9000009202", BillingAddress = "Addr", IsActive = true };
                var loc1 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "L9202A", LocationName = "A", Address = "A", City = "Pune", IsActive = true };
                var loc2 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "L9202B", LocationName = "B", Address = "B", City = "Mumbai", IsActive = true };
                setupDb.Vehicles.Add(vehicle);
                setupDb.DriverProfiles.Add(driver);
                setupDb.Customers.Add(cust);
                setupDb.Locations.AddRange(loc1, loc2);
                await setupDb.SaveChangesAsync();

                var booking = new Booking { OrganizationId = orgId, BookingNumber = "BK-9202-1", ExternalReference = "EXT-9202-1", CustomerId = cust.Id, PickupLocationId = loc1.Id, DeliveryLocationId = loc2.Id, Status = "Consigned", TotalWeightKg = 10m, TotalPackages = 2, CalculatedFreightAmount = 500m, CurrencyCode = "INR" };
                setupDb.Bookings.Add(booking);
                await setupDb.SaveChangesAsync();

                var cons = new Consignment { OrganizationId = orgId, BookingId = booking.Id, LrNumber = "LR-2026-9202", Status = "Assigned", ConsignorNameSnapshot = "Cust", ConsigneeLocationSnapshot = "B", OriginCitySnapshot = "Pune", DestinationCitySnapshot = "Mumbai", TotalWeightKg = 10m, TotalPackages = 2, FreightAmount = 500m, CurrencyCode = "INR", PdfGenerationStatus = "Pending" };
                setupDb.Consignments.Add(cons);
                await setupDb.SaveChangesAsync();

                var trip = new Trip
                {
                    OrganizationId = orgId,
                    TripNumber = "TRP-9202-1",
                    VehicleId = vehicle.Id,
                    DriverProfileId = driver.Id,
                    Status = TripStatusWorkflow.Statuses.InTransit,
                    Consignments = new List<TripConsignment> { new() { OrganizationId = orgId, ConsignmentId = cons.Id, AssignedAtUtc = DateTime.UtcNow, IsActive = true } }
                };
                setupDb.Trips.Add(trip);
                await setupDb.SaveChangesAsync();

                // Concurrent POD submission with same ClientOperationId -> no duplicate POD or exception
                async Task<ProofOfDelivery> SubmitPodAsync()
                {
                    using var db = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9202");
                    var (res, flg, acc) = CreateDeps(orgId, "ORG9202", "Employee", empId);
                    var svc = new PodAndSyncService(db, new NoopMediaStorage(), new ConfigRequiredTicketAdapter(), new LiveTrackingService(db, res, flg, acc), new DriverMobileService(db, new TripStatusWorkflow(db), res, flg, acc), res, flg, acc);
                    return await svc.SubmitDriverPodAsync(trip.Id, new SubmitPodDto
                    {
                        ClientOperationId = "pod-sync-9202",
                        ConsignmentId = cons.Id,
                        DeliveryOutcome = "PartialDelivery",
                        RecipientName = "Receiver",
                        Items = new List<PodItemInputDto>
                        {
                            new() { ItemDescription = "Cartons", ExpectedQuantity = 2m, DeliveredQuantity = 1m, ShortQuantity = 1m }
                        }
                    });
                }

                var pods = await Task.WhenAll(SubmitPodAsync(), SubmitPodAsync());
                Assert.Equal(pods[0].Id, pods[1].Id);
                Assert.Equal(1, await setupDb.ProofsOfDelivery.CountAsync(p => p.OrganizationId == orgId));
                Assert.Equal(1, await setupDb.DeliveryExceptions.CountAsync(e => e.OrganizationId == orgId));

                // Ticket integration preserves Logistics exception with ConfigurationRequired
                using var exDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgId, "ORG9202");
                var (r2, f2, a2) = CreateDeps(orgId, "ORG9202", "Admin");
                var exSvc = new PodAndSyncService(exDb, new NoopMediaStorage(), new ConfigRequiredTicketAdapter(), new LiveTrackingService(exDb, r2, f2, a2), new DriverMobileService(exDb, new TripStatusWorkflow(exDb), r2, f2, a2), r2, f2, a2);
                var exRecord = await exSvc.CreateDeliveryExceptionAsync(new CreateDeliveryExceptionDto
                {
                    ClientOperationId = "ex-9202-1",
                    TripId = trip.Id,
                    ConsignmentId = cons.Id,
                    ExceptionType = "DamagedGoods",
                    Severity = "High",
                    Description = "Wet carton",
                    CreateEmsTicket = true
                });
                Assert.Equal("ConfigurationRequired", exRecord.TicketIntegrationStatus);
                Assert.Null(exRecord.LinkedTicketId);
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgId);
            }
        }

        [Fact]
        public async Task J_MySql_Batch3OrgIsolationAndCompositeFkEnforcement()
        {
            const int orgA = 9203;
            const int orgB = 9204;
            using var setupDb = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgA, "ORG9203");
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgA);
            await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgB);

            try
            {
                var locA = new LogisticsLocation { OrganizationId = orgA, LocationCode = "L9203A", LocationName = "A", Address = "A", City = "Pune", IsActive = true };
                setupDb.Locations.Add(locA);
                await setupDb.SaveChangesAsync();

                // Composite FK prevents OrgB Geofence referencing OrgA LocationId
                setupDb.Geofences.Add(new Geofence
                {
                    OrganizationId = orgB,
                    LocationId = locA.Id,
                    Name = "Cross-Org Geofence",
                    CenterLatitude = 18.5m,
                    CenterLongitude = 73.8m,
                    RadiusMeters = 200m,
                    CreatedAtUtc = DateTime.UtcNow
                });
                await Assert.ThrowsAsync<DbUpdateException>(() => setupDb.SaveChangesAsync());
                setupDb.ChangeTracker.Clear();

                // OrgB cannot see OrgA Geofence
                setupDb.Geofences.Add(new Geofence
                {
                    OrganizationId = orgA,
                    LocationId = locA.Id,
                    Name = "OrgA Geofence",
                    CenterLatitude = 18.5m,
                    CenterLongitude = 73.8m,
                    RadiusMeters = 200m,
                    CreatedAtUtc = DateTime.UtcNow
                });
                await setupDb.SaveChangesAsync();

                using var dbB = await MySqlIntegrationFixture.CreateVerifiedDbContextAsync(orgB, "ORG9204");
                var (rB, fB, aB) = CreateDeps(orgB, "ORG9204", "Admin");
                var trackB = new LiveTrackingService(dbB, rB, fB, aB);
                Assert.Empty(await trackB.GetGeofencesAsync());
            }
            finally
            {
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgA);
                await MySqlIntegrationFixture.CleanupOrganizationDataAsync(setupDb, orgB);
            }

            Assert.Equal(0, await setupDb.Geofences.CountAsync(g => g.OrganizationId == orgA || g.OrganizationId == orgB));
        }

        private sealed class NoopMediaStorage : IPodMediaStorage
        {
            public Task<(string StorageKey, string Sha256Hash, long FileSizeBytes, string ContentType)> SaveMediaAsync(
                int organizationId, int podId, IFormFile file, CancellationToken cancellationToken = default)
                => Task.FromResult(("noop", "noop", 0L, "image/png"));

            public Task<System.IO.Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
                => Task.FromResult<System.IO.Stream?>(null);

            public Task DeleteIfExistsAsync(string storageKey, CancellationToken cancellationToken = default)
                => Task.CompletedTask;
        }

        private sealed class ConfigRequiredTicketAdapter : ILogisticsTicketAdapter
        {
            public Task<LogisticsTicketCreateResult> CreateTicketForExceptionAsync(
                LogisticsTicketCreateRequest request, ClaimsPrincipal? actorPrincipal, CancellationToken cancellationToken = default)
                => Task.FromResult(new LogisticsTicketCreateResult
                {
                    Status = "ConfigurationRequired",
                    Message = "No valid Logistics project mapping is configured for this organization."
                });
        }
    }
}
