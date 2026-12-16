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
    public sealed class LogisticsCustomerService : LogisticsServiceBase, ILogisticsCustomerService
    {
        private readonly LogisticsOpsDbContext _logisticsDb;

        public LogisticsCustomerService(
            LogisticsOpsDbContext logisticsDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
        }

        public async Task<LogisticsPagedResult<LogisticsCustomer>> GetAllAsync(
            int page = 1,
            int pageSize = 20,
            string? search = null,
            bool? isActive = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query = _logisticsDb.Customers
                .AsNoTracking()
                .Where(c => c.OrganizationId == tenant.OrganizationId && !c.IsDeleted);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(c =>
                    c.CustomerCode.ToLower().Contains(term) ||
                    c.CustomerName.ToLower().Contains(term) ||
                    (c.City != null && c.City.ToLower().Contains(term)));
            }

            if (isActive.HasValue)
            {
                query = query.Where(c => c.IsActive == isActive.Value);
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderBy(c => c.CustomerName)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<LogisticsCustomer>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        public async Task<LogisticsCustomer?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await _logisticsDb.Customers
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.OrganizationId == tenant.OrganizationId && c.Id == id && !c.IsDeleted, cancellationToken);
        }

        public async Task<LogisticsCustomer> CreateAsync(CreateLogisticsCustomerDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var code = dto.CustomerCode.Trim().ToUpperInvariant();

            if (string.IsNullOrWhiteSpace(code))
            {
                throw new ArgumentException("CustomerCode is required.");
            }

            var exists = await _logisticsDb.Customers
                .AnyAsync(c => c.OrganizationId == tenant.OrganizationId && c.CustomerCode == code, cancellationToken);
            if (exists)
            {
                throw new InvalidOperationException($"CustomerCode '{code}' already exists in this organization.");
            }

            var entity = new LogisticsCustomer
            {
                OrganizationId = tenant.OrganizationId,
                CustomerCode = code,
                CustomerName = dto.CustomerName.Trim(),
                ContactPerson = string.IsNullOrWhiteSpace(dto.ContactPerson) ? null : dto.ContactPerson.Trim(),
                Email = string.IsNullOrWhiteSpace(dto.Email) ? null : dto.Email.Trim(),
                PhoneNumber = dto.PhoneNumber.Trim(),
                BillingAddress = dto.BillingAddress.Trim(),
                City = string.IsNullOrWhiteSpace(dto.City) ? null : dto.City.Trim(),
                State = string.IsNullOrWhiteSpace(dto.State) ? null : dto.State.Trim(),
                Country = string.IsNullOrWhiteSpace(dto.Country) ? "India" : dto.Country.Trim(),
                PostalCode = string.IsNullOrWhiteSpace(dto.PostalCode) ? null : dto.PostalCode.Trim(),
                TaxRegistrationNumber = string.IsNullOrWhiteSpace(dto.TaxRegistrationNumber) ? null : dto.TaxRegistrationNumber.Trim(),
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier()
            };

            _logisticsDb.Customers.Add(entity);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return entity;
        }

        public async Task<LogisticsCustomer?> UpdateAsync(int id, UpdateLogisticsCustomerDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var entity = await _logisticsDb.Customers
                .FirstOrDefaultAsync(c => c.OrganizationId == tenant.OrganizationId && c.Id == id && !c.IsDeleted, cancellationToken);

            if (entity == null)
            {
                return null;
            }

            entity.CustomerName = dto.CustomerName.Trim();
            entity.ContactPerson = string.IsNullOrWhiteSpace(dto.ContactPerson) ? null : dto.ContactPerson.Trim();
            entity.Email = string.IsNullOrWhiteSpace(dto.Email) ? null : dto.Email.Trim();
            entity.PhoneNumber = dto.PhoneNumber.Trim();
            entity.BillingAddress = dto.BillingAddress.Trim();
            entity.City = string.IsNullOrWhiteSpace(dto.City) ? null : dto.City.Trim();
            entity.State = string.IsNullOrWhiteSpace(dto.State) ? null : dto.State.Trim();
            entity.Country = string.IsNullOrWhiteSpace(dto.Country) ? "India" : dto.Country.Trim();
            entity.PostalCode = string.IsNullOrWhiteSpace(dto.PostalCode) ? null : dto.PostalCode.Trim();
            entity.TaxRegistrationNumber = string.IsNullOrWhiteSpace(dto.TaxRegistrationNumber) ? null : dto.TaxRegistrationNumber.Trim();
            entity.IsActive = dto.IsActive;
            entity.UpdatedAtUtc = DateTime.UtcNow;
            entity.UpdatedBy = GetCurrentActorIdentifier();

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return entity;
        }

        public async Task<bool> SoftDeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var entity = await _logisticsDb.Customers
                .FirstOrDefaultAsync(c => c.OrganizationId == tenant.OrganizationId && c.Id == id && !c.IsDeleted, cancellationToken);

            if (entity == null)
            {
                return false;
            }

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedAtUtc = DateTime.UtcNow;
            entity.UpdatedBy = GetCurrentActorIdentifier();

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
