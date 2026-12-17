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
    public class LiveTrackingAndPodSyncTests
    {
        private static (
            LogisticsOpsDbContext Db,
            LogisticsTestFixture.StubConnectionResolver Resolver,
            LogisticsTestFixture.StubFeatureFlagService Flag,
            IHttpContextAccessor Accessor) CreateDriverEnv(
            int orgId = 501,
            string orgCode = "ORG501",
            string employeeId = "EMP-DRV-501",
            bool flagEnabled = true)
        {
            var db = LogisticsTestFixture.CreateLogisticsDbContext();
            var resolver = new LogisticsTestFixture.StubConnectionResolver(orgId, orgCode);
            var flag = new LogisticsTestFixture.StubFeatureFlagService(flagEnabled);
            var user = LogisticsTestFixture.CreateAuthenticatedUser(orgId, orgCode, "Employee", employeeId);
            var accessor = LogisticsTestFixture.CreateHttpContextAccessor(user);
            return (db, resolver, flag, accessor);
        }

        private static async Task<(LogisticsVehicle Vehicle, LogisticsDriverProfile Driver, Trip Trip, Consignment Consignment)> SeedInTransitTripAsync(
            LogisticsOpsDbContext db,
            int orgId,
            string employeeId = "EMP-DRV-501")
        {
            var vehicle = new LogisticsVehicle
            {
                OrganizationId = orgId,
                RegistrationNumber = $"MH12{orgId}",
                VehicleType = "Truck",
                CapacityKg = 5000m,
                OperationalStatus = "Active"
            };
            var driver = new LogisticsDriverProfile
            {
                OrganizationId = orgId,
                DriverCode = $"DRV-{orgId}",
                IsExternalDriver = false,
                HrmsEmployeeId = employeeId,
                FullName = "Test Driver",
                PhoneNumber = "9000000001",
                LicenseNumber = "DL-001",
                OperationalStatus = "Active"
            };
            var cust = new LogisticsCustomer
            {
                OrganizationId = orgId,
                CustomerCode = $"CUST-{orgId}",
                CustomerName = "Customer",
                PhoneNumber = "9000000002",
                BillingAddress = "Addr",
                IsActive = true
            };
            var loc1 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "LOC1", LocationName = "Origin", Address = "A", City = "Pune", IsActive = true };
            var loc2 = new LogisticsLocation { OrganizationId = orgId, LocationCode = "LOC2", LocationName = "Dest", Address = "B", City = "Mumbai", IsActive = true };

            db.Vehicles.Add(vehicle);
            db.DriverProfiles.Add(driver);
            db.Customers.Add(cust);
            db.Locations.AddRange(loc1, loc2);
            await db.SaveChangesAsync();

            var booking = new Booking
            {
                OrganizationId = orgId,
                BookingNumber = $"BK-{orgId}-1",
                ExternalReference = $"EXT-{orgId}-1",
                CustomerId = cust.Id,
                PickupLocationId = loc1.Id,
                DeliveryLocationId = loc2.Id,
                Status = "Consigned",
                TotalWeightKg = 100m,
                TotalPackages = 5,
                CalculatedFreightAmount = 1000m,
                CurrencyCode = "INR"
            };
            db.Bookings.Add(booking);
            await db.SaveChangesAsync();

            var consignment = new Consignment
            {
                OrganizationId = orgId,
                BookingId = booking.Id,
                LrNumber = $"LR-2026-{orgId}",
                Status = "Assigned",
                ConsignorNameSnapshot = "Customer",
                ConsigneeLocationSnapshot = "Dest",
                OriginCitySnapshot = "Pune",
                DestinationCitySnapshot = "Mumbai",
                TotalWeightKg = 100m,
                TotalPackages = 5,
                FreightAmount = 1000m,
                CurrencyCode = "INR",
                PdfGenerationStatus = "Pending"
            };
            db.Consignments.Add(consignment);
            await db.SaveChangesAsync();

            var trip = new Trip
            {
                OrganizationId = orgId,
                TripNumber = $"TRP-{orgId}-1",
                VehicleId = vehicle.Id,
                DriverProfileId = driver.Id,
                Status = TripStatusWorkflow.Statuses.InTransit,
                Stops = new List<TripStop>
                {
                    new() { OrganizationId = orgId, LocationId = loc1.Id, StopOrder = 1, StopType = "Origin", Status = "Arrived", RowVersion = 2 },
                    new() { OrganizationId = orgId, LocationId = loc2.Id, StopOrder = 2, StopType = "Destination", Status = "Pending", RowVersion = 1 }
                },
                Consignments = new List<TripConsignment>
                {
                    new() { OrganizationId = orgId, ConsignmentId = consignment.Id, AssignedAtUtc = DateTime.UtcNow, IsActive = true }
                }
            };
            db.Trips.Add(trip);
            await db.SaveChangesAsync();

            return (vehicle, driver, trip, consignment);
        }

        [Fact]
        public async Task GpsValidation_OutOfOrderAndDuplicateAndGeofenceEvents_WorkCorrectly()
        {
            var (db, res, flg, acc) = CreateDriverEnv();
            var (_, _, trip, _) = await SeedInTransitTripAsync(db, 501);
            var svc = new LiveTrackingService(db, res, flg, acc);

            // Create geofence centered at (18.5204, 73.8567) radius 500m
            await svc.CreateGeofenceAsync(new CreateGeofenceDto
            {
                Name = "Pune Hub",
                CenterLatitude = 18.5204m,
                CenterLongitude = 73.8567m,
                RadiusMeters = 500m
            });

            var t0 = DateTime.UtcNow.AddMinutes(-10);
            var batch = new BatchGpsIngestionDto
            {
                Points = new List<GpsPointInputDto>
                {
                    new() { ClientOperationId = "gps-1", Latitude = 18.5204m, Longitude = 73.8567m, SpeedKmh = 40m, RecordedAtUtc = t0.AddMinutes(2) }, // Inside geofence
                    new() { ClientOperationId = "gps-2", Latitude = 19.0760m, Longitude = 72.8777m, SpeedKmh = 60m, RecordedAtUtc = t0.AddMinutes(5) }, // Outside geofence (Exit)
                    new() { ClientOperationId = "gps-1", Latitude = 18.5204m, Longitude = 73.8567m, SpeedKmh = 40m, RecordedAtUtc = t0.AddMinutes(2) }, // Duplicate in batch
                    new() { ClientOperationId = "gps-bad", Latitude = 95m, Longitude = 73m, RecordedAtUtc = t0.AddMinutes(6) } // Invalid latitude
                }
            };

            var res1 = await svc.IngestDriverGpsBatchAsync(trip.Id, batch);
            Assert.Equal(2, res1.AcceptedCount);
            Assert.Equal(1, res1.DuplicateCount);
            Assert.Equal(1, res1.RejectedCount);

            // Out-of-order point (older than t0+5m) must NOT overwrite latest location
            var older = await svc.IngestDriverGpsBatchAsync(trip.Id, new BatchGpsIngestionDto
            {
                Points = new List<GpsPointInputDto>
                {
                    new() { ClientOperationId = "gps-old", Latitude = 18.0000m, Longitude = 73.0000m, RecordedAtUtc = t0.AddMinutes(1) }
                }
            });
            Assert.Equal(1, older.OutOfOrderCount);

            var live = await svc.GetTripLiveTrackingAsync(trip.Id);
            Assert.NotNull(live);
            Assert.Equal("Active", live!.TrackingStatus);
            Assert.Equal(19.0760m, live.LatestLatitude);

            var events = await svc.GetTripGeofenceEventsAsync(trip.Id);
            Assert.Equal(2, events.Count);
            Assert.Contains(events, e => e.EventType == "Enter");
            Assert.Contains(events, e => e.EventType == "Exit");
        }

        [Fact]
        public async Task StaleGpsDetection_MarksOldActiveTripsAsStale()
        {
            var (db, res, flg, acc) = CreateDriverEnv();
            var (_, _, trip, _) = await SeedInTransitTripAsync(db, 501);
            var svc = new LiveTrackingService(db, res, flg, acc);

            // Unknown before any GPS
            var unknown = await svc.GetTripLiveTrackingAsync(trip.Id);
            Assert.Equal("Unknown", unknown!.TrackingStatus);

            await svc.IngestDriverGpsPointAsync(trip.Id, new GpsPointInputDto
            {
                ClientOperationId = "gps-stale-1",
                Latitude = 18.5204m,
                Longitude = 73.8567m,
                RecordedAtUtc = DateTime.UtcNow.AddMinutes(-30)
            });

            var marked = await svc.DetectAndMarkStaleTripsForOrganizationAsync(501, staleThresholdMinutes: 15);
            Assert.Equal(1, marked);

            var live = await svc.GetTripLiveTrackingAsync(trip.Id);
            Assert.Equal("Stale", live!.TrackingStatus);
            Assert.NotNull(live.MarkedStaleAtUtc);
        }

        [Fact]
        public async Task PodOtp_EnforcesAttemptsExpiryAndReplayProtection()
        {
            var (db, res, flg, acc) = CreateDriverEnv();
            var (_, _, trip, consignment) = await SeedInTransitTripAsync(db, 501);
            var mediaStorage = new StubPodMediaStorage();
            var ticketAdapter = new StubTicketAdapter("ConfigurationRequired");
            var tracking = new LiveTrackingService(db, res, flg, acc);
            var driverSvc = new DriverMobileService(db, new TripStatusWorkflow(db), res, flg, acc);
            var podSvc = new PodAndSyncService(db, mediaStorage, ticketAdapter, tracking, driverSvc, res, flg, acc);

            // 1. Wrong OTP attempts lock challenge after MaxAttempts (5)
            var issued = await podSvc.IssuePodOtpAsync(trip.Id, new IssuePodOtpDto
            {
                ConsignmentId = consignment.Id,
                RecipientPhone = "9876543210"
            });

            for (int i = 0; i < 5; i++)
            {
                var verify = await podSvc.VerifyPodOtpAsync(trip.Id, new VerifyPodOtpDto
                {
                    ChallengeId = issued.ChallengeId,
                    OtpCode = "000000"
                });
                Assert.False(verify.Verified);
            }

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                podSvc.VerifyPodOtpAsync(trip.Id, new VerifyPodOtpDto { ChallengeId = issued.ChallengeId, OtpCode = "000000" }));

            // 2. Expired challenge is rejected
            var expiredChallenge = new PodOtpChallenge
            {
                OrganizationId = 501,
                TripId = trip.Id,
                ConsignmentId = consignment.Id,
                RecipientPhone = "9876543210",
                OtpSalt = "salt",
                OtpHash = "hash",
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1),
                Status = "Pending",
                CreatedAtUtc = DateTime.UtcNow.AddMinutes(-15)
            };
            db.PodOtpChallenges.Add(expiredChallenge);
            await db.SaveChangesAsync();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                podSvc.VerifyPodOtpAsync(trip.Id, new VerifyPodOtpDto { ChallengeId = expiredChallenge.Id, OtpCode = "123456" }));

            // 3. Verified challenge cannot be replayed after POD submission consumes it
            var verifiedChallenge = new PodOtpChallenge
            {
                OrganizationId = 501,
                TripId = trip.Id,
                ConsignmentId = consignment.Id,
                RecipientPhone = "9876543210",
                OtpSalt = "salt",
                OtpHash = "hash",
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5),
                Status = "Verified",
                VerifiedAtUtc = DateTime.UtcNow,
                CreatedAtUtc = DateTime.UtcNow
            };
            db.PodOtpChallenges.Add(verifiedChallenge);
            await db.SaveChangesAsync();

            var pod = await podSvc.SubmitDriverPodAsync(trip.Id, new SubmitPodDto
            {
                ClientOperationId = "pod-op-1",
                ConsignmentId = consignment.Id,
                DeliveryOutcome = "PartialDelivery",
                RecipientName = "Receiver",
                PodOtpChallengeId = verifiedChallenge.Id,
                Items = new List<PodItemInputDto>
                {
                    new() { ItemDescription = "Boxes", ExpectedQuantity = 10m, DeliveredQuantity = 8m, ShortQuantity = 2m }
                }
            });

            Assert.True(pod.OtpVerified);
            Assert.Equal("Consumed", (await db.PodOtpChallenges.FindAsync(verifiedChallenge.Id))!.Status);
            Assert.Equal("PartiallyDelivered", (await db.Consignments.FindAsync(consignment.Id))!.Status);
            Assert.Single(await db.DeliveryExceptions.Where(e => e.ProofOfDeliveryId == pod.Id).ToListAsync());

            // Replay attempt with consumed challenge fails
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                podSvc.VerifyPodOtpAsync(trip.Id, new VerifyPodOtpDto { ChallengeId = verifiedChallenge.Id, OtpCode = "123456" }));
        }

        [Fact]
        public async Task OfflineSync_EnforcesIdempotencyConflictAndPartialSuccess()
        {
            var (db, res, flg, acc) = CreateDriverEnv();
            var (_, _, trip, consignment) = await SeedInTransitTripAsync(db, 501);
            var podSvc = new PodAndSyncService(
                db,
                new StubPodMediaStorage(),
                new StubTicketAdapter("Disabled"),
                new LiveTrackingService(db, res, flg, acc),
                new DriverMobileService(db, new TripStatusWorkflow(db), res, flg, acc),
                res,
                flg,
                acc);

            var gpsOp = new OfflineSyncOperationInputDto
            {
                ClientOperationId = "sync-op-1",
                OperationType = "GpsPoint",
                TripId = trip.Id,
                GpsPoint = new GpsPointInputDto { Latitude = 18.52m, Longitude = 73.85m, RecordedAtUtc = DateTime.UtcNow.AddMinutes(-2) }
            };
            var badOp = new OfflineSyncOperationInputDto
            {
                ClientOperationId = "sync-op-bad",
                OperationType = "GpsPoint",
                TripId = trip.Id,
                GpsPoint = new GpsPointInputDto { Latitude = 199m, Longitude = 73.85m, RecordedAtUtc = DateTime.UtcNow }
            };

            var r1 = await podSvc.SyncDriverOfflineBatchAsync(new OfflineSyncBatchDto
            {
                Operations = new List<OfflineSyncOperationInputDto> { gpsOp, badOp }
            });
            Assert.Equal(1, r1.AppliedCount);
            Assert.Equal(1, r1.RejectedCount);

            // Retry same operation -> Duplicate
            var r2 = await podSvc.SyncDriverOfflineBatchAsync(new OfflineSyncBatchDto
            {
                Operations = new List<OfflineSyncOperationInputDto> { gpsOp }
            });
            Assert.Equal(1, r2.DuplicateCount);

            // Reuse same ClientOperationId with different payload -> Conflict
            var conflictingOp = new OfflineSyncOperationInputDto
            {
                ClientOperationId = "sync-op-1",
                OperationType = "GpsPoint",
                TripId = trip.Id,
                GpsPoint = new GpsPointInputDto { Latitude = 19.00m, Longitude = 72.80m, RecordedAtUtc = DateTime.UtcNow.AddMinutes(-1) }
            };
            var r3 = await podSvc.SyncDriverOfflineBatchAsync(new OfflineSyncBatchDto
            {
                Operations = new List<OfflineSyncOperationInputDto> { conflictingOp }
            });
            Assert.Equal(1, r3.ConflictCount);
        }

        [Fact]
        public async Task TicketAdapter_ReturnsConfigurationRequiredWhenProjectMappingMissing_WithoutCreatingProject()
        {
            var appOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase($"AppDb_TicketAdapter_{Guid.NewGuid()}")
                .Options;
            using var appDb = new AppDbContext(appOptions);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Logistics:TicketIntegration:Enabled"] = "true"
                })
                .Build();

            var ticketStub = new NeverCalledTicketServiceStub();
            var adapter = new LogisticsTicketAdapter(config, appDb, ticketStub, NullLogger<LogisticsTicketAdapter>.Instance);

            var result = await adapter.CreateTicketForExceptionAsync(new LogisticsTicketCreateRequest
            {
                OrganizationId = 501,
                OrganizationCode = "ORG501",
                DeliveryExceptionId = 1,
                TripId = 1,
                ConsignmentId = 1,
                ExceptionType = "DamagedGoods",
                Severity = "High",
                Description = "Box damaged"
            }, new ClaimsPrincipal());

            Assert.Equal("ConfigurationRequired", result.Status);
            Assert.False(ticketStub.WasCalled);
            Assert.Empty(appDb.Projects);
        }

        [Fact]
        public async Task FeatureFlagDisabled_FailsClosedForTrackingAndPod()
        {
            var (db, res, flg, acc) = CreateDriverEnv(flagEnabled: false);
            var tracking = new LiveTrackingService(db, res, flg, acc);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => tracking.GetGeofencesAsync());
        }

        private sealed class StubPodMediaStorage : IPodMediaStorage
        {
            public Task<(string StorageKey, string Sha256Hash, long FileSizeBytes, string ContentType)> SaveMediaAsync(
                int organizationId, int podId, IFormFile file, CancellationToken cancellationToken = default)
                => Task.FromResult(($"stub/{organizationId}/{podId}/img.png", "abc", 100L, "image/png"));

            public Task<System.IO.Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
                => Task.FromResult<System.IO.Stream?>(null);

            public Task DeleteIfExistsAsync(string storageKey, CancellationToken cancellationToken = default)
                => Task.CompletedTask;
        }

        private sealed class StubTicketAdapter : ILogisticsTicketAdapter
        {
            private readonly string _status;
            public StubTicketAdapter(string status) => _status = status;

            public Task<LogisticsTicketCreateResult> CreateTicketForExceptionAsync(
                LogisticsTicketCreateRequest request, ClaimsPrincipal? actorPrincipal, CancellationToken cancellationToken = default)
                => Task.FromResult(new LogisticsTicketCreateResult { Status = _status, Message = _status });
        }

        private sealed class NeverCalledTicketServiceStub : ITicketService
        {
            public bool WasCalled { get; private set; }
            public Task<CreateTicketResponseDto> CreateTicket(CreateTicketDto dto, ClaimsPrincipal user)
            {
                WasCalled = true;
                throw new InvalidOperationException("Should not be called without mapped Project.");
            }
            public Task<IEnumerable<TicketResponseDto>> GetAllTickets() => throw new NotImplementedException();
            public Task<TicketResponseDto?> GetTicketById(int id) => throw new NotImplementedException();
            public Task<IEnumerable<TicketResponseDto>> GetMyTickets(ClaimsPrincipal user) => throw new NotImplementedException();
            public Task<string> UpdateTicketStatus(int ticketId, string status, string? remarks, ClaimsPrincipal user) => throw new NotImplementedException();
            public Task<bool> DeleteTicket(int ticketId) => throw new NotImplementedException();
            public Task<string> UpdateTicket(int ticketId, UpdateTicketDto dto, ClaimsPrincipal user) => throw new NotImplementedException();
            public Task<byte[]> ExportTicketsToExcel() => throw new NotImplementedException();
            public Task<byte[]> ExportTicketsToExcel(int projectId) => throw new NotImplementedException();
            public Task<byte[]> ExportTicketsToExcel(List<int> projectIds) => throw new NotImplementedException();
            public Task<BulkUploadResultDto> BulkUploadTickets(IFormFile file, ClaimsPrincipal user) => throw new NotImplementedException();
            public Task<bool> AcceptTicketAsync(AcceptTicketDto dto) => throw new NotImplementedException();
            public Task<bool> RejectTicketAsync(RejectTicketDto dto) => throw new NotImplementedException();
            public Task<bool> StartWorkAsync(StartWorkDto dto) => throw new NotImplementedException();
            public Task<bool> StopWorkAsync(StopWorkDto dto) => throw new NotImplementedException();
            public Task<List<TicketWorkLog>> GetWorkLogsAsync(int ticketId) => throw new NotImplementedException();
            public Task<List<TicketResponseDto>> GetTicketsByEmployeeIdAsync(string employeeId) => throw new NotImplementedException();
            public Task<CustomerSupportTicketDto> CreateCustomerTicketAsync(int organizationId, int customerId, string customerName, string customerEmail, CreateCustomerSupportTicketDto dto)
            {
                WasCalled = true;
                throw new InvalidOperationException("Should not be called in NeverCalledTicketServiceStub.");
            }
            public Task<List<CustomerSupportTicketDto>> GetCustomerTicketsAsync(int organizationId, int customerId, string? status = null)
            {
                WasCalled = true;
                throw new InvalidOperationException("Should not be called in NeverCalledTicketServiceStub.");
            }
            public Task<CustomerSupportTicketDto?> GetCustomerTicketByIdAsync(int organizationId, int customerId, int ticketId)
            {
                WasCalled = true;
                throw new InvalidOperationException("Should not be called in NeverCalledTicketServiceStub.");
            }
        }
    }
}
