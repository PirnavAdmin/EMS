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
        private readonly ISelfieStorageService _selfieStorageService;
        private readonly IPermissionService _permissionService;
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
            ISelfieStorageService selfieStorageService,
            IPermissionService permissionService,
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
            _selfieStorageService = selfieStorageService;
            _permissionService = permissionService;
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

        private const string ModuleViewFaceIdentity = "Face Identity";
        private const string ModuleViewRegisteredFaces = "Face Identity - View Registered Faces";
        private const string ModuleRegisterFace = "Face Identity - Register Face";
        private const string ModuleReRegisterFace = "Face Identity - Re-register Face";
        private const string ModuleViewVerificationHistory = "Face Identity - View Verification History";

        private static string GetActorIdentifier(ClaimsPrincipal user) =>
            user.FindFirst(ClaimTypes.Email)?.Value
            ?? user.FindFirst("EmployeeId")?.Value
            ?? user.FindFirst("AdminId")?.Value
            ?? user.FindFirst("SuperAdminId")?.Value
            ?? "Admin";

        private static bool IsActiveRegisteredProfile(bool isRegistered, string? rawStatus, bool hasFaceKey) =>
            isRegistered &&
            hasFaceKey &&
            (string.Equals(rawStatus?.Trim(), "Active", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(rawStatus?.Trim(), "Registered", StringComparison.OrdinalIgnoreCase));

        private static string ResolveDisplayStatus(bool isRegistered, string? rawStatus, bool hasFaceKey)
        {
            if (IsActiveRegisteredProfile(isRegistered, rawStatus, hasFaceKey))
                return "Registered";

            var trimmed = rawStatus?.Trim();
            if (string.Equals(trimmed, "ReRegistrationRequired", StringComparison.OrdinalIgnoreCase) ||
                (isRegistered && !hasFaceKey && string.Equals(trimmed, "Active", StringComparison.OrdinalIgnoreCase)))
            {
                return "Needs Re-registration";
            }

            return "Not Registered";
        }

        private static string MapDisplayStatus(EmployeeFaceProfile? profile)
        {
            if (profile == null)
                return "Not Registered";

            return ResolveDisplayStatus(
                profile.IsRegistered,
                profile.Status,
                !string.IsNullOrWhiteSpace(profile.FaceReferenceKey));
        }

        private static string? NormalizeFilterStatus(string? status)
        {
            if (string.IsNullOrWhiteSpace(status))
                return null;

            var compact = status.Trim().ToLowerInvariant().Replace(" ", "").Replace("-", "").Replace("_", "");
            return compact switch
            {
                "" or "all" => null,
                "registered" or "active" => "Registered",
                "notregistered" or "pending" => "Not Registered",
                "needsreregistration" or "reregistrationrequired" => "Needs Re-registration",
                _ => null
            };
        }

        private async Task<(Employee Employee, int OrganizationId)> RequireTenantEmployeeAsync(
            ClaimsPrincipal user,
            int? orgId,
            List<int> adminIds,
            string employeeId,
            CancellationToken cancellationToken)
        {
            var trimmedId = employeeId?.Trim();
            if (string.IsNullOrWhiteSpace(trimmedId))
            {
                throw new FaceVerificationException(400, "EMPLOYEE_ID_REQUIRED", "EmployeeId is required.");
            }

            var emp = await CurrentUserHelper
                .FilterEmployeesByTenant(_context, orgId, adminIds)
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Employee_Id == trimmedId, cancellationToken);

            if (emp == null)
            {
                var existsGlobally = await _context.Employees
                    .AsNoTracking()
                    .AnyAsync(e => e.Employee_Id == trimmedId, cancellationToken);

                if (existsGlobally)
                {
                    throw new FaceVerificationException(403, "ORGANIZATION_MISMATCH", "Target employee is outside your organization.");
                }

                throw new FaceVerificationException(404, "EMPLOYEE_NOT_FOUND", "Employee not found.");
            }

            var resolvedOrgId = emp.OrganizationId ?? orgId ?? 0;
            return (emp, resolvedOrgId);
        }

        private FaceIdentityDetailDto MapFaceIdentityDetail(
            Employee emp,
            EmployeeFaceProfile? profile,
            int resolvedOrgId,
            bool includeRegisteredImageUrl = false)
        {
            var hasFaceKey = !string.IsNullOrWhiteSpace(profile?.FaceReferenceKey);
            var isRegistered = IsActiveRegisteredProfile(profile?.IsRegistered ?? false, profile?.Status, hasFaceKey);
            var displayStatus = MapDisplayStatus(profile);

            return new FaceIdentityDetailDto
            {
                EmployeeId = emp.Employee_Id,
                EmployeeName = emp.Name,
                Department = emp.Department,
                RoleName = emp.RoleName,
                OrganizationId = profile?.OrganizationId > 0 ? profile.OrganizationId : resolvedOrgId,
                Status = displayStatus,
                RegistrationStatus = displayStatus,
                RawStatus = profile?.Status ?? "Pending",
                IsRegistered = isRegistered,
                HasRegisteredFace = isRegistered && hasFaceKey,
                FaceReferenceKey = includeRegisteredImageUrl && isRegistered && hasFaceKey
                    ? profile!.FaceReferenceKey
                    : null,
                RegisteredFaceImageUrl = includeRegisteredImageUrl && isRegistered && hasFaceKey
                    ? SafePresignUrl(profile!.FaceReferenceKey)
                    : null,
                RegisteredAt = profile?.RegisteredAt,
                RegistrationDate = profile?.RegisteredAt,
                LastVerifiedAt = profile?.LastVerifiedAt,
                FailureCount = profile?.FailureCount ?? 0,
                AllowAlternativeAttendance = profile?.AllowAlternativeAttendance ?? false,
                ConsentAcceptedAt = profile?.ConsentAcceptedAt,
                ConsentVersion = profile?.ConsentVersion,
                ReRegistrationRequestedAt = profile?.ReRegistrationRequestedAt,
                ReRegistrationRequestedBy = profile?.ReRegistrationRequestedBy,
                UpdatedAt = profile?.UpdatedAt
            };
        }

        public async Task<FaceIdentitySummaryDto> GetFaceIdentitySummaryAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (orgId, adminIds) = await FaceRecognitionContextHelper.RequirePermissionTenantAsync(
                _context,
                _permissionService,
                user,
                ModuleViewFaceIdentity,
                "access",
                "You do not have permission to view Face Identity.",
                cancellationToken);

            var activeEmployees = await CurrentUserHelper
                .FilterEmployeesByTenant(_context, orgId, adminIds)
                .AsNoTracking()
                .Where(e => e.Status != null && e.Status.Trim().ToLower() == "active")
                .Select(e => new { e.Employee_Id, e.OrganizationId })
                .ToListAsync(cancellationToken);

            var totalEmployees = activeEmployees.Count;
            if (totalEmployees == 0)
            {
                return new FaceIdentitySummaryDto();
            }

            var activeEmployeeIds = activeEmployees.Select(e => e.Employee_Id).ToList();
            var orgByEmp = activeEmployees
                .GroupBy(e => e.Employee_Id.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().OrganizationId ?? orgId ?? 0, StringComparer.OrdinalIgnoreCase);

            var profileByEmp = await LoadPreferredProfilesByEmployeeAsync(activeEmployeeIds, orgByEmp, cancellationToken);

            int registered = 0;
            int needsReReg = 0;
            int notRegistered = 0;

            foreach (var emp in activeEmployees)
            {
                profileByEmp.TryGetValue(emp.Employee_Id.Trim(), out var profile);
                var status = profile == null
                    ? "Not Registered"
                    : ResolveDisplayStatus(profile.IsRegistered, profile.Status, profile.HasFaceKey);

                if (status == "Registered")
                    registered += 1;
                else if (status == "Needs Re-registration")
                    needsReReg += 1;
                else
                    notRegistered += 1;
            }

            return new FaceIdentitySummaryDto
            {
                TotalEmployees = totalEmployees,
                RegisteredFaces = registered,
                NotRegisteredFaces = notRegistered,
                NeedsReRegistration = needsReReg
            };
        }

        public async Task<FaceIdentityPagedResponseDto> GetFaceIdentityRegistrationsAsync(
            ClaimsPrincipal user,
            FaceIdentityQueryDto query,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (orgId, adminIds) = await FaceRecognitionContextHelper.RequirePermissionTenantAsync(
                _context,
                _permissionService,
                user,
                ModuleViewFaceIdentity,
                "access",
                "You do not have permission to view Face Identity.",
                cancellationToken);

            var canViewRegisteredFaces = await _permissionService.HasModulePermissionByNameAsync(
                user,
                ModuleViewRegisteredFaces,
                "access",
                cancellationToken);

            query ??= new FaceIdentityQueryDto();
            var pageNumber = Math.Max(1, query.PageNumber);
            var pageSize = Math.Clamp(query.PageSize <= 0 ? 10 : query.PageSize, 1, 50);

            var baseEmployeesQuery = CurrentUserHelper
                .FilterEmployeesByTenant(_context, orgId, adminIds)
                .AsNoTracking()
                .Where(e => e.Status != null && e.Status.Trim().ToLower() == "active");

            var departments = await baseEmployeesQuery
                .Where(e => e.Department != null && e.Department.Trim() != "")
                .Select(e => e.Department!.Trim())
                .Distinct()
                .OrderBy(d => d)
                .ToListAsync(cancellationToken);

            var filteredEmployeesQuery = baseEmployeesQuery;

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                filteredEmployeesQuery = filteredEmployeesQuery.Where(e =>
                    e.Employee_Id.ToLower().Contains(term) ||
                    e.Name.ToLower().Contains(term) ||
                    (e.Department != null && e.Department.ToLower().Contains(term)));
            }

            if (!string.IsNullOrWhiteSpace(query.EmployeeId))
            {
                var empIdTerm = query.EmployeeId.Trim().ToLower();
                filteredEmployeesQuery = filteredEmployeesQuery.Where(e => e.Employee_Id.ToLower().Contains(empIdTerm));
            }

            if (!string.IsNullOrWhiteSpace(query.EmployeeName))
            {
                var empNameTerm = query.EmployeeName.Trim().ToLower();
                filteredEmployeesQuery = filteredEmployeesQuery.Where(e => e.Name.ToLower().Contains(empNameTerm));
            }

            if (!string.IsNullOrWhiteSpace(query.Department) && !string.Equals(query.Department.Trim(), "All", StringComparison.OrdinalIgnoreCase))
            {
                var deptTerm = query.Department.Trim().ToLower();
                filteredEmployeesQuery = filteredEmployeesQuery.Where(e => e.Department != null && e.Department.Trim().ToLower() == deptTerm);
            }

            var normalizedStatusFilter = NormalizeFilterStatus(query.Status);

            List<(string EmployeeId, string Name, string? Department, string? RoleName, int? EmpOrgId)> selectedEmployees;
            Dictionary<string, FaceIdentityProfileProjection> profileByEmp;
            int totalCount;
            int totalPages;

            if (normalizedStatusFilter == null)
            {
                totalCount = await filteredEmployeesQuery.CountAsync(cancellationToken);
                totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)pageSize);
                if (pageNumber > totalPages)
                {
                    pageNumber = totalPages;
                }

                var pageEmps = await filteredEmployeesQuery
                    .OrderBy(e => e.Name)
                    .ThenBy(e => e.Employee_Id)
                    .Skip((pageNumber - 1) * pageSize)
                    .Take(pageSize)
                    .Select(e => new
                    {
                        e.Employee_Id,
                        e.Name,
                        e.Department,
                        e.RoleName,
                        e.OrganizationId
                    })
                    .ToListAsync(cancellationToken);

                selectedEmployees = pageEmps
                    .Select(e => (e.Employee_Id, e.Name, (string?)e.Department, (string?)e.RoleName, e.OrganizationId))
                    .ToList();

                var pageEmpIds = pageEmps.Select(e => e.Employee_Id).ToList();
                var orgByEmp = pageEmps
                    .GroupBy(e => e.Employee_Id.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First().OrganizationId ?? orgId ?? 0, StringComparer.OrdinalIgnoreCase);

                profileByEmp = pageEmpIds.Count == 0
                    ? new Dictionary<string, FaceIdentityProfileProjection>(StringComparer.OrdinalIgnoreCase)
                    : await LoadPreferredProfilesByEmployeeAsync(pageEmpIds, orgByEmp, cancellationToken);
            }
            else
            {
                var allMatchingEmps = await filteredEmployeesQuery
                    .OrderBy(e => e.Name)
                    .ThenBy(e => e.Employee_Id)
                    .Select(e => new
                    {
                        e.Employee_Id,
                        e.Name,
                        e.Department,
                        e.RoleName,
                        e.OrganizationId
                    })
                    .ToListAsync(cancellationToken);

                var allEmpIds = allMatchingEmps.Select(e => e.Employee_Id).ToList();
                var orgByEmp = allMatchingEmps
                    .GroupBy(e => e.Employee_Id.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First().OrganizationId ?? orgId ?? 0, StringComparer.OrdinalIgnoreCase);

                profileByEmp = allEmpIds.Count == 0
                    ? new Dictionary<string, FaceIdentityProfileProjection>(StringComparer.OrdinalIgnoreCase)
                    : await LoadPreferredProfilesByEmployeeAsync(allEmpIds, orgByEmp, cancellationToken);

                var statusMatched = allMatchingEmps
                    .Where(e =>
                    {
                        profileByEmp.TryGetValue(e.Employee_Id.Trim(), out var profile);
                        var displayStatus = profile == null
                            ? "Not Registered"
                            : ResolveDisplayStatus(profile.IsRegistered, profile.Status, profile.HasFaceKey);
                        return string.Equals(displayStatus, normalizedStatusFilter, StringComparison.OrdinalIgnoreCase);
                    })
                    .ToList();

                totalCount = statusMatched.Count;
                totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)pageSize);
                if (pageNumber > totalPages)
                {
                    pageNumber = totalPages;
                }

                selectedEmployees = statusMatched
                    .Skip((pageNumber - 1) * pageSize)
                    .Take(pageSize)
                    .Select(e => (e.Employee_Id, e.Name, (string?)e.Department, (string?)e.RoleName, e.OrganizationId))
                    .ToList();
            }

            var startIndex = (pageNumber - 1) * pageSize;
            var items = selectedEmployees.Select((emp, index) =>
            {
                profileByEmp.TryGetValue(emp.EmployeeId.Trim(), out var profile);
                var rawStatus = profile?.Status ?? "Pending";
                var hasFaceKey = profile?.HasFaceKey ?? false;
                var isActiveRegistered = IsActiveRegisteredProfile(profile?.IsRegistered ?? false, rawStatus, hasFaceKey);
                var displayStatus = profile == null
                    ? "Not Registered"
                    : ResolveDisplayStatus(profile.IsRegistered, rawStatus, hasFaceKey);

                var resolvedFaceKey = isActiveRegistered && hasFaceKey ? profile!.FaceReferenceKey : null;
                var resolvedImageUrl = canViewRegisteredFaces && !string.IsNullOrWhiteSpace(resolvedFaceKey)
                    ? SafePresignUrl(resolvedFaceKey)
                    : null;

                return new FaceIdentityListItemDto
                {
                    SerialNumber = startIndex + index + 1,
                    EmployeeId = emp.EmployeeId,
                    EmployeeName = emp.Name,
                    Department = emp.Department,
                    RoleName = emp.RoleName,
                    OrganizationId = profile?.OrganizationId > 0 ? profile.OrganizationId : (emp.EmpOrgId ?? orgId ?? 0),
                    Status = displayStatus,
                    RegistrationStatus = displayStatus,
                    RawStatus = rawStatus,
                    IsRegistered = isActiveRegistered,
                    HasRegisteredFace = isActiveRegistered && hasFaceKey,
                    FaceReferenceKey = canViewRegisteredFaces ? resolvedFaceKey : null,
                    RegisteredFaceImageUrl = resolvedImageUrl,
                    RegisteredAt = profile?.RegisteredAt,
                    RegistrationDate = profile?.RegisteredAt,
                    LastVerifiedAt = profile?.LastVerifiedAt,
                    FailureCount = profile?.FailureCount ?? 0,
                    AllowAlternativeAttendance = profile?.AllowAlternativeAttendance ?? false
                };
            }).ToList();

            return new FaceIdentityPagedResponseDto
            {
                Items = items,
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalPages = totalPages,
                Departments = departments
            };
        }

        private sealed class FaceIdentityProfileProjection
        {
            public string EmployeeId { get; init; } = string.Empty;
            public int OrganizationId { get; init; }
            public string Status { get; init; } = "Pending";
            public bool IsRegistered { get; init; }
            public string? FaceReferenceKey { get; init; }
            public bool HasFaceKey => !string.IsNullOrWhiteSpace(FaceReferenceKey);
            public DateTime? RegisteredAt { get; init; }
            public DateTime? LastVerifiedAt { get; init; }
            public int FailureCount { get; init; }
            public bool AllowAlternativeAttendance { get; init; }
            public DateTime UpdatedAt { get; init; }
        }

        private async Task<Dictionary<string, FaceIdentityProfileProjection>> LoadPreferredProfilesByEmployeeAsync(
            IReadOnlyCollection<string> employeeIds,
            IReadOnlyDictionary<string, int> expectedOrgByEmployee,
            CancellationToken cancellationToken)
        {
            var rows = await _context.EmployeeFaceProfiles
                .AsNoTracking()
                .Where(p => employeeIds.Contains(p.EmployeeId))
                .Select(p => new FaceIdentityProfileProjection
                {
                    EmployeeId = p.EmployeeId,
                    OrganizationId = p.OrganizationId,
                    Status = p.Status,
                    IsRegistered = p.IsRegistered,
                    FaceReferenceKey = p.FaceReferenceKey,
                    RegisteredAt = p.RegisteredAt,
                    LastVerifiedAt = p.LastVerifiedAt,
                    FailureCount = p.FailureCount,
                    AllowAlternativeAttendance = p.AllowAlternativeAttendance,
                    UpdatedAt = p.UpdatedAt
                })
                .ToListAsync(cancellationToken);

            var result = new Dictionary<string, FaceIdentityProfileProjection>(StringComparer.OrdinalIgnoreCase);

            foreach (var group in rows.GroupBy(p => p.EmployeeId.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                expectedOrgByEmployee.TryGetValue(group.Key, out var expectedOrgId);

                var scopedCandidates = expectedOrgId > 0
                    ? group.Where(p => p.OrganizationId == expectedOrgId || p.OrganizationId == 0).ToList()
                    : group.ToList();

                var preferred = (scopedCandidates.Count > 0 ? scopedCandidates : group.ToList())
                    .OrderByDescending(p => IsActiveRegisteredProfile(p.IsRegistered, p.Status, p.HasFaceKey))
                    .ThenByDescending(p => expectedOrgId > 0 && p.OrganizationId == expectedOrgId)
                    .ThenByDescending(p => p.UpdatedAt)
                    .First();

                result[group.Key] = preferred;
            }

            return result;
        }

        private async Task<EmployeeFaceProfile?> FindPreferredProfileEntityAsync(
            string employeeId,
            int resolvedOrgId,
            bool asNoTracking,
            CancellationToken cancellationToken)
        {
            var query = asNoTracking
                ? _context.EmployeeFaceProfiles.AsNoTracking()
                : _context.EmployeeFaceProfiles.AsQueryable();

            var candidates = await query
                .Where(p => p.EmployeeId == employeeId)
                .ToListAsync(cancellationToken);

            if (candidates.Count == 0)
                return null;

            var scoped = resolvedOrgId > 0
                ? candidates.Where(p => p.OrganizationId == resolvedOrgId || p.OrganizationId == 0).ToList()
                : candidates;

            return (scoped.Count > 0 ? scoped : candidates)
                .OrderByDescending(p => resolvedOrgId > 0 && p.OrganizationId == resolvedOrgId)
                .ThenByDescending(p => IsActiveRegisteredProfile(p.IsRegistered, p.Status, !string.IsNullOrWhiteSpace(p.FaceReferenceKey)))
                .ThenByDescending(p => p.UpdatedAt)
                .FirstOrDefault();
        }

        public async Task<FaceIdentityDetailDto> GetFaceIdentityDetailAsync(
            ClaimsPrincipal user,
            string employeeId,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (orgId, adminIds) = await FaceRecognitionContextHelper.RequirePermissionTenantAsync(
                _context,
                _permissionService,
                user,
                ModuleViewFaceIdentity,
                "access",
                "You do not have permission to view Face Identity details.",
                cancellationToken);

            var canViewRegisteredFaces = await _permissionService.HasModulePermissionByNameAsync(
                user,
                ModuleViewRegisteredFaces,
                "access",
                cancellationToken);

            var (emp, resolvedOrgId) = await RequireTenantEmployeeAsync(user, orgId, adminIds, employeeId, cancellationToken);
            var profile = await FindPreferredProfileEntityAsync(emp.Employee_Id, resolvedOrgId, asNoTracking: true, cancellationToken);

            return MapFaceIdentityDetail(emp, profile, resolvedOrgId, includeRegisteredImageUrl: canViewRegisteredFaces);
        }

        public async Task<FaceIdentityImageResponseDto> GetRegisteredFaceImageAsync(
            ClaimsPrincipal user,
            string employeeId,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (orgId, adminIds) = await FaceRecognitionContextHelper.RequirePermissionTenantAsync(
                _context,
                _permissionService,
                user,
                ModuleViewRegisteredFaces,
                "access",
                "You do not have permission to view registered face images.",
                cancellationToken);

            var (emp, resolvedOrgId) = await RequireTenantEmployeeAsync(user, orgId, adminIds, employeeId, cancellationToken);
            var profile = await FindPreferredProfileEntityAsync(emp.Employee_Id, resolvedOrgId, asNoTracking: true, cancellationToken);

            var hasValidFace = profile != null
                && IsActiveRegisteredProfile(profile.IsRegistered, profile.Status, !string.IsNullOrWhiteSpace(profile.FaceReferenceKey));

            if (!hasValidFace)
            {
                return new FaceIdentityImageResponseDto
                {
                    EmployeeId = emp.Employee_Id,
                    HasRegisteredFace = false,
                    ImageUrl = null,
                    ExpiresInSeconds = 0
                };
            }

            var presignedUrl = SafePresignUrl(profile!.FaceReferenceKey);
            return new FaceIdentityImageResponseDto
            {
                EmployeeId = emp.Employee_Id,
                HasRegisteredFace = !string.IsNullOrWhiteSpace(presignedUrl),
                ImageUrl = presignedUrl,
                ExpiresInSeconds = 600
            };
        }

        public async Task<FaceIdentityDetailDto> RegisterEmployeeFaceAsync(
            ClaimsPrincipal user,
            string employeeId,
            ReRegisterEmployeeFaceRequest request,
            CancellationToken cancellationToken = default)
        {
            return await UpsertEmployeeFaceProfileAsync(
                user,
                employeeId,
                request,
                requiredModuleName: ModuleRegisterFace,
                deniedMessage: "You do not have permission to register employee faces.",
                isReRegistration: false,
                cancellationToken: cancellationToken);
        }

        public async Task<FaceIdentityDetailDto> ReRegisterEmployeeFaceAsync(
            ClaimsPrincipal user,
            string employeeId,
            ReRegisterEmployeeFaceRequest request,
            CancellationToken cancellationToken = default)
        {
            return await UpsertEmployeeFaceProfileAsync(
                user,
                employeeId,
                request,
                requiredModuleName: ModuleReRegisterFace,
                deniedMessage: "You do not have permission to re-register employee faces.",
                isReRegistration: true,
                cancellationToken: cancellationToken);
        }

        private async Task<FaceIdentityDetailDto> UpsertEmployeeFaceProfileAsync(
            ClaimsPrincipal user,
            string employeeId,
            ReRegisterEmployeeFaceRequest request,
            string requiredModuleName,
            string deniedMessage,
            bool isReRegistration,
            CancellationToken cancellationToken)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (orgId, adminIds) = await FaceRecognitionContextHelper.RequirePermissionTenantAsync(
                _context,
                _permissionService,
                user,
                requiredModuleName,
                "access",
                deniedMessage,
                cancellationToken);

            var canViewRegisteredFaces = await _permissionService.HasModulePermissionByNameAsync(
                user,
                ModuleViewRegisteredFaces,
                "access",
                cancellationToken);

            var (emp, resolvedOrgId) = await RequireTenantEmployeeAsync(user, orgId, adminIds, employeeId, cancellationToken);

            if (!string.Equals(emp.Status?.Trim(), "Active", StringComparison.OrdinalIgnoreCase))
            {
                throw new FaceVerificationException(400, "EMPLOYEE_INACTIVE", "Cannot register a face for an inactive employee.");
            }

            if (request == null)
            {
                throw new FaceVerificationException(400, "INVALID_REQUEST", "Face registration payload is required.");
            }

            var existingProfile = await FindPreferredProfileEntityAsync(emp.Employee_Id, resolvedOrgId, asNoTracking: false, cancellationToken);
            if (!isReRegistration &&
                existingProfile != null &&
                IsActiveRegisteredProfile(existingProfile.IsRegistered, existingProfile.Status, !string.IsNullOrWhiteSpace(existingProfile.FaceReferenceKey)))
            {
                throw new FaceVerificationException(
                    409,
                    "ALREADY_REGISTERED",
                    "This employee already has an active registered face profile. Use Re-register instead.");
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
                        "Double-blink verification is required before completing face registration.");
                }

                var maxBytes = int.TryParse(_configuration["FaceVerification:MaxImageSizeBytes"], out var cfgBytes) && cfgBytes > 0
                    ? cfgBytes
                    : 5 * 1024 * 1024;
                if (request.ApprovedImage.Length > maxBytes)
                {
                    throw new FaceVerificationException(400, "INVALID_IMAGE_SIZE", "Captured face image exceeds the maximum allowed size.");
                }

                using var ms = new MemoryStream();
                await request.ApprovedImage.CopyToAsync(ms, cancellationToken);
                referenceBytes = ms.ToArray();
            }
            else if (request.SessionId.HasValue && request.SessionId.Value != Guid.Empty)
            {
                session = await _context.FaceVerificationSessions
                    .FirstOrDefaultAsync(s => s.Id == request.SessionId.Value, cancellationToken)
                    ?? throw new FaceVerificationException(404, "SESSION_NOT_FOUND", "Verification session was not found.");

                if (!string.Equals(session.EmployeeId, emp.Employee_Id, StringComparison.Ordinal) ||
                    session.OrganizationId != resolvedOrgId)
                {
                    throw new FaceVerificationException(403, "SESSION_OWNERSHIP_MISMATCH", "Verification session does not belong to the selected employee.");
                }

                if (session.ConsumedAt.HasValue || string.Equals(session.VerificationStatus, "Consumed", StringComparison.OrdinalIgnoreCase))
                {
                    throw new FaceVerificationException(409, "SESSION_REUSED", "This registration session has already been used.");
                }

                if (session.ExpiresAt <= now)
                {
                    throw new FaceVerificationException(410, "SESSION_EXPIRED", "Registration session expired. Please retry.");
                }

                if (!string.Equals(session.LivenessStatus, "Succeeded", StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(session.ReferenceImageKey))
                {
                    throw new FaceVerificationException(400, "LIVENESS_REQUIRED", "Completed liveness verification is required.");
                }

                referenceBytes = await DownloadS3BytesAsync(bucketName, session.ReferenceImageKey, cancellationToken);
            }
            else
            {
                throw new FaceVerificationException(400, "FACE_IMAGE_REQUIRED", "A captured face image is required for face registration.");
            }

            // Validate single-face quality BEFORE modifying any active profile or S3 reference.
            FaceQualityValidationResult qualityResult;
            try
            {
                qualityResult = await _faceMatchingService.ValidateSingleFaceImageAsync(referenceBytes, cancellationToken);
            }
            catch (AmazonRekognitionException ex)
            {
                _logger.LogError(ex, "AWS Rekognition unavailable during admin face registration for {EmployeeId}.", emp.Employee_Id);
                throw new FaceVerificationException(503, "AWS_SERVICE_UNAVAILABLE", "Face verification service is temporarily unavailable.");
            }

            if (!qualityResult.IsValid)
            {
                await _faceAuditService.LogVerificationAttemptAsync(
                    emp.Employee_Id,
                    resolvedOrgId,
                    session?.Id,
                    isReRegistration ? "ReRegistration" : "Registration",
                    "Error",
                    null,
                    session?.LivenessStatus ?? "BlinkVerified",
                    request.BlinkVerified ? "DoubleBlinkCompleted" : "NotCompleted",
                    qualityResult.FailureReason,
                    null,
                    user,
                    cancellationToken);

                throw new FaceVerificationException(400, qualityResult.FailureReason ?? "INVALID_FACE_IMAGE", qualityResult.UserMessage);
            }

            var safeEmpId = FaceRecognitionContextHelper.SanitizeEmployeeKeySegment(emp.Employee_Id);
            var profileKey = $"face-profiles/{resolvedOrgId}/{safeEmpId}/reference-{Guid.NewGuid():N}.jpg";

            // Upload new approved image to S3 first; retain oldKey until DB save commits.
            using (var uploadStream = new MemoryStream(referenceBytes, writable: false))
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

            var actor = GetActorIdentifier(user);
            var oldKey = existingProfile?.FaceReferenceKey;
            var consentVersion = string.IsNullOrWhiteSpace(request.ConsentVersion) ? "1.0" : request.ConsentVersion.Trim();

            try
            {
                if (existingProfile == null)
                {
                    existingProfile = new EmployeeFaceProfile
                    {
                        EmployeeId = emp.Employee_Id,
                        OrganizationId = resolvedOrgId,
                        FaceReferenceKey = profileKey,
                        IsRegistered = true,
                        Status = "Active",
                        ConsentAcceptedAt = now,
                        ConsentVersion = consentVersion,
                        RegisteredAt = now,
                        LastVerifiedAt = now,
                        ReRegistrationRequestedAt = isReRegistration ? now : null,
                        ReRegistrationRequestedBy = isReRegistration ? actor : null,
                        FailureCount = 0,
                        CreatedAt = now,
                        UpdatedAt = now
                    };
                    _context.EmployeeFaceProfiles.Add(existingProfile);
                }
                else
                {
                    existingProfile.OrganizationId = resolvedOrgId;
                    existingProfile.FaceReferenceKey = profileKey;
                    existingProfile.IsRegistered = true;
                    existingProfile.Status = "Active";
                    existingProfile.ConsentAcceptedAt = existingProfile.ConsentAcceptedAt ?? now;
                    existingProfile.ConsentVersion = consentVersion;
                    existingProfile.RegisteredAt = now;
                    existingProfile.LastVerifiedAt = now;
                    existingProfile.ReRegistrationRequestedAt = isReRegistration ? now : existingProfile.ReRegistrationRequestedAt;
                    existingProfile.ReRegistrationRequestedBy = isReRegistration ? actor : existingProfile.ReRegistrationRequestedBy;
                    existingProfile.RevokedAt = null;
                    existingProfile.RevokedBy = null;
                    existingProfile.RevocationReason = null;
                    existingProfile.ClearedAt = null;
                    existingProfile.ClearedBy = null;
                    existingProfile.ClearReason = null;
                    existingProfile.FailureCount = 0;
                    existingProfile.UpdatedAt = now;

                    // Ensure no duplicate legacy rows remain for the same employee and organization.
                    var duplicateRows = await _context.EmployeeFaceProfiles
                        .Where(p => p.EmployeeId == emp.Employee_Id &&
                                    p.Id != existingProfile.Id &&
                                    (p.OrganizationId == resolvedOrgId || p.OrganizationId == 0))
                        .ToListAsync(cancellationToken);

                    if (duplicateRows.Count > 0)
                    {
                        _context.EmployeeFaceProfiles.RemoveRange(duplicateRows);
                    }
                }

                if (session == null)
                {
                    session = new FaceVerificationSession
                    {
                        Id = Guid.NewGuid(),
                        EmployeeId = emp.Employee_Id,
                        OrganizationId = resolvedOrgId,
                        AwsSessionId = $"blink-{(isReRegistration ? "rereg" : "reg")}-{Guid.NewGuid():N}",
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

                await _context.SaveChangesAsync(cancellationToken);
            }
            catch
            {
                await TryDeleteS3ObjectAsync(profileKey, cancellationToken);
                throw;
            }

            // Only clean up the superseded S3 object AFTER database commit succeeds so failure keeps the previous valid profile intact.
            if (!string.IsNullOrWhiteSpace(oldKey) && !string.Equals(oldKey, profileKey, StringComparison.Ordinal))
            {
                _faceMatchingService.EvictRegisteredProfileCache(oldKey);
                await TryDeleteS3ObjectAsync(oldKey, cancellationToken);
            }

            await _faceAuditService.LogVerificationAttemptAsync(
                emp.Employee_Id,
                resolvedOrgId,
                session.Id,
                isReRegistration ? "ReRegistration" : "Registration",
                "Matched",
                session.LivenessConfidence,
                session.LivenessStatus,
                "DoubleBlinkCompleted",
                request.Reason?.Trim(),
                now,
                user,
                cancellationToken);

            await _auditLogService.LogUpdateAsync(
                module: "FaceIdentity",
                entityName: "EmployeeFaceProfile",
                entityId: emp.Employee_Id,
                description: $"{(isReRegistration ? "Face re-registration" : "Face registration")} completed for {emp.Employee_Id} ({emp.Name}) by {actor}.",
                newValues: new { EmployeeId = emp.Employee_Id, OrganizationId = resolvedOrgId, Status = "Active", RegisteredAt = now, Reason = request.Reason },
                user: user);

            return MapFaceIdentityDetail(emp, existingProfile, resolvedOrgId, includeRegisteredImageUrl: canViewRegisteredFaces);
        }

        public async Task<IReadOnlyList<FaceVerificationLogDto>> GetEmployeeFaceHistoryAsync(
            ClaimsPrincipal user,
            string employeeId,
            int limit = 50,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (orgId, adminIds) = await FaceRecognitionContextHelper.RequirePermissionTenantAsync(
                _context,
                _permissionService,
                user,
                ModuleViewVerificationHistory,
                "access",
                "You do not have permission to view employee face verification history.",
                cancellationToken);

            var (emp, resolvedOrgId) = await RequireTenantEmployeeAsync(user, orgId, adminIds, employeeId, cancellationToken);
            var boundedLimit = Math.Clamp(limit, 1, 200);

            var query = _context.FaceVerificationLogs
                .AsNoTracking()
                .Where(l => l.EmployeeId == emp.Employee_Id);

            if (resolvedOrgId > 0)
            {
                query = query.Where(l => l.OrganizationId == resolvedOrgId || l.OrganizationId == 0);
            }

            var logs = await query
                .OrderByDescending(l => l.CreatedAt)
                .Take(boundedLimit)
                .Select(l => new FaceVerificationLogDto
                {
                    Id = l.Id,
                    EmployeeId = l.EmployeeId,
                    EmployeeName = emp.Name,
                    VerificationSessionId = l.VerificationSessionId,
                    AttendanceType = l.AttendanceType,
                    MatchStatus = l.MatchStatus,
                    MatchScore = l.MatchScore,
                    LivenessStatus = l.LivenessStatus,
                    BlinkStatus = l.BlinkStatus,
                    FailureReason = l.FailureReason,
                    VerifiedAt = l.VerifiedAt,
                    CreatedAt = l.CreatedAt
                })
                .ToListAsync(cancellationToken);

            await _auditLogService.LogActionAsync(
                action: "FaceVerificationHistoryAccessed",
                module: "FaceIdentity",
                entityName: "FaceVerificationLog",
                entityId: emp.Employee_Id,
                description: $"Accessed face verification history for {emp.Employee_Id} ({emp.Name}).",
                newValues: new { EmployeeId = emp.Employee_Id, OrganizationId = resolvedOrgId, ResultCount = logs.Count },
                statusCode: 200,
                user: user);

            return logs;
        }

        public async Task<AttendanceFaceOverviewPagedDto> GetAttendanceFaceOverviewAsync(
            ClaimsPrincipal user,
            AttendanceFaceOverviewQueryDto query,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (orgId, adminIds) = await FaceRecognitionContextHelper.RequireHrAdminOrModuleTenantAsync(
                _context,
                _permissionService,
                user,
                "Attendance",
                "view",
                "You do not have permission to view Attendance Face Recognition records.",
                cancellationToken);

            query ??= new AttendanceFaceOverviewQueryDto();
            var targetDate = (query.Date ?? DateTime.UtcNow).Date;
            var nextDate = targetDate.AddDays(1);
            var pageNumber = Math.Max(1, query.PageNumber);
            var pageSize = Math.Clamp(query.PageSize <= 0 ? 10 : query.PageSize, 1, 50);

            var employeesQuery = CurrentUserHelper
                .FilterEmployeesByTenant(_context, orgId, adminIds)
                .AsNoTracking()
                .Where(e => e.Status != null && e.Status.Trim().ToLower() == "active");

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                employeesQuery = employeesQuery.Where(e =>
                    e.Employee_Id.ToLower().Contains(term) ||
                    e.Name.ToLower().Contains(term));
            }

            var totalCount = await employeesQuery.CountAsync(cancellationToken);
            var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)pageSize);
            if (pageNumber > totalPages)
            {
                pageNumber = totalPages;
            }

            if (totalCount == 0)
            {
                return new AttendanceFaceOverviewPagedDto
                {
                    Date = targetDate.ToString("yyyy-MM-dd"),
                    Items = Array.Empty<AttendanceFaceOverviewItemDto>(),
                    TotalCount = 0,
                    PageNumber = 1,
                    PageSize = pageSize,
                    TotalPages = 1
                };
            }

            var pageEmployees = await employeesQuery
                .OrderBy(e => e.Name)
                .ThenBy(e => e.Employee_Id)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .Select(e => new
                {
                    e.Employee_Id,
                    e.Name,
                    e.OrganizationId
                })
                .ToListAsync(cancellationToken);

            var pageEmployeeIds = pageEmployees.Select(e => e.Employee_Id).ToList();
            var orgByEmp = pageEmployees
                .GroupBy(e => e.Employee_Id.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().OrganizationId ?? orgId ?? 0, StringComparer.OrdinalIgnoreCase);

            var profilesByEmp = await LoadPreferredProfilesByEmployeeAsync(pageEmployeeIds, orgByEmp, cancellationToken);

            var attendanceRecords = await _context.Attendance
                .AsNoTracking()
                .Where(a =>
                    pageEmployeeIds.Contains(a.Employee_Id) &&
                    a.Attendance_Date >= targetDate &&
                    a.Attendance_Date < nextDate)
                .Select(a => new
                {
                    a.Id,
                    a.Employee_Id,
                    a.CheckInSelfieUrl,
                    a.CheckOutSelfieUrl
                })
                .ToListAsync(cancellationToken);

            var attendanceByEmp = attendanceRecords
                .GroupBy(a => a.Employee_Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderByDescending(x => x.Id).First(),
                    StringComparer.OrdinalIgnoreCase);

            var items = pageEmployees.Select(emp =>
            {
                profilesByEmp.TryGetValue(emp.Employee_Id.Trim(), out var profile);
                var hasValidFace = profile != null &&
                    IsActiveRegisteredProfile(profile.IsRegistered, profile.Status, profile.HasFaceKey);
                var registeredFaceKey = hasValidFace ? profile!.FaceReferenceKey : null;

                attendanceByEmp.TryGetValue(emp.Employee_Id, out var attendance);

                return new AttendanceFaceOverviewItemDto
                {
                    EmployeeId = emp.Employee_Id,
                    EmployeeName = emp.Name,
                    RegisteredFaceImageUrl = SafePresignUrl(registeredFaceKey),
                    CheckInImageUrl = SafePresignUrl(attendance?.CheckInSelfieUrl),
                    CheckOutImageUrl = SafePresignUrl(attendance?.CheckOutSelfieUrl)
                };
            }).ToList();

            return new AttendanceFaceOverviewPagedDto
            {
                Date = targetDate.ToString("yyyy-MM-dd"),
                Items = items,
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalPages = totalPages
            };
        }

        private string? SafePresignUrl(string? storageKey)
        {
            if (string.IsNullOrWhiteSpace(storageKey))
            {
                return null;
            }

            try
            {
                return _selfieStorageService.GetPresignedUrl(storageKey);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to generate presigned URL for face/selfie key {StorageKey}.", storageKey);
                return null;
            }
        }
    }
}
