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

            // Module 81: Organization-wide Face Identity attendance enforcement.
            const int faceIdentityModuleId = 81;

            var isFaceVerificationRequired = await (
                from permission in _context.AdminPermissions.AsNoTracking()
                join admin in _context.Admins.AsNoTracking()
                    on permission.AdminId equals admin.Id
                where admin.OrganizationId == orgId
                      && permission.ModuleId == faceIdentityModuleId
                      && permission.CanAccess
                select permission.AdminId
            ).AnyAsync(cancellationToken);

            var profile = await _context.EmployeeFaceProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    p => p.EmployeeId == employee.Employee_Id
                         && p.OrganizationId == orgId,
                    cancellationToken);

            return MapStatusDto(
                profile,
                isFaceVerificationRequired: isFaceVerificationRequired);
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

            var connection = _context.Database.GetDbConnection();

            await _context.Database.OpenConnectionAsync(cancellationToken);

            string databaseName;
            string serverName;

            try
            {
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT DATABASE(), @@hostname";

                using var reader = await command.ExecuteReaderAsync(cancellationToken);

                await reader.ReadAsync(cancellationToken);

                databaseName = reader.IsDBNull(0) ? "NULL" : reader.GetString(0);
                serverName = reader.IsDBNull(1) ? "NULL" : reader.GetString(1);
            }
            finally
            {
                await _context.Database.CloseConnectionAsync();
            }

            _logger.LogWarning(
                "FACE REGISTRATION DB CHECK: EmployeeId={EmployeeId}, OrganizationId={OrganizationId}, Database={Database}, Server={Server}",
                employee.Employee_Id,
                orgId,
                databaseName,
                serverName);

            var savedEntries = await _context.SaveChangesAsync(cancellationToken);

            _logger.LogWarning(
                "FACE REGISTRATION SAVE CHECK: EmployeeId={EmployeeId}, Database={Database}, SavedEntries={SavedEntries}",
                employee.Employee_Id,
                databaseName,
                savedEntries);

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

            var (orgId, adminIds) = await CurrentUserHelper
                .GetTenantContextAsync(_context, user);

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
                var registeredKey = profile != null &&
                    !string.Equals(profile.Status, "Revoked", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(profile.FaceReferenceKey)
                    ? profile.FaceReferenceKey
                    : null;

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
                    RevocationReason = profile?.RevocationReason,
                    RegisteredFaceImageUrl = ResolveImageUrlOrPresigned(registeredKey)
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

        public async Task<FaceIdentitySummaryDto> GetFaceIdentitySummaryAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (_, rows) = await LoadTenantEmployeeFaceRowsAsync(user, cancellationToken);

            var registered = 0;
            var notRegistered = 0;
            var needsReReg = 0;

            foreach (var (_, profile) in rows)
            {
                var status = ResolveFaceIdentityDisplayStatus(profile);
                if (status == "Needs Re-registration")
                {
                    needsReReg++;
                }
                else if (status == "Registered")
                {
                    registered++;
                }
                else
                {
                    notRegistered++;
                }
            }

            return new FaceIdentitySummaryDto
            {
                TotalEmployees = rows.Count,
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

            var (_, rows) = await LoadTenantEmployeeFaceRowsAsync(user, cancellationToken);

            var departments = rows
                .Select(x => x.Employee.Department?.Trim())
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .Select(d => d!)
                .ToList();

            IEnumerable<(Employee Employee, EmployeeFaceProfile? Profile)> filtered = rows;

            if (!string.IsNullOrWhiteSpace(query?.Search))
            {
                var term = query.Search.Trim();
                filtered = filtered.Where(x =>
                    x.Employee.Employee_Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Employee.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(x.Employee.Department) &&
                     x.Employee.Department.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }

            if (!string.IsNullOrWhiteSpace(query?.EmployeeId))
            {
                var empIdTerm = query.EmployeeId.Trim();
                filtered = filtered.Where(x =>
                    x.Employee.Employee_Id.Contains(empIdTerm, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(query?.EmployeeName))
            {
                var empNameTerm = query.EmployeeName.Trim();
                filtered = filtered.Where(x =>
                    x.Employee.Name.Contains(empNameTerm, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(query?.Department))
            {
                var deptTerm = query.Department.Trim();
                filtered = filtered.Where(x =>
                    string.Equals(x.Employee.Department?.Trim(), deptTerm, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(query?.Status) &&
                !string.Equals(query.Status.Trim(), "All", StringComparison.OrdinalIgnoreCase))
            {
                var statusTerm = query.Status.Trim();
                filtered = filtered.Where(x =>
                    string.Equals(ResolveFaceIdentityDisplayStatus(x.Profile), statusTerm, StringComparison.OrdinalIgnoreCase));
            }

            var filteredList = filtered.ToList();
            var pageSize = Math.Clamp(query?.PageSize ?? 10, 1, 100);
            var totalCount = filteredList.Count;
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
            var pageNumber = Math.Clamp(query?.PageNumber ?? 1, 1, totalPages);

            var pagedRows = filteredList
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .Select((entry, idx) => MapListItemDto(entry.Employee, entry.Profile, ((pageNumber - 1) * pageSize) + idx + 1, includeImageUrl: true))
                .ToList();

            return new FaceIdentityPagedResponseDto
            {
                Items = pagedRows,
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalPages = totalPages,
                Departments = departments
            };
        }

        public async Task<FaceIdentityDetailDto> GetFaceIdentityDetailAsync(
            ClaimsPrincipal user,
            string employeeId,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var trimmedId = employeeId?.Trim();
            if (string.IsNullOrWhiteSpace(trimmedId))
            {
                throw new FaceVerificationException(400, "EMPLOYEE_ID_REQUIRED", "EmployeeId is required.");
            }

            var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
            var emp = await CurrentUserHelper
                .FilterEmployeesByTenant(_context, orgId, adminIds)
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Employee_Id == trimmedId, cancellationToken)
                ?? throw new FaceVerificationException(404, "EMPLOYEE_NOT_FOUND", "Employee was not found in your organization.");

            var profile = await _context.EmployeeFaceProfiles
                .AsNoTracking()
                .Where(p => p.EmployeeId == emp.Employee_Id)
                .OrderByDescending(p => p.UpdatedAt)
                .FirstOrDefaultAsync(cancellationToken);

            var baseDto = MapListItemDto(emp, profile, 1, includeImageUrl: true);

            return new FaceIdentityDetailDto
            {
                SerialNumber = baseDto.SerialNumber,
                EmployeeId = baseDto.EmployeeId,
                EmployeeName = baseDto.EmployeeName,
                Department = baseDto.Department,
                RoleName = baseDto.RoleName,
                OrganizationId = baseDto.OrganizationId,
                Status = baseDto.Status,
                RegistrationStatus = baseDto.RegistrationStatus,
                RawStatus = baseDto.RawStatus,
                IsRegistered = baseDto.IsRegistered,
                HasRegisteredFace = baseDto.HasRegisteredFace,
                FaceReferenceKey = baseDto.FaceReferenceKey,
                RegisteredFaceImageUrl = baseDto.RegisteredFaceImageUrl,
                RegisteredAt = baseDto.RegisteredAt,
                RegistrationDate = baseDto.RegistrationDate,
                LastVerifiedAt = baseDto.LastVerifiedAt,
                ClearedAt = baseDto.ClearedAt,
                RevokedAt = baseDto.RevokedAt,
                FailureCount = baseDto.FailureCount,
                AllowAlternativeAttendance = baseDto.AllowAlternativeAttendance,
                ConsentAcceptedAt = profile?.ConsentAcceptedAt,
                ConsentVersion = profile?.ConsentVersion,
                ReRegistrationRequestedAt = profile?.ReRegistrationRequestedAt,
                ReRegistrationRequestedBy = profile?.ReRegistrationRequestedBy,
                UpdatedAt = profile?.UpdatedAt
            };
        }

        public async Task<FaceIdentityImageResponseDto> GetRegisteredFaceImageAsync(
            ClaimsPrincipal user,
            string employeeId,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var trimmedId = employeeId?.Trim();
            if (string.IsNullOrWhiteSpace(trimmedId))
            {
                throw new FaceVerificationException(400, "EMPLOYEE_ID_REQUIRED", "EmployeeId is required.");
            }

            var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
            var emp = await CurrentUserHelper
                .FilterEmployeesByTenant(_context, orgId, adminIds)
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Employee_Id == trimmedId, cancellationToken)
                ?? throw new FaceVerificationException(404, "EMPLOYEE_NOT_FOUND", "Employee was not found in your organization.");

            var profile = await _context.EmployeeFaceProfiles
                .AsNoTracking()
                .Where(p => p.EmployeeId == emp.Employee_Id)
                .OrderByDescending(p => p.UpdatedAt)
                .FirstOrDefaultAsync(cancellationToken);

            var hasFace = profile != null &&
                !string.Equals(profile.Status, "Revoked", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(profile.FaceReferenceKey);
            const int expiresInSeconds = 600;
            var imageUrl = hasFace
                ? TryCreatePresignedFaceUrl(profile!.FaceReferenceKey, expiresInSeconds)
                : null;

            return new FaceIdentityImageResponseDto
            {
                EmployeeId = emp.Employee_Id,
                HasRegisteredFace = hasFace && !string.IsNullOrWhiteSpace(imageUrl),
                ImageUrl = imageUrl,
                ExpiresInSeconds = expiresInSeconds
            };
        }

        public async Task<FaceStatusResponseDto> RegisterOrReRegisterEmployeeAsync(
            ClaimsPrincipal user,
            string employeeId,
            ReRegisterEmployeeFaceRequest request,
            bool isReRegistration,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var trimmedId = employeeId?.Trim();
            if (string.IsNullOrWhiteSpace(trimmedId))
            {
                throw new FaceVerificationException(400, "EMPLOYEE_ID_REQUIRED", "EmployeeId is required.");
            }

            if (!request.ConsentAccepted)
            {
                throw new FaceVerificationException(
                    400,
                    "CONSENT_REQUIRED",
                    "Biometric consent must be accepted before registering face identity.");
            }

            var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
            var emp = await CurrentUserHelper
                .FilterEmployeesByTenant(_context, orgId, adminIds)
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Employee_Id == trimmedId, cancellationToken)
                ?? throw new FaceVerificationException(404, "EMPLOYEE_NOT_FOUND", "Employee was not found in your organization.");

            var targetOrgId = emp.OrganizationId ?? orgId ?? 0;

            if (request.ApprovedImage == null || request.ApprovedImage.Length == 0)
            {
                throw new FaceVerificationException(
                    400,
                    "FACE_IMAGE_REQUIRED",
                    "A captured face image is required.");
            }

            if (!request.BlinkVerified || request.BlinkCount < 2)
            {
                throw new FaceVerificationException(
                    400,
                    "BLINK_CHALLENGE_REQUIRED",
                    "Please complete the double-blink verification check first.");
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

            byte[] referenceBytes;
            using (var ms = new MemoryStream())
            {
                await request.ApprovedImage.CopyToAsync(ms, cancellationToken);
                referenceBytes = ms.ToArray();
            }

            FaceQualityValidationResult qualityResult;
            try
            {
                qualityResult = await _faceMatchingService.ValidateSingleFaceImageAsync(referenceBytes, cancellationToken);
            }
            catch (AmazonRekognitionException ex)
            {
                _logger.LogError(ex, "AWS Rekognition unavailable during admin-assisted face registration for {EmployeeId}.", emp.Employee_Id);
                throw new FaceVerificationException(
                    503,
                    "AWS_SERVICE_UNAVAILABLE",
                    "Face verification service is temporarily unavailable. Please try again.");
            }

            if (!qualityResult.IsValid)
            {
                await _faceAuditService.LogVerificationAttemptAsync(
                    emp.Employee_Id,
                    targetOrgId,
                    null,
                    "Registration",
                    "Error",
                    null,
                    "BlinkVerified",
                    "DoubleBlinkCompleted",
                    qualityResult.FailureReason,
                    null,
                    user,
                    cancellationToken);

                throw new FaceVerificationException(
                    400,
                    qualityResult.FailureReason ?? "INVALID_FACE_IMAGE",
                    qualityResult.UserMessage);
            }

            var bucketName = GetBucketName();
            var safeEmpId = FaceRecognitionContextHelper.SanitizeEmployeeKeySegment(emp.Employee_Id);
            var profileKey = $"face-profiles/{targetOrgId}/{safeEmpId}/reference-{Guid.NewGuid():N}.jpg";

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

            var now = DateTime.UtcNow;
            var existingProfile = await _context.EmployeeFaceProfiles
                .FirstOrDefaultAsync(
                    p => p.EmployeeId == emp.Employee_Id && p.OrganizationId == targetOrgId,
                    cancellationToken);

            var oldKey = existingProfile?.FaceReferenceKey;

            if (existingProfile == null)
            {
                existingProfile = new EmployeeFaceProfile
                {
                    EmployeeId = emp.Employee_Id,
                    OrganizationId = targetOrgId,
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

            await _context.SaveChangesAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(oldKey) && !string.Equals(oldKey, profileKey, StringComparison.Ordinal))
            {
                _faceMatchingService.EvictRegisteredProfileCache(oldKey);
                await TryDeleteS3ObjectAsync(oldKey, cancellationToken);
            }

            await _faceAuditService.LogVerificationAttemptAsync(
                emp.Employee_Id,
                targetOrgId,
                null,
                "Registration",
                "Matched",
                null,
                "BlinkVerified",
                "DoubleBlinkCompleted",
                null,
                now,
                user,
                cancellationToken);

            var actionLabel = isReRegistration ? "re-registered" : "registered";
            await _auditLogService.LogUpdateAsync(
                module: "FaceRecognition",
                entityName: "EmployeeFaceProfile",
                entityId: emp.Employee_Id,
                description: $"Face identity {actionLabel} for {emp.Employee_Id}. Reason: {request.Reason ?? "Face Identity Management"}",
                newValues: new { emp.Employee_Id, Status = existingProfile.Status, RegisteredAt = existingProfile.RegisteredAt, request.Reason },
                user: user);

            return MapStatusDto(
                existingProfile,
                isReRegistration
                    ? "Employee face re-registered successfully."
                    : "Employee face registered successfully.");
        }


        public async Task<FaceIdentityDetailDto> RegisterEmployeeFaceAsync(
    ClaimsPrincipal user,
    string employeeId,
    ReRegisterEmployeeFaceRequest request,
    CancellationToken cancellationToken = default)
        {
            await RegisterOrReRegisterEmployeeAsync(
                user,
                employeeId,
                request,
                false,
                cancellationToken);

            return await GetFaceIdentityDetailAsync(user, employeeId, cancellationToken);
        }

        public async Task<FaceIdentityDetailDto> ReRegisterEmployeeFaceAsync(
            ClaimsPrincipal user,
            string employeeId,
            ReRegisterEmployeeFaceRequest request,
            CancellationToken cancellationToken = default)
        {
            await RegisterOrReRegisterEmployeeAsync(
                user,
                employeeId,
                request,
                true,
                cancellationToken);

            return await GetFaceIdentityDetailAsync(user, employeeId, cancellationToken);
        }
        public async Task<IReadOnlyList<FaceVerificationLogDto>> GetEmployeeFaceHistoryAsync(
    ClaimsPrincipal user,
    string employeeId,
    int limit = 50,
    CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(employeeId))
            {
                throw new ArgumentException(
                    "Employee ID is required.",
                    nameof(employeeId));
            }

            return await _faceAuditService.GetAdminLogsAsync(
                user,
                employeeId.Trim(),
                limit,
                cancellationToken);
        }
        public Task<AttendanceFaceOverviewPagedDto> GetAttendanceFaceOverviewAsync(
            ClaimsPrincipal user,
            AttendanceFaceOverviewQueryDto query,
            CancellationToken cancellationToken = default)
        {
            return GetAdminAttendanceOverviewAsync(user, query, cancellationToken);
        }


        public async Task<AttendanceFaceOverviewPagedDto> GetAdminAttendanceOverviewAsync(
            ClaimsPrincipal user,
            AttendanceFaceOverviewQueryDto query,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (_, rows) = await LoadTenantEmployeeFaceRowsAsync(user, cancellationToken);

            var departments = rows
                .Select(x => x.Employee.Department?.Trim())
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .Select(d => d!)
                .ToList();

            var targetDate = (query?.Date ?? DateTime.UtcNow.AddMinutes(330)).Date;
            var nextDate = targetDate.AddDays(1);

            IEnumerable<(Employee Employee, EmployeeFaceProfile? Profile)> filtered = rows;

            if (!string.IsNullOrWhiteSpace(query?.Search))
            {
                var term = query.Search.Trim();
                filtered = filtered.Where(x =>
                    x.Employee.Employee_Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Employee.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(x.Employee.Department) &&
                     x.Employee.Department.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }

            if (!string.IsNullOrWhiteSpace(query?.Department))
            {
                var deptTerm = query.Department.Trim();
                filtered = filtered.Where(x =>
                    string.Equals(x.Employee.Department?.Trim(), deptTerm, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(query?.Status) &&
                !string.Equals(query.Status.Trim(), "All", StringComparison.OrdinalIgnoreCase))
            {
                var statusTerm = query.Status.Trim();
                filtered = filtered.Where(x =>
                    string.Equals(x.Profile?.Status ?? "Pending", statusTerm, StringComparison.OrdinalIgnoreCase));
            }

            var filteredList = filtered.ToList();
            var pageSize = Math.Clamp(query?.PageSize ?? 20, 1, 100);
            var totalCount = filteredList.Count;
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
            var pageNumber = Math.Clamp(query?.PageNumber ?? 1, 1, totalPages);

            var pagedRows = filteredList
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            var pagedEmployeeIds = pagedRows
                .Select(x => x.Employee.Employee_Id)
                .ToList();

            var attendanceByEmp = pagedEmployeeIds.Any()
                ? (await _context.Attendance
                    .AsNoTracking()
                    .Where(a =>
                        pagedEmployeeIds.Contains(a.Employee_Id) &&
                        a.Attendance_Date >= targetDate &&
                        a.Attendance_Date < nextDate)
                    .ToListAsync(cancellationToken))
                    .GroupBy(a => a.Employee_Id, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        g => g.Key,
                        g => g.OrderByDescending(a => a.Check_In ?? a.Attendance_Date).ThenByDescending(a => a.Id).First(),
                        StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, Attendance>(StringComparer.OrdinalIgnoreCase);

            var items = pagedRows.Select(entry =>
            {
                var (emp, profile) = entry;
                attendanceByEmp.TryGetValue(emp.Employee_Id, out var att);

                var registeredKey = profile != null &&
                    !string.Equals(profile.Status, "Revoked", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(profile.FaceReferenceKey)
                    ? profile.FaceReferenceKey
                    : null;

                return new AttendanceFaceOverviewItemDto
                {
                    EmployeeId = emp.Employee_Id,
                    EmployeeName = emp.Name,
                    Department = emp.Department,
                    Status = profile?.Status ?? "Pending",
                    AttendanceStatus = att?.Status,
                    RegisteredFaceImageUrl = ResolveImageUrlOrPresigned(registeredKey),
                    CheckInImageUrl = ResolveImageUrlOrPresigned(att?.CheckInSelfieUrl),
                    CheckOutImageUrl = ResolveImageUrlOrPresigned(att?.CheckOutSelfieUrl),
                    CheckInTime = att?.Check_In != null
                        ? DateTime.SpecifyKind(att.Check_In.Value.AddMinutes(330), DateTimeKind.Unspecified)
                        : null,
                    CheckOutTime = att?.Check_Out != null
                        ? DateTime.SpecifyKind(att.Check_Out.Value.AddMinutes(330), DateTimeKind.Unspecified)
                        : null,
                    RegisteredAt = profile?.RegisteredAt,
                    LastVerifiedAt = profile?.LastVerifiedAt,
                    FailureCount = profile?.FailureCount ?? 0,
                    AllowAlternativeAttendance = profile?.AllowAlternativeAttendance ?? false,
                    AlternativeAttendanceReason = profile?.AlternativeAttendanceReason
                };
            }).ToList();

            return new AttendanceFaceOverviewPagedDto
            {
                Date = targetDate.ToString("yyyy-MM-dd"),
                Items = items,
                Departments = departments,
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalPages = totalPages
            };
        }

        private string? ResolveImageUrlOrPresigned(string? keyOrUrl, int expiresInSeconds = 600)
        {
            if (string.IsNullOrWhiteSpace(keyOrUrl))
            {
                return null;
            }

            var trimmed = keyOrUrl.Trim();
            if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("/", StringComparison.Ordinal))
            {
                return trimmed;
            }

            return TryCreatePresignedFaceUrl(trimmed, expiresInSeconds);
        }

        private async Task<(int? OrgId, List<(Employee Employee, EmployeeFaceProfile? Profile)> Rows)> LoadTenantEmployeeFaceRowsAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken)
        {
            var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);

            var employees = await CurrentUserHelper
                .FilterEmployeesByTenant(_context, orgId, adminIds)
                .AsNoTracking()
                .Where(e => e.Status != null && e.Status.Trim().ToLower() == "active")
                .OrderBy(e => e.Name)
                .ToListAsync(cancellationToken);

            var empIds = employees.Select(e => e.Employee_Id).ToList();
            var profiles = empIds.Any()
                ? await _context.EmployeeFaceProfiles
                    .AsNoTracking()
                    .Where(p => empIds.Contains(p.EmployeeId))
                    .ToListAsync(cancellationToken)
                : new List<EmployeeFaceProfile>();

            var profileByEmp = profiles
                .GroupBy(p => p.EmployeeId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderByDescending(x => x.UpdatedAt).First(),
                    StringComparer.OrdinalIgnoreCase);

            var rows = employees
                .Select(emp => (emp, profileByEmp.TryGetValue(emp.Employee_Id, out var profile) ? profile : null))
                .ToList();

            return (orgId, rows);
        }

        private static string ResolveFaceIdentityDisplayStatus(EmployeeFaceProfile? profile)
        {
            if (profile != null && string.Equals(profile.Status, "ReRegistrationRequired", StringComparison.OrdinalIgnoreCase))
            {
                return "Needs Re-registration";
            }

            if (profile != null &&
                profile.IsRegistered &&
                string.Equals(profile.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                return "Registered";
            }

            return "Not Registered";
        }

        private FaceIdentityListItemDto MapListItemDto(
            Employee emp,
            EmployeeFaceProfile? profile,
            int serialNumber,
            bool includeImageUrl)
        {
            var displayStatus = ResolveFaceIdentityDisplayStatus(profile);
            var hasFace = profile != null &&
                profile.IsRegistered &&
                !string.IsNullOrWhiteSpace(profile.FaceReferenceKey);

            return new FaceIdentityListItemDto
            {
                SerialNumber = serialNumber,
                EmployeeId = emp.Employee_Id,
                EmployeeName = emp.Name,
                Department = emp.Department,
                RoleName = emp.RoleName,
                OrganizationId = emp.OrganizationId ?? 0,
                Status = displayStatus,
                RegistrationStatus = displayStatus,
                RawStatus = profile?.Status ?? "Pending",
                IsRegistered = displayStatus == "Registered",
                HasRegisteredFace = hasFace,
                FaceReferenceKey = hasFace ? profile!.FaceReferenceKey : null,
                RegisteredFaceImageUrl = includeImageUrl && hasFace
                    ? TryCreatePresignedFaceUrl(profile!.FaceReferenceKey)
                    : null,
                RegisteredAt = profile?.RegisteredAt,
                RegistrationDate = profile?.RegisteredAt,
                LastVerifiedAt = profile?.LastVerifiedAt,
                ClearedAt = null,
                RevokedAt = profile?.RevokedAt,
                FailureCount = profile?.FailureCount ?? 0,
                AllowAlternativeAttendance = profile?.AllowAlternativeAttendance ?? false
            };
        }

        private string? TryCreatePresignedFaceUrl(string? faceReferenceKey, int expiresInSeconds = 600)
        {
            if (string.IsNullOrWhiteSpace(faceReferenceKey))
            {
                return null;
            }

            var bucketName = _configuration["AWS:S3:BucketName"];
            if (string.IsNullOrWhiteSpace(bucketName))
            {
                return null;
            }

            var cleanKey = faceReferenceKey.Trim().TrimStart('/');
            try
            {
                return _s3Client.GetPreSignedURL(new GetPreSignedUrlRequest
                {
                    BucketName = bucketName,
                    Key = cleanKey,
                    Verb = HttpVerb.GET,
                    Expires = DateTime.UtcNow.AddSeconds(expiresInSeconds)
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to generate presigned URL for face reference key {Key}; falling back to direct S3 URL.", cleanKey);
                var region = _configuration["AWS:S3:Region"];
                if (string.IsNullOrWhiteSpace(region))
                {
                    region = "ap-south-2";
                }
                return $"https://{bucketName}.s3.{region}.amazonaws.com/{cleanKey}";
            }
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

        private static FaceStatusResponseDto MapStatusDto(
            EmployeeFaceProfile? profile,
            string? message = null,
            bool isFaceVerificationRequired = false)
        {
            if (profile == null)
            {
                return new FaceStatusResponseDto
                {
                    IsRegistered = false,
                    IsFaceVerificationRequired = isFaceVerificationRequired,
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
                IsFaceVerificationRequired = isFaceVerificationRequired,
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
