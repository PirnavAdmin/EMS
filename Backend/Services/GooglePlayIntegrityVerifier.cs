using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Configuration;
using EmployeeManagementSystem.DTOs.AttendanceSecurity;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EmployeeManagementSystem.Services
{
    public class GooglePlayIntegrityVerifier : IPlayIntegrityVerifier
    {
        private const string PlayIntegrityScope = "https://www.googleapis.com/auth/playintegrity";

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IOptionsMonitor<AttendanceSecurityOptions> _optionsMonitor;
        private readonly ILogger<GooglePlayIntegrityVerifier> _logger;

        public GooglePlayIntegrityVerifier(
            IHttpClientFactory httpClientFactory,
            IOptionsMonitor<AttendanceSecurityOptions> optionsMonitor,
            ILogger<GooglePlayIntegrityVerifier> logger)
        {
            _httpClientFactory = httpClientFactory;
            _optionsMonitor = optionsMonitor;
            _logger = logger;
        }

        public async Task<PlayIntegrityVerificationResult> VerifyStandardTokenAsync(
            string integrityToken,
            string expectedRequestHash,
            CancellationToken cancellationToken = default)
        {
            var opts = _optionsMonitor.CurrentValue.Android;
            if (string.IsNullOrWhiteSpace(integrityToken))
            {
                return Failed("INTEGRITY_TOKEN_MISSING", "Play Integrity token is required.");
            }

            if (string.IsNullOrWhiteSpace(expectedRequestHash))
            {
                return Failed("REQUEST_HASH_MISSING", "Server request hash binding is missing.");
            }

            var packageName = string.IsNullOrWhiteSpace(opts.PackageName)
                ? "com.pirnav.hrms"
                : opts.PackageName.Trim();

            string accessToken;
            try
            {
                accessToken = await ResolveAccessTokenAsync(opts, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Play Integrity credentials are unavailable for package {PackageName}.", packageName);
                return new PlayIntegrityVerificationResult
                {
                    IsValid = false,
                    ServiceUnavailable = true,
                    Status = "Unavailable",
                    ErrorCode = "INTEGRITY_UNAVAILABLE",
                    FailureReason = "Play Integrity verification service is temporarily unavailable."
                };
            }

            try
            {
                var client = _httpClientFactory.CreateClient("PlayIntegrity");
                var endpoint = $"https://playintegrity.googleapis.com/v1/{Uri.EscapeDataString(packageName)}:decodeIntegrityToken";

                using var requestMessage = new HttpRequestMessage(HttpMethod.Post, endpoint);
                requestMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                requestMessage.Content = new StringContent(
                    JsonSerializer.Serialize(new { integrity_token = integrityToken.Trim() }),
                    Encoding.UTF8,
                    "application/json");

                using var response = await client.SendAsync(requestMessage, cancellationToken);
                var body = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning(
                        "Google Play Integrity decodeIntegrityToken failed with HTTP {StatusCode} for {PackageName}.",
                        (int)response.StatusCode,
                        packageName);

                    var statusCode = (int)response.StatusCode;
                    if (statusCode == 400)
                    {
                        return Failed("INTEGRITY_TOKEN_INVALID", "Play Integrity token is invalid or malformed.");
                    }

                    return new PlayIntegrityVerificationResult
                    {
                        IsValid = false,
                        ServiceUnavailable = true,
                        Status = "Unavailable",
                        ErrorCode = "INTEGRITY_UNAVAILABLE",
                        FailureReason = "Unable to verify Play Integrity token with Google services."
                    };
                }

                return EvaluateDecodedPayload(body, packageName, expectedRequestHash, opts);
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is OperationCanceledException)
            {
                _logger.LogWarning(ex, "Google Play Integrity HTTP verification failed.");
                return new PlayIntegrityVerificationResult
                {
                    IsValid = false,
                    ServiceUnavailable = true,
                    Status = "Unavailable",
                    ErrorCode = "INTEGRITY_UNAVAILABLE",
                    FailureReason = "Play Integrity verification request failed or timed out."
                };
            }
        }

        public static PlayIntegrityVerificationResult EvaluateDecodedPayload(
            string jsonBody,
            string expectedPackageName,
            string expectedRequestHash,
            AndroidIntegrityOptions opts)
        {
            using var doc = JsonDocument.Parse(jsonBody);
            if (!doc.RootElement.TryGetProperty("tokenPayloadExternal", out var payload))
            {
                return Failed("INTEGRITY_PAYLOAD_MISSING", "Play Integrity payload was missing in response.");
            }

            string? requestPackageName = null;
            string? requestHash = null;
            long? timestampMillis = null;

            if (payload.TryGetProperty("requestDetails", out var requestDetails))
            {
                if (requestDetails.TryGetProperty("requestPackageName", out var rpn))
                    requestPackageName = rpn.GetString();

                if (requestDetails.TryGetProperty("requestHash", out var rh))
                    requestHash = rh.GetString();

                if (requestDetails.TryGetProperty("timestampMillis", out var ts))
                {
                    if (ts.ValueKind == JsonValueKind.Number && ts.TryGetInt64(out var numTs))
                        timestampMillis = numTs;
                    else if (ts.ValueKind == JsonValueKind.String && long.TryParse(ts.GetString(), out var strTs))
                        timestampMillis = strTs;
                }
            }

            string? appVerdict = null;
            string? appPackageName = null;
            if (payload.TryGetProperty("appIntegrity", out var appIntegrity))
            {
                if (appIntegrity.TryGetProperty("appRecognitionVerdict", out var arv))
                    appVerdict = arv.GetString();

                if (appIntegrity.TryGetProperty("packageName", out var apn))
                    appPackageName = apn.GetString();
            }

            var deviceVerdicts = new List<string>();
            if (payload.TryGetProperty("deviceIntegrity", out var deviceIntegrity) &&
                deviceIntegrity.TryGetProperty("deviceRecognitionVerdict", out var drv) &&
                drv.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in drv.EnumerateArray())
                {
                    var verdict = item.GetString();
                    if (!string.IsNullOrWhiteSpace(verdict))
                        deviceVerdicts.Add(verdict.Trim());
                }
            }

            var resolvedPackage = appPackageName ?? requestPackageName;
            if (!string.Equals(requestPackageName, expectedPackageName, StringComparison.Ordinal) ||
                (!string.IsNullOrWhiteSpace(appPackageName) &&
                 !string.Equals(appPackageName, expectedPackageName, StringComparison.Ordinal)))
            {
                return new PlayIntegrityVerificationResult
                {
                    IsValid = false,
                    Status = "Failed",
                    PackageName = resolvedPackage,
                    RequestHash = requestHash,
                    AppRecognitionVerdict = appVerdict,
                    DeviceRecognitionVerdicts = deviceVerdicts,
                    RequestTimestampMillis = timestampMillis,
                    ErrorCode = "INTEGRITY_PACKAGE_MISMATCH",
                    FailureReason = "Play Integrity package verdict does not match the authorized Android app."
                };
            }

            if (!AttendanceSecurityCanonicalizer.FixedTimeEquals(requestHash, expectedRequestHash))
            {
                return new PlayIntegrityVerificationResult
                {
                    IsValid = false,
                    Status = "Failed",
                    PackageName = resolvedPackage,
                    RequestHash = requestHash,
                    AppRecognitionVerdict = appVerdict,
                    DeviceRecognitionVerdicts = deviceVerdicts,
                    RequestTimestampMillis = timestampMillis,
                    ErrorCode = "INTEGRITY_REQUEST_HASH_MISMATCH",
                    FailureReason = "Play Integrity request binding does not match this attendance attempt."
                };
            }

            if (!timestampMillis.HasValue)
            {
                return new PlayIntegrityVerificationResult
                {
                    IsValid = false,
                    Status = "Failed",
                    PackageName = resolvedPackage,
                    RequestHash = requestHash,
                    AppRecognitionVerdict = appVerdict,
                    DeviceRecognitionVerdicts = deviceVerdicts,
                    ErrorCode = "INTEGRITY_TIMESTAMP_MISSING",
                    FailureReason = "Play Integrity response did not include a token timestamp."
                };
            }

            var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var maxAgeMs = Math.Max(30, opts.MaxTokenAgeSeconds) * 1000L;
            if (timestampMillis.Value < nowMs - maxAgeMs || timestampMillis.Value > nowMs + 60_000L)
            {
                return new PlayIntegrityVerificationResult
                {
                    IsValid = false,
                    Status = "Failed",
                    PackageName = resolvedPackage,
                    RequestHash = requestHash,
                    AppRecognitionVerdict = appVerdict,
                    DeviceRecognitionVerdicts = deviceVerdicts,
                    RequestTimestampMillis = timestampMillis,
                    ErrorCode = "INTEGRITY_TOKEN_EXPIRED",
                    FailureReason = "Play Integrity token has expired or is outside the allowed clock skew."
                };
            }

            var allowedApps = opts.AllowedAppVerdicts ?? new List<string> { "PLAY_RECOGNIZED" };
            if (string.IsNullOrWhiteSpace(appVerdict) ||
                !allowedApps.Any(a => string.Equals(a, appVerdict, StringComparison.OrdinalIgnoreCase)))
            {
                return new PlayIntegrityVerificationResult
                {
                    IsValid = false,
                    Status = "Failed",
                    PackageName = resolvedPackage,
                    RequestHash = requestHash,
                    AppRecognitionVerdict = appVerdict,
                    DeviceRecognitionVerdicts = deviceVerdicts,
                    RequestTimestampMillis = timestampMillis,
                    ErrorCode = "INTEGRITY_APP_UNRECOGNIZED",
                    FailureReason = "Application integrity verdict is not permitted."
                };
            }

            var allowedDevices = opts.AllowedDeviceVerdicts ?? new List<string>
            {
                "MEETS_DEVICE_INTEGRITY",
                "MEETS_STRONG_INTEGRITY"
            };
            if (!deviceVerdicts.Any(d => allowedDevices.Any(a => string.Equals(a, d, StringComparison.OrdinalIgnoreCase))))
            {
                return new PlayIntegrityVerificationResult
                {
                    IsValid = false,
                    Status = "Failed",
                    PackageName = resolvedPackage,
                    RequestHash = requestHash,
                    AppRecognitionVerdict = appVerdict,
                    DeviceRecognitionVerdicts = deviceVerdicts,
                    RequestTimestampMillis = timestampMillis,
                    ErrorCode = "INTEGRITY_DEVICE_UNTRUSTED",
                    FailureReason = "Device integrity verdict does not satisfy attendance security policy."
                };
            }

            return new PlayIntegrityVerificationResult
            {
                IsValid = true,
                Status = "Passed",
                PackageName = resolvedPackage,
                RequestHash = requestHash,
                AppRecognitionVerdict = appVerdict,
                DeviceRecognitionVerdicts = deviceVerdicts,
                RequestTimestampMillis = timestampMillis
            };
        }

        private static async Task<string> ResolveAccessTokenAsync(
            AndroidIntegrityOptions opts,
            CancellationToken cancellationToken)
        {
            var path = opts.GoogleCredentialsPath;
            if (string.IsNullOrWhiteSpace(path))
                path = Environment.GetEnvironmentVariable("GOOGLE_PLAY_INTEGRITY_CREDENTIALS_PATH");
            if (string.IsNullOrWhiteSpace(path))
                path = Environment.GetEnvironmentVariable("GOOGLE_APPLICATION_CREDENTIALS");

            GoogleCredential credential;
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                credential = GoogleCredential.FromFile(path);
            }
            else
            {
                credential = await GoogleCredential.GetApplicationDefaultAsync(cancellationToken);
            }

            credential = credential.CreateScoped(PlayIntegrityScope);
            return await credential.UnderlyingCredential.GetAccessTokenForRequestAsync(
                cancellationToken: cancellationToken);
        }

        private static PlayIntegrityVerificationResult Failed(string code, string reason) =>
            new()
            {
                IsValid = false,
                Status = "Failed",
                ErrorCode = code,
                FailureReason = reason
            };
    }
}
