using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Configuration;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.AttendanceSecurity;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.AttendanceSecurity;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EmployeeManagementSystem.Services
{
    public sealed class AttendanceSecurityException : Exception
    {
        public int StatusCode { get; }
        public string ErrorCode { get; }

        public AttendanceSecurityException(int statusCode, string errorCode, string publicMessage)
            : base(publicMessage)
        {
            StatusCode = statusCode;
            ErrorCode = errorCode;
        }
    }

    public class AttendanceSecurityService : IAttendanceSecurityService
    {
        private readonly AppDbContext _context;
        private readonly MasterDbContext? _masterDb;
        private readonly ITenantProvider _tenantProvider;
        private readonly IPlayIntegrityVerifier _playIntegrityVerifier;
        private readonly IAttendanceSecuritySchemaInitializer _schemaInitializer;
        private readonly IOptionsMonitor<AttendanceSecurityOptions> _optionsMonitor;
        private readonly IMemoryCache _memoryCache;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IAuditLogService? _auditLogService;
        private readonly ILogger<AttendanceSecurityService> _logger;

        public AttendanceSecurityService(
            AppDbContext context,
            ITenantProvider tenantProvider,
            IPlayIntegrityVerifier playIntegrityVerifier,
            IAttendanceSecuritySchemaInitializer schemaInitializer,
            IOptionsMonitor<AttendanceSecurityOptions> optionsMonitor,
            IMemoryCache memoryCache,
            IHttpContextAccessor httpContextAccessor,
            MasterDbContext? masterDb = null,
            IAuditLogService? auditLogService = null,
            ILogger<AttendanceSecurityService>? logger = null)
        {
            _context = context;
            _tenantProvider = tenantProvider;
            _playIntegrityVerifier = playIntegrityVerifier;
            _schemaInitializer = schemaInitializer;
            _optionsMonitor = optionsMonitor;
            _memoryCache = memoryCache;
            _httpContextAccessor = httpContextAccessor;
            _masterDb = masterDb;
            _auditLogService = auditLogService;
            _logger = logger ?? NullLogger<AttendanceSecurityService>.Instance;
        }

        public async Task<AttendanceChallengeResponseDto> CreateChallengeAsync(
            ClaimsPrincipal user,
            CreateAttendanceChallengeRequestDto request,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (employee, orgId, orgCode) = await RequireEmployeeAndTenantAsync(user, cancellationToken);
            var options = _optionsMonitor.CurrentValue;

            var maxReq = options.RateLimit.MaxChallengeRequests > 0 ? options.RateLimit.MaxChallengeRequests : 30;
            var windowSec = options.RateLimit.WindowSeconds > 0 ? options.RateLimit.WindowSeconds : 60;
            FaceRecognitionContextHelper.EnforceRateLimit(
                _memoryCache,
                "att_sec_challenge",
                $"{orgId}:{employee.Employee_Id}",
                maxReq,
                windowSec);

            var attendanceType = NormalizeAttendanceType(request?.AttendanceType);
            var platform = NormalizePlatform(request?.Platform);

            var effectiveMode = options.ResolveEffectiveMode(orgId, orgCode, platform);
            var now = DateTime.UtcNow;
            var expiresAt = now.AddSeconds(Math.Clamp(options.ChallengeExpirySeconds, 30, 600));

            var (attendanceMode, geofences, requireGeofence) = await ResolveEmployeePolicyAndGeofencesAsync(
                employee.Employee_Id,
                orgId,
                orgCode,
                options,
                now,
                cancellationToken);

            var attempt = new AttendanceSecurityAttempt
            {
                Id = Guid.NewGuid(),
                EmployeeId = employee.Employee_Id,
                OrganizationId = orgId,
                OrganizationCode = orgCode,
                AttendanceType = attendanceType,
                Platform = platform,
                ChallengeNonce = AttendanceSecurityCanonicalizer.GenerateSecureTokenBase64Url(32),
                ChallengeCreatedAt = now,
                ChallengeExpiresAt = expiresAt,
                Status = "ChallengeIssued",
                PolicyModeEvaluated = effectiveMode,
                AttendanceMode = attendanceMode,
                DeviceIdHash = NormalizeDeviceHash(request?.DeviceIdHash),
                AppVersion = Truncate(request?.AppVersion, 64),
                ClientIpAddress = ResolveClientIp(),
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.AttendanceSecurityAttempts.Add(attempt);
            _context.AttendanceSecurityEvents.Add(new AttendanceSecurityEvent
            {
                AttemptId = attempt.Id,
                EmployeeId = employee.Employee_Id,
                OrganizationId = orgId,
                EventType = "ChallengeCreated",
                Platform = platform,
                RiskCategory = "None",
                Decision = "Created",
                ReasonCode = effectiveMode,
                Details = JsonSerializer.Serialize(new
                {
                    attendanceType,
                    attendanceMode,
                    effectiveMode,
                    requireGeofence,
                    geofenceCount = geofences.Count
                }),
                ClientIpAddress = attempt.ClientIpAddress,
                CreatedAt = now
            });

            await _context.SaveChangesAsync(cancellationToken);

            var isAndroid = string.Equals(platform, "Android", StringComparison.OrdinalIgnoreCase);
            var isEnforcedMode = string.Equals(effectiveMode, AttendanceSecurityModes.Enforced, StringComparison.OrdinalIgnoreCase);
            var isAuditOnlyMode = string.Equals(effectiveMode, AttendanceSecurityModes.AuditOnly, StringComparison.OrdinalIgnoreCase);

            var requireIntegrity =
                isAndroid &&
                ((isEnforcedMode && options.Android.RequireIntegrityInEnforcedMode) ||
                 (isAuditOnlyMode && options.Android.RequestIntegrityInAuditOnly));

            return new AttendanceChallengeResponseDto
            {
                AttemptId = attempt.Id,
                ChallengeNonce = attempt.ChallengeNonce,
                AttendanceType = attempt.AttendanceType,
                Platform = attempt.Platform,
                EffectiveMode = effectiveMode,
                AttendanceMode = attendanceMode,
                RequireIntegrityToken = requireIntegrity,
                RequireGeofence = requireGeofence,
                MaxGpsAccuracyMeters = options.MaxGpsAccuracyMeters,
                IssuedAtUtc = now,
                ExpiresAtUtc = expiresAt,
                CanonicalHashTemplate = AttendanceSecurityCanonicalizer.CanonicalTemplate,
                ApprovedGeofences = geofences
                    .Select(g => new GeofenceSummaryDto
                    {
                        Id = g.Id,
                        Name = g.Name,
                        RadiusMeters = g.RadiusMeters > 0 ? g.RadiusMeters : options.DefaultGeofenceRadiusMeters
                    })
                    .ToList()
            };
        }

        public async Task<AttendanceSecurityVerificationResponseDto> VerifySecurityAsync(
            ClaimsPrincipal user,
            VerifyAttendanceSecurityRequestDto request,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (employee, orgId, orgCode) = await RequireEmployeeAndTenantAsync(user, cancellationToken);
            var options = _optionsMonitor.CurrentValue;

            if (request == null || request.AttemptId == Guid.Empty)
            {
                throw new AttendanceSecurityException(400, "INVALID_REQUEST", "AttemptId is required.");
            }

            var attempt = await _context.AttendanceSecurityAttempts
                .FirstOrDefaultAsync(a => a.Id == request.AttemptId, cancellationToken);

            if (attempt == null)
            {
                throw new AttendanceSecurityException(404, "CHALLENGE_NOT_FOUND", "Attendance security challenge was not found.");
            }

            if (attempt.OrganizationId != orgId)
            {
                await RecordSecurityEventAsync(
                    attempt.Id,
                    employee.Employee_Id,
                    orgId,
                    "CrossTenantAttempt",
                    attempt.Platform,
                    "Identity",
                    "Rejected",
                    "CROSS_TENANT_CHALLENGE",
                    new { attemptOrganizationId = attempt.OrganizationId, callerOrganizationId = orgId },
                    cancellationToken);

                throw new AttendanceSecurityException(403, "CROSS_TENANT_CHALLENGE", "Challenge does not belong to your organization.");
            }

            if (!string.Equals(attempt.EmployeeId, employee.Employee_Id, StringComparison.Ordinal))
            {
                await RecordSecurityEventAsync(
                    attempt.Id,
                    employee.Employee_Id,
                    orgId,
                    "CrossUserAttempt",
                    attempt.Platform,
                    "Identity",
                    "Rejected",
                    "CHALLENGE_OWNERSHIP_MISMATCH",
                    new { attemptOwner = attempt.EmployeeId },
                    cancellationToken);

                throw new AttendanceSecurityException(403, "CHALLENGE_OWNERSHIP_MISMATCH", "Challenge does not belong to the authenticated employee.");
            }

            if (!string.Equals(attempt.Status, "ChallengeIssued", StringComparison.OrdinalIgnoreCase))
            {
                await RecordSecurityEventAsync(
                    attempt.Id,
                    employee.Employee_Id,
                    orgId,
                    "ReusedAuthorization",
                    attempt.Platform,
                    "Replay",
                    "Rejected",
                    "CHALLENGE_REPLAYED",
                    new { status = attempt.Status },
                    cancellationToken);

                throw new AttendanceSecurityException(409, "CHALLENGE_REPLAYED", "Security challenge has already been processed. Please start a new attempt.");
            }

            var now = DateTime.UtcNow;
            if (attempt.ChallengeExpiresAt <= now)
            {
                attempt.Status = "Expired";
                attempt.FailureCode = "CHALLENGE_EXPIRED";
                attempt.FailureReason = "Security challenge expired.";
                attempt.UpdatedAt = now;
                await _context.SaveChangesAsync(cancellationToken);

                await RecordSecurityEventAsync(
                    attempt.Id,
                    employee.Employee_Id,
                    orgId,
                    "ExpiredChallenge",
                    attempt.Platform,
                    "Replay",
                    "Rejected",
                    "CHALLENGE_EXPIRED",
                    null,
                    cancellationToken);

                throw new AttendanceSecurityException(410, "CHALLENGE_EXPIRED", "Attendance security challenge expired. Please try again.");
            }

            if (!string.IsNullOrWhiteSpace(request.Platform))
            {
                var requestedPlatform = NormalizePlatform(request.Platform);
                if (!string.Equals(requestedPlatform, attempt.Platform, StringComparison.OrdinalIgnoreCase))
                {
                    throw new AttendanceSecurityException(400, "PLATFORM_MISMATCH", "Verification platform does not match challenge platform.");
                }
            }

            var effectiveMode = options.ResolveEffectiveMode(orgId, orgCode, attempt.Platform);
            var (attendanceMode, geofences, requireGeofence) = await ResolveEmployeePolicyAndGeofencesAsync(
                employee.Employee_Id,
                orgId,
                orgCode,
                options,
                now,
                cancellationToken);

            var riskSignals = new List<string>();
            var riskLevel = "Low";
            string? primaryFailureCode = null;
            string? primaryFailureMessage = null;
            string locationStatus = "Pending";
            string integrityStatus = "Pending";
            int? matchedGeofenceId = null;
            string? matchedGeofenceName = null;
            decimal? distanceMeters = null;
            int? geofenceRadiusMeters = null;

            var deviceHash = NormalizeDeviceHash(request.DeviceIdHash) ?? attempt.DeviceIdHash;
            attempt.DeviceIdHash = deviceHash;
            attempt.AppVersion = Truncate(request.AppVersion, 64) ?? attempt.AppVersion;
            attempt.FaceVerificationSessionId = request.FaceVerificationSessionId;
            attempt.ClientIpAddress = ResolveClientIp();
            attempt.AttendanceMode = attendanceMode;
            attempt.PolicyModeEvaluated = effectiveMode;
            attempt.ClientMockReported = request.IsMockLocationReported;

            // 1. Validate Location, Accuracy, Freshness, Mock Flag & Geofence
            var isExempt = string.Equals(attendanceMode, "Exempt", StringComparison.OrdinalIgnoreCase);
            var hasCoords = request.Latitude.HasValue && request.Longitude.HasValue;
            var coordsValid = hasCoords && GeoHelper.IsValidCoordinatePair(
                (double)request.Latitude!.Value,
                (double)request.Longitude!.Value);

            if (!coordsValid)
            {
                if (!isExempt)
                {
                    locationStatus = "Invalid";
                    riskSignals.Add("INVALID_OR_MISSING_COORDINATES");
                    riskLevel = EscalateRisk(riskLevel, "High");
                    primaryFailureCode ??= "INVALID_LOCATION";
                    primaryFailureMessage ??= "Valid GPS coordinates are required.";
                }
                else
                {
                    locationStatus = "Exempt";
                }
            }
            else
            {
                attempt.Latitude = request.Latitude!.Value;
                attempt.Longitude = request.Longitude!.Value;
                attempt.AccuracyMeters = request.AccuracyMeters;
                if (request.LocationTimestampMs.HasValue && request.LocationTimestampMs.Value > 0)
                {
                    attempt.LocationTimestampUtc = DateTimeOffset
                        .FromUnixTimeMilliseconds(request.LocationTimestampMs.Value)
                        .UtcDateTime;
                }

                if (request.IsMockLocationReported == true)
                {
                    locationStatus = "UntrustedMockLocation";
                    riskSignals.Add("MOCK_LOCATION_REPORTED");
                    riskLevel = EscalateRisk(riskLevel, "Critical");
                    primaryFailureCode ??= "MOCK_LOCATION_DETECTED";
                    primaryFailureMessage ??= "Mock or spoofed GPS location is not permitted for attendance.";
                }

                if (request.AccuracyMeters.HasValue)
                {
                    var acc = (double)request.AccuracyMeters.Value;
                    if (acc <= 0 || acc > options.MaxGpsAccuracyMeters)
                    {
                        riskSignals.Add("GPS_ACCURACY_POOR");
                        riskLevel = EscalateRisk(riskLevel, "Medium");
                        if (primaryFailureCode == null)
                        {
                            primaryFailureCode = "GPS_ACCURACY_EXCEEDED";
                            primaryFailureMessage = $"GPS accuracy ({acc:F0}m) exceeds the maximum allowed {options.MaxGpsAccuracyMeters:F0}m threshold.";
                        }
                    }
                }
                else if (string.Equals(attempt.Platform, "Android", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(attempt.Platform, "iOS", StringComparison.OrdinalIgnoreCase))
                {
                    riskSignals.Add("GPS_ACCURACY_MISSING");
                    riskLevel = EscalateRisk(riskLevel, "Medium");
                }

                if (request.LocationTimestampMs.HasValue && request.LocationTimestampMs.Value > 0)
                {
                    var fixTime = DateTimeOffset.FromUnixTimeMilliseconds(request.LocationTimestampMs.Value).UtcDateTime;
                    var ageSeconds = (now - fixTime).TotalSeconds;
                    if (ageSeconds > Math.Max(30, options.MaxLocationAgeSeconds) || ageSeconds < -60)
                    {
                        riskSignals.Add("STALE_LOCATION_FIX");
                        riskLevel = EscalateRisk(riskLevel, "Medium");
                        primaryFailureCode ??= "STALE_LOCATION_FIX";
                        primaryFailureMessage ??= "GPS fix timestamp is too old or invalid. Please refresh location.";
                    }
                }

                // Server-side geofence check
                if (geofences.Count > 0)
                {
                    AttendanceGeofence? nearest = null;
                    double minDist = double.MaxValue;
                    foreach (var gf in geofences)
                    {
                        var dist = GeoHelper.CalculateDistanceMeters(
                            (double)request.Latitude.Value,
                            (double)request.Longitude.Value,
                            (double)gf.Latitude,
                            (double)gf.Longitude);

                        if (dist < minDist)
                        {
                            minDist = dist;
                            nearest = gf;
                        }
                    }

                    if (nearest != null)
                    {
                        matchedGeofenceId = nearest.Id;
                        matchedGeofenceName = nearest.Name;
                        distanceMeters = Math.Round((decimal)minDist, 2);
                        geofenceRadiusMeters = nearest.RadiusMeters > 0
                            ? nearest.RadiusMeters
                            : options.DefaultGeofenceRadiusMeters;
                        attempt.MatchedGeofenceId = nearest.Id;
                        attempt.DistanceFromGeofenceMeters = distanceMeters;

                        if (requireGeofence)
                        {
                            if (minDist > geofenceRadiusMeters.Value)
                            {
                                locationStatus = "OutOfGeofence";
                                riskSignals.Add("OUT_OF_GEOFENCE");
                                riskLevel = EscalateRisk(riskLevel, "High");
                                primaryFailureCode ??= "OUT_OF_GEOFENCE";
                                primaryFailureMessage ??= $"Current location is {distanceMeters.Value:F0}m from '{nearest.Name}' (allowed radius {geofenceRadiusMeters.Value}m).";
                            }
                            else
                            {
                                locationStatus = "Valid";
                            }
                        }
                        else if (string.Equals(locationStatus, "Pending", StringComparison.OrdinalIgnoreCase))
                        {
                            locationStatus = minDist <= geofenceRadiusMeters.Value ? "Valid" : "RemoteAllowed";
                        }
                    }
                }
                else if (requireGeofence)
                {
                    locationStatus = "NoGeofenceConfigured";
                    riskSignals.Add("MISSING_OFFICE_GEOFENCE");
                    riskLevel = EscalateRisk(riskLevel, "High");
                    primaryFailureCode ??= "MISSING_OFFICE_GEOFENCE";
                    primaryFailureMessage ??= "No approved office geofence is configured for your organization.";
                }
                else if (string.Equals(locationStatus, "Pending", StringComparison.OrdinalIgnoreCase))
                {
                    locationStatus = string.Equals(attendanceMode, "Flexible", StringComparison.OrdinalIgnoreCase)
                        ? "LocationVerified"
                        : "RemoteAllowed";
                }
            }

            // 2. VPN / Proxy / Network Risk Evaluation across all platforms (auditable signal; never sole reject reason)
            var networkRiskSources = EvaluateVpnAndNetworkSignals(request);
            attempt.VpnOrProxySignal = networkRiskSources.Count > 0;
            if (attempt.VpnOrProxySignal)
            {
                riskSignals.Add("VPN_OR_PROXY_SIGNAL");
                riskLevel = EscalateRisk(riskLevel, "Medium");
            }

            // 3. Location & Device Anomaly Evaluation (audited for HR review)
            var detectedAnomalies = await EvaluateLocationAndDeviceAnomaliesAsync(
                attempt,
                orgId,
                coordsValid,
                request.Latitude,
                request.Longitude,
                deviceHash,
                now,
                options,
                cancellationToken);

            foreach (var anomaly in detectedAnomalies)
            {
                riskSignals.Add(anomaly.ReasonCode);
                riskLevel = EscalateRisk(riskLevel, anomaly.Severity);
            }

            // 4. Platform-specific Attestation / Policy Evaluation
            if (string.Equals(attempt.Platform, "Android", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(request.IntegrityToken))
                {
                    integrityStatus = "Missing";
                    riskSignals.Add("ANDROID_INTEGRITY_MISSING");
                    if (options.Android.RequireIntegrityInEnforcedMode)
                    {
                        riskLevel = EscalateRisk(riskLevel, "High");
                        primaryFailureCode ??= "INTEGRITY_TOKEN_MISSING";
                        primaryFailureMessage ??= "Android Play Integrity token is required.";
                    }
                }
                else
                {
                    var expectedHash = AttendanceSecurityCanonicalizer.ComputeRequestHashBase64Url(
                        attempt.Id,
                        attempt.ChallengeNonce,
                        attempt.AttendanceType,
                        attempt.Platform,
                        request.Latitude ?? 0m,
                        request.Longitude ?? 0m,
                        request.AccuracyMeters ?? 0m,
                        request.LocationTimestampMs ?? 0L,
                        deviceHash);

                    attempt.RequestHashExpected = expectedHash;

                    var integrityResult = await _playIntegrityVerifier.VerifyStandardTokenAsync(
                        request.IntegrityToken,
                        expectedHash,
                        cancellationToken);

                    integrityStatus = integrityResult.Status;
                    attempt.AppPackageName = Truncate(integrityResult.PackageName, 150);
                    attempt.AppRecognitionVerdict = Truncate(integrityResult.AppRecognitionVerdict, 64);
                    attempt.DeviceRecognitionVerdicts = Truncate(
                        string.Join(",", integrityResult.DeviceRecognitionVerdicts),
                        250);

                    if (!integrityResult.IsValid)
                    {
                        riskSignals.Add(integrityResult.ErrorCode ?? "INTEGRITY_FAILED");
                        riskLevel = EscalateRisk(riskLevel, integrityResult.ServiceUnavailable ? "Medium" : "High");
                        primaryFailureCode ??= integrityResult.ErrorCode ?? "INTEGRITY_FAILED";
                        primaryFailureMessage ??= integrityResult.FailureReason ?? "Play Integrity verification failed.";
                    }
                }
            }
            else if (string.Equals(attempt.Platform, "Web", StringComparison.OrdinalIgnoreCase))
            {
                if (!options.Web.AllowBrowserAttendance)
                {
                    integrityStatus = "WebBlocked";
                    riskSignals.Add("WEB_ATTENDANCE_DISABLED");
                    riskLevel = EscalateRisk(riskLevel, "High");
                    primaryFailureCode ??= "WEB_ATTENDANCE_DISABLED";
                    primaryFailureMessage ??= "Browser attendance is disabled by organization policy.";
                }
                else
                {
                    integrityStatus = "WebPolicyChecked";
                }
            }
            else if (string.Equals(attempt.Platform, "iOS", StringComparison.OrdinalIgnoreCase))
            {
                if (!options.Ios.Enabled)
                {
                    integrityStatus = "NotApplicable";
                    riskSignals.Add("IOS_APP_ATTEST_DEFERRED");
                }
                else
                {
                    integrityStatus = "NotImplemented";
                    riskSignals.Add("IOS_APP_ATTEST_VERIFIER_PENDING");
                    if (options.Ios.RequireAppAttestInEnforcedMode)
                    {
                        primaryFailureCode ??= "IOS_APP_ATTEST_UNAVAILABLE";
                        primaryFailureMessage ??= "iOS App Attest verification is enabled in policy but verifier is not configured.";
                    }
                }
            }

            attempt.LocationStatus = locationStatus;
            attempt.IntegrityStatus = integrityStatus;
            attempt.RiskLevel = riskLevel;
            attempt.RiskSignals = riskSignals.Count > 0
                ? Truncate(JsonSerializer.Serialize(riskSignals.Distinct()), 1000)
                : null;
            attempt.UpdatedAt = now;

            var policyPassed = string.IsNullOrEmpty(primaryFailureCode);
            var isEnforced = string.Equals(effectiveMode, AttendanceSecurityModes.Enforced, StringComparison.OrdinalIgnoreCase);

            // Emit specialized risk events before final decision
            await EmitVerificationRiskEventsAsync(
                attempt,
                orgId,
                locationStatus,
                integrityStatus,
                primaryFailureCode,
                networkRiskSources,
                Truncate(request.NetworkTransport, 32),
                detectedAnomalies,
                isEnforced,
                cancellationToken);

            if (!policyPassed && isEnforced)
            {
                attempt.Status = "Rejected";
                attempt.FailureCode = primaryFailureCode;
                attempt.FailureReason = Truncate(primaryFailureMessage, 500);
                await _context.SaveChangesAsync(cancellationToken);

                await RecordSecurityEventAsync(
                    attempt.Id,
                    employee.Employee_Id,
                    orgId,
                    "VerificationRejected",
                    attempt.Platform,
                    DetermineRiskCategory(primaryFailureCode),
                    "Rejected",
                    primaryFailureCode,
                    new { attendanceMode, locationStatus, integrityStatus, riskLevel, riskSignals },
                    cancellationToken);

                return new AttendanceSecurityVerificationResponseDto
                {
                    AttemptId = attempt.Id,
                    Authorized = false,
                    EffectiveMode = effectiveMode,
                    AttendanceMode = attendanceMode,
                    IntegrityStatus = integrityStatus,
                    LocationStatus = locationStatus,
                    DistanceMeters = distanceMeters,
                    GeofenceRadiusMeters = geofenceRadiusMeters,
                    MatchedGeofenceId = matchedGeofenceId,
                    MatchedGeofenceName = matchedGeofenceName,
                    RiskLevel = riskLevel,
                    RiskSignals = riskSignals,
                    ErrorCode = primaryFailureCode,
                    Message = primaryFailureMessage ?? "Attendance security verification failed."
                };
            }

            // Either checks passed OR mode is DISABLED / AUDIT_ONLY (audit-only records findings and permits rollout)
            var rawAuthToken = AttendanceSecurityCanonicalizer.GenerateSecureTokenBase64Url(32);
            attempt.AuthorizationTokenHash = AttendanceSecurityCanonicalizer.ComputeSha256Base64Url(rawAuthToken);
            attempt.AuthorizationIssuedAt = now;
            attempt.AuthorizationExpiresAt = now.AddSeconds(Math.Clamp(options.AuthorizationExpirySeconds, 60, 900));
            attempt.Status = "Verified";
            attempt.FailureCode = policyPassed ? null : primaryFailureCode;
            attempt.FailureReason = policyPassed ? null : Truncate(primaryFailureMessage, 500);

            await _context.SaveChangesAsync(cancellationToken);

            await RecordSecurityEventAsync(
                attempt.Id,
                employee.Employee_Id,
                orgId,
                "VerificationPassed",
                attempt.Platform,
                policyPassed ? "None" : DetermineRiskCategory(primaryFailureCode),
                policyPassed ? "Allowed" : "Audited",
                policyPassed ? effectiveMode : (primaryFailureCode ?? effectiveMode),
                new { attendanceMode, locationStatus, integrityStatus, riskLevel, riskSignals },
                cancellationToken);

            return new AttendanceSecurityVerificationResponseDto
            {
                AttemptId = attempt.Id,
                Authorized = true,
                SecurityAuthorizationToken = rawAuthToken,
                AuthorizationExpiresAtUtc = attempt.AuthorizationExpiresAt,
                EffectiveMode = effectiveMode,
                AttendanceMode = attendanceMode,
                IntegrityStatus = integrityStatus,
                LocationStatus = locationStatus,
                DistanceMeters = distanceMeters,
                GeofenceRadiusMeters = geofenceRadiusMeters,
                MatchedGeofenceId = matchedGeofenceId,
                MatchedGeofenceName = matchedGeofenceName,
                RiskLevel = riskLevel,
                RiskSignals = riskSignals,
                ErrorCode = policyPassed ? null : primaryFailureCode,
                Message = policyPassed
                    ? "Attendance security verification passed."
                    : $"Attendance security recorded risk in {effectiveMode} mode: {primaryFailureMessage}"
            };
        }

        public async Task<AttendanceSecurityValidationResult> ValidateAuthorizationForAttendanceAsync(
            Employee employee,
            int organizationId,
            string attendanceType,
            Guid? securityAttemptId,
            string? securityAuthorizationToken,
            decimal latitude,
            decimal longitude,
            ClaimsPrincipal? user = null,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            if (_tenantProvider.HasConflictingTenantHeader(out var headerOrgCode, out var claimOrgCode))
            {
                await RecordSecurityEventAsync(
                    securityAttemptId,
                    employee.Employee_Id,
                    organizationId,
                    "TenantSpoofAttempt",
                    "Unknown",
                    "Identity",
                    "Rejected",
                    "TENANT_SPOOFING_DETECTED",
                    new { headerOrgCode, claimOrgCode },
                    cancellationToken);

                return Reject(403, "TENANT_SPOOFING_DETECTED", "Tenant header conflicts with authenticated organization identity.");
            }

            if (user != null)
            {
                var claimOrgId = CurrentUserHelper.GetOrganizationId(user);
                if (claimOrgId.HasValue && claimOrgId.Value > 0 && claimOrgId.Value != organizationId)
                {
                    return Reject(403, "CROSS_TENANT_FORBIDDEN", "Authenticated tenant mismatch.");
                }
            }

            var normalizedType = NormalizeAttendanceType(attendanceType);
            var options = _optionsMonitor.CurrentValue;
            var orgCode = user?.FindFirst("OrganizationCode")?.Value?.Trim()
                ?? await ResolveOrganizationCodeAsync(organizationId, cancellationToken);
            var effectiveMode = options.ResolveEffectiveMode(organizationId, orgCode, platform: null);

            if (string.Equals(effectiveMode, AttendanceSecurityModes.Disabled, StringComparison.OrdinalIgnoreCase))
            {
                return new AttendanceSecurityValidationResult
                {
                    IsAllowed = true,
                    StatusCode = 200,
                    EffectiveMode = effectiveMode,
                    ValidationStatus = "Disabled"
                };
            }

            var hasSecurityCredentials =
                (securityAttemptId.HasValue && securityAttemptId.Value != Guid.Empty) ||
                !string.IsNullOrWhiteSpace(securityAuthorizationToken);

            if (!hasSecurityCredentials)
            {
                // Always reject malformed coordinates even for CheckIn if security layer is in ENFORCED,
                // while in AUDIT_ONLY legacy mobile/web clients without challenge tokens remain allowed & audited.
                if (string.Equals(effectiveMode, AttendanceSecurityModes.Enforced, StringComparison.OrdinalIgnoreCase))
                {
                    await RecordSecurityEventAsync(
                        null,
                        employee.Employee_Id,
                        organizationId,
                        "VerificationRejected",
                        "Unknown",
                        "Identity",
                        "Rejected",
                        "SECURITY_AUTHORIZATION_REQUIRED",
                        new { attendanceType = normalizedType },
                        cancellationToken);

                    return Reject(403, "SECURITY_AUTHORIZATION_REQUIRED", "Attendance security challenge verification is required.");
                }

                await RecordSecurityEventAsync(
                    null,
                    employee.Employee_Id,
                    organizationId,
                    "LegacyUnattestedAttendance",
                    "Legacy",
                    "Identity",
                    "Audited",
                    "AUDIT_ONLY_NO_CHALLENGE",
                    new { attendanceType = normalizedType },
                    cancellationToken);

                return new AttendanceSecurityValidationResult
                {
                    IsAllowed = true,
                    StatusCode = 200,
                    EffectiveMode = effectiveMode,
                    ValidationStatus = "AuditOnlyUnattested"
                };
            }

            if (!securityAttemptId.HasValue || securityAttemptId.Value == Guid.Empty || string.IsNullOrWhiteSpace(securityAuthorizationToken))
            {
                return Reject(400, "SECURITY_AUTHORIZATION_INCOMPLETE", "Both SecurityAttemptId and SecurityAuthorizationToken are required.");
            }

            var attempt = await _context.AttendanceSecurityAttempts
                .FirstOrDefaultAsync(a => a.Id == securityAttemptId.Value, cancellationToken);

            if (attempt == null)
            {
                return Reject(403, "INVALID_SECURITY_AUTHORIZATION", "Invalid attendance security authorization.");
            }

            if (attempt.OrganizationId != organizationId)
            {
                await RecordSecurityEventAsync(attempt.Id, employee.Employee_Id, organizationId, "CrossTenantAttempt", attempt.Platform, "Identity", "Rejected", "CROSS_TENANT_AUTHORIZATION", null, cancellationToken);
                return Reject(403, "CROSS_TENANT_AUTHORIZATION", "Security authorization belongs to another organization.");
            }

            if (!string.Equals(attempt.EmployeeId, employee.Employee_Id, StringComparison.Ordinal))
            {
                await RecordSecurityEventAsync(attempt.Id, employee.Employee_Id, organizationId, "CrossUserAttempt", attempt.Platform, "Identity", "Rejected", "CROSS_USER_AUTHORIZATION", null, cancellationToken);
                return Reject(403, "CROSS_USER_AUTHORIZATION", "Security authorization does not belong to the authenticated employee.");
            }

            if (!string.Equals(attempt.AttendanceType, normalizedType, StringComparison.OrdinalIgnoreCase))
            {
                return Reject(400, "ATTENDANCE_TYPE_MISMATCH", $"A {attempt.AttendanceType} security authorization cannot be used for {normalizedType}.");
            }

            if (attempt.AuthorizationConsumedAt.HasValue || string.Equals(attempt.Status, "Consumed", StringComparison.OrdinalIgnoreCase))
            {
                await RecordSecurityEventAsync(attempt.Id, employee.Employee_Id, organizationId, "ReusedAuthorization", attempt.Platform, "Replay", "Rejected", "SECURITY_AUTHORIZATION_REUSED", null, cancellationToken);
                return Reject(409, "SECURITY_AUTHORIZATION_REUSED", "Attendance security authorization has already been used.");
            }

            if (!string.Equals(attempt.Status, "Verified", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(attempt.AuthorizationTokenHash))
            {
                return Reject(403, "SECURITY_AUTHORIZATION_NOT_VERIFIED", "Attendance security challenge has not passed verification.");
            }

            var presentedHash = AttendanceSecurityCanonicalizer.ComputeSha256Base64Url(securityAuthorizationToken.Trim());
            if (!AttendanceSecurityCanonicalizer.FixedTimeEquals(presentedHash, attempt.AuthorizationTokenHash))
            {
                await RecordSecurityEventAsync(attempt.Id, employee.Employee_Id, organizationId, "InvalidIntegrityEvidence", attempt.Platform, "Identity", "Rejected", "SECURITY_TOKEN_MISMATCH", null, cancellationToken);
                return Reject(403, "SECURITY_TOKEN_MISMATCH", "Attendance security authorization token is invalid.");
            }

            var now = DateTime.UtcNow;
            if (!attempt.AuthorizationExpiresAt.HasValue || attempt.AuthorizationExpiresAt.Value <= now)
            {
                attempt.Status = "Expired";
                attempt.UpdatedAt = now;
                await _context.SaveChangesAsync(cancellationToken);

                await RecordSecurityEventAsync(attempt.Id, employee.Employee_Id, organizationId, "ExpiredChallenge", attempt.Platform, "Replay", "Rejected", "SECURITY_AUTHORIZATION_EXPIRED", null, cancellationToken);
                return Reject(410, "SECURITY_AUTHORIZATION_EXPIRED", "Attendance security authorization expired. Please re-verify.");
            }

            // Coordinate binding check when ENFORCED: reject swapping coordinates after challenge verification
            var effectivePlatformMode = options.ResolveEffectiveMode(organizationId, orgCode, attempt.Platform);
            if (string.Equals(effectivePlatformMode, AttendanceSecurityModes.Enforced, StringComparison.OrdinalIgnoreCase) &&
                attempt.Latitude.HasValue && attempt.Longitude.HasValue)
            {
                if (!GeoHelper.IsValidCoordinatePair((double)latitude, (double)longitude))
                {
                    return Reject(400, "INVALID_LOCATION", "Submitted attendance coordinates are invalid.");
                }

                var driftMeters = GeoHelper.CalculateDistanceMeters(
                    (double)attempt.Latitude.Value,
                    (double)attempt.Longitude.Value,
                    (double)latitude,
                    (double)longitude);

                // Allow small GPS jitter (<= 100m); reject swapping far coordinates between /verify and /checkin
                if (driftMeters > 100.0)
                {
                    await RecordSecurityEventAsync(
                        attempt.Id,
                        employee.Employee_Id,
                        organizationId,
                        "LocationRiskSignal",
                        attempt.Platform,
                        "Location",
                        "Rejected",
                        "LOCATION_BINDING_MISMATCH",
                        new { driftMeters = Math.Round(driftMeters, 2) },
                        cancellationToken);

                    return Reject(403, "LOCATION_BINDING_MISMATCH", "Attendance location does not match the verified security challenge location.");
                }
            }

            return new AttendanceSecurityValidationResult
            {
                IsAllowed = true,
                StatusCode = 200,
                EffectiveMode = effectivePlatformMode,
                ValidationStatus = string.Equals(effectivePlatformMode, AttendanceSecurityModes.Enforced, StringComparison.OrdinalIgnoreCase)
                    ? "EnforcedPassed"
                    : "AuditLogged",
                AttemptId = attempt.Id,
                ShouldConsumeAuthorization = true,
                TokenHash = presentedHash
            };
        }

        public async Task<DateTime?> ExtendAuthorizationForContinuationAsync(
            Guid attemptId,
            string employeeId,
            int organizationId,
            CancellationToken cancellationToken = default)
        {
            var attempt = await _context.AttendanceSecurityAttempts
                .FirstOrDefaultAsync(a => a.Id == attemptId, cancellationToken);

            if (attempt == null ||
                attempt.OrganizationId != organizationId ||
                !string.Equals(attempt.EmployeeId, employeeId, StringComparison.Ordinal) ||
                !string.Equals(attempt.AttendanceType, "CheckOut", StringComparison.OrdinalIgnoreCase) ||
                attempt.AuthorizationConsumedAt.HasValue ||
                !string.Equals(attempt.Status, "Verified", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var now = DateTime.UtcNow;
            if (!attempt.AuthorizationExpiresAt.HasValue || attempt.AuthorizationExpiresAt.Value <= now)
                return null;

            if (attempt.ContinuationExtended)
                return attempt.AuthorizationExpiresAt;

            var graceMinutes = Math.Clamp(_optionsMonitor.CurrentValue.ContinuationGraceMinutes, 1, 15);
            attempt.ContinuationExtended = true;
            attempt.AuthorizationExpiresAt = now.AddMinutes(graceMinutes);
            attempt.UpdatedAt = now;
            await _context.SaveChangesAsync(cancellationToken);
            return attempt.AuthorizationExpiresAt;
        }

        public async Task<bool> ConsumeAuthorizationAtomicallyAsync(
            Guid attemptId,
            string tokenHash,
            string employeeId,
            int organizationId,
            string attendanceType,
            int? committedAttendanceId = null,
            CancellationToken cancellationToken = default)
        {
            var normalizedType = NormalizeAttendanceType(attendanceType);
            var now = DateTime.UtcNow;

            var affectedRows = await _context.Database.ExecuteSqlInterpolatedAsync(
                $@"UPDATE attendancesecurityattempts
                   SET AuthorizationConsumedAt = {now},
                       Status = 'Consumed',
                       CommittedAttendanceId = COALESCE({committedAttendanceId}, CommittedAttendanceId),
                       UpdatedAt = {now}
                   WHERE Id = {attemptId}
                     AND AuthorizationTokenHash = {tokenHash}
                     AND EmployeeId = {employeeId}
                     AND OrganizationId = {organizationId}
                     AND AttendanceType = {normalizedType}
                     AND Status = 'Verified'
                     AND AuthorizationConsumedAt IS NULL
                     AND AuthorizationExpiresAt > {now};",
                cancellationToken);

            return affectedRows == 1;
        }

        public async Task RecordAttendanceCommittedAsync(
            Guid? attemptId,
            string employeeId,
            int organizationId,
            string attendanceType,
            int attendanceId,
            string validationStatus,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (attemptId.HasValue && attemptId.Value != Guid.Empty)
                {
                    var attempt = await _context.AttendanceSecurityAttempts
                        .FirstOrDefaultAsync(a => a.Id == attemptId.Value, cancellationToken);
                    if (attempt != null && !attempt.CommittedAttendanceId.HasValue)
                    {
                        attempt.CommittedAttendanceId = attendanceId;
                        attempt.UpdatedAt = DateTime.UtcNow;
                    }
                }

                await RecordSecurityEventAsync(
                    attemptId,
                    employeeId,
                    organizationId,
                    "AttendanceCommitted",
                    "Server",
                    "None",
                    "Allowed",
                    validationStatus,
                    new { attendanceId, attendanceType },
                    cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to persist AttendanceCommitted security event for attendance {AttendanceId}.", attendanceId);
            }
        }

        public async Task RecordHrExceptionEventAsync(
            string adminEmail,
            string employeeId,
            int organizationId,
            DateTime attendanceDate,
            int attendanceId,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            await RecordSecurityEventAsync(
                null,
                employeeId,
                organizationId,
                "HrExceptionUsed",
                "Admin",
                "None",
                "Allowed",
                "HR_ADMIN_ATTENDANCE_CORRECTION",
                new
                {
                    attendanceId,
                    attendanceDate = attendanceDate.ToString("yyyy-MM-dd"),
                    actedBy = Truncate(adminEmail, 100)
                },
                cancellationToken);
        }

        public async Task<IReadOnlyList<object>> GetAuditEventsAsync(
            ClaimsPrincipal user,
            AttendanceSecurityAuditQueryDto query,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);
            var (orgId, _) = await RequireHrOrAdminAsync(user, cancellationToken);

            var q = _context.AttendanceSecurityEvents
                .AsNoTracking()
                .Where(e => e.OrganizationId == orgId);

            if (!string.IsNullOrWhiteSpace(query.EmployeeId))
            {
                var emp = query.EmployeeId.Trim();
                q = q.Where(e => e.EmployeeId == emp);
            }

            if (!string.IsNullOrWhiteSpace(query.EventType))
            {
                var ev = query.EventType.Trim();
                q = q.Where(e => e.EventType == ev);
            }

            if (query.FromUtc.HasValue)
                q = q.Where(e => e.CreatedAt >= query.FromUtc.Value);

            if (query.ToUtc.HasValue)
                q = q.Where(e => e.CreatedAt <= query.ToUtc.Value);

            var limit = Math.Clamp(query.Limit, 1, 500);
            var items = await q
                .OrderByDescending(e => e.CreatedAt)
                .Take(limit)
                .Select(e => new
                {
                    e.Id,
                    e.AttemptId,
                    e.EmployeeId,
                    e.OrganizationId,
                    e.EventType,
                    e.Platform,
                    e.RiskCategory,
                    e.Decision,
                    e.ReasonCode,
                    e.Details,
                    e.ClientIpAddress,
                    e.CreatedAt
                })
                .ToListAsync(cancellationToken);

            return items;
        }

        public async Task<AttendanceSecurityReadinessDto> GetReadinessStatusAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);
            var (orgId, _) = await RequireHrOrAdminAsync(user, cancellationToken);
            var options = _optionsMonitor.CurrentValue;
            var orgCode = user.FindFirst("OrganizationCode")?.Value?.Trim()
                ?? await ResolveOrganizationCodeAsync(orgId, cancellationToken);

            var activeGeofenceCount = await _context.AttendanceGeofences
                .AsNoTracking()
                .CountAsync(g => g.OrganizationId == orgId && g.IsActive, cancellationToken);

            var activePolicyCount = await _context.EmployeeAttendancePolicies
                .AsNoTracking()
                .CountAsync(p => p.OrganizationId == orgId && p.IsActive, cancellationToken);

            var configuredCredPath = options.Android.GoogleCredentialsPath;
            if (string.IsNullOrWhiteSpace(configuredCredPath))
                configuredCredPath = Environment.GetEnvironmentVariable("GOOGLE_PLAY_INTEGRITY_CREDENTIALS_PATH");
            if (string.IsNullOrWhiteSpace(configuredCredPath))
                configuredCredPath = Environment.GetEnvironmentVariable("GOOGLE_APPLICATION_CREDENTIALS");

            var credentialsConfigured =
                !string.IsNullOrWhiteSpace(configuredCredPath) && File.Exists(configuredCredPath);

            return new AttendanceSecurityReadinessDto
            {
                SchemaReady = true,
                EffectiveMode = options.ResolveEffectiveMode(orgId, orgCode, null),
                AndroidEffectiveMode = options.ResolveEffectiveMode(orgId, orgCode, "Android"),
                WebEffectiveMode = options.ResolveEffectiveMode(orgId, orgCode, "Web"),
                AndroidPackageName = string.IsNullOrWhiteSpace(options.Android.PackageName)
                    ? "com.pirnav.hrms"
                    : options.Android.PackageName.Trim(),
                PlayIntegrityCredentialsConfigured = credentialsConfigured,
                RequireIntegrityInEnforcedMode = options.Android.RequireIntegrityInEnforcedMode,
                RequestIntegrityInAuditOnly = options.Android.RequestIntegrityInAuditOnly,
                GeofenceRequiredByDefault = options.IsOfficeGeofenceRequired(orgId, orgCode),
                ActiveGeofenceCount = activeGeofenceCount,
                ActivePolicyCount = activePolicyCount,
                MaxGpsAccuracyMeters = options.MaxGpsAccuracyMeters,
                CheckoutLocationChangeThresholdMeters = options.CheckoutLocationChangeThresholdMeters,
                ChallengeExpirySeconds = Math.Clamp(options.ChallengeExpirySeconds, 30, 600),
                AuthorizationExpirySeconds = Math.Clamp(options.AuthorizationExpirySeconds, 60, 900),
                ContinuationGraceMinutes = Math.Clamp(options.ContinuationGraceMinutes, 1, 15),
                ServerUtcNow = DateTime.UtcNow
            };
        }

        public async Task<IReadOnlyList<object>> GetGeofencesAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);
            var (orgId, _) = await RequireHrOrAdminAsync(user, cancellationToken);

            return await _context.AttendanceGeofences
                .AsNoTracking()
                .Where(g => g.OrganizationId == orgId)
                .OrderByDescending(g => g.IsActive)
                .ThenBy(g => g.Name)
                .Select(g => new
                {
                    g.Id,
                    g.OrganizationId,
                    g.BranchId,
                    g.Name,
                    g.Latitude,
                    g.Longitude,
                    g.RadiusMeters,
                    g.IsActive,
                    g.CreatedBy,
                    g.CreatedAt,
                    g.UpdatedAt
                })
                .ToListAsync(cancellationToken);
        }

        public async Task<object> CreateGeofenceAsync(
            ClaimsPrincipal user,
            UpsertAttendanceGeofenceDto dto,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);
            var (orgId, actorEmail) = await RequireHrOrAdminAsync(user, cancellationToken);

            if (dto == null || string.IsNullOrWhiteSpace(dto.Name))
                throw new AttendanceSecurityException(400, "INVALID_GEOFENCE", "Geofence name is required.");

            if (!GeoHelper.IsValidCoordinatePair((double)dto.Latitude, (double)dto.Longitude))
                throw new AttendanceSecurityException(400, "INVALID_COORDINATES", "Valid latitude and longitude are required.");

            if (dto.BranchId.HasValue)
            {
                var branchExists = await _context.Branches.AsNoTracking()
                    .AnyAsync(b => b.Id == dto.BranchId.Value && b.OrganizationId == orgId, cancellationToken);
                if (!branchExists)
                    throw new AttendanceSecurityException(404, "BRANCH_NOT_FOUND", "Selected branch does not belong to your organization.");
            }

            var now = DateTime.UtcNow;
            var entity = new AttendanceGeofence
            {
                OrganizationId = orgId,
                BranchId = dto.BranchId,
                Name = dto.Name.Trim(),
                Latitude = dto.Latitude,
                Longitude = dto.Longitude,
                RadiusMeters = dto.RadiusMeters > 0 ? dto.RadiusMeters : _optionsMonitor.CurrentValue.DefaultGeofenceRadiusMeters,
                IsActive = dto.IsActive,
                CreatedBy = Truncate(actorEmail, 150),
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.AttendanceGeofences.Add(entity);
            await _context.SaveChangesAsync(cancellationToken);

            if (_auditLogService != null)
            {
                await _auditLogService.LogCreateAsync(
                    "AttendanceSecurity",
                    "AttendanceGeofence",
                    entity.Id.ToString(),
                    $"Created attendance geofence '{entity.Name}' ({entity.RadiusMeters}m)",
                    new { entity.Id, entity.Name, entity.Latitude, entity.Longitude, entity.RadiusMeters, entity.BranchId },
                    user: user);
            }

            return entity;
        }

        public async Task<bool> DeactivateGeofenceAsync(
            ClaimsPrincipal user,
            int id,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);
            var (orgId, _) = await RequireHrOrAdminAsync(user, cancellationToken);

            var entity = await _context.AttendanceGeofences
                .FirstOrDefaultAsync(g => g.Id == id && g.OrganizationId == orgId, cancellationToken);

            if (entity == null)
                return false;

            entity.IsActive = false;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }

        public async Task<IReadOnlyList<object>> GetPoliciesAsync(
            ClaimsPrincipal user,
            string? employeeId = null,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);
            var (orgId, _) = await RequireHrOrAdminAsync(user, cancellationToken);

            var q = _context.EmployeeAttendancePolicies
                .AsNoTracking()
                .Where(p => p.OrganizationId == orgId);

            if (!string.IsNullOrWhiteSpace(employeeId))
            {
                var emp = employeeId.Trim();
                q = q.Where(p => p.EmployeeId == emp);
            }

            return await q
                .OrderByDescending(p => p.UpdatedAt)
                .Select(p => new
                {
                    p.Id,
                    p.OrganizationId,
                    p.EmployeeId,
                    p.AttendanceMode,
                    p.ApprovedGeofenceId,
                    p.RequireStrictOfficeGeofence,
                    p.Reason,
                    p.ApprovedBy,
                    p.EffectiveFrom,
                    p.EffectiveTo,
                    p.IsActive,
                    p.CreatedAt,
                    p.UpdatedAt
                })
                .ToListAsync(cancellationToken);
        }

        public async Task<object> UpsertPolicyAsync(
            ClaimsPrincipal user,
            UpsertEmployeeAttendancePolicyDto dto,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);
            var (orgId, actorEmail) = await RequireHrOrAdminAsync(user, cancellationToken);

            if (dto == null || string.IsNullOrWhiteSpace(dto.EmployeeId))
                throw new AttendanceSecurityException(400, "INVALID_POLICY", "EmployeeId is required.");

            var normalizedMode = NormalizeAttendanceMode(dto.AttendanceMode);
            var empId = dto.EmployeeId.Trim();

            var employeeExists = await _context.Employees.AsNoTracking()
                .AnyAsync(e => e.Employee_Id == empId && e.OrganizationId == orgId, cancellationToken);
            if (!employeeExists)
                throw new AttendanceSecurityException(404, "EMPLOYEE_NOT_FOUND", "Employee was not found in your organization.");

            if (dto.ApprovedGeofenceId.HasValue)
            {
                var gfExists = await _context.AttendanceGeofences.AsNoTracking()
                    .AnyAsync(g => g.Id == dto.ApprovedGeofenceId.Value && g.OrganizationId == orgId && g.IsActive, cancellationToken);
                if (!gfExists)
                    throw new AttendanceSecurityException(404, "GEOFENCE_NOT_FOUND", "Selected geofence was not found in your organization.");
            }

            var now = DateTime.UtcNow;
            var existing = await _context.EmployeeAttendancePolicies
                .FirstOrDefaultAsync(p => p.EmployeeId == empId && p.OrganizationId == orgId && p.IsActive, cancellationToken);

            if (existing == null)
            {
                existing = new EmployeeAttendancePolicy
                {
                    OrganizationId = orgId,
                    EmployeeId = empId,
                    AttendanceMode = normalizedMode,
                    ApprovedGeofenceId = dto.ApprovedGeofenceId,
                    RequireStrictOfficeGeofence = dto.RequireStrictOfficeGeofence,
                    Reason = Truncate(dto.Reason, 500),
                    ApprovedBy = Truncate(actorEmail, 150),
                    EffectiveFrom = dto.EffectiveFrom,
                    EffectiveTo = dto.EffectiveTo,
                    IsActive = dto.IsActive,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                _context.EmployeeAttendancePolicies.Add(existing);
            }
            else
            {
                existing.AttendanceMode = normalizedMode;
                existing.ApprovedGeofenceId = dto.ApprovedGeofenceId;
                existing.RequireStrictOfficeGeofence = dto.RequireStrictOfficeGeofence;
                existing.Reason = Truncate(dto.Reason, 500);
                existing.ApprovedBy = Truncate(actorEmail, 150);
                existing.EffectiveFrom = dto.EffectiveFrom;
                existing.EffectiveTo = dto.EffectiveTo;
                existing.IsActive = dto.IsActive;
                existing.UpdatedAt = now;
            }

            await _context.SaveChangesAsync(cancellationToken);
            return existing;
        }

        private async Task<(Employee Employee, int OrganizationId, string OrganizationCode)> RequireEmployeeAndTenantAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken)
        {
            if (user?.Identity?.IsAuthenticated != true)
                throw new AttendanceSecurityException(401, "UNAUTHORIZED", "Authentication is required.");

            if (_tenantProvider.HasConflictingTenantHeader(out var headerOrgCode, out var claimOrgCode))
            {
                var claimEmp = CurrentUserHelper.GetEmployeeId(user) ?? "Unknown";
                var claimOrgId = CurrentUserHelper.GetOrganizationId(user) ?? 0;
                await RecordSecurityEventAsync(
                    null,
                    claimEmp,
                    claimOrgId,
                    "TenantSpoofAttempt",
                    "Unknown",
                    "Identity",
                    "Rejected",
                    "TENANT_SPOOFING_DETECTED",
                    new { headerOrgCode, claimOrgCode },
                    cancellationToken);

                throw new AttendanceSecurityException(403, "TENANT_SPOOFING_DETECTED", "Tenant header does not match authenticated organization.");
            }

            try
            {
                var (employee, orgId) = await FaceRecognitionContextHelper.RequireAuthenticatedEmployeeAsync(
                    _context, user, cancellationToken);

                if (orgId <= 0)
                {
                    throw new AttendanceSecurityException(403, "TENANT_REQUIRED", "Authenticated organization identity is required.");
                }

                var orgCode = user.FindFirst("OrganizationCode")?.Value?.Trim()
                    ?? await ResolveOrganizationCodeAsync(orgId, cancellationToken);

                return (employee, orgId, orgCode);
            }
            catch (FaceVerificationException ex)
            {
                throw new AttendanceSecurityException(ex.StatusCode, ex.ErrorCode, ex.Message);
            }
        }

        private async Task<(int OrganizationId, string ActorEmail)> RequireHrOrAdminAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken)
        {
            if (user?.Identity?.IsAuthenticated != true)
                throw new AttendanceSecurityException(401, "UNAUTHORIZED", "Authentication is required.");

            if (_tenantProvider.HasConflictingTenantHeader(out _, out _))
                throw new AttendanceSecurityException(403, "TENANT_SPOOFING_DETECTED", "Tenant header does not match authenticated organization.");

            if (!FaceRecognitionContextHelper.IsHrOrAdmin(user))
                throw new AttendanceSecurityException(403, "FORBIDDEN", "HR or Admin authorization is required.");

            var (orgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
            if (!orgId.HasValue || orgId.Value <= 0)
                throw new AttendanceSecurityException(403, "TENANT_REQUIRED", "Organization context is required.");

            var email = user.FindFirst(ClaimTypes.Email)?.Value?.Trim()
                ?? user.FindFirst("EmployeeId")?.Value?.Trim()
                ?? "Admin";

            return (orgId.Value, email);
        }

        private async Task<(string AttendanceMode, List<AttendanceGeofence> Geofences, bool RequireGeofence)> ResolveEmployeePolicyAndGeofencesAsync(
            string employeeId,
            int organizationId,
            string organizationCode,
            AttendanceSecurityOptions options,
            DateTime utcNow,
            CancellationToken cancellationToken)
        {
            var orgRequiresOfficeGeofence = options.IsOfficeGeofenceRequired(organizationId, organizationCode);

            var policy = await _context.EmployeeAttendancePolicies
                .AsNoTracking()
                .Where(p =>
                    p.EmployeeId == employeeId &&
                    p.OrganizationId == organizationId &&
                    p.IsActive &&
                    (!p.EffectiveFrom.HasValue || p.EffectiveFrom.Value <= utcNow) &&
                    (!p.EffectiveTo.HasValue || p.EffectiveTo.Value >= utcNow))
                .OrderByDescending(p => p.UpdatedAt)
                .FirstOrDefaultAsync(cancellationToken);

            var geofenceQuery = _context.AttendanceGeofences
                .AsNoTracking()
                .Where(g => g.OrganizationId == organizationId && g.IsActive);

            if (policy?.ApprovedGeofenceId.HasValue == true)
            {
                var specific = await geofenceQuery
                    .Where(g => g.Id == policy.ApprovedGeofenceId.Value)
                    .ToListAsync(cancellationToken);
                if (specific.Count > 0)
                {
                    var specificMode = string.Equals(policy.AttendanceMode, "Office", StringComparison.OrdinalIgnoreCase) &&
                                       policy.RequireStrictOfficeGeofence != false;
                    return (policy.AttendanceMode, specific, specificMode);
                }
            }

            var geofences = await geofenceQuery.ToListAsync(cancellationToken);

            if (policy != null)
            {
                if (string.Equals(policy.AttendanceMode, "Office", StringComparison.OrdinalIgnoreCase))
                {
                    if (policy.RequireStrictOfficeGeofence == false)
                        return ("Field", geofences, false);

                    if (policy.RequireStrictOfficeGeofence == true || policy.ApprovedGeofenceId.HasValue)
                        return ("Office", geofences, true);

                    return (orgRequiresOfficeGeofence ? "Office" : "Flexible", geofences, orgRequiresOfficeGeofence);
                }

                return (policy.AttendanceMode, geofences, false);
            }

            // Automatically honor approved WFH for today from existing EMS leave / WFH tables
            var istToday = TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(utcNow, DateTimeKind.Unspecified),
                ResolveIst()).Date;

            var hasApprovedWfh = await _context.WorkFromHomeRequests
                .AsNoTracking()
                .AnyAsync(w =>
                    w.EmployeeId == employeeId &&
                    w.FromDate.Date <= istToday &&
                    w.ToDate.Date >= istToday &&
                    (w.Status.Contains("Approved") || w.ApprovedType == "WFH") &&
                    !w.Status.Contains("Rejected"),
                    cancellationToken);

            if (!hasApprovedWfh)
            {
                var empLeaves = await _context.EmployeeLeaves
                    .AsNoTracking()
                    .Where(l =>
                        l.EmployeeId == employeeId &&
                        l.FromDate.Date <= istToday &&
                        l.ToDate.Date >= istToday)
                    .Select(l => new { l.Status, l.LeaveType, l.ApprovedType })
                    .ToListAsync(cancellationToken);

                hasApprovedWfh = empLeaves.Any(l =>
                    (l.Status != null && l.Status.Contains("Approved", StringComparison.OrdinalIgnoreCase)) &&
                    (AttendanceGate.IsWfh(l.ApprovedType) || AttendanceGate.IsWfh(l.LeaveType) || AttendanceGate.IsWfh(l.Status)));
            }

            if (hasApprovedWfh)
                return ("WFH", geofences, false);

            return orgRequiresOfficeGeofence
                ? ("Office", geofences, true)
                : ("Flexible", geofences, false);
        }

        private async Task<string> ResolveOrganizationCodeAsync(int organizationId, CancellationToken cancellationToken)
        {
            if (_masterDb != null && organizationId > 0)
            {
                var orgCode = await _masterDb.Organizations
                    .AsNoTracking()
                    .Where(o => o.Id == organizationId && !o.IsDeleted)
                    .Select(o => o.OrganizationCode)
                    .FirstOrDefaultAsync(cancellationToken);

                if (!string.IsNullOrWhiteSpace(orgCode))
                    return orgCode.Trim();
            }

            return string.Empty;
        }

        private sealed record DetectedAnomalySignal(
            string EventType,
            string RiskCategory,
            string ReasonCode,
            string Severity,
            object Details);

        private async Task<List<DetectedAnomalySignal>> EvaluateLocationAndDeviceAnomaliesAsync(
            AttendanceSecurityAttempt attempt,
            int organizationId,
            bool coordsValid,
            decimal? latitude,
            decimal? longitude,
            string? deviceHash,
            DateTime utcNow,
            AttendanceSecurityOptions options,
            CancellationToken cancellationToken)
        {
            var findings = new List<DetectedAnomalySignal>();
            var lookbackHours = Math.Clamp(options.AnomalyLookbackHours, 1, 168);
            var lookbackUtc = utcNow.AddHours(-lookbackHours);

            if (coordsValid && latitude.HasValue && longitude.HasValue)
            {
                var currentFixUtc = attempt.LocationTimestampUtc ?? utcNow;

                var prevAttempt = await _context.AttendanceSecurityAttempts
                    .AsNoTracking()
                    .Where(a =>
                        a.OrganizationId == organizationId &&
                        a.EmployeeId == attempt.EmployeeId &&
                        a.Id != attempt.Id &&
                        a.Latitude.HasValue &&
                        a.Longitude.HasValue &&
                        a.CreatedAt >= lookbackUtc &&
                        a.Status != "Expired")
                    .OrderByDescending(a => a.CreatedAt)
                    .Select(a => new
                    {
                        a.Id,
                        a.Latitude,
                        a.Longitude,
                        a.LocationTimestampUtc,
                        a.CreatedAt
                    })
                    .FirstOrDefaultAsync(cancellationToken);

                if (prevAttempt != null && prevAttempt.Latitude.HasValue && prevAttempt.Longitude.HasValue)
                {
                    var prevFixUtc = prevAttempt.LocationTimestampUtc ?? prevAttempt.CreatedAt;
                    var jumpMeters = GeoHelper.CalculateDistanceMeters(
                        (double)prevAttempt.Latitude.Value,
                        (double)prevAttempt.Longitude.Value,
                        (double)latitude.Value,
                        (double)longitude.Value);

                    var elapsedSeconds = Math.Abs((currentFixUtc - prevFixUtc).TotalSeconds);
                    var minDistanceMeters = Math.Max(1000.0, options.ImpossibleTravelMinDistanceMeters);
                    var speedThresholdKmh = Math.Max(80.0, options.ImpossibleTravelSpeedKmhThreshold);

                    if (jumpMeters >= minDistanceMeters && elapsedSeconds >= 10.0)
                    {
                        var speedKmh = (jumpMeters / 1000.0) / (elapsedSeconds / 3600.0);
                        if (speedKmh > speedThresholdKmh)
                        {
                            findings.Add(new DetectedAnomalySignal(
                                "LocationAnomaly",
                                "Location",
                                "IMPOSSIBLE_TRAVEL_ANOMALY",
                                "High",
                                new
                                {
                                    previousAttemptId = prevAttempt.Id,
                                    distanceMeters = Math.Round(jumpMeters, 2),
                                    elapsedSeconds = Math.Round(elapsedSeconds, 1),
                                    impliedSpeedKmh = Math.Round(speedKmh, 1)
                                }));
                        }
                    }
                }

                if (string.Equals(attempt.AttendanceType, "CheckOut", StringComparison.OrdinalIgnoreCase))
                {
                    var utcDayStart = utcNow.Date;
                    var checkInAttempt = await _context.AttendanceSecurityAttempts
                        .AsNoTracking()
                        .Where(a =>
                            a.OrganizationId == organizationId &&
                            a.EmployeeId == attempt.EmployeeId &&
                            a.Id != attempt.Id &&
                            a.AttendanceType == "CheckIn" &&
                            (a.Status == "Verified" || a.Status == "Consumed") &&
                            a.Latitude.HasValue &&
                            a.Longitude.HasValue &&
                            a.CreatedAt >= utcDayStart)
                        .OrderByDescending(a => a.CreatedAt)
                        .Select(a => new { a.Id, a.Latitude, a.Longitude })
                        .FirstOrDefaultAsync(cancellationToken);

                    if (checkInAttempt != null && checkInAttempt.Latitude.HasValue && checkInAttempt.Longitude.HasValue)
                    {
                        var checkoutShiftMeters = GeoHelper.CalculateDistanceMeters(
                            (double)checkInAttempt.Latitude.Value,
                            (double)checkInAttempt.Longitude.Value,
                            (double)latitude.Value,
                            (double)longitude.Value);

                        if (checkoutShiftMeters > options.CheckoutLocationChangeThresholdMeters)
                        {
                            findings.Add(new DetectedAnomalySignal(
                                "LocationAnomaly",
                                "Location",
                                "CHECKOUT_LOCATION_CHANGED",
                                "Medium",
                                new
                                {
                                    checkInAttemptId = checkInAttempt.Id,
                                    distanceMeters = Math.Round(checkoutShiftMeters, 2),
                                    thresholdMeters = options.CheckoutLocationChangeThresholdMeters
                                }));
                        }
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(deviceHash))
            {
                var sharedWithOtherEmployee = await _context.AttendanceSecurityAttempts
                    .AsNoTracking()
                    .AnyAsync(a =>
                        a.OrganizationId == organizationId &&
                        a.EmployeeId != attempt.EmployeeId &&
                        a.DeviceIdHash == deviceHash &&
                        a.CreatedAt >= lookbackUtc &&
                        a.Status != "Rejected",
                        cancellationToken);

                if (sharedWithOtherEmployee)
                {
                    findings.Add(new DetectedAnomalySignal(
                        "DeviceAnomaly",
                        "Identity",
                        "SHARED_DEVICE_DETECTED",
                        "High",
                        new { deviceIdHash = deviceHash }));
                }

                var priorDeviceHash = await _context.AttendanceSecurityAttempts
                    .AsNoTracking()
                    .Where(a =>
                        a.OrganizationId == organizationId &&
                        a.EmployeeId == attempt.EmployeeId &&
                        a.Id != attempt.Id &&
                        a.DeviceIdHash != null &&
                        a.DeviceIdHash != "" &&
                        a.CreatedAt >= lookbackUtc)
                    .OrderByDescending(a => a.CreatedAt)
                    .Select(a => a.DeviceIdHash)
                    .FirstOrDefaultAsync(cancellationToken);

                if (!string.IsNullOrWhiteSpace(priorDeviceHash) &&
                    !string.Equals(priorDeviceHash, deviceHash, StringComparison.OrdinalIgnoreCase))
                {
                    findings.Add(new DetectedAnomalySignal(
                        "DeviceAnomaly",
                        "Identity",
                        "DEVICE_SWITCH_DETECTED",
                        "Medium",
                        new { previousDeviceChanged = true }));
                }
            }

            return findings;
        }

        private async Task EmitVerificationRiskEventsAsync(
            AttendanceSecurityAttempt attempt,
            int organizationId,
            string locationStatus,
            string integrityStatus,
            string? primaryFailureCode,
            IReadOnlyList<string> networkRiskSources,
            string? networkTransport,
            IReadOnlyList<DetectedAnomalySignal> detectedAnomalies,
            bool isEnforced,
            CancellationToken cancellationToken)
        {
            var decision = isEnforced ? "Rejected" : "Audited";

            if (string.Equals(locationStatus, "OutOfGeofence", StringComparison.OrdinalIgnoreCase))
            {
                await RecordSecurityEventAsync(
                    attempt.Id,
                    attempt.EmployeeId,
                    organizationId,
                    "GeofenceMismatch",
                    attempt.Platform,
                    "Location",
                    decision,
                    "OUT_OF_GEOFENCE",
                    new { attempt.MatchedGeofenceId, attempt.DistanceFromGeofenceMeters },
                    cancellationToken);
            }
            else if (string.Equals(locationStatus, "UntrustedMockLocation", StringComparison.OrdinalIgnoreCase))
            {
                await RecordSecurityEventAsync(
                    attempt.Id,
                    attempt.EmployeeId,
                    organizationId,
                    "LocationRiskSignal",
                    attempt.Platform,
                    "Location",
                    decision,
                    "MOCK_LOCATION_DETECTED",
                    null,
                    cancellationToken);
            }

            if (attempt.VpnOrProxySignal)
            {
                await RecordSecurityEventAsync(
                    attempt.Id,
                    attempt.EmployeeId,
                    organizationId,
                    "DeviceRiskSignal",
                    attempt.Platform,
                    "Network",
                    "Audited",
                    "VPN_OR_PROXY_SIGNAL",
                    new { sources = networkRiskSources, networkTransport },
                    cancellationToken);
            }

            foreach (var anomaly in detectedAnomalies)
            {
                await RecordSecurityEventAsync(
                    attempt.Id,
                    attempt.EmployeeId,
                    organizationId,
                    anomaly.EventType,
                    attempt.Platform,
                    anomaly.RiskCategory,
                    "Audited",
                    anomaly.ReasonCode,
                    anomaly.Details,
                    cancellationToken);
            }

            if (string.Equals(integrityStatus, "Unavailable", StringComparison.OrdinalIgnoreCase))
            {
                await RecordSecurityEventAsync(
                    attempt.Id,
                    attempt.EmployeeId,
                    organizationId,
                    "VerificationOutcomeUncertain",
                    attempt.Platform,
                    "System",
                    decision,
                    primaryFailureCode ?? "INTEGRITY_UNAVAILABLE",
                    null,
                    cancellationToken);
            }
            else if (string.Equals(integrityStatus, "Failed", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(integrityStatus, "Missing", StringComparison.OrdinalIgnoreCase))
            {
                await RecordSecurityEventAsync(
                    attempt.Id,
                    attempt.EmployeeId,
                    organizationId,
                    "InvalidIntegrityEvidence",
                    attempt.Platform,
                    "Integrity",
                    decision,
                    primaryFailureCode ?? "INTEGRITY_FAILED",
                    new { attempt.AppPackageName, attempt.AppRecognitionVerdict },
                    cancellationToken);
            }
        }

        private async Task RecordSecurityEventAsync(
            Guid? attemptId,
            string employeeId,
            int organizationId,
            string eventType,
            string platform,
            string riskCategory,
            string decision,
            string? reasonCode,
            object? metadata,
            CancellationToken cancellationToken)
        {
            string? details = null;
            if (metadata != null)
            {
                details = Truncate(AuditSanitizer.Sanitize(metadata), 1000);
            }

            _context.AttendanceSecurityEvents.Add(new AttendanceSecurityEvent
            {
                AttemptId = attemptId,
                EmployeeId = employeeId,
                OrganizationId = organizationId,
                EventType = Truncate(eventType, 64) ?? "SecurityEvent",
                Platform = Truncate(platform, 32) ?? "Unknown",
                RiskCategory = Truncate(riskCategory, 50) ?? "None",
                Decision = Truncate(decision, 32) ?? "Audited",
                ReasonCode = Truncate(reasonCode, 100),
                Details = details,
                ClientIpAddress = ResolveClientIp(),
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync(cancellationToken);
        }

        private List<string> EvaluateVpnAndNetworkSignals(VerifyAttendanceSecurityRequestDto request)
        {
            var sources = new List<string>();

            if (request.IsVpnOrProxyDetected == true)
                sources.Add("ClientVpnOrProxyFlag");

            if (!string.IsNullOrWhiteSpace(request.NetworkTransport) &&
                request.NetworkTransport.Contains("vpn", StringComparison.OrdinalIgnoreCase))
            {
                sources.Add("ClientVpnTransport");
            }

            var headers = _httpContextAccessor.HttpContext?.Request.Headers;
            if (headers != null)
            {
                if (headers.ContainsKey("Via"))
                    sources.Add("HeaderVia");
                if (headers.ContainsKey("Forwarded"))
                    sources.Add("HeaderForwarded");
                if (headers.ContainsKey("X-Proxy-Id"))
                    sources.Add("HeaderXProxyId");
                if (headers.ContainsKey("Proxy-Connection"))
                    sources.Add("HeaderProxyConnection");
                if (headers.ContainsKey("X-Tor-Exit-Node") || headers.ContainsKey("CF-Tor"))
                    sources.Add("HeaderTorExit");
                if (headers.ContainsKey("X-Anonymizer"))
                    sources.Add("HeaderAnonymizer");

                if (headers.TryGetValue("X-Forwarded-For", out var xff) &&
                    !string.IsNullOrWhiteSpace(xff))
                {
                    var hops = xff.ToString()
                        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (hops.Length > 1)
                        sources.Add("MultiHopXForwardedFor");
                }
            }

            return sources;
        }

        private string? ResolveClientIp()
        {
            var ctx = _httpContextAccessor.HttpContext;
            if (ctx == null) return null;

            var ip = ctx.Connection.RemoteIpAddress?.ToString();
            if (string.IsNullOrWhiteSpace(ip) &&
                ctx.Request.Headers.TryGetValue("X-Forwarded-For", out var xff))
            {
                ip = xff.ToString().Split(',').FirstOrDefault()?.Trim();
            }

            return Truncate(ip, 100);
        }

        private static string NormalizeAttendanceType(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new AttendanceSecurityException(400, "INVALID_ATTENDANCE_TYPE", "AttendanceType must be CheckIn or CheckOut.");

            var trimmed = value.Trim();
            if (trimmed.Equals("CheckIn", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("check-in", StringComparison.OrdinalIgnoreCase))
            {
                return "CheckIn";
            }

            if (trimmed.Equals("CheckOut", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("check-out", StringComparison.OrdinalIgnoreCase))
            {
                return "CheckOut";
            }

            throw new AttendanceSecurityException(400, "INVALID_ATTENDANCE_TYPE", "AttendanceType must be CheckIn or CheckOut.");
        }

        private static string NormalizePlatform(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "Web";

            return value.Trim().ToLowerInvariant() switch
            {
                "android" => "Android",
                "ios" => "iOS",
                "web" => "Web",
                _ => throw new AttendanceSecurityException(400, "INVALID_PLATFORM", "Platform must be Android, iOS, or Web.")
            };
        }

        private static string NormalizeAttendanceMode(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "Office";

            return value.Trim().ToUpperInvariant() switch
            {
                "OFFICE" => "Office",
                "FLEXIBLE" => "Flexible",
                "ANYWHERE" => "Flexible",
                "WFH" => "WFH",
                "REMOTE" => "WFH",
                "FIELD" => "Field",
                "EXEMPT" => "Exempt",
                _ => throw new AttendanceSecurityException(400, "INVALID_ATTENDANCE_MODE", "AttendanceMode must be Office, Flexible, WFH, Field, or Exempt.")
            };
        }

        private static string? NormalizeDeviceHash(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;
            return Truncate(value.Trim().ToLowerInvariant(), 128);
        }

        private static string? Truncate(string? value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;
            var trimmed = value.Trim();
            return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
        }

        private static string EscalateRisk(string current, string next)
        {
            static int Rank(string level) => level switch
            {
                "Critical" => 4,
                "High" => 3,
                "Medium" => 2,
                _ => 1
            };

            return Rank(next) > Rank(current) ? next : current;
        }

        private static string DetermineRiskCategory(string? errorCode)
        {
            if (string.IsNullOrWhiteSpace(errorCode))
                return "None";

            if (errorCode.Contains("GEOFENCE", StringComparison.OrdinalIgnoreCase) ||
                errorCode.Contains("LOCATION", StringComparison.OrdinalIgnoreCase) ||
                errorCode.Contains("GPS", StringComparison.OrdinalIgnoreCase) ||
                errorCode.Contains("MOCK", StringComparison.OrdinalIgnoreCase))
            {
                return "Location";
            }

            if (errorCode.Contains("INTEGRITY", StringComparison.OrdinalIgnoreCase))
                return "Integrity";

            if (errorCode.Contains("REPLAY", StringComparison.OrdinalIgnoreCase) ||
                errorCode.Contains("EXPIRED", StringComparison.OrdinalIgnoreCase))
            {
                return "Replay";
            }

            if (errorCode.Contains("TENANT", StringComparison.OrdinalIgnoreCase) ||
                errorCode.Contains("USER", StringComparison.OrdinalIgnoreCase) ||
                errorCode.Contains("AUTHORIZATION", StringComparison.OrdinalIgnoreCase))
            {
                return "Identity";
            }

            return "System";
        }

        private static TimeZoneInfo ResolveIst()
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); }
            catch { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
        }

        private static AttendanceSecurityValidationResult Reject(int statusCode, string errorCode, string message) =>
            new()
            {
                IsAllowed = false,
                StatusCode = statusCode,
                ErrorCode = errorCode,
                ErrorMessage = message,
                ValidationStatus = "Rejected"
            };
    }
}
