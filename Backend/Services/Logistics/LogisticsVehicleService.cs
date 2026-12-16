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
    public sealed class LogisticsVehicleService : LogisticsServiceBase, ILogisticsVehicleService
    {
        private static readonly string[] AllowedStatuses = { "Active", "Maintenance", "Inactive" };

        private readonly LogisticsOpsDbContext _logisticsDb;

        public LogisticsVehicleService(
            LogisticsOpsDbContext logisticsDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
        }

        public async Task<LogisticsPagedResult<LogisticsVehicle>> GetAllAsync(
            int page = 1,
            int pageSize = 20,
            string? search = null,
            string? status = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query = _logisticsDb.Vehicles
                .AsNoTracking()
                .Where(v => v.OrganizationId == tenant.OrganizationId && !v.IsDeleted);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(v =>
                    v.RegistrationNumber.ToLower().Contains(term) ||
                    v.VehicleCode.ToLower().Contains(term) ||
                    (v.Make != null && v.Make.ToLower().Contains(term)) ||
                    (v.Model != null && v.Model.ToLower().Contains(term)));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim().ToLower();
                query = query.Where(v => v.OperationalStatus.ToLower() == s);
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderBy(v => v.RegistrationNumber)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<LogisticsVehicle>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        public async Task<LogisticsVehicle?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await _logisticsDb.Vehicles
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.OrganizationId == tenant.OrganizationId && v.Id == id && !v.IsDeleted, cancellationToken);
        }

        public async Task<LogisticsVehicle> CreateAsync(CreateLogisticsVehicleDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var regNo = dto.RegistrationNumber.Trim().ToUpperInvariant();

            if (string.IsNullOrWhiteSpace(regNo))
            {
                throw new ArgumentException("RegistrationNumber is required.");
            }

            if (dto.CapacityKg <= 0)
            {
                throw new ArgumentException("CapacityKg must be greater than zero.");
            }

            if (dto.CapacityVolumeCbm.HasValue && dto.CapacityVolumeCbm.Value <= 0)
            {
                throw new ArgumentException("CapacityVolumeCbm must be greater than zero when provided.");
            }

            var exists = await _logisticsDb.Vehicles
                .AnyAsync(v => v.OrganizationId == tenant.OrganizationId && v.RegistrationNumber == regNo, cancellationToken);
            if (exists)
            {
                throw new InvalidOperationException($"RegistrationNumber '{regNo}' already exists in this organization.");
            }

            var entity = new LogisticsVehicle
            {
                OrganizationId = tenant.OrganizationId,
                VehicleCode = $"VEH-{regNo}",
                RegistrationNumber = regNo,
                VehicleType = dto.VehicleType.Trim(),
                MakeModel = string.IsNullOrWhiteSpace(dto.MakeModel) ? null : dto.MakeModel.Trim(),
                CapacityKg = dto.CapacityKg,
                CapacityVolumeCbm = dto.CapacityVolumeCbm,
                OperationalStatus = NormalizeStatus(dto.OperationalStatus),
                InsuranceExpiryDate = dto.InsuranceExpiryDate,
                FitnessExpiryDate = dto.FitnessExpiryDate,
                PermitNumber = string.IsNullOrWhiteSpace(dto.PermitNumber) ? null : dto.PermitNumber.Trim(),
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier()
            };

            _logisticsDb.Vehicles.Add(entity);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return entity;
        }

        public async Task<LogisticsVehicle?> UpdateAsync(int id, UpdateLogisticsVehicleDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var entity = await _logisticsDb.Vehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == tenant.OrganizationId && v.Id == id && !v.IsDeleted, cancellationToken);

            if (entity == null)
            {
                return null;
            }

            if (dto.CapacityKg <= 0)
            {
                throw new ArgumentException("CapacityKg must be greater than zero.");
            }

            if (dto.CapacityVolumeCbm.HasValue && dto.CapacityVolumeCbm.Value <= 0)
            {
                throw new ArgumentException("CapacityVolumeCbm must be greater than zero when provided.");
            }

            entity.VehicleType = dto.VehicleType.Trim();
            entity.MakeModel = string.IsNullOrWhiteSpace(dto.MakeModel) ? null : dto.MakeModel.Trim();
            entity.CapacityKg = dto.CapacityKg;
            entity.CapacityVolumeCbm = dto.CapacityVolumeCbm;
            entity.OperationalStatus = NormalizeStatus(dto.OperationalStatus);
            entity.InsuranceExpiryDate = dto.InsuranceExpiryDate;
            entity.FitnessExpiryDate = dto.FitnessExpiryDate;
            entity.PermitNumber = string.IsNullOrWhiteSpace(dto.PermitNumber) ? null : dto.PermitNumber.Trim();
            entity.UpdatedAtUtc = DateTime.UtcNow;
            entity.UpdatedBy = GetCurrentActorIdentifier();

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return entity;
        }

        public async Task<bool> SoftDeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var entity = await _logisticsDb.Vehicles
                .FirstOrDefaultAsync(v => v.OrganizationId == tenant.OrganizationId && v.Id == id && !v.IsDeleted, cancellationToken);

            if (entity == null)
            {
                return false;
            }

            entity.IsDeleted = true;
            entity.OperationalStatus = "Inactive";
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
                throw new ArgumentException($"Invalid vehicle operational status '{status}'. Allowed: {string.Join(", ", AllowedStatuses)}.");
            }

            return match;
        }
    }
}
