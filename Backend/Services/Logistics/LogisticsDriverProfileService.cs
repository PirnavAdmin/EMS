using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public sealed class LogisticsDriverProfileService : LogisticsServiceBase, ILogisticsDriverProfileService
    {
        private static readonly string[] AllowedStatuses = { "Active", "Inactive", "Suspended" };

        private readonly LogisticsOpsDbContext _logisticsDb;
        private readonly AppDbContext _hrmsDb;

        public LogisticsDriverProfileService(
            LogisticsOpsDbContext logisticsDb,
            AppDbContext hrmsDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
            _hrmsDb = hrmsDb;
        }

        public async Task<LogisticsPagedResult<LogisticsDriverProfile>> GetAllAsync(
            int page = 1,
            int pageSize = 20,
            string? search = null,
            string? status = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query = _logisticsDb.DriverProfiles
                .AsNoTracking()
                .Where(d => d.OrganizationId == tenant.OrganizationId && !d.IsDeleted);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(d =>
                    d.DriverCode.ToLower().Contains(term) ||
                    (d.BadgeNumber != null && d.BadgeNumber.ToLower().Contains(term)) ||
                    (d.HrmsEmployeeId != null && d.HrmsEmployeeId.ToLower().Contains(term)));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim().ToLower();
                query = query.Where(d => d.OperationalStatus.ToLower() == s);
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderBy(d => d.DriverCode)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<LogisticsDriverProfile>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        public async Task<LogisticsDriverProfile?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await _logisticsDb.DriverProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.OrganizationId == tenant.OrganizationId && d.Id == id && !d.IsDeleted, cancellationToken);
        }

        public async Task<LogisticsDriverProfile> CreateAsync(CreateLogisticsDriverProfileDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            var driverCode = dto.DriverCode.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(driverCode))
            {
                throw new ArgumentException("DriverCode is required.");
            }

            var normalizedStatus = NormalizeStatus(dto.OperationalStatus);

            var codeExists = await _logisticsDb.DriverProfiles
                .AnyAsync(d => d.OrganizationId == tenant.OrganizationId && d.DriverCode == driverCode, cancellationToken);
            if (codeExists)
            {
                throw new InvalidOperationException($"DriverCode '{driverCode}' already exists in this organization.");
            }

            string? hrmsEmployeeId = null;
            string fullName;

            if (dto.IsExternalDriver)
            {
                if (!string.IsNullOrWhiteSpace(dto.HrmsEmployeeId))
                {
                    throw new ArgumentException("External drivers must not specify HrmsEmployeeId.");
                }

                if (string.IsNullOrWhiteSpace(dto.FullName))
                {
                    throw new ArgumentException("FullName is required for external drivers.");
                }

                fullName = dto.FullName.Trim();
            }
            else
            {
                if (string.IsNullOrWhiteSpace(dto.HrmsEmployeeId))
                {
                    throw new ArgumentException("HrmsEmployeeId is required for HRMS-linked drivers.");
                }

                hrmsEmployeeId = dto.HrmsEmployeeId.Trim();

                var employee = await _hrmsDb.Employees
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e =>
                        e.Employee_Id == hrmsEmployeeId &&
                        (!e.OrganizationId.HasValue || e.OrganizationId.Value == tenant.OrganizationId),
                        cancellationToken);

                if (employee == null)
                {
                    throw new InvalidOperationException($"HRMS Employee '{hrmsEmployeeId}' was not found in this organization.");
                }

                if (!string.Equals(employee.Status?.Trim(), "Active", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"HRMS Employee '{hrmsEmployeeId}' is not Active.");
                }

                var empAlreadyLinked = await _logisticsDb.DriverProfiles
                    .AnyAsync(d => d.OrganizationId == tenant.OrganizationId && d.HrmsEmployeeId == hrmsEmployeeId, cancellationToken);
                if (empAlreadyLinked)
                {
                    throw new InvalidOperationException($"HRMS Employee '{hrmsEmployeeId}' already has a Logistics driver profile.");
                }

                fullName = string.IsNullOrWhiteSpace(dto.FullName) ? employee.Name.Trim() : dto.FullName.Trim();
            }

            var entity = new LogisticsDriverProfile
            {
                OrganizationId = tenant.OrganizationId,
                DriverCode = driverCode,
                IsExternalDriver = dto.IsExternalDriver,
                HrmsEmployeeId = hrmsEmployeeId,
                FullName = fullName,
                PhoneNumber = dto.PhoneNumber.Trim(),
                Email = string.IsNullOrWhiteSpace(dto.Email) ? null : dto.Email.Trim(),
                LicenseNumber = dto.LicenseNumber.Trim().ToUpperInvariant(),
                LicenseType = string.IsNullOrWhiteSpace(dto.LicenseType) ? null : dto.LicenseType.Trim(),
                LicenseExpiryDate = dto.LicenseExpiryDate,
                EmergencyContactName = string.IsNullOrWhiteSpace(dto.EmergencyContactName) ? null : dto.EmergencyContactName.Trim(),
                EmergencyContactPhone = string.IsNullOrWhiteSpace(dto.EmergencyContactPhone) ? null : dto.EmergencyContactPhone.Trim(),
                OperationalStatus = normalizedStatus,
                // External driver auth is disabled until an approved authentication design is implemented.
                CanAuthenticate = false,
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier()
            };

            _logisticsDb.DriverProfiles.Add(entity);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return entity;
        }

        public async Task<LogisticsDriverProfile?> UpdateAsync(int id, UpdateLogisticsDriverProfileDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var entity = await _logisticsDb.DriverProfiles
                .FirstOrDefaultAsync(d => d.OrganizationId == tenant.OrganizationId && d.Id == id && !d.IsDeleted, cancellationToken);

            if (entity == null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(dto.FullName))
            {
                entity.FullName = dto.FullName.Trim();
            }

            entity.PhoneNumber = dto.PhoneNumber.Trim();
            entity.Email = string.IsNullOrWhiteSpace(dto.Email) ? null : dto.Email.Trim();
            entity.LicenseNumber = dto.LicenseNumber.Trim().ToUpperInvariant();
            entity.LicenseType = string.IsNullOrWhiteSpace(dto.LicenseType) ? null : dto.LicenseType.Trim();
            entity.LicenseExpiryDate = dto.LicenseExpiryDate;
            entity.EmergencyContactName = string.IsNullOrWhiteSpace(dto.EmergencyContactName) ? null : dto.EmergencyContactName.Trim();
            entity.EmergencyContactPhone = string.IsNullOrWhiteSpace(dto.EmergencyContactPhone) ? null : dto.EmergencyContactPhone.Trim();
            entity.OperationalStatus = NormalizeStatus(dto.OperationalStatus);
            entity.UpdatedAtUtc = DateTime.UtcNow;
            entity.UpdatedBy = GetCurrentActorIdentifier();

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return entity;
        }

        public async Task<bool> SoftDeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var entity = await _logisticsDb.DriverProfiles
                .FirstOrDefaultAsync(d => d.OrganizationId == tenant.OrganizationId && d.Id == id && !d.IsDeleted, cancellationToken);

            if (entity == null)
            {
                return false;
            }

            entity.IsDeleted = true;
            entity.OperationalStatus = "Inactive";
            entity.CanAuthenticate = false;
            entity.UpdatedAtUtc = DateTime.UtcNow;
            entity.UpdatedBy = GetCurrentActorIdentifier();

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return true;
        }

        private static string NormalizeStatus(string? status)
        {
            var s = (status ?? "Active").Trim();
            var match = AllowedStatuses.FirstOrDefault(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase));
            if (match == null)
            {
                throw new ArgumentException($"Invalid driver operational status '{status}'. Allowed: {string.Join(", ", AllowedStatuses)}.");
            }

            return match;
        }
    }
}
