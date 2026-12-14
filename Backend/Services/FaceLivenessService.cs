using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Amazon;
using Amazon.Rekognition;
using Amazon.Rekognition.Model;
using Amazon.Runtime;
using Amazon.Runtime.Credentials;
using Amazon.S3;
using Amazon.S3.Model;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace EmployeeManagementSystem.Services
{
    public class FaceLivenessService : IFaceLivenessService
    {
        private readonly AppDbContext _context;
        private readonly IAmazonRekognition _rekognitionClient;
        private readonly IAmazonS3 _s3Client;
        private readonly IConfiguration _configuration;
        private readonly IMemoryCache _memoryCache;
        private readonly IFaceAuditService _faceAuditService;
        private readonly IFaceVerificationSchemaInitializer _schemaInitializer;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<FaceLivenessService> _logger;

        public FaceLivenessService(
            AppDbContext context,
            IAmazonRekognition rekognitionClient,
            IAmazonS3 s3Client,
            IConfiguration configuration,
            IMemoryCache memoryCache,
            IFaceAuditService faceAuditService,
            IFaceVerificationSchemaInitializer schemaInitializer,
            IHttpClientFactory httpClientFactory,
            ILogger<FaceLivenessService> logger)
        {
            _context = context;
            _rekognitionClient = rekognitionClient;
            _s3Client = s3Client;
            _configuration = configuration;
            _memoryCache = memoryCache;
            _faceAuditService = faceAuditService;
            _schemaInitializer = schemaInitializer;
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        private string ResolveRekognitionRegion()
        {
            return _configuration["AWS:Rekognition:Region"]
                ?? _configuration["AWS:S3:Region"]
                ?? RegionEndpoint.APSouth1.SystemName;
        }

        private int GetSessionExpiryMinutes()
        {
            var raw = _configuration["FaceVerification:SessionExpiryMinutes"];
            return int.TryParse(raw, out var minutes) && minutes is >= 1 and <= 15 ? minutes : 5;
        }

        private decimal GetLivenessConfidenceThreshold()
        {
            var raw = _configuration["FaceVerification:LivenessConfidenceThreshold"];
            return decimal.TryParse(raw, out var val) && val is >= 50m and <= 99m ? val : 85m;
        }

        private (int MaxRequests, int WindowSeconds) GetRateLimitSettings()
        {
            var max = int.TryParse(_configuration["FaceVerification:RateLimitMaxRequests"], out var m) && m > 0 ? m : 20;
            var window = int.TryParse(_configuration["FaceVerification:RateLimitWindowSeconds"], out var w) && w > 0 ? w : 60;
            return (max, window);
        }

        public async Task<CreateFaceSessionResponseDto> CreateSessionAsync(
            ClaimsPrincipal user,
            CreateFaceSessionRequest request,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (employee, orgId) = await FaceRecognitionContextHelper
                .RequireAuthenticatedEmployeeAsync(_context, user, cancellationToken);

            var (maxRequests, windowSeconds) = GetRateLimitSettings();
            FaceRecognitionContextHelper.EnforceRateLimit(
                _memoryCache,
                "create_session",
                $"{orgId}:{employee.Employee_Id}",
                maxRequests,
                windowSeconds);

            var attendanceType = FaceRecognitionContextHelper.NormalizeAttendanceType(request?.AttendanceType);

            if (!request!.BlinkVerified || request.BlinkCount < 2)
            {
                throw new FaceVerificationException(
                    400,
                    "BLINK_CHALLENGE_REQUIRED",
                    "Please complete the double-blink check before starting liveness verification.");
            }

            var profile = await _context.EmployeeFaceProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    p => p.EmployeeId == employee.Employee_Id && p.OrganizationId == orgId,
                    cancellationToken);

            if (attendanceType == "Registration")
            {
                if (profile != null &&
                    profile.IsRegistered &&
                    string.Equals(profile.Status, "Active", StringComparison.OrdinalIgnoreCase))
                {
                    throw new FaceVerificationException(
                        409,
                        "ALREADY_REGISTERED",
                        "Your face profile is already registered. Contact HR/Admin if you need re-registration.");
                }
            }
            else
            {
                if (profile == null || !profile.IsRegistered)
                {
                    throw new FaceVerificationException(
                        400,
                        "FACE_NOT_REGISTERED",
                        "Face registration is required before marking attendance.");
                }

                if (string.Equals(profile.Status, "Revoked", StringComparison.OrdinalIgnoreCase))
                {
                    throw new FaceVerificationException(
                        403,
                        "FACE_PROFILE_REVOKED",
                        "Your face profile has been revoked. Please contact HR/Admin.");
                }

                if (string.Equals(profile.Status, "ReRegistrationRequired", StringComparison.OrdinalIgnoreCase))
                {
                    throw new FaceVerificationException(
                        409,
                        "REREGISTRATION_REQUIRED",
                        "Face re-registration is required before marking attendance.");
                }

                if (!string.Equals(profile.Status, "Active", StringComparison.OrdinalIgnoreCase))
                {
                    throw new FaceVerificationException(
                        403,
                        "FACE_PROFILE_INACTIVE",
                        "Your face profile is not active. Please contact HR/Admin.");
                }
            }

            string awsSessionId;
            try
            {
                var awsResponse = await _rekognitionClient.CreateFaceLivenessSessionAsync(
                    new CreateFaceLivenessSessionRequest
                    {
                        ClientRequestToken = Guid.NewGuid().ToString("N"),
                        Settings = new CreateFaceLivenessSessionRequestSettings
                        {
                            AuditImagesLimit = 1
                        }
                    },
                    cancellationToken);

                awsSessionId = awsResponse.SessionId;
                if (string.IsNullOrWhiteSpace(awsSessionId))
                {
                    throw new InvalidOperationException("AWS Rekognition returned an empty liveness session ID.");
                }
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogWarning(ex, "Timed out creating AWS Face Liveness session for {EmployeeId}.", employee.Employee_Id);
                throw new FaceVerificationException(
                    504,
                    "NETWORK_TIMEOUT",
                    "Face liveness service timed out. Please try again.");
            }
            catch (AmazonRekognitionException ex)
            {
                _logger.LogError(ex, "AWS Rekognition CreateFaceLivenessSession failed for {EmployeeId}.", employee.Employee_Id);
                throw new FaceVerificationException(
                    503,
                    "AWS_SERVICE_UNAVAILABLE",
                    "Face liveness service is temporarily unavailable. Please try again shortly.");
            }

            var temporaryCredentials = await IssueTemporaryLivenessCredentialsAsync(
                employee.Employee_Id,
                ResolveRekognitionRegion(),
                cancellationToken);

            var now = DateTime.UtcNow;
            var expiresAt = now.AddMinutes(GetSessionExpiryMinutes());

            var session = new FaceVerificationSession
            {
                Id = Guid.NewGuid(),
                EmployeeId = employee.Employee_Id,
                OrganizationId = orgId,
                AwsSessionId = awsSessionId,
                AttendanceType = attendanceType,
                BlinkVerified = request.BlinkVerified,
                BlinkCount = request.BlinkCount,
                LivenessStatus = "Created",
                VerificationStatus = "Pending",
                ExpiresAt = expiresAt,
                CreatedAt = now
            };

            _context.FaceVerificationSessions.Add(session);
            await _context.SaveChangesAsync(cancellationToken);

            return new CreateFaceSessionResponseDto
            {
                SessionId = session.Id,
                AwsSessionId = session.AwsSessionId,
                Region = ResolveRekognitionRegion(),
                AttendanceType = session.AttendanceType,
                ExpiresAt = session.ExpiresAt,
                Credentials = temporaryCredentials
            };
        }

        public async Task<CompleteLivenessResponseDto> CompleteLivenessAsync(
            ClaimsPrincipal user,
            CompleteLivenessRequest request,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (employee, orgId) = await FaceRecognitionContextHelper
                .RequireAuthenticatedEmployeeAsync(_context, user, cancellationToken);

            var session = await _context.FaceVerificationSessions
                .FirstOrDefaultAsync(s => s.Id == request.SessionId, cancellationToken);

            if (session == null)
            {
                throw new FaceVerificationException(404, "SESSION_NOT_FOUND", "Verification session was not found.");
            }

            if (!string.Equals(session.EmployeeId, employee.Employee_Id, StringComparison.Ordinal) ||
                session.OrganizationId != orgId)
            {
                throw new FaceVerificationException(403, "SESSION_OWNERSHIP_MISMATCH", "Verification session does not belong to the authenticated employee.");
            }

            if (session.ConsumedAt.HasValue || string.Equals(session.VerificationStatus, "Consumed", StringComparison.OrdinalIgnoreCase))
            {
                throw new FaceVerificationException(409, "SESSION_REUSED", "This verification session has already been used.");
            }

            if (session.ExpiresAt <= DateTime.UtcNow)
            {
                session.LivenessStatus = "Expired";
                session.VerificationStatus = "Expired";
                session.FailureReason = "SESSION_EXPIRED";
                await _context.SaveChangesAsync(cancellationToken);

                await _faceAuditService.LogVerificationAttemptAsync(
                    employee.Employee_Id,
                    orgId,
                    session.Id,
                    session.AttendanceType,
                    "NotApplicable",
                    null,
                    "Expired",
                    session.BlinkVerified ? "DoubleBlinkCompleted" : "NotCompleted",
                    "SESSION_EXPIRED",
                    null,
                    user,
                    cancellationToken);

                throw new FaceVerificationException(410, "SESSION_EXPIRED", "Verification session expired. Please start again.");
            }

            // Prevent re-completing an already failed/succeeded session to avoid replay
            if (!string.Equals(session.LivenessStatus, "Created", StringComparison.OrdinalIgnoreCase))
            {
                throw new FaceVerificationException(409, "SESSION_ALREADY_PROCESSED", "This liveness session has already been processed. Start a new verification.");
            }

            if (request.BlinkVerified && request.BlinkCount >= 2)
            {
                session.BlinkVerified = true;
                session.BlinkCount = Math.Max(session.BlinkCount, request.BlinkCount);
            }

            GetFaceLivenessSessionResultsResponse results;
            try
            {
                results = await _rekognitionClient.GetFaceLivenessSessionResultsAsync(
                    new GetFaceLivenessSessionResultsRequest
                    {
                        SessionId = session.AwsSessionId
                    },
                    cancellationToken);
            }
            catch (SessionNotFoundException ex)
            {
                _logger.LogWarning(ex, "AWS liveness session {SessionId} not found.", session.Id);
                session.LivenessStatus = "Expired";
                session.VerificationStatus = "Expired";
                session.FailureReason = "AWS_SESSION_NOT_FOUND";
                await _context.SaveChangesAsync(cancellationToken);

                throw new FaceVerificationException(410, "SESSION_EXPIRED", "Liveness session expired or was not found. Please retry.");
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogWarning(ex, "AWS GetFaceLivenessSessionResults timed out.");
                throw new FaceVerificationException(504, "NETWORK_TIMEOUT", "Liveness verification timed out. Please try again.");
            }
            catch (AmazonRekognitionException ex)
            {
                _logger.LogError(ex, "AWS GetFaceLivenessSessionResults failed.");
                throw new FaceVerificationException(503, "AWS_SERVICE_UNAVAILABLE", "Face liveness service is temporarily unavailable. Please try again.");
            }

            var confidence = Math.Round((decimal)(results.Confidence ?? 0f), 2);
            var minConfidence = GetLivenessConfidenceThreshold();
            var awsSucceeded = results.Status == LivenessSessionStatus.SUCCEEDED;
            var hasReferenceImage = results.ReferenceImage?.Bytes != null && results.ReferenceImage.Bytes.Length > 0;

            if (!awsSucceeded || confidence < minConfidence || !hasReferenceImage)
            {
                var failureReason = !awsSucceeded
                    ? $"AWS_LIVENESS_{results.Status?.Value ?? "FAILED"}"
                    : (!hasReferenceImage ? "MISSING_LIVENESS_REFERENCE_IMAGE" : "LOW_LIVENESS_CONFIDENCE");

                session.LivenessStatus = results.Status == LivenessSessionStatus.EXPIRED ? "Expired" : "Failed";
                session.LivenessConfidence = confidence;
                session.VerificationStatus = "Failed";
                session.FailureReason = failureReason;
                await _context.SaveChangesAsync(cancellationToken);

                await _faceAuditService.LogVerificationAttemptAsync(
                    employee.Employee_Id,
                    orgId,
                    session.Id,
                    session.AttendanceType,
                    "NotApplicable",
                    null,
                    session.LivenessStatus,
                    session.BlinkVerified ? "DoubleBlinkCompleted" : "NotCompleted",
                    failureReason,
                    null,
                    user,
                    cancellationToken);

                return new CompleteLivenessResponseDto
                {
                    SessionId = session.Id,
                    AwsSessionId = session.AwsSessionId,
                    LivenessStatus = session.LivenessStatus,
                    LivenessConfidence = confidence,
                    Passed = false,
                    Message = "Liveness check could not be verified. Look straight into the camera in good lighting and try again."
                };
            }

            // Persist the trusted liveness reference image from AWS in encrypted private S3 storage
            var referenceKey = await StoreTrustedReferenceImageAsync(
                results.ReferenceImage!.Bytes!,
                orgId,
                employee.Employee_Id,
                session.Id,
                cancellationToken);

            session.LivenessStatus = "Succeeded";
            session.LivenessConfidence = confidence;
            session.ReferenceImageKey = referenceKey;
            session.VerificationStatus = "LivenessPassed";
            session.FailureReason = null;
            await _context.SaveChangesAsync(cancellationToken);

            return new CompleteLivenessResponseDto
            {
                SessionId = session.Id,
                AwsSessionId = session.AwsSessionId,
                LivenessStatus = session.LivenessStatus,
                LivenessConfidence = confidence,
                Passed = true,
                Message = "Face liveness verified successfully."
            };
        }

        private async Task<string> StoreTrustedReferenceImageAsync(
            MemoryStream referenceStream,
            int orgId,
            string employeeId,
            Guid sessionId,
            CancellationToken cancellationToken)
        {
            var bucketName = _configuration["AWS:S3:BucketName"];
            if (string.IsNullOrWhiteSpace(bucketName))
            {
                throw new InvalidOperationException("AWS S3 bucket name is not configured.");
            }

            var safeEmpId = FaceRecognitionContextHelper.SanitizeEmployeeKeySegment(employeeId);
            var key = $"face-liveness-ref/{orgId}/{safeEmpId}/{DateTime.UtcNow:yyyy-MM-dd}/{sessionId:N}.jpg";

            referenceStream.Position = 0;
            using var uploadBuffer = new MemoryStream();
            await referenceStream.CopyToAsync(uploadBuffer, cancellationToken);
            uploadBuffer.Position = 0;

            await _s3Client.PutObjectAsync(new PutObjectRequest
            {
                BucketName = bucketName,
                Key = key,
                InputStream = uploadBuffer,
                ContentType = "image/jpeg",
                ServerSideEncryptionMethod = ServerSideEncryptionMethod.AES256,
                AutoCloseStream = false
            }, cancellationToken);

            return key;
        }

        private async Task<FaceLivenessCredentialsDto> IssueTemporaryLivenessCredentialsAsync(
            string employeeId,
            string region,
            CancellationToken cancellationToken)
        {
            ImmutableCredentials baseCreds;
            try
            {
                var creds = DefaultAWSCredentialsIdentityResolver.GetCredentials();
                baseCreds = await creds.GetCredentialsAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unable to resolve backend AWS IAM credentials for STS liveness token issuance.");
                throw new FaceVerificationException(
                    503,
                    "AWS_CREDENTIALS_UNAVAILABLE",
                    "Face liveness credentials are not configured on the server.");
            }

            var safeEmp = FaceRecognitionContextHelper.SanitizeEmployeeKeySegment(employeeId);
            if (string.IsNullOrWhiteSpace(safeEmp))
            {
                safeEmp = "emp";
            }

            var roleArn = _configuration["AWS:Rekognition:LivenessRoleArn"]
                ?? Environment.GetEnvironmentVariable("AWS_REKOGNITION_LIVENESS_ROLE_ARN");

            var scopedPolicy = "{\"Version\":\"2012-10-17\",\"Statement\":[{\"Effect\":\"Allow\",\"Action\":[\"rekognition:StartFaceLivenessSession\"],\"Resource\":\"*\"}]}";

            try
            {
                if (!string.IsNullOrWhiteSpace(roleArn))
                {
                    var sessionSuffix = Guid.NewGuid().ToString("N");
                    var sessionName = $"ems-live-{safeEmp}-{sessionSuffix}";
                    if (sessionName.Length > 64) sessionName = sessionName[..64];

                    var assumeParams = new SortedDictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["Action"] = "AssumeRole",
                        ["DurationSeconds"] = "900",
                        ["Policy"] = scopedPolicy,
                        ["RoleArn"] = roleArn.Trim(),
                        ["RoleSessionName"] = sessionName,
                        ["Version"] = "2011-06-15"
                    };

                    var assumeResult = await SendStsRequestWithRegionFallbackAsync(
                        baseCreds, assumeParams, region, cancellationToken);
                    if (assumeResult.Credentials != null)
                    {
                        return assumeResult.Credentials;
                    }

                    throw new FaceVerificationException(
                        503,
                        "AWS_STS_UNAVAILABLE",
                        BuildStsFailureMessage("AssumeRole", assumeResult.ErrorCode, assumeResult.ErrorMessage));
                }

                if (!string.IsNullOrWhiteSpace(baseCreds.Token))
                {
                    _logger.LogError("Backend is running with temporary IAM credentials but AWS:Rekognition:LivenessRoleArn is not configured.");
                    throw new FaceVerificationException(
                        503,
                        "AWS_LIVENESS_ROLE_REQUIRED",
                        "Face liveness role ARN is not configured on the server.");
                }

                // 1. Prefer GetFederationToken with least-privilege policy scoped only to rekognition:StartFaceLivenessSession
                var fedName = $"ems-{safeEmp}";
                if (fedName.Length > 32) fedName = fedName[..32];

                var fedParams = new SortedDictionary<string, string>(StringComparer.Ordinal)
                {
                    ["Action"] = "GetFederationToken",
                    ["DurationSeconds"] = "900",
                    ["Name"] = fedName,
                    ["Policy"] = scopedPolicy,
                    ["Version"] = "2011-06-15"
                };

                var fedResult = await SendStsRequestWithRegionFallbackAsync(
                    baseCreds, fedParams, region, cancellationToken);
                if (fedResult.Credentials != null)
                {
                    return fedResult.Credentials;
                }

                _logger.LogWarning(
                    "AWS STS GetFederationToken failed ({ErrorCode}: {ErrorMessage}). Falling back to GetSessionToken; grant sts:GetFederationToken or configure AWS:Rekognition:LivenessRoleArn for least-privilege session policies.",
                    fedResult.ErrorCode,
                    fedResult.ErrorMessage);

                // 2. Fallback to GetSessionToken (allowed by default for standard IAM users without extra STS policies)
                var sessionTokenParams = new SortedDictionary<string, string>(StringComparer.Ordinal)
                {
                    ["Action"] = "GetSessionToken",
                    ["DurationSeconds"] = "900",
                    ["Version"] = "2011-06-15"
                };

                var sessionTokenResult = await SendStsRequestWithRegionFallbackAsync(
                    baseCreds, sessionTokenParams, region, cancellationToken);
                if (sessionTokenResult.Credentials != null)
                {
                    return sessionTokenResult.Credentials;
                }

                throw new FaceVerificationException(
                    503,
                    "AWS_STS_UNAVAILABLE",
                    BuildStsFailureMessage("GetSessionToken", sessionTokenResult.ErrorCode, sessionTokenResult.ErrorMessage));
            }
            catch (FaceVerificationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected failure issuing temporary STS credentials for liveness.");
                throw new FaceVerificationException(
                    503,
                    "AWS_SERVICE_UNAVAILABLE",
                    "Face liveness credential service is temporarily unavailable.");
            }
        }

        private async Task<(FaceLivenessCredentialsDto? Credentials, string ErrorCode, string ErrorMessage)> SendStsRequestWithRegionFallbackAsync(
            ImmutableCredentials baseCreds,
            SortedDictionary<string, string> parameters,
            string region,
            CancellationToken cancellationToken)
        {
            var regionalHost = $"sts.{region}.amazonaws.com";
            var regionalResult = await SendSingleStsRequestAsync(
                baseCreds, parameters, regionalHost, region, cancellationToken);

            if (regionalResult.Credentials != null)
            {
                return regionalResult;
            }

            if (string.Equals(regionalResult.ErrorCode, "RegionDisabledException", StringComparison.OrdinalIgnoreCase) ||
                regionalResult.ErrorMessage.Contains("STS is not activated", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Regional STS endpoint {Host} is disabled for this account. Retrying via global sts.amazonaws.com.", regionalHost);
                return await SendSingleStsRequestAsync(
                    baseCreds, parameters, "sts.amazonaws.com", "us-east-1", cancellationToken);
            }

            return regionalResult;
        }

        private async Task<(FaceLivenessCredentialsDto? Credentials, string ErrorCode, string ErrorMessage)> SendSingleStsRequestAsync(
            ImmutableCredentials baseCreds,
            SortedDictionary<string, string> parameters,
            string stsHost,
            string signingRegion,
            CancellationToken cancellationToken)
        {
            var endpoint = $"https://{stsHost}/";
            var body = string.Join("&", parameters.Select(kvp =>
                $"{Uri.EscapeDataString(kvp.Key)}={Uri.EscapeDataString(kvp.Value)}"));

            var now = DateTime.UtcNow;
            var amzDate = now.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);
            var dateStamp = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            var payloadHash = ComputeSha256Hex(body);

            var canonicalHeadersBuilder = new StringBuilder();
            canonicalHeadersBuilder.Append("content-type:application/x-www-form-urlencoded; charset=utf-8\n");
            canonicalHeadersBuilder.Append($"host:{stsHost}\n");
            canonicalHeadersBuilder.Append($"x-amz-date:{amzDate}\n");

            var signedHeaders = "content-type;host;x-amz-date";
            if (!string.IsNullOrWhiteSpace(baseCreds.Token))
            {
                canonicalHeadersBuilder.Append($"x-amz-security-token:{baseCreds.Token}\n");
                signedHeaders = "content-type;host;x-amz-date;x-amz-security-token";
            }

            var canonicalRequest = $"POST\n/\n\n{canonicalHeadersBuilder}\n{signedHeaders}\n{payloadHash}";
            var credentialScope = $"{dateStamp}/{signingRegion}/sts/aws4_request";
            var stringToSign = $"AWS4-HMAC-SHA256\n{amzDate}\n{credentialScope}\n{ComputeSha256Hex(canonicalRequest)}";

            var signingKey = GetSignatureKey(baseCreds.SecretKey, dateStamp, signingRegion, "sts");
            var signature = ToHex(HmacSha256(signingKey, stringToSign));
            var authHeader = $"AWS4-HMAC-SHA256 Credential={baseCreds.AccessKey}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}";

            var client = _httpClientFactory.CreateClient("AwsSts");
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/x-www-form-urlencoded")
            };
            httpRequest.Headers.Host = stsHost;
            httpRequest.Headers.TryAddWithoutValidation("Authorization", authHeader);
            httpRequest.Headers.TryAddWithoutValidation("X-Amz-Date", amzDate);
            if (!string.IsNullOrWhiteSpace(baseCreds.Token))
            {
                httpRequest.Headers.TryAddWithoutValidation("X-Amz-Security-Token", baseCreds.Token);
            }

            using var response = await client.SendAsync(httpRequest, cancellationToken);
            var xmlContent = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var (errCode, errMessage) = ParseStsError(xmlContent);
                _logger.LogError(
                    "AWS STS {Action} against {Host} failed with HTTP {StatusCode} ({ErrorCode}): {ErrorMessage} | Raw: {Body}",
                    parameters["Action"], stsHost, (int)response.StatusCode, errCode, errMessage, xmlContent);
                return (null, errCode, errMessage);
            }

            var doc = XDocument.Parse(xmlContent);
            var credsEl = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Credentials");
            if (credsEl == null)
            {
                _logger.LogError("AWS STS {Action} succeeded but returned no <Credentials> element.", parameters["Action"]);
                return (null, "AWS_STS_INVALID_RESPONSE", "STS response did not contain temporary credentials.");
            }

            string GetCredValue(string localName) =>
                credsEl.Elements().FirstOrDefault(e => e.Name.LocalName == localName)?.Value ?? string.Empty;

            var expirationStr = GetCredValue("Expiration");
            var expiration = DateTime.TryParse(
                expirationStr,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out var parsedExp)
                ? parsedExp
                : DateTime.UtcNow.AddMinutes(15);

            return (
                new FaceLivenessCredentialsDto
                {
                    AccessKeyId = GetCredValue("AccessKeyId"),
                    SecretAccessKey = GetCredValue("SecretAccessKey"),
                    SessionToken = GetCredValue("SessionToken"),
                    Expiration = expiration
                },
                string.Empty,
                string.Empty
            );
        }

        private static (string ErrorCode, string ErrorMessage) ParseStsError(string xmlContent)
        {
            if (string.IsNullOrWhiteSpace(xmlContent))
            {
                return ("STS_HTTP_ERROR", "Empty error response from AWS STS.");
            }

            try
            {
                var doc = XDocument.Parse(xmlContent);
                var code = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Code")?.Value ?? "STS_ERROR";
                var message = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Message")?.Value ?? "AWS STS rejected the request.";
                return (code, message);
            }
            catch
            {
                return ("STS_HTTP_ERROR", "AWS STS returned a non-XML error response.");
            }
        }

        private static string BuildStsFailureMessage(string action, string errorCode, string errorMessage)
        {
            if (string.IsNullOrWhiteSpace(errorCode))
            {
                return "Unable to initialize temporary face liveness credentials.";
            }

            return $"Unable to initialize temporary face liveness credentials ({action} / {errorCode}: {errorMessage}).";
        }

        private static string ComputeSha256Hex(string input)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            return ToHex(bytes);
        }

        private static byte[] HmacSha256(byte[] key, string data)
        {
            using var hmac = new HMACSHA256(key);
            return hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
        }

        private static byte[] GetSignatureKey(string secretKey, string dateStamp, string regionName, string serviceName)
        {
            var kDate = HmacSha256(Encoding.UTF8.GetBytes("AWS4" + secretKey), dateStamp);
            var kRegion = HmacSha256(kDate, regionName);
            var kService = HmacSha256(kRegion, serviceName);
            return HmacSha256(kService, "aws4_request");
        }

        private static string ToHex(byte[] bytes)
        {
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }
    }
}
