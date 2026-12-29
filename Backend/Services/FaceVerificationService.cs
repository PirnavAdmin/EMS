using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace EmployeeManagementSystem.Services
{
    public class FaceVerificationService : IFaceVerificationService
    {
        private readonly AppDbContext _context;
        private readonly IAmazonS3 _s3Client;
        private readonly IConfiguration _configuration;
        private readonly IMemoryCache _memoryCache;
        private readonly IFaceMatchingService _faceMatchingService;
        private readonly IFaceAuditService _faceAuditService;
        private readonly IFaceVerificationSchemaInitializer _schemaInitializer;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly ILogger<FaceVerificationService> _logger;

        public FaceVerificationService(
            AppDbContext context,
            IAmazonS3 s3Client,
            IConfiguration configuration,
            IMemoryCache memoryCache,
            IFaceMatchingService faceMatchingService,
            IFaceAuditService faceAuditService,
            IFaceVerificationSchemaInitializer schemaInitializer,
            IHttpContextAccessor httpContextAccessor,
            ILogger<FaceVerificationService> logger)
        {
            _context = context;
            _s3Client = s3Client;
            _configuration = configuration;
            _memoryCache = memoryCache;
            _faceMatchingService = faceMatchingService;
            _faceAuditService = faceAuditService;
            _schemaInitializer = schemaInitializer;
            _httpContextAccessor = httpContextAccessor;
            _logger = logger;
        }

        private string GetCorrelationId()
        {
            var httpContext = _httpContextAccessor.HttpContext;
            var header = httpContext?.Request.Headers["X-Correlation-Id"].FirstOrDefault();
            return !string.IsNullOrWhiteSpace(header)
                ? header.Trim()
                : (httpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N"));
        }

        private int GetTicketExpiryMinutes()
        {
            var raw = _configuration["FaceVerification:TicketExpiryMinutes"];
            return int.TryParse(raw, out var minutes) && minutes is >= 1 and <= 15 ? minutes : 5;
        }

        private decimal GetMatchThreshold()
        {
            var raw = _configuration["FaceVerification:MatchThreshold"];
            return decimal.TryParse(raw, out var threshold) && threshold is >= 50m and <= 99.9m ? threshold : 90m;
        }

        public async Task<FaceVerificationResponseDto> VerifyAsync(
            ClaimsPrincipal user,
            AttendanceVerificationRequest request,
            CancellationToken cancellationToken = default)
        {
            var totalSw = Stopwatch.StartNew();
            var correlationId = GetCorrelationId();
            long employeeLookupMs = 0;
            long faceDetectMs = 0;
            long s3UploadMs = 0;
            long faceMatchingMs = 0;
            long dbSaveMs = 0;

            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var empSw = Stopwatch.StartNew();
            var (employee, orgId) = await FaceRecognitionContextHelper
                .RequireAuthenticatedEmployeeAsync(_context, user, cancellationToken);

            var max = int.TryParse(_configuration["FaceVerification:RateLimitMaxRequests"], out var m) && m > 0 ? m : 20;
            var window = int.TryParse(_configuration["FaceVerification:RateLimitWindowSeconds"], out var w) && w > 0 ? w : 60;
            FaceRecognitionContextHelper.EnforceRateLimit(
                _memoryCache,
                "verify_face",
                $"{orgId}:{employee.Employee_Id}",
                max,
                window);

            var now = DateTime.UtcNow;
            FaceVerificationSession session;

            var profile = await _context.EmployeeFaceProfiles
                .FirstOrDefaultAsync(
                    p => p.EmployeeId == employee.Employee_Id && p.OrganizationId == orgId,
                    cancellationToken);
            empSw.Stop();
            employeeLookupMs = empSw.ElapsedMilliseconds;

            if (profile == null || !profile.IsRegistered || string.IsNullOrWhiteSpace(profile.FaceReferenceKey))
            {
                throw new FaceVerificationException(400, "FACE_NOT_REGISTERED", "Employee face profile is not registered.");
            }

            if (string.Equals(profile.Status, "Revoked", StringComparison.OrdinalIgnoreCase))
            {
                throw new FaceVerificationException(403, "FACE_PROFILE_REVOKED", "Your face profile has been revoked. Contact HR/Admin.");
            }

            if (!string.Equals(profile.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                throw new FaceVerificationException(403, "FACE_PROFILE_INACTIVE", "Face re-registration is required before verification.");
            }

            FaceMatchResult matchResult;

            if (request.CapturedImage != null && request.CapturedImage.Length > 0)
            {
                var requestedType = FaceRecognitionContextHelper.NormalizeAttendanceType(request.AttendanceType);
                if (!string.Equals(requestedType, "CheckIn", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(requestedType, "CheckOut", StringComparison.OrdinalIgnoreCase))
                {
                    throw new FaceVerificationException(
                        400,
                        "INVALID_VERIFICATION_TYPE",
                        "Only CheckIn or CheckOut sessions can issue an attendance verification ticket.");
                }

                if (!request.BlinkVerified || request.BlinkCount < 2)
                {
                    throw new FaceVerificationException(400, "BLINK_NOT_VERIFIED", "Double-blink verification was not completed.");
                }

                var maxBytes = int.TryParse(_configuration["FaceVerification:MaxImageSizeBytes"], out var cfgBytes) && cfgBytes > 0
                    ? cfgBytes
                    : 5 * 1024 * 1024;
                if (request.CapturedImage.Length > maxBytes)
                {
                    throw new FaceVerificationException(400, "INVALID_IMAGE_SIZE", "Captured face image exceeds the maximum allowed size.");
                }

                var bucketName = _configuration["AWS:S3:BucketName"];
                if (string.IsNullOrWhiteSpace(bucketName))
                {
                    throw new InvalidOperationException("AWS S3 bucket name is not configured.");
                }

                byte[] capturedBytes;
                using (var ms = new MemoryStream())
                {
                    await request.CapturedImage.CopyToAsync(ms, cancellationToken);
                    capturedBytes = ms.ToArray();
                }

                var detectSw = Stopwatch.StartNew();
                FaceQualityValidationResult qualityResult;
                try
                {
                    qualityResult = await _faceMatchingService.ValidateSingleFaceImageAsync(capturedBytes, cancellationToken);
                }
                catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
                {
                    _logger.LogWarning(
                        ex,
                        "FaceVerify pre-validation timed out: CorrelationId={CorrelationId}, EmployeeId={EmployeeId}, OrganizationId={OrganizationId}",
                        correlationId,
                        employee.Employee_Id,
                        orgId);
                    throw new FaceVerificationException(
                        504,
                        "NETWORK_TIMEOUT",
                        "Face verification timed out. Please check your connection and try again.");
                }
                catch (Exception ex) when (ex is AmazonClientException || ex is AmazonServiceException || ex is HttpRequestException)
                {
                    _logger.LogError(
                        ex,
                        "FaceVerify pre-validation AWS/network failure: CorrelationId={CorrelationId}, EmployeeId={EmployeeId}, OrganizationId={OrganizationId}, DurationMs={DurationMs}",
                        correlationId,
                        employee.Employee_Id,
                        orgId,
                        totalSw.ElapsedMilliseconds);
                    throw new FaceVerificationException(
                        503,
                        "AWS_SERVICE_UNAVAILABLE",
                        "Face verification service is temporarily unavailable. Please try again shortly.");
                }
                detectSw.Stop();
                faceDetectMs = detectSw.ElapsedMilliseconds;

                var sessionId = Guid.NewGuid();
                string? refKey = null;

                session = new FaceVerificationSession
                {
                    Id = sessionId,
                    EmployeeId = employee.Employee_Id,
                    OrganizationId = orgId,
                    AwsSessionId = $"blink-{sessionId:N}",
                    AttendanceType = requestedType,
                    BlinkVerified = true,
                    BlinkCount = Math.Max(2, request.BlinkCount),
                    LivenessStatus = "BlinkVerified",
                    ReferenceImageKey = null,
                    VerificationStatus = qualityResult.IsValid ? "Pending" : "Failed",
                    FailureReason = qualityResult.IsValid ? null : qualityResult.FailureReason,
                    ExpiresAt = now.AddMinutes(GetTicketExpiryMinutes()),
                    CreatedAt = now
                };
                _context.FaceVerificationSessions.Add(session);

                if (!qualityResult.IsValid)
                {
                    profile.FailureCount += 1;
                    profile.UpdatedAt = now;
                    var dbSw = Stopwatch.StartNew();
                    await _context.SaveChangesAsync(cancellationToken);
                    dbSw.Stop();
                    dbSaveMs = dbSw.ElapsedMilliseconds;

                    await _faceAuditService.LogVerificationAttemptAsync(
                        employee.Employee_Id,
                        orgId,
                        session.Id,
                        session.AttendanceType,
                        qualityResult.FaceCount > 1 ? "MultipleFaces" : (qualityResult.FaceCount == 0 ? "NoFace" : "LowQuality"),
                        null,
                        session.LivenessStatus,
                        "DoubleBlinkCompleted",
                        qualityResult.FailureReason,
                        null,
                        user,
                        cancellationToken);

                    _logger.LogInformation(
                        "FaceVerify failed quality check: CorrelationId={CorrelationId}, EmployeeId={EmployeeId}, OrganizationId={OrganizationId}, Reason={Reason}, EmployeeLookupMs={EmployeeLookupMs}, FaceDetectMs={FaceDetectMs}, DatabaseSaveMs={DatabaseSaveMs}, TotalApiDurationMs={TotalApiDurationMs}",
                        correlationId,
                        employee.Employee_Id,
                        orgId,
                        qualityResult.FailureReason,
                        employeeLookupMs,
                        faceDetectMs,
                        dbSaveMs,
                        totalSw.ElapsedMilliseconds);

                    return new FaceVerificationResponseDto
                    {
                        VerificationId = null,
                        SessionId = session.Id,
                        AttendanceType = session.AttendanceType,
                        LivenessStatus = session.LivenessStatus,
                        MatchStatus = qualityResult.FaceCount > 1 ? "MultipleFaces" : (qualityResult.FaceCount == 0 ? "NoFace" : "LowQuality"),
                        MatchScore = null,
                        MatchThreshold = GetMatchThreshold(),
                        Verified = false,
                        Message = qualityResult.UserMessage
                    };
                }

                var safeEmpId = FaceRecognitionContextHelper.SanitizeEmployeeKeySegment(employee.Employee_Id);
                refKey = $"face-liveness-ref/{orgId}/{safeEmpId}/{now:yyyy-MM-dd}/{sessionId:N}.jpg";
                session.ReferenceImageKey = refKey;

                // Execute S3 upload and Rekognition 1:1 face comparison in parallel using the validated in-memory bytes.
                var uploadSw = Stopwatch.StartNew();
                var uploadTask = UploadVerifiedCaptureToS3Async(bucketName, refKey, capturedBytes, cancellationToken)
                    .ContinueWith(t =>
                    {
                        uploadSw.Stop();
                        s3UploadMs = uploadSw.ElapsedMilliseconds;
                        if (t.IsFaulted && t.Exception != null)
                        {
                            throw t.Exception.InnerException ?? t.Exception;
                        }
                    }, cancellationToken, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

                var matchSw = Stopwatch.StartNew();
                var matchTask = _faceMatchingService.CompareImageToS3ProfileAsync(
                    profile.FaceReferenceKey,
                    capturedBytes,
                    targetAlreadyValidated: true,
                    cancellationToken);

                try
                {
                    await Task.WhenAll(uploadTask, matchTask);
                }
                catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
                {
                    _logger.LogWarning(
                        ex,
                        "FaceVerify upload/matching timed out: CorrelationId={CorrelationId}, EmployeeId={EmployeeId}, OrganizationId={OrganizationId}",
                        correlationId,
                        employee.Employee_Id,
                        orgId);
                    throw new FaceVerificationException(
                        504,
                        "NETWORK_TIMEOUT",
                        "Face verification timed out. Please check your connection and try again.");
                }
                catch (Exception ex) when (ex is AmazonClientException || ex is AmazonServiceException || ex is HttpRequestException)
                {
                    _logger.LogError(
                        ex,
                        "FaceVerify upload/matching AWS failure: CorrelationId={CorrelationId}, EmployeeId={EmployeeId}, OrganizationId={OrganizationId}, DurationMs={DurationMs}",
                        correlationId,
                        employee.Employee_Id,
                        orgId,
                        totalSw.ElapsedMilliseconds);
                    throw new FaceVerificationException(
                        503,
                        "AWS_SERVICE_UNAVAILABLE",
                        "Face verification service is temporarily unavailable. Please try again shortly.");
                }
                matchSw.Stop();
                faceMatchingMs = matchSw.ElapsedMilliseconds;
                matchResult = matchTask.Result;
            }
            else if (request.SessionId.HasValue && request.SessionId.Value != Guid.Empty)
            {
                session = await _context.FaceVerificationSessions
                    .FirstOrDefaultAsync(s => s.Id == request.SessionId.Value, cancellationToken)
                    ?? throw new FaceVerificationException(404, "SESSION_NOT_FOUND", "Verification session was not found.");

                if (!string.Equals(session.EmployeeId, employee.Employee_Id, StringComparison.Ordinal) ||
                    session.OrganizationId != orgId)
                {
                    throw new FaceVerificationException(403, "SESSION_OWNERSHIP_MISMATCH", "Verification session does not belong to the authenticated employee.");
                }

                if (!string.IsNullOrWhiteSpace(request.AttendanceType))
                {
                    var requestedType = FaceRecognitionContextHelper.NormalizeAttendanceType(request.AttendanceType);
                    if (!string.Equals(session.AttendanceType, requestedType, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new FaceVerificationException(
                            400,
                            "ATTENDANCE_ACTION_MISMATCH",
                            "Verification session action does not match the requested attendance action.");
                    }
                }

                if (!string.Equals(session.AttendanceType, "CheckIn", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(session.AttendanceType, "CheckOut", StringComparison.OrdinalIgnoreCase))
                {
                    throw new FaceVerificationException(
                        400,
                        "INVALID_VERIFICATION_TYPE",
                        "Only CheckIn or CheckOut sessions can issue an attendance verification ticket.");
                }

                if (session.ConsumedAt.HasValue || string.Equals(session.VerificationStatus, "Consumed", StringComparison.OrdinalIgnoreCase))
                {
                    throw new FaceVerificationException(409, "TICKET_REUSED", "This verification session has already been used.");
                }

                if (session.ExpiresAt <= now)
                {
                    session.VerificationStatus = "Expired";
                    session.LivenessStatus = "Expired";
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

                    throw new FaceVerificationException(410, "SESSION_EXPIRED", "Verification session expired. Please retry.");
                }

                if (!session.BlinkVerified)
                {
                    throw new FaceVerificationException(400, "BLINK_NOT_VERIFIED", "Double-blink verification was not completed.");
                }

                if ((!string.Equals(session.LivenessStatus, "Succeeded", StringComparison.OrdinalIgnoreCase) &&
                     !string.Equals(session.LivenessStatus, "BlinkVerified", StringComparison.OrdinalIgnoreCase)) ||
                    string.IsNullOrWhiteSpace(session.ReferenceImageKey))
                {
                    throw new FaceVerificationException(400, "LIVENESS_NOT_VERIFIED", "Face verification capture is incomplete.");
                }

                var matchSw = Stopwatch.StartNew();
                matchResult = await _faceMatchingService.CompareS3FacesAsync(
                    profile.FaceReferenceKey,
                    session.ReferenceImageKey!,
                    cancellationToken);
                matchSw.Stop();
                faceMatchingMs = matchSw.ElapsedMilliseconds;
            }
            else
            {
                throw new FaceVerificationException(400, "INVALID_REQUEST", "Captured face image is required for verification.");
            }

            now = DateTime.UtcNow;
            if (!matchResult.IsMatch &&
                string.Equals(matchResult.MatchStatus, "Error", StringComparison.OrdinalIgnoreCase) &&
                (string.Equals(matchResult.FailureReason, "AWS_SERVICE_UNAVAILABLE", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(matchResult.FailureReason, "NETWORK_ERROR", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(matchResult.FailureReason, "NETWORK_TIMEOUT", StringComparison.OrdinalIgnoreCase)))
            {
                var statusCode = string.Equals(matchResult.FailureReason, "NETWORK_TIMEOUT", StringComparison.OrdinalIgnoreCase)
                    ? 504
                    : 503;

                throw new FaceVerificationException(
                    statusCode,
                    matchResult.FailureReason ?? "AWS_SERVICE_UNAVAILABLE",
                    string.IsNullOrWhiteSpace(matchResult.UserMessage)
                        ? "Face verification service is temporarily unavailable. Please try again shortly."
                        : matchResult.UserMessage);
            }

            if (!matchResult.IsMatch)
            {
                profile.FailureCount += 1;
                profile.UpdatedAt = now;

                session.FaceMatchScore = matchResult.SimilarityScore;
                session.VerificationStatus = "Failed";
                session.FailureReason = matchResult.FailureReason;

                var dbSw = Stopwatch.StartNew();
                await _context.SaveChangesAsync(cancellationToken);
                dbSw.Stop();
                dbSaveMs = dbSw.ElapsedMilliseconds;

                await _faceAuditService.LogVerificationAttemptAsync(
                    employee.Employee_Id,
                    orgId,
                    session.Id,
                    session.AttendanceType,
                    matchResult.MatchStatus,
                    matchResult.SimilarityScore,
                    session.LivenessStatus,
                    session.BlinkVerified ? "DoubleBlinkCompleted" : "NotCompleted",
                    matchResult.FailureReason,
                    null,
                    user,
                    cancellationToken);

                _logger.LogInformation(
                    "FaceVerify mismatch: CorrelationId={CorrelationId}, EmployeeId={EmployeeId}, OrganizationId={OrganizationId}, MatchStatus={MatchStatus}, EmployeeLookupMs={EmployeeLookupMs}, FaceDetectMs={FaceDetectMs}, S3UploadMs={S3UploadMs}, FaceMatchingMs={FaceMatchingMs}, DatabaseSaveMs={DatabaseSaveMs}, TotalApiDurationMs={TotalApiDurationMs}",
                    correlationId,
                    employee.Employee_Id,
                    orgId,
                    matchResult.MatchStatus,
                    employeeLookupMs,
                    faceDetectMs,
                    s3UploadMs,
                    faceMatchingMs,
                    dbSaveMs,
                    totalSw.ElapsedMilliseconds);

                return new FaceVerificationResponseDto
                {
                    VerificationId = null,
                    SessionId = session.Id,
                    AttendanceType = session.AttendanceType,
                    LivenessStatus = session.LivenessStatus,
                    MatchStatus = matchResult.MatchStatus,
                    MatchScore = matchResult.SimilarityScore,
                    MatchThreshold = matchResult.Threshold,
                    Verified = false,
                    Message = matchResult.UserMessage
                };
            }

            var ticketExpiry = now.AddMinutes(GetTicketExpiryMinutes());
            session.FaceMatchScore = matchResult.SimilarityScore;
            session.VerificationStatus = "Verified";
            session.FailureReason = null;
            session.ExpiresAt = ticketExpiry;

            profile.LastVerifiedAt = now;
            profile.UpdatedAt = now;

            var saveSw = Stopwatch.StartNew();
            await _context.SaveChangesAsync(cancellationToken);
            saveSw.Stop();
            dbSaveMs = saveSw.ElapsedMilliseconds;

            await _faceAuditService.LogVerificationAttemptAsync(
                employee.Employee_Id,
                orgId,
                session.Id,
                session.AttendanceType,
                matchResult.MatchStatus,
                matchResult.SimilarityScore,
                session.LivenessStatus,
                session.BlinkVerified ? "DoubleBlinkCompleted" : "NotCompleted",
                null,
                now,
                user,
                cancellationToken);

            _logger.LogInformation(
                "FaceVerify succeeded: CorrelationId={CorrelationId}, EmployeeId={EmployeeId}, OrganizationId={OrganizationId}, AttendanceType={AttendanceType}, EmployeeLookupMs={EmployeeLookupMs}, FaceDetectMs={FaceDetectMs}, S3UploadMs={S3UploadMs}, FaceMatchingMs={FaceMatchingMs}, DatabaseSaveMs={DatabaseSaveMs}, TotalApiDurationMs={TotalApiDurationMs}",
                correlationId,
                employee.Employee_Id,
                orgId,
                session.AttendanceType,
                employeeLookupMs,
                faceDetectMs,
                s3UploadMs,
                faceMatchingMs,
                dbSaveMs,
                totalSw.ElapsedMilliseconds);

            return new FaceVerificationResponseDto
            {
                VerificationId = session.Id,
                SessionId = session.Id,
                AttendanceType = session.AttendanceType,
                LivenessStatus = session.LivenessStatus,
                MatchStatus = matchResult.MatchStatus,
                MatchScore = matchResult.SimilarityScore,
                MatchThreshold = matchResult.Threshold,
                Verified = true,
                ExpiresAt = ticketExpiry,
                Message = "Face verification succeeded."
            };
        }

        private async Task UploadVerifiedCaptureToS3Async(
            string bucketName,
            string refKey,
            byte[] capturedBytes,
            CancellationToken cancellationToken)
        {
            using var uploadStream = new MemoryStream(capturedBytes, writable: false);
            await _s3Client.PutObjectAsync(new PutObjectRequest
            {
                BucketName = bucketName,
                Key = refKey,
                InputStream = uploadStream,
                ContentType = "image/jpeg",
                ServerSideEncryptionMethod = ServerSideEncryptionMethod.AES256,
                AutoCloseStream = false
            }, cancellationToken);
        }

        public async Task<AttendanceTicketValidationResult> ValidateTicketForAttendanceAsync(
        Employee employee,
        int organizationId,
        Guid? verificationId,
        string? fallbackToken,
        string attendanceType,
        bool extendForCheckoutContinuation = false,
        CancellationToken cancellationToken = default,
        bool forceRequireFace = false)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var normalizedType = FaceRecognitionContextHelper.NormalizeAttendanceType(attendanceType);
            var requireFace = forceRequireFace ||
                !string.Equals(
                    _configuration["FaceVerification:RequireFaceVerificationForAttendance"],
                    "false",
                    StringComparison.OrdinalIgnoreCase);
            var profile = await _context.EmployeeFaceProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    p => p.EmployeeId == employee.Employee_Id && p.OrganizationId == organizationId,
                    cancellationToken);

            if (!forceRequireFace &&
                profile != null &&
                profile.AllowAlternativeAttendance)
            {
                await _faceAuditService.LogVerificationAttemptAsync(
                    employee.Employee_Id,
                    organizationId,
                    null,
                    normalizedType,
                    "Skipped",
                    null,
                    "AlternativeProcedure",
                    "Skipped",
                    null,
                    DateTime.UtcNow,
                    null,
                    cancellationToken);

                return new AttendanceTicketValidationResult
                {
                    IsAllowed = true,
                    UsedAlternativeProcedure = true,
                    StatusCode = 200
                };
            }

            if (!requireFace)
            {
                return new AttendanceTicketValidationResult
                {
                    IsAllowed = true,
                    UsedAlternativeProcedure = true,
                    StatusCode = 200
                };
            }

            if (profile == null || !profile.IsRegistered)
            {
                return new AttendanceTicketValidationResult
                {
                    IsAllowed = false,
                    StatusCode = 400,
                    ErrorMessage = "Face registration is required before marking attendance."
                };
            }

            if (string.Equals(profile.Status, "Revoked", StringComparison.OrdinalIgnoreCase))
            {
                return new AttendanceTicketValidationResult
                {
                    IsAllowed = false,
                    StatusCode = 403,
                    ErrorMessage = "Your face profile has been revoked. Contact HR/Admin."
                };
            }

            if (!string.Equals(profile.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                return new AttendanceTicketValidationResult
                {
                    IsAllowed = false,
                    StatusCode = 403,
                    ErrorMessage = "Face re-registration is required before marking attendance."
                };
            }

            Guid resolvedTicketId;
            if (verificationId.HasValue && verificationId.Value != Guid.Empty)
            {
                resolvedTicketId = verificationId.Value;
            }
            else if (!string.IsNullOrWhiteSpace(fallbackToken) && Guid.TryParse(fallbackToken.Trim(), out var parsedGuid))
            {
                resolvedTicketId = parsedGuid;
            }
            else
            {
                return new AttendanceTicketValidationResult
                {
                    IsAllowed = false,
                    StatusCode = 400,
                    ErrorMessage = "Face liveness and identity verification is required before marking attendance."
                };
            }

            var session = await _context.FaceVerificationSessions
                .FirstOrDefaultAsync(s => s.Id == resolvedTicketId, cancellationToken);

            if (session == null)
            {
                return new AttendanceTicketValidationResult
                {
                    IsAllowed = false,
                    StatusCode = 403,
                    ErrorMessage = "Invalid face verification ticket."
                };
            }

            if (!string.Equals(session.EmployeeId, employee.Employee_Id, StringComparison.Ordinal))
            {
                return new AttendanceTicketValidationResult
                {
                    IsAllowed = false,
                    StatusCode = 403,
                    ErrorMessage = "Verification ticket does not belong to the authenticated employee."
                };
            }

            if (session.OrganizationId != organizationId)
            {
                return new AttendanceTicketValidationResult
                {
                    IsAllowed = false,
                    StatusCode = 403,
                    ErrorMessage = "Organization mismatch on face verification ticket."
                };
            }

            if (!string.Equals(session.AttendanceType, normalizedType, StringComparison.OrdinalIgnoreCase))
            {
                return new AttendanceTicketValidationResult
                {
                    IsAllowed = false,
                    StatusCode = 400,
                    ErrorMessage = $"A {session.AttendanceType} verification ticket cannot be used for {normalizedType}."
                };
            }

            if (session.ConsumedAt.HasValue || string.Equals(session.VerificationStatus, "Consumed", StringComparison.OrdinalIgnoreCase))
            {
                return new AttendanceTicketValidationResult
                {
                    IsAllowed = false,
                    StatusCode = 409,
                    ErrorMessage = "This verification ticket has already been used. Please verify again."
                };
            }

            var validLivenessStatus =
                string.Equals(session.LivenessStatus, "Succeeded", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(session.LivenessStatus, "BlinkVerified", StringComparison.OrdinalIgnoreCase);

            if (!session.BlinkVerified ||
                !validLivenessStatus ||
                !string.Equals(session.VerificationStatus, "Verified", StringComparison.OrdinalIgnoreCase))
            {
                return new AttendanceTicketValidationResult
                {
                    IsAllowed = false,
                    StatusCode = 400,
                    ErrorMessage = "Face verification is incomplete or failed. Please verify again."
                };
            }

            var threshold = GetMatchThreshold();
            if (!session.FaceMatchScore.HasValue || session.FaceMatchScore.Value < threshold)
            {
                return new AttendanceTicketValidationResult
                {
                    IsAllowed = false,
                    StatusCode = 403,
                    ErrorMessage = "Face match validation failed."
                };
            }

            var now = DateTime.UtcNow;
            if (session.ExpiresAt <= now)
            {
                session.VerificationStatus = "Expired";
                await _context.SaveChangesAsync(cancellationToken);

                return new AttendanceTicketValidationResult
                {
                    IsAllowed = false,
                    StatusCode = 410,
                    ErrorMessage = "Face verification ticket expired. Please verify your face again."
                };
            }

            if (extendForCheckoutContinuation && !session.ContinuationExtended && normalizedType == "CheckOut")
            {
                session.ContinuationExtended = true;
                session.ExpiresAt = DateTime.UtcNow.AddMinutes(5);
                await _context.SaveChangesAsync(cancellationToken);
            }

            return new AttendanceTicketValidationResult
            {
                IsAllowed = true,
                UsedAlternativeProcedure = false,
                VerificationSessionId = session.Id,
                ReferenceImageKey = session.ReferenceImageKey,
                StatusCode = 200
            };
        }

        public async Task<bool> ConsumeTicketAtomicallyAsync(
            Guid verificationSessionId,
            string employeeId,
            int organizationId,
            string attendanceType,
            CancellationToken cancellationToken = default)
        {
            var normalizedType = FaceRecognitionContextHelper.NormalizeAttendanceType(attendanceType);
            var now = DateTime.UtcNow;

            // Conditional atomic UPDATE prevents concurrent duplicate requests or replays from consuming the same ticket twice.
            var affectedRows = await _context.Database.ExecuteSqlInterpolatedAsync(
                $@"UPDATE faceverificationsessions
                   SET ConsumedAt = {now},
                       VerificationStatus = 'Consumed'
                   WHERE Id = {verificationSessionId}
                     AND EmployeeId = {employeeId}
                     AND OrganizationId = {organizationId}
                     AND AttendanceType = {normalizedType}
                     AND VerificationStatus = 'Verified'
                     AND ConsumedAt IS NULL
                     AND ExpiresAt > {now};",
                cancellationToken);

            return affectedRows == 1;
        }

        public async Task<byte[]?> GetTrustedReferenceImageBytesAsync(
            string? storageKey,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(storageKey))
                return Array.Empty<byte>();

            var bucketName = _configuration["AWS:S3:BucketName"];
            if (string.IsNullOrWhiteSpace(bucketName))
                return Array.Empty<byte>();

            try
            {
                using var response = await _s3Client.GetObjectAsync(new GetObjectRequest
                {
                    BucketName = bucketName,
                    Key = storageKey
                }, cancellationToken);

                using var ms = new MemoryStream();
                await response.ResponseStream.CopyToAsync(ms, cancellationToken);
                return ms.ToArray();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to read trusted liveness reference image from S3.");
                return Array.Empty<byte>();
            }
        }
    }
}
