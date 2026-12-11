using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services
{
    public class FaceAuditService : IFaceAuditService
    {
        private readonly AppDbContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IAuditLogService _auditLogService;
        private readonly IFaceVerificationSchemaInitializer _schemaInitializer;

        public FaceAuditService(
            AppDbContext context,
            IHttpContextAccessor httpContextAccessor,
            IAuditLogService auditLogService,
            IFaceVerificationSchemaInitializer schemaInitializer)
        {
            _context = context;
            _httpContextAccessor = httpContextAccessor;
            _auditLogService = auditLogService;
            _schemaInitializer = schemaInitializer;
        }

        public async Task LogVerificationAttemptAsync(
            string employeeId,
            int organizationId,
            Guid? verificationSessionId,
            string attendanceType,
            string matchStatus,
            decimal? matchScore,
            string livenessStatus,
            string blinkStatus,
            string? failureReason,
            DateTime? verifiedAt,
            ClaimsPrincipal? user = null,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var httpContext = _httpContextAccessor.HttpContext;
            var ipAddress = httpContext?.Request.Headers["X-Forwarded-For"].FirstOrDefault()
                ?? httpContext?.Connection.RemoteIpAddress?.ToString();
            var userAgent = httpContext?.Request.Headers["User-Agent"].ToString();
            if (userAgent?.Length > 500)
            {
                userAgent = userAgent[..500];
            }

            var safeFailure = failureReason?.Length > 500
                ? failureReason[..500]
                : failureReason;

            var logEntry = new FaceVerificationLog
            {
                EmployeeId = employeeId,
                OrganizationId = organizationId,
                VerificationSessionId = verificationSessionId,
                AttendanceType = attendanceType,
                MatchStatus = matchStatus,
                MatchScore = matchScore,
                LivenessStatus = livenessStatus,
                BlinkStatus = blinkStatus,
                FailureReason = safeFailure,
                IpAddress = ipAddress?.Length > 100 ? ipAddress[..100] : ipAddress,
                UserAgent = userAgent,
                VerifiedAt = verifiedAt,
                CreatedAt = DateTime.UtcNow
            };

            _context.FaceVerificationLogs.Add(logEntry);
            await _context.SaveChangesAsync(cancellationToken);

            var isSuccess = string.Equals(matchStatus, "Matched", StringComparison.OrdinalIgnoreCase)
                || (string.Equals(attendanceType, "Registration", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(livenessStatus, "Succeeded", StringComparison.OrdinalIgnoreCase)
                    && string.IsNullOrWhiteSpace(safeFailure));

            await _auditLogService.LogActionAsync(
                action: isSuccess ? "FaceVerificationSuccess" : "FaceVerificationAttempt",
                module: "FaceRecognition",
                entityName: "FaceVerificationSession",
                entityId: verificationSessionId?.ToString() ?? employeeId,
                description: $"Face {attendanceType} attempt for {employeeId}: Liveness={livenessStatus}, Match={matchStatus}, Blink={blinkStatus}",
                newValues: new
                {
                    EmployeeId = employeeId,
                    OrganizationId = organizationId,
                    AttendanceType = attendanceType,
                    LivenessStatus = livenessStatus,
                    MatchStatus = matchStatus,
                    MatchScore = matchScore,
                    BlinkStatus = blinkStatus,
                    FailureReason = safeFailure
                },
                statusCode: isSuccess ? 200 : 400,
                user: user);
        }

        public async Task<IReadOnlyList<FaceVerificationLogDto>> GetEmployeeHistoryAsync(
            ClaimsPrincipal user,
            int limit = 50,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (employee, orgId) = await FaceRecognitionContextHelper
                .RequireAuthenticatedEmployeeAsync(_context, user, cancellationToken);

            var boundedLimit = Math.Clamp(limit, 1, 200);

            return await _context.FaceVerificationLogs
                .AsNoTracking()
                .Where(l => l.EmployeeId == employee.Employee_Id && l.OrganizationId == orgId)
                .OrderByDescending(l => l.CreatedAt)
                .Take(boundedLimit)
                .Select(l => new FaceVerificationLogDto
                {
                    Id = l.Id,
                    EmployeeId = l.EmployeeId,
                    EmployeeName = employee.Name,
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
        }

        public async Task<IReadOnlyList<FaceVerificationLogDto>> GetAdminLogsAsync(
            ClaimsPrincipal user,
            string? employeeId = null,
            int limit = 100,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var (orgId, adminIds) = await FaceRecognitionContextHelper
                .RequireHrOrAdminTenantAsync(_context, user, cancellationToken);

            var allowedEmployees = await CurrentUserHelper
                .FilterEmployeesByTenant(_context, orgId, adminIds)
                .AsNoTracking()
                .Select(e => new { e.Employee_Id, e.Name })
                .ToListAsync(cancellationToken);

            var nameMap = allowedEmployees.ToDictionary(x => x.Employee_Id, x => x.Name, StringComparer.OrdinalIgnoreCase);
            var allowedIds = nameMap.Keys.ToList();

            if (!allowedIds.Any())
            {
                return Array.Empty<FaceVerificationLogDto>();
            }

            var query = _context.FaceVerificationLogs
                .AsNoTracking()
                .Where(l => allowedIds.Contains(l.EmployeeId));

            if (orgId.HasValue && orgId.Value > 0)
            {
                query = query.Where(l => l.OrganizationId == orgId.Value || l.OrganizationId == 0);
            }

            if (!string.IsNullOrWhiteSpace(employeeId))
            {
                var trimmedId = employeeId.Trim();
                query = query.Where(l => l.EmployeeId == trimmedId);
            }

            var boundedLimit = Math.Clamp(limit, 1, 500);

            var rows = await query
                .OrderByDescending(l => l.CreatedAt)
                .Take(boundedLimit)
                .ToListAsync(cancellationToken);

            return rows.Select(l => new FaceVerificationLogDto
            {
                Id = l.Id,
                EmployeeId = l.EmployeeId,
                EmployeeName = nameMap.TryGetValue(l.EmployeeId, out var name) ? name : l.EmployeeId,
                VerificationSessionId = l.VerificationSessionId,
                AttendanceType = l.AttendanceType,
                MatchStatus = l.MatchStatus,
                MatchScore = l.MatchScore,
                LivenessStatus = l.LivenessStatus,
                BlinkStatus = l.BlinkStatus,
                FailureReason = l.FailureReason,
                VerifiedAt = l.VerifiedAt,
                CreatedAt = l.CreatedAt
            }).ToList();
        }

        public async Task<IReadOnlyList<FaceVerificationLogDto>> GetEmployeeHistoryForIdentityAsync(
            ClaimsPrincipal user,
            string employeeId,
            int limit = 30,
            CancellationToken cancellationToken = default)
        {
            await _schemaInitializer.EnsureSchemaAsync(cancellationToken);

            var trimmedId = employeeId?.Trim();
            if (string.IsNullOrWhiteSpace(trimmedId))
            {
                throw new FaceVerificationException(400, "EMPLOYEE_ID_REQUIRED", "EmployeeId is required.");
            }

            var (orgId, adminIds) = await CurrentUserHelper.GetTenantContextAsync(_context, user);
            var targetEmployee = await CurrentUserHelper
                .FilterEmployeesByTenant(_context, orgId, adminIds)
                .AsNoTracking()
                .Where(e => e.Employee_Id == trimmedId)
                .Select(e => new { e.Employee_Id, e.Name, e.OrganizationId })
                .FirstOrDefaultAsync(cancellationToken);

            if (targetEmployee == null)
            {
                throw new FaceVerificationException(404, "EMPLOYEE_NOT_FOUND", "Employee was not found in your organization.");
            }

            var targetOrgId = targetEmployee.OrganizationId ?? orgId ?? 0;
            var boundedLimit = Math.Clamp(limit, 1, 200);

            var rows = await _context.FaceVerificationLogs
                .AsNoTracking()
                .Where(l => l.EmployeeId == targetEmployee.Employee_Id && (l.OrganizationId == targetOrgId || l.OrganizationId == 0))
                .OrderByDescending(l => l.CreatedAt)
                .Take(boundedLimit)
                .ToListAsync(cancellationToken);

            return rows.Select(l => new FaceVerificationLogDto
            {
                Id = l.Id,
                EmployeeId = l.EmployeeId,
                EmployeeName = targetEmployee.Name,
                VerificationSessionId = l.VerificationSessionId,
                AttendanceType = l.AttendanceType,
                MatchStatus = l.MatchStatus,
                MatchScore = l.MatchScore,
                LivenessStatus = l.LivenessStatus,
                BlinkStatus = l.BlinkStatus,
                FailureReason = l.FailureReason,
                VerifiedAt = l.VerifiedAt,
                CreatedAt = l.CreatedAt
            }).ToList();
        }
    }
}
