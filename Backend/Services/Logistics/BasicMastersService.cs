using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Helpers.Logistics;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Interfaces.Logistics;
using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class BasicMastersService : IBasicMastersService
    {
        private readonly AppDbContext _context;
        private readonly INumberSequenceService _sequenceService;
        private readonly IAuditLogService _auditLogService;

        public BasicMastersService(
            AppDbContext context,
            INumberSequenceService sequenceService,
            IAuditLogService auditLogService)
        {
            _context = context;
            _sequenceService = sequenceService;
            _auditLogService = auditLogService;
        }

        public async Task<List<VehicleTypeDto>> GetVehicleTypesAsync(int organizationId)
        {
            return await _context.LogisticsVehicleTypes
                .AsNoTracking()
                .Where(x => x.OrganizationId == organizationId && !x.IsDeleted)
                .OrderBy(x => x.Name)
                .Select(x => MapVehicleType(x))
                .ToListAsync();
        }

        public async Task<VehicleTypeDto?> GetVehicleTypeByIdAsync(int organizationId, int id)
        {
            var entity = await _context.LogisticsVehicleTypes
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == id && !x.IsDeleted);
            return entity == null ? null : MapVehicleType(entity);
        }

        public async Task<VehicleTypeDto> CreateVehicleTypeAsync(int organizationId, string actor, SaveVehicleTypeDto dto, ClaimsPrincipal? user = null)
        {
            var code = LogisticsTenantHelper.NormalizeCode(dto.TypeCode ?? dto.Code);
            if (string.IsNullOrWhiteSpace(code))
                throw new InvalidOperationException("TypeCode is required.");

            if (await _context.LogisticsVehicleTypes.AnyAsync(x => x.OrganizationId == organizationId && !x.IsDeleted && x.TypeCode == code))
                throw new InvalidOperationException($"Vehicle type code '{code}' already exists.");

            var entity = new VehicleType
            {
                OrganizationId = organizationId,
                TypeCode = code,
                Name = dto.Name.Trim(),
                CapacityKg = dto.CapacityKg,
                CapacityVolumeCbm = dto.CapacityVolumeCbm,
                AxleCount = dto.AxleCount,
                LengthFt = dto.LengthFt,
                WidthFt = dto.WidthFt,
                HeightFt = dto.HeightFt,
                FuelType = LogisticsTenantHelper.TrimOrNull(dto.FuelType),
                RequiresSpecialLicenseClass = LogisticsTenantHelper.TrimOrNull(dto.RequiresSpecialLicenseClass),
                Description = LogisticsTenantHelper.TrimOrNull(dto.Description),
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsVehicleTypes.Add(entity);
            await _context.SaveChangesAsync();

            var mapped = MapVehicleType(entity);
            await _auditLogService.LogCreateAsync("LogisticsMasters", nameof(VehicleType), entity.Id.ToString(),
                $"Created vehicle type {entity.TypeCode}", mapped, user: user);
            return mapped;
        }

        public async Task<VehicleTypeDto> UpdateVehicleTypeAsync(int organizationId, int id, string actor, SaveVehicleTypeDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsVehicleTypes
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == id && !x.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle type not found.");

            var code = LogisticsTenantHelper.NormalizeCode(dto.TypeCode ?? dto.Code ?? entity.TypeCode);
            if (await _context.LogisticsVehicleTypes.AnyAsync(x => x.OrganizationId == organizationId && !x.IsDeleted && x.Id != id && x.TypeCode == code))
                throw new InvalidOperationException($"Vehicle type code '{code}' already exists.");

            var oldDto = MapVehicleType(entity);
            entity.TypeCode = code;
            entity.Name = dto.Name.Trim();
            entity.CapacityKg = dto.CapacityKg;
            entity.CapacityVolumeCbm = dto.CapacityVolumeCbm;
            entity.AxleCount = dto.AxleCount;
            entity.LengthFt = dto.LengthFt;
            entity.WidthFt = dto.WidthFt;
            entity.HeightFt = dto.HeightFt;
            entity.FuelType = LogisticsTenantHelper.TrimOrNull(dto.FuelType);
            entity.RequiresSpecialLicenseClass = LogisticsTenantHelper.TrimOrNull(dto.RequiresSpecialLicenseClass);
            entity.Description = LogisticsTenantHelper.TrimOrNull(dto.Description);
            entity.IsActive = dto.IsActive;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            var newDto = MapVehicleType(entity);
            await _auditLogService.LogUpdateAsync("LogisticsMasters", nameof(VehicleType), entity.Id.ToString(),
                $"Updated vehicle type {entity.TypeCode}", oldDto, newDto, user: user);
            return newDto;
        }

        public async Task DeleteVehicleTypeAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsVehicleTypes
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == id && !x.IsDeleted)
                ?? throw new KeyNotFoundException("Vehicle type not found.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("LogisticsMasters", nameof(VehicleType), entity.Id.ToString(),
                $"Deleted vehicle type {entity.TypeCode}", MapVehicleType(entity), user: user);
        }

        public async Task<List<MaterialCategoryDto>> GetMaterialCategoriesAsync(int organizationId)
        {
            return await _context.LogisticsMaterialCategories
                .AsNoTracking()
                .Where(x => x.OrganizationId == organizationId && !x.IsDeleted)
                .OrderBy(x => x.Name)
                .Select(x => MapMaterialCategory(x))
                .ToListAsync();
        }

        public async Task<MaterialCategoryDto?> GetMaterialCategoryByIdAsync(int organizationId, int id)
        {
            var entity = await _context.LogisticsMaterialCategories
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == id && !x.IsDeleted);
            return entity == null ? null : MapMaterialCategory(entity);
        }

        public async Task<MaterialCategoryDto> CreateMaterialCategoryAsync(int organizationId, string actor, SaveMaterialCategoryDto dto, ClaimsPrincipal? user = null)
        {
            var code = LogisticsTenantHelper.NormalizeCode(dto.CategoryCode ?? dto.Code);
            if (string.IsNullOrWhiteSpace(code))
                throw new InvalidOperationException("CategoryCode is required.");

            if (await _context.LogisticsMaterialCategories.AnyAsync(x => x.OrganizationId == organizationId && !x.IsDeleted && x.CategoryCode == code))
                throw new InvalidOperationException($"Material category code '{code}' already exists.");

            var entity = new MaterialCategory
            {
                OrganizationId = organizationId,
                CategoryCode = code,
                Name = dto.Name.Trim(),
                Description = LogisticsTenantHelper.TrimOrNull(dto.Description),
                RequiresTemperatureControl = dto.RequiresTemperatureControl,
                IsHazardous = dto.IsHazardous,
                RequiresSpecialLicenseClass = LogisticsTenantHelper.TrimOrNull(dto.RequiresSpecialLicenseClass),
                DefaultWeightUnit = string.IsNullOrWhiteSpace(dto.DefaultWeightUnit) ? "KG" : dto.DefaultWeightUnit.Trim().ToUpperInvariant(),
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsMaterialCategories.Add(entity);
            await _context.SaveChangesAsync();

            var mapped = MapMaterialCategory(entity);
            await _auditLogService.LogCreateAsync("LogisticsMasters", nameof(MaterialCategory), entity.Id.ToString(),
                $"Created material category {entity.CategoryCode}", mapped, user: user);
            return mapped;
        }

        public async Task<MaterialCategoryDto> UpdateMaterialCategoryAsync(int organizationId, int id, string actor, SaveMaterialCategoryDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsMaterialCategories
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == id && !x.IsDeleted)
                ?? throw new KeyNotFoundException("Material category not found.");

            var code = LogisticsTenantHelper.NormalizeCode(dto.CategoryCode ?? dto.Code ?? entity.CategoryCode);
            if (await _context.LogisticsMaterialCategories.AnyAsync(x => x.OrganizationId == organizationId && !x.IsDeleted && x.Id != id && x.CategoryCode == code))
                throw new InvalidOperationException($"Material category code '{code}' already exists.");

            var oldDto = MapMaterialCategory(entity);
            entity.CategoryCode = code;
            entity.Name = dto.Name.Trim();
            entity.Description = LogisticsTenantHelper.TrimOrNull(dto.Description);
            entity.RequiresTemperatureControl = dto.RequiresTemperatureControl;
            entity.IsHazardous = dto.IsHazardous;
            entity.RequiresSpecialLicenseClass = LogisticsTenantHelper.TrimOrNull(dto.RequiresSpecialLicenseClass);
            entity.DefaultWeightUnit = string.IsNullOrWhiteSpace(dto.DefaultWeightUnit) ? "KG" : dto.DefaultWeightUnit.Trim().ToUpperInvariant();
            entity.IsActive = dto.IsActive;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            var newDto = MapMaterialCategory(entity);
            await _auditLogService.LogUpdateAsync("LogisticsMasters", nameof(MaterialCategory), entity.Id.ToString(),
                $"Updated material category {entity.CategoryCode}", oldDto, newDto, user: user);
            return newDto;
        }

        public async Task DeleteMaterialCategoryAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsMaterialCategories
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == id && !x.IsDeleted)
                ?? throw new KeyNotFoundException("Material category not found.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("LogisticsMasters", nameof(MaterialCategory), entity.Id.ToString(),
                $"Deleted material category {entity.CategoryCode}", MapMaterialCategory(entity), user: user);
        }

        public async Task<List<CustomerDto>> GetCustomersAsync(int organizationId)
        {
            var list = await _context.LogisticsCustomers
                .AsNoTracking()
                .Include(x => x.Addresses.Where(a => !a.IsDeleted))
                .Where(x => x.OrganizationId == organizationId && !x.IsDeleted)
                .OrderBy(x => x.CustomerName)
                .ToListAsync();

            return list.Select(MapCustomer).ToList();
        }

        public async Task<CustomerDto?> GetCustomerByIdAsync(int organizationId, int id)
        {
            var entity = await _context.LogisticsCustomers
                .AsNoTracking()
                .Include(x => x.Addresses.Where(a => !a.IsDeleted))
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == id && !x.IsDeleted);

            return entity == null ? null : MapCustomer(entity);
        }

        public async Task<CustomerDto> CreateCustomerAsync(int organizationId, string actor, SaveCustomerDto dto, ClaimsPrincipal? user = null)
        {
            var code = string.IsNullOrWhiteSpace(dto.CustomerCode)
                ? await _sequenceService.GenerateNextCodeAsync(organizationId, "CUST", actor, "CUST-")
                : LogisticsTenantHelper.NormalizeCode(dto.CustomerCode);

            if (await _context.LogisticsCustomers.AnyAsync(x => x.OrganizationId == organizationId && !x.IsDeleted && x.CustomerCode == code))
                throw new InvalidOperationException($"Customer code '{code}' already exists.");

            var entity = new LogisticsCustomer
            {
                OrganizationId = organizationId,
                CustomerCode = code,
                CustomerName = dto.CustomerName.Trim(),
                CustomerType = string.IsNullOrWhiteSpace(dto.CustomerType) ? "CORPORATE" : dto.CustomerType.Trim().ToUpperInvariant(),
                ContactPerson = LogisticsTenantHelper.TrimOrNull(dto.ContactPerson),
                Phone = LogisticsTenantHelper.TrimOrNull(dto.Phone),
                Email = LogisticsTenantHelper.TrimOrNull(dto.Email),
                TaxNumber = LogisticsTenantHelper.TrimOrNull(dto.TaxNumber),
                CreditLimit = dto.CreditLimit,
                PaymentTermsDays = dto.PaymentTermsDays,
                BillingAddress = LogisticsTenantHelper.TrimOrNull(dto.BillingAddress),
                Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes),
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsCustomers.Add(entity);
            await _context.SaveChangesAsync();

            var mapped = MapCustomer(entity);
            await _auditLogService.LogCreateAsync("LogisticsMasters", nameof(LogisticsCustomer), entity.Id.ToString(),
                $"Created logistics customer {entity.CustomerCode}", mapped, user: user);
            return mapped;
        }

        public async Task<CustomerDto> UpdateCustomerAsync(int organizationId, int id, string actor, SaveCustomerDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsCustomers
                .Include(x => x.Addresses.Where(a => !a.IsDeleted))
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == id && !x.IsDeleted)
                ?? throw new KeyNotFoundException("Customer not found.");

            var code = string.IsNullOrWhiteSpace(dto.CustomerCode)
                ? entity.CustomerCode
                : LogisticsTenantHelper.NormalizeCode(dto.CustomerCode);

            if (await _context.LogisticsCustomers.AnyAsync(x => x.OrganizationId == organizationId && !x.IsDeleted && x.Id != id && x.CustomerCode == code))
                throw new InvalidOperationException($"Customer code '{code}' already exists.");

            var oldDto = MapCustomer(entity);
            entity.CustomerCode = code;
            entity.CustomerName = dto.CustomerName.Trim();
            entity.CustomerType = string.IsNullOrWhiteSpace(dto.CustomerType) ? "CORPORATE" : dto.CustomerType.Trim().ToUpperInvariant();
            entity.ContactPerson = LogisticsTenantHelper.TrimOrNull(dto.ContactPerson);
            entity.Phone = LogisticsTenantHelper.TrimOrNull(dto.Phone);
            entity.Email = LogisticsTenantHelper.TrimOrNull(dto.Email);
            entity.TaxNumber = LogisticsTenantHelper.TrimOrNull(dto.TaxNumber);
            entity.CreditLimit = dto.CreditLimit;
            entity.PaymentTermsDays = dto.PaymentTermsDays;
            entity.BillingAddress = LogisticsTenantHelper.TrimOrNull(dto.BillingAddress);
            entity.Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes);
            entity.IsActive = dto.IsActive;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            var newDto = MapCustomer(entity);
            await _auditLogService.LogUpdateAsync("LogisticsMasters", nameof(LogisticsCustomer), entity.Id.ToString(),
                $"Updated logistics customer {entity.CustomerCode}", oldDto, newDto, user: user);
            return newDto;
        }

        public async Task DeleteCustomerAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsCustomers
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == id && !x.IsDeleted)
                ?? throw new KeyNotFoundException("Customer not found.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("LogisticsMasters", nameof(LogisticsCustomer), entity.Id.ToString(),
                $"Deleted logistics customer {entity.CustomerCode}", MapCustomer(entity), user: user);
        }

        public async Task<List<CustomerAddressDto>> GetCustomerAddressesAsync(int organizationId, int customerId)
        {
            await EnsureCustomerExistsAsync(organizationId, customerId);
            return await _context.LogisticsCustomerAddresses
                .AsNoTracking()
                .Where(a => a.OrganizationId == organizationId && a.CustomerId == customerId && !a.IsDeleted)
                .OrderByDescending(a => a.IsDefaultPickup || a.IsDefaultDrop)
                .ThenBy(a => a.AddressLabel)
                .Select(a => MapAddress(a))
                .ToListAsync();
        }

        public async Task<CustomerAddressDto> CreateCustomerAddressAsync(int organizationId, int customerId, string actor, SaveCustomerAddressDto dto, ClaimsPrincipal? user = null)
        {
            await EnsureCustomerExistsAsync(organizationId, customerId);
            await ClearDefaultFlagsIfNeededAsync(organizationId, customerId, null, dto.IsDefaultPickup, dto.IsDefaultDrop);

            var address = new LogisticsCustomerAddress
            {
                OrganizationId = organizationId,
                CustomerId = customerId,
                AddressLabel = dto.AddressLabel.Trim(),
                AddressLine1 = dto.AddressLine1.Trim(),
                AddressLine2 = LogisticsTenantHelper.TrimOrNull(dto.AddressLine2),
                City = dto.City.Trim(),
                State = LogisticsTenantHelper.TrimOrNull(dto.State),
                PostalCode = LogisticsTenantHelper.TrimOrNull(dto.PostalCode),
                Country = string.IsNullOrWhiteSpace(dto.Country) ? "India" : dto.Country.Trim(),
                Latitude = dto.Latitude,
                Longitude = dto.Longitude,
                ContactName = LogisticsTenantHelper.TrimOrNull(dto.ContactName),
                ContactPhone = LogisticsTenantHelper.TrimOrNull(dto.ContactPhone),
                IsDefaultPickup = dto.IsDefaultPickup,
                IsDefaultDrop = dto.IsDefaultDrop,
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsCustomerAddresses.Add(address);
            await _context.SaveChangesAsync();

            var mapped = MapAddress(address);
            await _auditLogService.LogCreateAsync("LogisticsMasters", nameof(LogisticsCustomerAddress), address.Id.ToString(),
                $"Added address '{address.AddressLabel}' for customer #{customerId}", mapped, user: user);
            return mapped;
        }

        public async Task<CustomerAddressDto> UpdateCustomerAddressAsync(int organizationId, int customerId, int addressId, string actor, SaveCustomerAddressDto dto, ClaimsPrincipal? user = null)
        {
            await EnsureCustomerExistsAsync(organizationId, customerId);

            var address = await _context.LogisticsCustomerAddresses
                .FirstOrDefaultAsync(a => a.OrganizationId == organizationId && a.CustomerId == customerId && a.Id == addressId && !a.IsDeleted)
                ?? throw new KeyNotFoundException("Customer address not found.");

            await ClearDefaultFlagsIfNeededAsync(organizationId, customerId, addressId, dto.IsDefaultPickup, dto.IsDefaultDrop);

            var oldDto = MapAddress(address);
            address.AddressLabel = dto.AddressLabel.Trim();
            address.AddressLine1 = dto.AddressLine1.Trim();
            address.AddressLine2 = LogisticsTenantHelper.TrimOrNull(dto.AddressLine2);
            address.City = dto.City.Trim();
            address.State = LogisticsTenantHelper.TrimOrNull(dto.State);
            address.PostalCode = LogisticsTenantHelper.TrimOrNull(dto.PostalCode);
            address.Country = string.IsNullOrWhiteSpace(dto.Country) ? "India" : dto.Country.Trim();
            address.Latitude = dto.Latitude;
            address.Longitude = dto.Longitude;
            address.ContactName = LogisticsTenantHelper.TrimOrNull(dto.ContactName);
            address.ContactPhone = LogisticsTenantHelper.TrimOrNull(dto.ContactPhone);
            address.IsDefaultPickup = dto.IsDefaultPickup;
            address.IsDefaultDrop = dto.IsDefaultDrop;
            address.IsActive = dto.IsActive;
            address.UpdatedBy = actor;
            address.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            var newDto = MapAddress(address);
            await _auditLogService.LogUpdateAsync("LogisticsMasters", nameof(LogisticsCustomerAddress), address.Id.ToString(),
                $"Updated address '{address.AddressLabel}' for customer #{customerId}", oldDto, newDto, user: user);
            return newDto;
        }

        public async Task DeleteCustomerAddressAsync(int organizationId, int customerId, int addressId, string actor, ClaimsPrincipal? user = null)
        {
            var address = await _context.LogisticsCustomerAddresses
                .FirstOrDefaultAsync(a => a.OrganizationId == organizationId && a.CustomerId == customerId && a.Id == addressId && !a.IsDeleted)
                ?? throw new KeyNotFoundException("Customer address not found.");

            address.IsDeleted = true;
            address.IsActive = false;
            address.IsDefaultPickup = false;
            address.IsDefaultDrop = false;
            address.UpdatedBy = actor;
            address.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("LogisticsMasters", nameof(LogisticsCustomerAddress), address.Id.ToString(),
                $"Deleted address '{address.AddressLabel}'", MapAddress(address), user: user);
        }

        private async Task EnsureCustomerExistsAsync(int organizationId, int customerId)
        {
            var exists = await _context.LogisticsCustomers
                .AnyAsync(c => c.OrganizationId == organizationId && c.Id == customerId && !c.IsDeleted);
            if (!exists)
            {
                throw new KeyNotFoundException("Customer not found.");
            }
        }

        private async Task ClearDefaultFlagsIfNeededAsync(int organizationId, int customerId, int? excludeAddressId, bool clearPickup, bool clearDrop)
        {
            if (!clearPickup && !clearDrop) return;

            var existing = await _context.LogisticsCustomerAddresses
                .Where(a => a.OrganizationId == organizationId && a.CustomerId == customerId && !a.IsDeleted
                            && (!excludeAddressId.HasValue || a.Id != excludeAddressId.Value)
                            && ((clearPickup && a.IsDefaultPickup) || (clearDrop && a.IsDefaultDrop)))
                .ToListAsync();

            foreach (var item in existing)
            {
                if (clearPickup) item.IsDefaultPickup = false;
                if (clearDrop) item.IsDefaultDrop = false;
            }
        }

        private static VehicleTypeDto MapVehicleType(VehicleType x) => new()
        {
            Id = x.Id,
            TypeCode = x.TypeCode,
            Name = x.Name,
            CapacityKg = x.CapacityKg,
            CapacityVolumeCbm = x.CapacityVolumeCbm,
            AxleCount = x.AxleCount,
            LengthFt = x.LengthFt,
            WidthFt = x.WidthFt,
            HeightFt = x.HeightFt,
            FuelType = x.FuelType,
            RequiresSpecialLicenseClass = x.RequiresSpecialLicenseClass,
            Description = x.Description,
            IsActive = x.IsActive
        };

        private static MaterialCategoryDto MapMaterialCategory(MaterialCategory x) => new()
        {
            Id = x.Id,
            CategoryCode = x.CategoryCode,
            Name = x.Name,
            Description = x.Description,
            RequiresTemperatureControl = x.RequiresTemperatureControl,
            IsHazardous = x.IsHazardous,
            RequiresSpecialLicenseClass = x.RequiresSpecialLicenseClass,
            DefaultWeightUnit = x.DefaultWeightUnit,
            IsActive = x.IsActive
        };

        private static CustomerDto MapCustomer(LogisticsCustomer x) => new()
        {
            Id = x.Id,
            CustomerCode = x.CustomerCode,
            CustomerName = x.CustomerName,
            CustomerType = x.CustomerType,
            ContactPerson = x.ContactPerson,
            Phone = x.Phone,
            Email = x.Email,
            TaxNumber = x.TaxNumber,
            CreditLimit = x.CreditLimit,
            PaymentTermsDays = x.PaymentTermsDays,
            BillingAddress = x.BillingAddress,
            Notes = x.Notes,
            IsActive = x.IsActive,
            Addresses = x.Addresses?.Where(a => !a.IsDeleted).Select(MapAddress).ToList() ?? new List<CustomerAddressDto>()
        };

        private static CustomerAddressDto MapAddress(LogisticsCustomerAddress a) => new()
        {
            Id = a.Id,
            CustomerId = a.CustomerId,
            AddressLabel = a.AddressLabel,
            AddressLine1 = a.AddressLine1,
            AddressLine2 = a.AddressLine2,
            City = a.City,
            State = a.State,
            PostalCode = a.PostalCode,
            Country = a.Country,
            Latitude = a.Latitude,
            Longitude = a.Longitude,
            ContactName = a.ContactName,
            ContactPhone = a.ContactPhone,
            IsDefaultPickup = a.IsDefaultPickup,
            IsDefaultDrop = a.IsDefaultDrop,
            IsActive = a.IsActive
        };
    }
}
