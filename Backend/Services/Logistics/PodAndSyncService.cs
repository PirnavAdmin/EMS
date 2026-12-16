using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class PodAndSyncService : LogisticsServiceBase, IPodAndSyncService
    {
        public const int MaxOfflineBatchSize = 50;

        private static readonly HashSet<string> AllowedOutcomes = new(StringComparer.OrdinalIgnoreCase)
        {
            "Delivered", "PartialDelivery", "Rejected", "Failed"
        };

        private static readonly HashSet<string> AllowedMediaTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "Photo", "Signature"
        };

        private static readonly HashSet<string> AllowedExceptionTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "ShortDelivery", "DamagedGoods", "MissingItems", "RecipientUnavailable", "Refused", "Delay", "Other"
        };

        private static readonly HashSet<string> AllowedSeverities = new(StringComparer.OrdinalIgnoreCase)
        {
            "Low", "Medium", "High", "Critical"
        };

        private readonly LogisticsOpsDbContext _logisticsDb;
        private readonly IPodMediaStorage _mediaStorage;
        private readonly ILogisticsTicketAdapter _ticketAdapter;
        private readonly ILiveTrackingService _liveTrackingService;
        private readonly IDriverMobileService _driverMobileService;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public PodAndSyncService(
            LogisticsOpsDbContext logisticsDb,
            IPodMediaStorage mediaStorage,
            ILogisticsTicketAdapter ticketAdapter,
            ILiveTrackingService liveTrackingService,
            IDriverMobileService driverMobileService,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
            _mediaStorage = mediaStorage;
            _ticketAdapter = ticketAdapter;
            _liveTrackingService = liveTrackingService;
            _driverMobileService = driverMobileService;
            _httpContextAccessor = httpContextAccessor;
        }

        public async Task<PodOtpIssueResultDto> IssuePodOtpAsync(
            int tripId,
            IssuePodOtpDto dto,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var driver = await ResolveAuthenticatedDriverAsync(tenant.OrganizationId, cancellationToken);

            await EnsureDriverInTransitConsignmentAsync(tenant.OrganizationId, driver.Id, tripId, dto.ConsignmentId, cancellationToken);

            // Invalidate any prior Pending challenges for this consignment
            var priorPending = await _logisticsDb.PodOtpChallenges
                .Where(o =>
                    o.OrganizationId == tenant.OrganizationId &&
                    o.ConsignmentId == dto.ConsignmentId &&
                    o.Status == "Pending")
                .ToListAsync(cancellationToken);

            foreach (var p in priorPending)
            {
                p.Status = "Expired";
            }

            var otpCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
            var salt = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            var hash = ComputeOtpHash(salt, otpCode);
            var now = DateTime.UtcNow;

            var challenge = new PodOtpChallenge
            {
                OrganizationId = tenant.OrganizationId,
                TripId = tripId,
                ConsignmentId = dto.ConsignmentId,
                RecipientPhone = dto.RecipientPhone.Trim(),
                OtpSalt = salt,
                OtpHash = hash,
                ExpiresAtUtc = now.AddMinutes(10),
                MaxAttempts = 5,
                AttemptCount = 0,
                Status = "Pending",
                CreatedAtUtc = now,
                CreatedBy = GetCurrentActorIdentifier()
            };

            _logisticsDb.PodOtpChallenges.Add(challenge);
            await _logisticsDb.SaveChangesAsync(cancellationToken);

            // Note: OTP is never returned in API response or written to logs.
            return new PodOtpIssueResultDto
            {
                ChallengeId = challenge.Id,
                ExpiresAtUtc = challenge.ExpiresAtUtc,
                MaxAttempts = challenge.MaxAttempts,
                DeliveryChannelStatus = "Issued"
            };
        }

        public async Task<PodOtpVerifyResultDto> VerifyPodOtpAsync(
            int tripId,
            VerifyPodOtpDto dto,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var driver = await ResolveAuthenticatedDriverAsync(tenant.OrganizationId, cancellationToken);

            var challenge = await _logisticsDb.PodOtpChallenges
                .FirstOrDefaultAsync(o =>
                    o.OrganizationId == tenant.OrganizationId &&
                    o.TripId == tripId &&
                    o.Id == dto.ChallengeId,
                    cancellationToken)
                ?? throw new InvalidOperationException("POD OTP challenge was not found.");

            await EnsureDriverInTransitConsignmentAsync(tenant.OrganizationId, driver.Id, tripId, challenge.ConsignmentId, cancellationToken);

            if (string.Equals(challenge.Status, "Consumed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(challenge.Status, "Verified", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"POD OTP challenge is already '{challenge.Status}' and cannot be re-verified.");
            }

            if (string.Equals(challenge.Status, "Locked", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("POD OTP challenge is locked due to too many failed attempts.");
            }

            if (string.Equals(challenge.Status, "Expired", StringComparison.OrdinalIgnoreCase) ||
                DateTime.UtcNow > challenge.ExpiresAtUtc)
            {
                challenge.Status = "Expired";
                await _logisticsDb.SaveChangesAsync(cancellationToken);
                throw new InvalidOperationException("POD OTP challenge has expired.");
            }

            challenge.AttemptCount += 1;
            var candidateHash = ComputeOtpHash(challenge.OtpSalt, dto.OtpCode.Trim());
            var matches = CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(candidateHash),
                Encoding.UTF8.GetBytes(challenge.OtpHash));

            if (matches)
            {
                challenge.Status = "Verified";
                challenge.VerifiedAtUtc = DateTime.UtcNow;
                await _logisticsDb.SaveChangesAsync(cancellationToken);

                return new PodOtpVerifyResultDto
                {
                    ChallengeId = challenge.Id,
                    Verified = true,
                    Status = challenge.Status,
                    RemainingAttempts = Math.Max(0, challenge.MaxAttempts - challenge.AttemptCount)
                };
            }

            if (challenge.AttemptCount >= challenge.MaxAttempts)
            {
                challenge.Status = "Locked";
            }

            await _logisticsDb.SaveChangesAsync(cancellationToken);

            return new PodOtpVerifyResultDto
            {
                ChallengeId = challenge.Id,
                Verified = false,
                Status = challenge.Status,
                RemainingAttempts = Math.Max(0, challenge.MaxAttempts - challenge.AttemptCount)
            };
        }

        public async Task<ProofOfDelivery> SubmitDriverPodAsync(
            int tripId,
            SubmitPodDto dto,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(dto.ClientOperationId))
                throw new ArgumentException("ClientOperationId is required.");

            var normalizedOutcome = AllowedOutcomes.FirstOrDefault(o =>
                string.Equals(o, dto.DeliveryOutcome?.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"Invalid DeliveryOutcome '{dto.DeliveryOutcome}'.");

            if (string.IsNullOrWhiteSpace(dto.RecipientName))
                throw new ArgumentException("RecipientName is required.");

            ValidatePodItems(normalizedOutcome, dto.Items);

            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var driver = await ResolveAuthenticatedDriverAsync(tenant.OrganizationId, cancellationToken);
            var opId = dto.ClientOperationId.Trim();

            var isRelational = _logisticsDb.Database.IsRelational();
            if (isRelational)
            {
                var strategy = _logisticsDb.Database.CreateExecutionStrategy();
                return await strategy.ExecuteAsync(async () =>
                {
                    await using var tx = await _logisticsDb.Database.BeginTransactionAsync(cancellationToken);
                    try
                    {
                        var pod = await SubmitDriverPodCoreAsync(
                            tenant.OrganizationId,
                            driver.Id,
                            tripId,
                            opId,
                            normalizedOutcome,
                            dto,
                            cancellationToken);

                        await tx.CommitAsync(cancellationToken);
                        return pod;
                    }
                    catch (DbUpdateException)
                    {
                        try { await tx.RollbackAsync(CancellationToken.None); } catch { }

                        var raced = await _logisticsDb.ProofsOfDelivery
                            .AsNoTracking()
                            .Include(p => p.Items)
                            .Include(p => p.Media)
                            .FirstOrDefaultAsync(p =>
                                p.OrganizationId == tenant.OrganizationId &&
                                p.ClientOperationId == opId,
                                cancellationToken);

                        if (raced != null)
                        {
                            return raced;
                        }

                        throw new InvalidOperationException("Concurrent POD conflict: a Proof of Delivery already exists for this consignment.");
                    }
                    catch
                    {
                        try { await tx.RollbackAsync(CancellationToken.None); } catch { }
                        throw;
                    }
                });
            }

            return await SubmitDriverPodCoreAsync(
                tenant.OrganizationId,
                driver.Id,
                tripId,
                opId,
                normalizedOutcome,
                dto,
                cancellationToken);
        }

        private async Task<ProofOfDelivery> SubmitDriverPodCoreAsync(
            int organizationId,
            int driverId,
            int tripId,
            string opId,
            string normalizedOutcome,
            SubmitPodDto dto,
            CancellationToken cancellationToken)
        {
            var existingByOp = await _logisticsDb.ProofsOfDelivery
                .AsNoTracking()
                .Include(p => p.Items)
                .Include(p => p.Media)
                .FirstOrDefaultAsync(p =>
                    p.OrganizationId == organizationId &&
                    p.ClientOperationId == opId,
                    cancellationToken);

            if (existingByOp != null)
            {
                return existingByOp;
            }

            var (_, consignment) = await EnsureDriverInTransitConsignmentAsync(
                organizationId, driverId, tripId, dto.ConsignmentId, cancellationToken);

            if (dto.TripStopId.HasValue)
            {
                var stopValid = await _logisticsDb.TripStops
                    .AsNoTracking()
                    .AnyAsync(s =>
                        s.OrganizationId == organizationId &&
                        s.TripId == tripId &&
                        s.Id == dto.TripStopId.Value,
                        cancellationToken);

                if (!stopValid)
                {
                    throw new InvalidOperationException("Referenced TripStopId does not belong to this trip.");
                }
            }

            var existingByConsignment = await _logisticsDb.ProofsOfDelivery
                .AsNoTracking()
                .AnyAsync(p =>
                    p.OrganizationId == organizationId &&
                    p.ConsignmentId == dto.ConsignmentId,
                    cancellationToken);

            if (existingByConsignment)
            {
                throw new InvalidOperationException("A Proof of Delivery already exists for this consignment.");
            }

            PodOtpChallenge? otpChallenge = null;
            if (dto.PodOtpChallengeId.HasValue)
            {
                otpChallenge = await _logisticsDb.PodOtpChallenges
                    .FirstOrDefaultAsync(o =>
                        o.OrganizationId == organizationId &&
                        o.TripId == tripId &&
                        o.ConsignmentId == dto.ConsignmentId &&
                        o.Id == dto.PodOtpChallengeId.Value,
                        cancellationToken)
                    ?? throw new InvalidOperationException("Referenced PodOtpChallengeId was not found for this consignment.");

                if (!string.Equals(otpChallenge.Status, "Verified", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"POD OTP challenge must be in 'Verified' status (current: '{otpChallenge.Status}').");
                }

                if (DateTime.UtcNow > otpChallenge.ExpiresAtUtc)
                {
                    otpChallenge.Status = "Expired";
                    await _logisticsDb.SaveChangesAsync(cancellationToken);
                    throw new InvalidOperationException("POD OTP challenge has expired.");
                }

                otpChallenge.Status = "Consumed";
                otpChallenge.ConsumedAtUtc = DateTime.UtcNow;
            }

            var now = DateTime.UtcNow;
            var pod = new ProofOfDelivery
            {
                OrganizationId = organizationId,
                TripId = tripId,
                ConsignmentId = dto.ConsignmentId,
                TripStopId = dto.TripStopId,
                RecordedByDriverProfileId = driverId,
                PodOtpChallengeId = otpChallenge?.Id,
                ClientOperationId = opId,
                DeliveryOutcome = normalizedOutcome,
                RecipientName = dto.RecipientName.Trim(),
                RecipientPhone = string.IsNullOrWhiteSpace(dto.RecipientPhone) ? null : dto.RecipientPhone.Trim(),
                Remarks = string.IsNullOrWhiteSpace(dto.Remarks) ? null : dto.Remarks.Trim(),
                OtpVerified = otpChallenge != null,
                SignatureCaptured = dto.SignatureCaptured,
                DeliveredLatitude = dto.DeliveredLatitude.HasValue ? decimal.Round(dto.DeliveredLatitude.Value, 6) : null,
                DeliveredLongitude = dto.DeliveredLongitude.HasValue ? decimal.Round(dto.DeliveredLongitude.Value, 6) : null,
                DeliveredAtUtc = dto.DeliveredAtUtc?.ToUniversalTime() ?? now,
                IsDeleted = false,
                CreatedAtUtc = now,
                CreatedBy = GetCurrentActorIdentifier(),
                RowVersion = 1,
                Items = dto.Items.Select(i => new PodItem
                {
                    OrganizationId = organizationId,
                    BookingItemId = i.BookingItemId,
                    ItemDescription = i.ItemDescription.Trim(),
                    ExpectedQuantity = decimal.Round(i.ExpectedQuantity, 3),
                    DeliveredQuantity = decimal.Round(i.DeliveredQuantity, 3),
                    ShortQuantity = decimal.Round(i.ShortQuantity, 3),
                    DamagedQuantity = decimal.Round(i.DamagedQuantity, 3),
                    MissingQuantity = decimal.Round(i.MissingQuantity, 3),
                    Remarks = string.IsNullOrWhiteSpace(i.Remarks) ? null : i.Remarks.Trim()
                }).ToList()
            };

            consignment.Status = normalizedOutcome switch
            {
                "Delivered" => "Delivered",
                "PartialDelivery" => "PartiallyDelivered",
                _ => "DeliveryFailed"
            };
            consignment.UpdatedAtUtc = now;
            consignment.UpdatedBy = GetCurrentActorIdentifier();

            _logisticsDb.ProofsOfDelivery.Add(pod);

            try
            {
                await _logisticsDb.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                foreach (var item in pod.Items.ToList())
                {
                    _logisticsDb.Entry(item).State = EntityState.Detached;
                }
                _logisticsDb.Entry(pod).State = EntityState.Detached;
                _logisticsDb.Entry(consignment).State = EntityState.Detached;
                if (otpChallenge != null) _logisticsDb.Entry(otpChallenge).State = EntityState.Detached;

                var raced = await _logisticsDb.ProofsOfDelivery
                    .AsNoTracking()
                    .Include(p => p.Items)
                    .Include(p => p.Media)
                    .FirstOrDefaultAsync(p =>
                        p.OrganizationId == organizationId &&
                        p.ClientOperationId == opId,
                        cancellationToken);

                if (raced != null)
                {
                    return raced;
                }

                if (_logisticsDb.Database.IsRelational())
                {
                    // Let outer transaction rollback first so a fresh snapshot can observe the winning commit
                    throw;
                }

                throw new InvalidOperationException("Concurrent POD conflict: a Proof of Delivery already exists for this consignment.");
            }

            // Automatically record a DeliveryException when partial delivery, rejection, failure, or item discrepancy occurs
            var hasDiscrepancy = pod.Items.Any(i => i.ShortQuantity > 0m || i.DamagedQuantity > 0m || i.MissingQuantity > 0m);
            if (!string.Equals(normalizedOutcome, "Delivered", StringComparison.OrdinalIgnoreCase) || hasDiscrepancy)
            {
                var exType = normalizedOutcome switch
                {
                    "Rejected" => "Refused",
                    "Failed" => "RecipientUnavailable",
                    _ when pod.Items.Any(i => i.DamagedQuantity > 0m) => "DamagedGoods",
                    _ when pod.Items.Any(i => i.MissingQuantity > 0m) => "MissingItems",
                    _ => "ShortDelivery"
                };

                _logisticsDb.DeliveryExceptions.Add(new DeliveryException
                {
                    OrganizationId = organizationId,
                    TripId = tripId,
                    ConsignmentId = dto.ConsignmentId,
                    ProofOfDeliveryId = pod.Id,
                    ClientOperationId = $"{opId}-auto-ex",
                    ExceptionType = exType,
                    Severity = normalizedOutcome == "Delivered" ? "Medium" : "High",
                    Description = $"POD outcome '{normalizedOutcome}' recorded with item discrepancy or non-delivery.",
                    Status = "Open",
                    TicketIntegrationStatus = "NotRequested",
                    CreatedAtUtc = now,
                    CreatedBy = GetCurrentActorIdentifier(),
                    RowVersion = 1
                });
                await _logisticsDb.SaveChangesAsync(cancellationToken);
            }

            return pod;
        }

        public async Task<ProofOfDelivery?> GetPodByIdAsync(int podId, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            return await _logisticsDb.ProofsOfDelivery
                .AsNoTracking()
                .Include(p => p.Items)
                .Include(p => p.Media)
                .FirstOrDefaultAsync(p =>
                    p.OrganizationId == tenant.OrganizationId &&
                    p.Id == podId &&
                    !p.IsDeleted,
                    cancellationToken);
        }

        public async Task<PodMediaResponseDto> UploadPodMediaAsync(
            int podId,
            string mediaType,
            IFormFile file,
            CancellationToken cancellationToken = default)
        {
            var normalizedType = AllowedMediaTypes.FirstOrDefault(m =>
                string.Equals(m, mediaType?.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException("MediaType must be 'Photo' or 'Signature'.");

            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            var pod = await _logisticsDb.ProofsOfDelivery
                .FirstOrDefaultAsync(p =>
                    p.OrganizationId == tenant.OrganizationId &&
                    p.Id == podId &&
                    !p.IsDeleted,
                    cancellationToken)
                ?? throw new InvalidOperationException("Proof of Delivery was not found in this organization.");

            var (storageKey, sha256, sizeBytes, contentType) = await _mediaStorage.SaveMediaAsync(
                tenant.OrganizationId,
                pod.Id,
                file,
                cancellationToken);

            var media = new PodMedia
            {
                OrganizationId = tenant.OrganizationId,
                ProofOfDeliveryId = pod.Id,
                MediaType = normalizedType,
                OriginalFileName = PathSafeFileName(file.FileName),
                ContentType = contentType,
                FileSizeBytes = sizeBytes,
                Sha256Hash = sha256,
                StorageKey = storageKey,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier()
            };

            if (string.Equals(normalizedType, "Signature", StringComparison.OrdinalIgnoreCase))
            {
                pod.SignatureCaptured = true;
                pod.RowVersion += 1;
            }

            _logisticsDb.PodMedia.Add(media);
            try
            {
                await _logisticsDb.SaveChangesAsync(cancellationToken);
            }
            catch
            {
                await _mediaStorage.DeleteIfExistsAsync(storageKey, CancellationToken.None);
                throw;
            }

            return new PodMediaResponseDto
            {
                Id = media.Id,
                ProofOfDeliveryId = media.ProofOfDeliveryId,
                MediaType = media.MediaType,
                OriginalFileName = media.OriginalFileName,
                ContentType = media.ContentType,
                FileSizeBytes = media.FileSizeBytes,
                Sha256Hash = media.Sha256Hash,
                CreatedAtUtc = media.CreatedAtUtc
            };
        }

        public async Task<(PodMedia Media, System.IO.Stream Content)?> DownloadPodMediaAsync(
            int podId,
            int mediaId,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            var media = await _logisticsDb.PodMedia
                .AsNoTracking()
                .FirstOrDefaultAsync(m =>
                    m.OrganizationId == tenant.OrganizationId &&
                    m.ProofOfDeliveryId == podId &&
                    m.Id == mediaId,
                    cancellationToken);

            if (media == null)
            {
                return null;
            }

            var stream = await _mediaStorage.OpenReadAsync(media.StorageKey, cancellationToken);
            if (stream == null)
            {
                return null;
            }

            return (media, stream);
        }

        public async Task<DeliveryException> CreateDeliveryExceptionAsync(
            CreateDeliveryExceptionDto dto,
            ClaimsPrincipal? actorPrincipal = null,
            CancellationToken cancellationToken = default)
        {
            var normalizedType = AllowedExceptionTypes.FirstOrDefault(t =>
                string.Equals(t, dto.ExceptionType?.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"Invalid ExceptionType '{dto.ExceptionType}'.");

            var normalizedSeverity = AllowedSeverities.FirstOrDefault(s =>
                string.Equals(s, dto.Severity?.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"Invalid Severity '{dto.Severity}'.");

            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var opId = string.IsNullOrWhiteSpace(dto.ClientOperationId) ? null : dto.ClientOperationId.Trim();

            if (opId != null)
            {
                var existing = await _logisticsDb.DeliveryExceptions
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e =>
                        e.OrganizationId == tenant.OrganizationId &&
                        e.ClientOperationId == opId,
                        cancellationToken);
                if (existing != null)
                {
                    return existing;
                }
            }

            var tripExists = await _logisticsDb.Trips
                .AsNoTracking()
                .AnyAsync(t => t.OrganizationId == tenant.OrganizationId && t.Id == dto.TripId && !t.IsDeleted, cancellationToken);
            if (!tripExists)
                throw new InvalidOperationException("Referenced TripId was not found in this organization.");

            var consignmentExists = await _logisticsDb.Consignments
                .AsNoTracking()
                .AnyAsync(c => c.OrganizationId == tenant.OrganizationId && c.Id == dto.ConsignmentId && !c.IsDeleted, cancellationToken);
            if (!consignmentExists)
                throw new InvalidOperationException("Referenced ConsignmentId was not found in this organization.");

            if (dto.ProofOfDeliveryId.HasValue)
            {
                var podExists = await _logisticsDb.ProofsOfDelivery
                    .AsNoTracking()
                    .AnyAsync(p => p.OrganizationId == tenant.OrganizationId && p.Id == dto.ProofOfDeliveryId.Value && !p.IsDeleted, cancellationToken);
                if (!podExists)
                    throw new InvalidOperationException("Referenced ProofOfDeliveryId was not found in this organization.");
            }

            var ex = new DeliveryException
            {
                OrganizationId = tenant.OrganizationId,
                TripId = dto.TripId,
                ConsignmentId = dto.ConsignmentId,
                ProofOfDeliveryId = dto.ProofOfDeliveryId,
                ClientOperationId = opId,
                ExceptionType = normalizedType,
                Severity = normalizedSeverity,
                Description = dto.Description.Trim(),
                Status = "Open",
                TicketIntegrationStatus = dto.CreateEmsTicket ? "NotRequested" : "NotRequested",
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier(),
                RowVersion = 1
            };

            _logisticsDb.DeliveryExceptions.Add(ex);
            try
            {
                await _logisticsDb.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException) when (opId != null)
            {
                _logisticsDb.Entry(ex).State = EntityState.Detached;
                var raced = await _logisticsDb.DeliveryExceptions
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e =>
                        e.OrganizationId == tenant.OrganizationId &&
                        e.ClientOperationId == opId,
                        cancellationToken);
                if (raced != null)
                {
                    return raced;
                }
                throw;
            }

            if (dto.CreateEmsTicket)
            {
                await TryAttachTicketAsync(tenant, ex, actorPrincipal ?? _httpContextAccessor.HttpContext?.User, cancellationToken);
            }

            return ex;
        }

        public async Task<List<DeliveryException>> GetDeliveryExceptionsAsync(
            int? tripId = null,
            int? consignmentId = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            var query = _logisticsDb.DeliveryExceptions
                .AsNoTracking()
                .Where(e => e.OrganizationId == tenant.OrganizationId);

            if (tripId.HasValue)
                query = query.Where(e => e.TripId == tripId.Value);

            if (consignmentId.HasValue)
                query = query.Where(e => e.ConsignmentId == consignmentId.Value);

            return await query
                .OrderByDescending(e => e.CreatedAtUtc)
                .ToListAsync(cancellationToken);
        }

        public async Task<DeliveryException> RetryExceptionTicketAsync(
            int exceptionId,
            ClaimsPrincipal? actorPrincipal = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            var ex = await _logisticsDb.DeliveryExceptions
                .FirstOrDefaultAsync(e =>
                    e.OrganizationId == tenant.OrganizationId &&
                    e.Id == exceptionId,
                    cancellationToken)
                ?? throw new InvalidOperationException("Delivery exception was not found in this organization.");

            // Idempotency guard: never create a duplicate ticket if one is already linked
            if (ex.LinkedTicketId.HasValue &&
                string.Equals(ex.TicketIntegrationStatus, "Created", StringComparison.OrdinalIgnoreCase))
            {
                return ex;
            }

            await TryAttachTicketAsync(tenant, ex, actorPrincipal ?? _httpContextAccessor.HttpContext?.User, cancellationToken);
            return ex;
        }

        public async Task<OfflineSyncBatchResultDto> SyncDriverOfflineBatchAsync(
            OfflineSyncBatchDto dto,
            CancellationToken cancellationToken = default)
        {
            if (dto.Operations == null || dto.Operations.Count == 0)
                throw new ArgumentException("At least one offline sync operation is required.");

            if (dto.Operations.Count > MaxOfflineBatchSize)
                throw new ArgumentException($"Offline sync batch cannot exceed {MaxOfflineBatchSize} operations.");

            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var driver = await ResolveAuthenticatedDriverAsync(tenant.OrganizationId, cancellationToken);

            var result = new OfflineSyncBatchResultDto();

            foreach (var op in dto.Operations)
            {
                var opId = (op.ClientOperationId ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(opId))
                {
                    result.RejectedCount++;
                    result.Results.Add(new OfflineSyncItemResultDto
                    {
                        ClientOperationId = string.Empty,
                        OperationType = op.OperationType,
                        Status = "Rejected",
                        Message = "ClientOperationId is required."
                    });
                    continue;
                }

                var payloadHash = ComputePayloadHash(op);
                var existing = await _logisticsDb.OfflineSyncOperations
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s =>
                        s.OrganizationId == tenant.OrganizationId &&
                        s.ClientOperationId == opId,
                        cancellationToken);

                if (existing != null)
                {
                    if (!string.Equals(existing.PayloadHash, payloadHash, StringComparison.OrdinalIgnoreCase))
                    {
                        result.ConflictCount++;
                        result.Results.Add(new OfflineSyncItemResultDto
                        {
                            ClientOperationId = opId,
                            OperationType = op.OperationType,
                            Status = "Conflict",
                            Message = "ClientOperationId was already used with a different payload."
                        });
                    }
                    else
                    {
                        result.DuplicateCount++;
                        result.Results.Add(new OfflineSyncItemResultDto
                        {
                            ClientOperationId = opId,
                            OperationType = op.OperationType,
                            Status = "Duplicate",
                            ResultEntityId = existing.ResultEntityId,
                            Message = existing.ResultMessage
                        });
                    }
                    continue;
                }

                try
                {
                    int? entityId = op.OperationType switch
                    {
                        "GpsPoint" => (await _liveTrackingService.IngestDriverGpsPointAsync(
                            op.TripId,
                            EnsureGpsClientOpId(op.GpsPoint ?? throw new ArgumentException("GpsPoint payload is required."), opId),
                            cancellationToken)).Id,
                        "StopArrival" => (await _driverMobileService.MarkStopArrivedAsync(
                            op.TripId,
                            op.TripStopId ?? throw new ArgumentException("TripStopId is required."),
                            op.StopArrival,
                            cancellationToken)).Id,
                        "StopPickup" => (await _driverMobileService.ConfirmStopPickupAsync(
                            op.TripId,
                            op.TripStopId ?? throw new ArgumentException("TripStopId is required."),
                            op.StopPickup,
                            cancellationToken)).Id,
                        "SubmitPod" => (await SubmitDriverPodAsync(
                            op.TripId,
                            EnsurePodClientOpId(op.Pod ?? throw new ArgumentException("Pod payload is required."), opId),
                            cancellationToken)).Id,
                        "ReportException" => (await CreateDeliveryExceptionForDriverAsync(
                            driver.Id,
                            tenant.OrganizationId,
                            op.Exception ?? throw new ArgumentException("Exception payload is required."),
                            opId,
                            cancellationToken)).Id,
                        _ => throw new ArgumentException($"Unsupported OperationType '{op.OperationType}'.")
                    };

                    var syncRecord = new OfflineSyncOperation
                    {
                        OrganizationId = tenant.OrganizationId,
                        DriverProfileId = driver.Id,
                        ClientOperationId = opId,
                        OperationType = op.OperationType,
                        PayloadHash = payloadHash,
                        Status = "Applied",
                        ResultEntityId = entityId,
                        ResultMessage = "Applied",
                        ProcessedAtUtc = DateTime.UtcNow
                    };
                    _logisticsDb.OfflineSyncOperations.Add(syncRecord);

                    try
                    {
                        await _logisticsDb.SaveChangesAsync(cancellationToken);
                        result.AppliedCount++;
                        result.Results.Add(new OfflineSyncItemResultDto
                        {
                            ClientOperationId = opId,
                            OperationType = op.OperationType,
                            Status = "Applied",
                            ResultEntityId = entityId,
                            Message = "Applied"
                        });
                    }
                    catch (DbUpdateException)
                    {
                        _logisticsDb.Entry(syncRecord).State = EntityState.Detached;
                        var raced = await _logisticsDb.OfflineSyncOperations
                            .AsNoTracking()
                            .FirstOrDefaultAsync(s =>
                                s.OrganizationId == tenant.OrganizationId &&
                                s.ClientOperationId == opId,
                                cancellationToken);

                        if (raced != null && string.Equals(raced.PayloadHash, payloadHash, StringComparison.OrdinalIgnoreCase))
                        {
                            result.DuplicateCount++;
                            result.Results.Add(new OfflineSyncItemResultDto
                            {
                                ClientOperationId = opId,
                                OperationType = op.OperationType,
                                Status = "Duplicate",
                                ResultEntityId = raced.ResultEntityId,
                                Message = raced.ResultMessage
                            });
                        }
                        else
                        {
                            result.ConflictCount++;
                            result.Results.Add(new OfflineSyncItemResultDto
                            {
                                ClientOperationId = opId,
                                OperationType = op.OperationType,
                                Status = "Conflict",
                                Message = "Concurrent sync conflict on ClientOperationId."
                            });
                        }
                    }
                }
                catch (Exception ex)
                {
                    result.RejectedCount++;
                    result.Results.Add(new OfflineSyncItemResultDto
                    {
                        ClientOperationId = opId,
                        OperationType = op.OperationType,
                        Status = "Rejected",
                        Message = ex.Message
                    });
                }
            }

            return result;
        }

        private async Task<DeliveryException> CreateDeliveryExceptionForDriverAsync(
            int driverId,
            int organizationId,
            CreateDeliveryExceptionDto dto,
            string opId,
            CancellationToken cancellationToken)
        {
            var trip = await _logisticsDb.Trips
                .AsNoTracking()
                .FirstOrDefaultAsync(t =>
                    t.OrganizationId == organizationId &&
                    t.Id == dto.TripId &&
                    !t.IsDeleted,
                    cancellationToken)
                ?? throw new InvalidOperationException("Referenced TripId was not found.");

            if (trip.DriverProfileId != driverId)
                throw new UnauthorizedAccessException("Driver is not assigned to this trip.");

            dto.ClientOperationId = opId;
            return await CreateDeliveryExceptionAsync(dto, _httpContextAccessor.HttpContext?.User, cancellationToken);
        }

        private async Task TryAttachTicketAsync(
            LogisticsTenantContext tenant,
            DeliveryException ex,
            ClaimsPrincipal? actorPrincipal,
            CancellationToken cancellationToken)
        {
            var ticketResult = await _ticketAdapter.CreateTicketForExceptionAsync(new LogisticsTicketCreateRequest
            {
                OrganizationId = tenant.OrganizationId,
                OrganizationCode = tenant.OrganizationCode,
                DeliveryExceptionId = ex.Id,
                TripId = ex.TripId,
                ConsignmentId = ex.ConsignmentId,
                ExceptionType = ex.ExceptionType,
                Severity = ex.Severity,
                Description = ex.Description
            }, actorPrincipal, cancellationToken);

            ex.TicketIntegrationStatus = ticketResult.Status;
            ex.TicketIntegrationMessage = ticketResult.Message.Length > 500
                ? ticketResult.Message[..500]
                : ticketResult.Message;
            ex.LinkedTicketId = ticketResult.TicketId;
            ex.TicketNumber = ticketResult.TicketNumber;
            ex.RowVersion += 1;

            await _logisticsDb.SaveChangesAsync(cancellationToken);
        }

        private async Task<(Trip Trip, Consignment Consignment)> EnsureDriverInTransitConsignmentAsync(
            int organizationId,
            int driverId,
            int tripId,
            int consignmentId,
            CancellationToken cancellationToken)
        {
            var trip = await _logisticsDb.Trips
                .AsNoTracking()
                .FirstOrDefaultAsync(t =>
                    t.OrganizationId == organizationId &&
                    t.Id == tripId &&
                    !t.IsDeleted,
                    cancellationToken)
                ?? throw new InvalidOperationException("Trip was not found in this organization.");

            if (trip.DriverProfileId != driverId)
                throw new UnauthorizedAccessException("Driver is not assigned to this trip.");

            if (!string.Equals(trip.Status, TripStatusWorkflow.Statuses.InTransit, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Trip must be in 'InTransit' status (current: '{trip.Status}').");

            var assigned = await _logisticsDb.TripConsignments
                .AsNoTracking()
                .AnyAsync(tc =>
                    tc.OrganizationId == organizationId &&
                    tc.TripId == tripId &&
                    tc.ConsignmentId == consignmentId &&
                    tc.IsActive,
                    cancellationToken);

            if (!assigned)
                throw new InvalidOperationException("Consignment is not actively assigned to this trip.");

            var consignment = await _logisticsDb.Consignments
                .FirstOrDefaultAsync(c =>
                    c.OrganizationId == organizationId &&
                    c.Id == consignmentId &&
                    !c.IsDeleted,
                    cancellationToken)
                ?? throw new InvalidOperationException("Consignment was not found in this organization.");

            return (trip, consignment);
        }

        private async Task<LogisticsDriverProfile> ResolveAuthenticatedDriverAsync(int organizationId, CancellationToken cancellationToken)
        {
            var principal = _httpContextAccessor.HttpContext?.User
                ?? throw new UnauthorizedAccessException("Authenticated driver context is required.");

            var employeeId = CurrentUserHelper.GetEmployeeId(principal);
            if (string.IsNullOrWhiteSpace(employeeId))
                throw new UnauthorizedAccessException("Authenticated EmployeeId claim is required for driver operations.");

            var driver = await _logisticsDb.DriverProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(d =>
                    d.OrganizationId == organizationId &&
                    !d.IsDeleted &&
                    d.IsActive &&
                    d.HrmsEmployeeId == employeeId,
                    cancellationToken)
                ?? throw new UnauthorizedAccessException("No active Logistics driver profile is linked to this employee.");

            if (!string.Equals(driver.OperationalStatus, "Active", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(driver.OperationalStatus, "AVAILABLE", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(driver.OperationalStatus, "ON_DUTY", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(driver.OperationalStatus, "ON_TRIP", StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("Driver profile is not Active.");

            return driver;
        }

        private static void ValidatePodItems(string outcome, List<PodItemInputDto> items)
        {
            if (items == null) return;

            foreach (var item in items)
            {
                if (item.ExpectedQuantity <= 0m)
                    throw new ArgumentException($"Item '{item.ItemDescription}': ExpectedQuantity must be positive.");
                if (item.DeliveredQuantity < 0m || item.ShortQuantity < 0m || item.DamagedQuantity < 0m || item.MissingQuantity < 0m)
                    throw new ArgumentException($"Item '{item.ItemDescription}': quantities cannot be negative.");

                var totalAccounted = item.DeliveredQuantity + item.ShortQuantity + item.DamagedQuantity + item.MissingQuantity;
                if (totalAccounted != item.ExpectedQuantity)
                    throw new ArgumentException($"Item '{item.ItemDescription}': Delivered + Short + Damaged + Missing must equal ExpectedQuantity.");
            }

            if (string.Equals(outcome, "PartialDelivery", StringComparison.OrdinalIgnoreCase) &&
                items.Count > 0 &&
                !items.Any(i => i.ShortQuantity > 0m || i.DamagedQuantity > 0m || i.MissingQuantity > 0m))
            {
                throw new ArgumentException("PartialDelivery requires at least one item with Short, Damaged, or Missing quantity.");
            }
        }

        private static string ComputeOtpHash(string salt, string otp)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{salt}:{otp}"));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        private static string ComputePayloadHash(OfflineSyncOperationInputDto op)
        {
            var json = JsonSerializer.Serialize(op);
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
        }

        private static string PathSafeFileName(string fileName)
        {
            var name = System.IO.Path.GetFileName(fileName ?? "upload");
            return string.IsNullOrWhiteSpace(name) ? "upload" : name;
        }

        private static GpsPointInputDto EnsureGpsClientOpId(GpsPointInputDto dto, string opId) =>
            new()
            {
                ClientOperationId = opId,
                Latitude = dto.Latitude,
                Longitude = dto.Longitude,
                SpeedKmh = dto.SpeedKmh,
                HeadingDegrees = dto.HeadingDegrees,
                AccuracyMeters = dto.AccuracyMeters,
                RecordedAtUtc = dto.RecordedAtUtc
            };

        private static SubmitPodDto EnsurePodClientOpId(SubmitPodDto dto, string opId) =>
            new()
            {
                ClientOperationId = opId,
                ConsignmentId = dto.ConsignmentId,
                TripStopId = dto.TripStopId,
                DeliveryOutcome = dto.DeliveryOutcome,
                RecipientName = dto.RecipientName,
                RecipientPhone = dto.RecipientPhone,
                Remarks = dto.Remarks,
                PodOtpChallengeId = dto.PodOtpChallengeId,
                SignatureCaptured = dto.SignatureCaptured,
                DeliveredLatitude = dto.DeliveredLatitude,
                DeliveredLongitude = dto.DeliveredLongitude,
                DeliveredAtUtc = dto.DeliveredAtUtc,
                Items = dto.Items
            };
    }
}
