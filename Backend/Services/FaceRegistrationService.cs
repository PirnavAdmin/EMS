using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Amazon.Rekognition;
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
    public class FaceRegistrationService : IFaceRegistrationService
    {
        private readonly AppDbContext _context;
        private readonly IAmazonS3 _s3Client;
        private readonly IConfiguration _configuration;
        private readonly IMemoryCache _memoryCache;
        private readonly IFaceMatchingService _faceMatchingService;
        private readonly IFaceAuditService _faceAuditService;
        private readonly IAuditLogService _auditLogService;
        private readonly IFaceVerificationSchemaInitializer _schemaInitializer;
        private readonly ILogger<FaceRegistrationService> _logger;

        public FaceRegistrationService(
            AppDbContext context,
            IAmazonS3 s3Client,
            IConfiguration configuration,
            IMemoryCache memoryCache,
            IFaceMatchingService faceMatchingService,
            IFaceAuditService faceAuditService,
            IAuditLogService auditLogService,
            IFaceVerificationSchemaInitializer schemaInitializer,
            ILogger<FaceRegistrationService> logger)
        {
            _context = context;
            _s3Client = s3Client;
            _configuration = configuration;
            _memoryCache = memoryCache;
            _faceMatchingService = faceMatchingService;
            _faceAuditService = faceAuditService;
            _auditLogService = auditLogService;
            _schemaInitializer = schemaInitializer;
            _logger = logger;
        }

        private string GetBucketName()
        {
            var bucket = _configuration["AWS:S3:BucketName"];
            if (string.IsNullOrWhiteSpace(bucket))
            {
                throw new InvalidOperationException("AWS S3 bucket name is not configured.");
            }
            return bucket;
        }

        public async Task<FaceStatusResponseDto> GetStatusAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (employee, orgId) = await FaceRecognitionContextHelper
                .RequireAuthenticatedEmployeeAsync(_context, user, cancellationToken);

            var profile = await _context.EmployeeFaceProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    p => p.EmployeeId == employee.Employee_Id && p.OrganizationId == orgId,
                    cancellationToken);

            return MapStatusDto(profile);
        }

        public async Task<FaceStatusResponseDto> RegisterAsync(
            ClaimsPrincipal user,
            FaceRegistrationRequest request,
            CancellationToken cancellationToken = default)
        {
            var totalSw = Stopwatch.StartNew();
            long employeeLookupMs = 0;
            long detectFacesMs = 0;
            long s3UploadMs = 0;
            long dbSaveMs = 0;

            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var empSw = Stopwatch.StartNew();
            var (employee, orgId) = await FaceRecognitionContextHelper
                .RequireAuthenticatedEmployeeAsync(_context, user, cancellationToken);
            empSw.Stop();
            employeeLookupMs = empSw.ElapsedMilliseconds;

            var max = int.TryParse(_configuration["FaceVerification:RateLimitMaxRequests"], out var m) && m > 0 ? m : 20;
            var window = int.TryParse(_configuration["FaceVerification:RateLimitWindowSeconds"], out var w) && w > 0 ? w : 60;
            FaceRecognitionContextHelper.EnforceRateLimit(
                _memoryCache,
                "register_face",
                $"{orgId}:{employee.Employee_Id}",
                max,
                window);

            if (!request.ConsentAccepted)
            {
                throw new FaceVerificationException(
                    400,
                    "CONSENT_REQUIRED",
                    "Biometric consent must be accepted before registering your face.");
            }

            var existingProfile = await _context.EmployeeFaceProfiles
                .FirstOrDefaultAsync(
                    p => p.EmployeeId == employee.Employee_Id && p.OrganizationId == orgId,
                    cancellationToken);

            if (existingProfile != null &&
                existingProfile.IsRegistered &&
                string.Equals(existingProfile.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                throw new FaceVerificationException(
                    409,
                    "DUPLICATE_REGISTRATION",
                    "Face profile is already active. Ask HR/Admin to initiate re-registration if needed.");
            }

            var bucketName = GetBucketName();
            var now = DateTime.UtcNow;
            byte[] referenceBytes;
            FaceVerificationSession? session = null;

            if (request.ApprovedImage != null && request.ApprovedImage.Length > 0)
            {
                if (!request.BlinkVerified || request.BlinkCount < 2)
                {
                    throw new FaceVerificationException(
                        400,
                        "BLINK_CHALLENGE_REQUIRED",
                        "Please complete the double-blink check before registering your face.");
                }

                var maxBytes = int.TryParse(_configuration["FaceVerification:MaxImageSizeBytes"], out var cfgBytes) && cfgBytes > 0
                    ? cfgBytes
                    : 5 * 1024 * 1024;
                if (request.ApprovedImage.Length > maxBytes)
                {
                    throw new FaceVerificationException(
                        400,
                        "INVALID_IMAGE_SIZE",
                        "Captured face image exceeds the maximum allowed size.");
                }

                using (var ms = new MemoryStream())
                {
                    await request.ApprovedImage.CopyToAsync(ms, cancellationToken);
                    referenceBytes = ms.ToArray();
                }
            }
            else if (request.SessionId.HasValue && request.SessionId.Value != Guid.Empty)
            {
                session = await _context.FaceVerificationSessions
                    .FirstOrDefaultAsync(s => s.Id == request.SessionId.Value, cancellationToken);

                if (session == null)
                {
                    throw new FaceVerificationException(404, "SESSION_NOT_FOUND", "Registration verification session was not found.");
                }

                if (!string.Equals(session.EmployeeId, employee.Employee_Id, StringComparison.Ordinal) ||
                    session.OrganizationId != orgId)
                {
                    throw new FaceVerificationException(403, "SESSION_OWNERSHIP_MISMATCH", "Verification session does not belong to the authenticated employee.");
                }

                if (!string.Equals(session.AttendanceType, "Registration", StringComparison.OrdinalIgnoreCase))
                {
                    throw new FaceVerificationException(400, "INVALID_SESSION_ACTION", "This verification session cannot be used for face registration.");
                }

                if (session.ConsumedAt.HasValue || string.Equals(session.VerificationStatus, "Consumed", StringComparison.OrdinalIgnoreCase))
                {
                    throw new FaceVerificationException(409, "SESSION_REUSED", "This registration session has already been used.");
                }

                if (session.ExpiresAt <= now)
                {
                    session.VerificationStatus = "Expired";
                    session.LivenessStatus = "Expired";
                    await _context.SaveChangesAsync(cancellationToken);
                    throw new FaceVerificationException(410, "SESSION_EXPIRED", "Registration session expired. Please retry.");
                }

                if (!string.Equals(session.LivenessStatus, "Succeeded", StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(session.ReferenceImageKey))
                {
                    throw new FaceVerificationException(
                        400,
                        "LIVENESS_REQUIRED",
                        "Completed face liveness verification is required before registering your face.");
                }

                try
                {
                    referenceBytes = await DownloadS3BytesAsync(bucketName, session.ReferenceImageKey, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to retrieve liveness reference image for registration.");
                    throw new FaceVerificationException(
                        503,
                        "AWS_SERVICE_UNAVAILABLE",
                        "Unable to retrieve verified face image. Please retry.");
                }
            }
            else
            {
                throw new FaceVerificationException(
                    400,
                    "FACE_IMAGE_REQUIRED",
                    "A captured face image is required for face registration.");
            }

            FaceQualityValidationResult qualityResult;
            var detectSw = Stopwatch.StartNew();
            try
            {
                qualityResult = await _faceMatchingService.ValidateSingleFaceImageAsync(referenceBytes, cancellationToken);
            }
            catch (AmazonRekognitionException ex)
            {
                _logger.LogError(ex, "AWS Rekognition unavailable during face registration validation.");
                throw new FaceVerificationException(
                    503,
                    "AWS_SERVICE_UNAVAILABLE",
                    "Face verification service is temporarily unavailable. Please try again.");
            }
            detectSw.Stop();
            detectFacesMs = detectSw.ElapsedMilliseconds;

            if (!qualityResult.IsValid)
            {
                if (session != null)
                {
                    session.VerificationStatus = "Failed";
                    session.FailureReason = qualityResult.FailureReason;
                    await _context.SaveChangesAsync(cancellationToken);
                }

                await _faceAuditService.LogVerificationAttemptAsync(
                    employee.Employee_Id,
                    orgId,
                    session?.Id,
                    "Registration",
                    "Error",
                    null,
                    session?.LivenessStatus ?? "BlinkVerified",
                    (session?.BlinkVerified ?? request.BlinkVerified) ? "DoubleBlinkCompleted" : "NotCompleted",
                    qualityResult.FailureReason,
                    null,
                    user,
                    cancellationToken);

                throw new FaceVerificationException(
                    400,
                    qualityResult.FailureReason ?? "INVALID_FACE_IMAGE",
                    qualityResult.UserMessage);
            }

            var safeEmpId = FaceRecognitionContextHelper.SanitizeEmployeeKeySegment(employee.Employee_Id);
            var profileKey = $"face-profiles/{orgId}/{safeEmpId}/reference-{Guid.NewGuid():N}.jpg";

            var s3Sw = Stopwatch.StartNew();
            using (var uploadStream = new MemoryStream(referenceBytes))
            {
                await _s3Client.PutObjectAsync(new PutObjectRequest
                {
                    BucketName = bucketName,
                    Key = profileKey,
                    InputStream = uploadStream,
                    ContentType = "image/jpeg",
                    ServerSideEncryptionMethod = ServerSideEncryptionMethod.AES256,
                    AutoCloseStream = false
                }, cancellationToken);
            }
            s3Sw.Stop();
            s3UploadMs = s3Sw.ElapsedMilliseconds;

            var oldKey = existingProfile?.FaceReferenceKey;

            if (existingProfile == null)
            {
                existingProfile = new EmployeeFaceProfile
                {
                    EmployeeId = employee.Employee_Id,
                    OrganizationId = orgId,
                    FaceReferenceKey = profileKey,
                    IsRegistered = true,
                    Status = "Active",
                    ConsentAcceptedAt = now,
                    ConsentVersion = string.IsNullOrWhiteSpace(request.ConsentVersion) ? "1.0" : request.ConsentVersion.Trim(),
                    RegisteredAt = now,
                    LastVerifiedAt = now,
                    FailureCount = 0,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                _context.EmployeeFaceProfiles.Add(existingProfile);
            }
            else
            {
                existingProfile.FaceReferenceKey = profileKey;
                existingProfile.IsRegistered = true;
                existingProfile.Status = "Active";
                existingProfile.ConsentAcceptedAt = now;
                existingProfile.ConsentVersion = string.IsNullOrWhiteSpace(request.ConsentVersion) ? "1.0" : request.ConsentVersion.Trim();
                existingProfile.RegisteredAt = now;
                existingProfile.LastVerifiedAt = now;
                existingProfile.RevokedAt = null;
                existingProfile.RevokedBy = null;
                existingProfile.RevocationReason = null;
                existingProfile.ReRegistrationRequestedAt = null;
                existingProfile.ReRegistrationRequestedBy = null;
                existingProfile.FailureCount = 0;
                existingProfile.UpdatedAt = now;
            }

            if (session == null)
            {
                session = new FaceVerificationSession
                {
                    Id = Guid.NewGuid(),
                    EmployeeId = employee.Employee_Id,
                    OrganizationId = orgId,
                    AwsSessionId = $"blink-{Guid.NewGuid():N}",
                    AttendanceType = "Registration",
                    BlinkVerified = true,
                    BlinkCount = Math.Max(2, request.BlinkCount),
                    LivenessStatus = "BlinkVerified",
                    ReferenceImageKey = profileKey,
                    VerificationStatus = "Consumed",
                    ExpiresAt = now,
                    ConsumedAt = now,
                    CreatedAt = now
                };
                _context.FaceVerificationSessions.Add(session);
            }
            else
            {
                session.VerificationStatus = "Consumed";
                session.ConsumedAt = now;
            }

            var dbSw = Stopwatch.StartNew();
            await _context.SaveChangesAsync(cancellationToken);
            dbSw.Stop();
            dbSaveMs = dbSw.ElapsedMilliseconds;

            // Clean up previous profile reference image if replaced during re-registration
            if (!string.IsNullOrWhiteSpace(oldKey) && !string.Equals(oldKey, profileKey, StringComparison.Ordinal))
            {
                _faceMatchingService.EvictRegisteredProfileCache(oldKey);
                try
                {
                    await _s3Client.DeleteObjectAsync(new DeleteObjectRequest
                    {
                        BucketName = bucketName,
                        Key = oldKey
                    }, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed deleting superseded face reference object for {EmployeeId}.", employee.Employee_Id);
                }
            }

            await _faceAuditService.LogVerificationAttemptAsync(
                employee.Employee_Id,
                orgId,
                session.Id,
                "Registration",
                "Matched",
                session.LivenessConfidence,
                session.LivenessStatus,
                session.BlinkVerified ? "DoubleBlinkCompleted" : "NotCompleted",
                null,
                now,
                user,
                cancellationToken);

            await _auditLogService.LogCreateAsync(
                module: "FaceRecognition",
                entityName: "EmployeeFaceProfile",
                entityId: employee.Employee_Id,
                description: $"Employee {employee.Employee_Id} registered face biometric profile.",
                newValues: new { employee.Employee_Id, Status = existingProfile.Status, RegisteredAt = existingProfile.RegisteredAt },
                user: user);

            totalSw.Stop();
            _logger.LogInformation(
                "FaceRegistration completed: EmployeeId={EmployeeId}, OrganizationId={OrganizationId}, EmployeeLookupMs={EmployeeLookupMs}, DetectFacesMs={DetectFacesMs}, S3UploadMs={S3UploadMs}, DatabaseSaveMs={DatabaseSaveMs}, TotalApiDurationMs={TotalApiDurationMs}",
                employee.Employee_Id,
                orgId,
                employeeLookupMs,
                detectFacesMs,
                s3UploadMs,
                dbSaveMs,
                totalSw.ElapsedMilliseconds);

            return MapStatusDto(existingProfile, "Face registration completed successfully.");
        }

        public async Task<FaceStatusResponseDto> RequestReRegistrationAsync(
            ClaimsPrincipal user,
            AdminReRegisterFaceRequest? request,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var isHrOrAdmin = FaceRecognitionContextHelper.IsHrOrAdmin(user);
            var authenticatedEmpId = CurrentUserHelper.GetEmployeeId(user)?.Trim();

            string targetEmployeeId;
            int targetOrgId;

            if (isHrOrAdmin && !string.IsNullOrWhiteSpace(request?.EmployeeId))
            {
                targetEmployeeId = request.EmployeeId.Trim();
                var inTenant = await CurrentUserHelper.IsEmployeeInTenantAsync(_context, user, targetEmployeeId);
                if (!inTenant)
                {
                    throw new FaceVerificationException(403, "ORGANIZATION_MISMATCH", "Target employee is outside your organization.");
                }

                var emp = await _context.Employees.AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Employee_Id == targetEmployeeId, cancellationToken)
                    ?? throw new FaceVerificationException(404, "EMPLOYEE_NOT_FOUND", "Employee not found.");

                var (tenantOrgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
                targetOrgId = emp.OrganizationId ?? tenantOrgId ?? 0;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(authenticatedEmpId))
                {
                    throw new FaceVerificationException(400, "EMPLOYEE_ID_REQUIRED", "EmployeeId is required.");
                }

                if (!isHrOrAdmin)
                {
                    throw new FaceVerificationException(403, "FORBIDDEN", "Only authorized HR or Admin users can initiate face re-registration.");
                }

                var (employee, orgId) = await FaceRecognitionContextHelper
                    .RequireAuthenticatedEmployeeAsync(_context, user, cancellationToken);
                targetEmployeeId = employee.Employee_Id;
                targetOrgId = orgId;
            }

            var profile = await _context.EmployeeFaceProfiles
                .FirstOrDefaultAsync(
                    p => p.EmployeeId == targetEmployeeId && p.OrganizationId == targetOrgId,
                    cancellationToken);

            var actor = user.FindFirst(ClaimTypes.Email)?.Value
                ?? user.FindFirst("EmployeeId")?.Value
                ?? user.FindFirst("AdminId")?.Value
                ?? "Admin";

            var now = DateTime.UtcNow;
            var oldKey = profile?.FaceReferenceKey;

            if (profile == null)
            {
                profile = new EmployeeFaceProfile
                {
                    EmployeeId = targetEmployeeId,
                    OrganizationId = targetOrgId,
                    IsRegistered = false,
                    Status = "ReRegistrationRequired",
                    ReRegistrationRequestedAt = now,
                    ReRegistrationRequestedBy = actor,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                _context.EmployeeFaceProfiles.Add(profile);
            }
            else
            {
                profile.IsRegistered = false;
                profile.Status = "ReRegistrationRequired";
                profile.FaceReferenceKey = null;
                profile.ReRegistrationRequestedAt = now;
                profile.ReRegistrationRequestedBy = actor;
                profile.UpdatedAt = now;
            }

            await _context.SaveChangesAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(oldKey))
            {
                _faceMatchingService.EvictRegisteredProfileCache(oldKey);
                await TryDeleteS3ObjectAsync(oldKey, cancellationToken);
            }

            await _auditLogService.LogUpdateAsync(
                module: "FaceRecognition",
                entityName: "EmployeeFaceProfile",
                entityId: targetEmployeeId,
                description: $"Face re-registration initiated for {targetEmployeeId} by {actor}. Reason: {request?.Reason ?? "Not specified"}",
                newValues: new { targetEmployeeId, Status = profile.Status, Reason = request?.Reason },
                user: user);

            return MapStatusDto(profile, "Face re-registration has been initiated.");
        }

        public async Task<FaceStatusResponseDto> RevokeAsync(
            ClaimsPrincipal user,
            AdminRevokeFaceRequest? request,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            if (!FaceRecognitionContextHelper.IsHrOrAdmin(user))
            {
                throw new FaceVerificationException(403, "FORBIDDEN", "Only authorized HR or Admin users can revoke a face profile.");
            }

            var targetEmployeeId = request?.EmployeeId?.Trim();
            if (string.IsNullOrWhiteSpace(targetEmployeeId))
            {
                throw new FaceVerificationException(400, "EMPLOYEE_ID_REQUIRED", "EmployeeId is required to revoke a face profile.");
            }

            var inTenant = await CurrentUserHelper.IsEmployeeInTenantAsync(_context, user, targetEmployeeId);
            if (!inTenant)
            {
                throw new FaceVerificationException(403, "ORGANIZATION_MISMATCH", "Target employee is outside your organization.");
            }

            var emp = await _context.Employees.AsNoTracking()
                .FirstOrDefaultAsync(e => e.Employee_Id == targetEmployeeId, cancellationToken)
                ?? throw new FaceVerificationException(404, "EMPLOYEE_NOT_FOUND", "Employee not found.");

            var (tenantOrgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
            var orgId = emp.OrganizationId ?? tenantOrgId ?? 0;

            var profile = await _context.EmployeeFaceProfiles
                .FirstOrDefaultAsync(
                    p => p.EmployeeId == targetEmployeeId && p.OrganizationId == orgId,
                    cancellationToken);

            var actor = user.FindFirst(ClaimTypes.Email)?.Value
                ?? user.FindFirst("AdminId")?.Value
                ?? user.FindFirst("EmployeeId")?.Value
                ?? "Admin";

            var now = DateTime.UtcNow;
            var oldKey = profile?.FaceReferenceKey;

            if (profile == null)
            {
                profile = new EmployeeFaceProfile
                {
                    EmployeeId = targetEmployeeId,
                    OrganizationId = orgId,
                    IsRegistered = false,
                    Status = "Revoked",
                    RevokedAt = now,
                    RevokedBy = actor,
                    RevocationReason = request?.Reason?.Trim(),
                    CreatedAt = now,
                    UpdatedAt = now
                };
                _context.EmployeeFaceProfiles.Add(profile);
            }
            else
            {
                profile.IsRegistered = false;
                profile.Status = "Revoked";
                profile.FaceReferenceKey = null;
                profile.RevokedAt = now;
                profile.RevokedBy = actor;
                profile.RevocationReason = request?.Reason?.Trim();
                profile.UpdatedAt = now;
            }

            await _context.SaveChangesAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(oldKey))
            {
                _faceMatchingService.EvictRegisteredProfileCache(oldKey);
                await TryDeleteS3ObjectAsync(oldKey, cancellationToken);
            }

            await _auditLogService.LogUpdateAsync(
                module: "FaceRecognition",
                entityName: "EmployeeFaceProfile",
                entityId: targetEmployeeId,
                description: $"Face profile revoked for {targetEmployeeId} by {actor}. Reason: {request?.Reason ?? "Not specified"}",
                newValues: new { targetEmployeeId, Status = "Revoked", Reason = request?.Reason },
                user: user);

            return MapStatusDto(profile, "Employee face profile has been revoked.");
        }

        public async Task<IReadOnlyList<AdminFaceProfileSummaryDto>> GetOrganizationProfilesAsync(
            ClaimsPrincipal user,
            string? search = null,
            string? status = null,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (orgId, adminIds) = await FaceRecognitionContextHelper
                .RequireHrOrAdminTenantAsync(_context, user, cancellationToken);

            var employeesQuery = CurrentUserHelper
                .FilterEmployeesByTenant(_context, orgId, adminIds)
                .AsNoTracking()
                .Where(e => e.Status != null && e.Status.Trim().ToLower() == "active");

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                employeesQuery = employeesQuery.Where(e =>
                    e.Name.ToLower().Contains(term) ||
                    e.Employee_Id.ToLower().Contains(term) ||
                    (e.Department != null && e.Department.ToLower().Contains(term)));
            }

            var employees = await employeesQuery
                .OrderBy(e => e.Name)
                .ToListAsync(cancellationToken);

            var empIds = employees.Select(e => e.Employee_Id).ToList();
            var profiles = await _context.EmployeeFaceProfiles
                .AsNoTracking()
                .Where(p => empIds.Contains(p.EmployeeId))
                .ToListAsync(cancellationToken);

            var profileByEmp = profiles
                .GroupBy(p => p.EmployeeId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdatedAt).First(), StringComparer.OrdinalIgnoreCase);

            var result = employees.Select(emp =>
            {
                profileByEmp.TryGetValue(emp.Employee_Id, out var profile);
                return new AdminFaceProfileSummaryDto
                {
                    EmployeeId = emp.Employee_Id,
                    EmployeeName = emp.Name,
                    Department = emp.Department,
                    RoleName = emp.RoleName,
                    IsRegistered = profile?.IsRegistered ?? false,
                    Status = profile?.Status ?? "Pending",
                    ConsentAcceptedAt = profile?.ConsentAcceptedAt,
                    RegisteredAt = profile?.RegisteredAt,
                    LastVerifiedAt = profile?.LastVerifiedAt,
                    FailureCount = profile?.FailureCount ?? 0,
                    AllowAlternativeAttendance = profile?.AllowAlternativeAttendance ?? false,
                    AlternativeAttendanceReason = profile?.AlternativeAttendanceReason,
                    RevokedAt = profile?.RevokedAt,
                    RevocationReason = profile?.RevocationReason
                };
            });

            if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "All", StringComparison.OrdinalIgnoreCase))
            {
                result = result.Where(r => string.Equals(r.Status, status.Trim(), StringComparison.OrdinalIgnoreCase));
            }

            return result.ToList();
        }

        public async Task<FaceStatusResponseDto> SetAlternativeAttendanceAsync(
            ClaimsPrincipal user,
            AdminAlternativeAttendanceRequest request,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            if (!FaceRecognitionContextHelper.IsHrOrAdmin(user))
            {
                throw new FaceVerificationException(403, "FORBIDDEN", "Only authorized HR or Admin users can manage alternative attendance.");
            }

            var targetEmployeeId = request.EmployeeId?.Trim();
            if (string.IsNullOrWhiteSpace(targetEmployeeId))
            {
                throw new FaceVerificationException(400, "EMPLOYEE_ID_REQUIRED", "EmployeeId is required.");
            }

            var inTenant = await CurrentUserHelper.IsEmployeeInTenantAsync(_context, user, targetEmployeeId);
            if (!inTenant)
            {
                throw new FaceVerificationException(403, "ORGANIZATION_MISMATCH", "Target employee is outside your organization.");
            }

            var emp = await _context.Employees.AsNoTracking()
                .FirstOrDefaultAsync(e => e.Employee_Id == targetEmployeeId, cancellationToken)
                ?? throw new FaceVerificationException(404, "EMPLOYEE_NOT_FOUND", "Employee not found.");

            var (tenantOrgId, _) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
            var orgId = emp.OrganizationId ?? tenantOrgId ?? 0;

            var profile = await _context.EmployeeFaceProfiles
                .FirstOrDefaultAsync(
                    p => p.EmployeeId == targetEmployeeId && p.OrganizationId == orgId,
                    cancellationToken);

            var now = DateTime.UtcNow;
            if (profile == null)
            {
                profile = new EmployeeFaceProfile
                {
                    EmployeeId = targetEmployeeId,
                    OrganizationId = orgId,
                    IsRegistered = false,
                    Status = request.AllowAlternativeAttendance ? "Exempt" : "Pending",
                    AllowAlternativeAttendance = request.AllowAlternativeAttendance,
                    AlternativeAttendanceReason = request.Reason?.Trim(),
                    CreatedAt = now,
                    UpdatedAt = now
                };
                _context.EmployeeFaceProfiles.Add(profile);
            }
            else
            {
                profile.AllowAlternativeAttendance = request.AllowAlternativeAttendance;
                profile.AlternativeAttendanceReason = request.AllowAlternativeAttendance ? request.Reason?.Trim() : null;
                if (request.AllowAlternativeAttendance && !profile.IsRegistered && profile.Status == "Pending")
                {
                    profile.Status = "Exempt";
                }
                else if (!request.AllowAlternativeAttendance && profile.Status == "Exempt")
                {
                    profile.Status = "Pending";
                }
                profile.UpdatedAt = now;
            }

            await _context.SaveChangesAsync(cancellationToken);

            await _auditLogService.LogUpdateAsync(
                module: "FaceRecognition",
                entityName: "EmployeeFaceProfile",
                entityId: targetEmployeeId,
                description: $"Alternative attendance exemption {(request.AllowAlternativeAttendance ? "enabled" : "disabled")} for {targetEmployeeId}.",
                newValues: new { targetEmployeeId, request.AllowAlternativeAttendance, request.Reason },
                user: user);

            return MapStatusDto(profile, "Alternative attendance setting updated.");
        }

        private async Task<byte[]> DownloadS3BytesAsync(string bucketName, string key, CancellationToken cancellationToken)
        {
            using var response = await _s3Client.GetObjectAsync(new GetObjectRequest
            {
                BucketName = bucketName,
                Key = key
            }, cancellationToken);

            using var ms = new MemoryStream();
            await response.ResponseStream.CopyToAsync(ms, cancellationToken);
            return ms.ToArray();
        }

        private async Task TryDeleteS3ObjectAsync(string key, CancellationToken cancellationToken)
        {
            try
            {
                var bucket = GetBucketName();
                await _s3Client.DeleteObjectAsync(new DeleteObjectRequest
                {
                    BucketName = bucket,
                    Key = key
                }, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed deleting S3 object {Key}.", key);
            }
        }

        private static FaceStatusResponseDto MapStatusDto(EmployeeFaceProfile? profile, string? message = null)
        {
            if (profile == null)
            {
                return new FaceStatusResponseDto
                {
                    IsRegistered = false,
                    Status = "Pending",
                    RequiresRegistration = true,
                    RequiresReRegistration = false,
                    IsRevoked = false,
                    Message = message ?? "Face registration is required before marking attendance."
                };
            }

            var isRevoked = string.Equals(profile.Status, "Revoked", StringComparison.OrdinalIgnoreCase);
            var requiresReReg = string.Equals(profile.Status, "ReRegistrationRequired", StringComparison.OrdinalIgnoreCase);

            return new FaceStatusResponseDto
            {
                IsRegistered = profile.IsRegistered && string.Equals(profile.Status, "Active", StringComparison.OrdinalIgnoreCase),
                Status = profile.Status,
                ConsentAcceptedAt = profile.ConsentAcceptedAt,
                ConsentVersion = profile.ConsentVersion,
                RegisteredAt = profile.RegisteredAt,
                LastVerifiedAt = profile.LastVerifiedAt,
                FailureCount = profile.FailureCount,
                AllowAlternativeAttendance = profile.AllowAlternativeAttendance,
                AlternativeAttendanceReason = profile.AlternativeAttendanceReason,
                RequiresRegistration = !profile.IsRegistered && !isRevoked && !profile.AllowAlternativeAttendance,
                RequiresReRegistration = requiresReReg,
                IsRevoked = isRevoked,
                Message = message
            };
        }
    }
}
