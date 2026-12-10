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
    public class CommercialMastersService : ICommercialMastersService
    {
        private readonly AppDbContext _context;
        private readonly INumberSequenceService _sequenceService;
        private readonly IAuditLogService _auditLogService;

        public CommercialMastersService(
            AppDbContext context,
            INumberSequenceService sequenceService,
            IAuditLogService auditLogService)
        {
            _context = context;
            _sequenceService = sequenceService;
            _auditLogService = auditLogService;
        }

        public async Task<List<RateCardDto>> GetRateCardsAsync(int organizationId)
        {
            var cards = await _context.LogisticsRateCards
                .AsNoTracking()
                .Include(r => r.Slabs)
                .Where(r => r.OrganizationId == organizationId && !r.IsDeleted)
                .OrderBy(r => r.Priority)
                .ThenByDescending(r => r.EffectiveFrom)
                .ToListAsync();

            var customers = await _context.LogisticsCustomers.AsNoTracking()
                .Where(c => c.OrganizationId == organizationId && !c.IsDeleted)
                .ToDictionaryAsync(c => c.Id, c => c.CustomerName);
            var routes = await _context.LogisticsRoutes.AsNoTracking()
                .Where(r => r.OrganizationId == organizationId && !r.IsDeleted)
                .ToDictionaryAsync(r => r.Id, r => r.RouteName);
            var vehicleTypes = await _context.LogisticsVehicleTypes.AsNoTracking()
                .Where(v => v.OrganizationId == organizationId && !v.IsDeleted)
                .ToDictionaryAsync(v => v.Id, v => v.Name);
            var categories = await _context.LogisticsMaterialCategories.AsNoTracking()
                .Where(m => m.OrganizationId == organizationId && !m.IsDeleted)
                .ToDictionaryAsync(m => m.Id, m => m.Name);

            return cards.Select(c => MapRateCard(c, customers, routes, vehicleTypes, categories)).ToList();
        }

        public async Task<RateCardDto?> GetRateCardByIdAsync(int organizationId, int id)
        {
            var list = await GetRateCardsAsync(organizationId);
            return list.FirstOrDefault(r => r.Id == id);
        }

        public async Task<RateCardDto> CreateRateCardAsync(int organizationId, string actor, SaveRateCardDto dto, ClaimsPrincipal? user = null)
        {
            ValidateRateCardAndSlabs(dto);
            await EnsureNoOverlappingRateCardAsync(organizationId, null, dto);

            var code = string.IsNullOrWhiteSpace(dto.RateCardCode)
                ? await _sequenceService.GenerateNextCodeAsync(organizationId, "RC", actor, "RC-")
                : LogisticsTenantHelper.NormalizeCode(dto.RateCardCode);

            if (await _context.LogisticsRateCards.AnyAsync(r => r.OrganizationId == organizationId && !r.IsDeleted && r.RateCardCode == code))
                throw new InvalidOperationException($"Rate card code '{code}' already exists.");

            var entity = new RateCard
            {
                OrganizationId = organizationId,
                RateCardCode = code,
                RateCardName = dto.RateCardName.Trim(),
                CustomerId = dto.CustomerId,
                RouteId = dto.RouteId,
                VehicleTypeId = dto.VehicleTypeId,
                MaterialCategoryId = dto.MaterialCategoryId,
                PricingModel = dto.PricingModel.Trim().ToUpperInvariant(),
                BaseRate = dto.BaseRate,
                MinimumCharge = dto.MinimumCharge,
                Currency = string.IsNullOrWhiteSpace(dto.Currency) ? "INR" : dto.Currency.Trim().ToUpperInvariant(),
                EffectiveFrom = dto.EffectiveFrom.Date,
                EffectiveTo = dto.EffectiveTo?.Date,
                Priority = dto.Priority,
                Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes),
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                Slabs = (dto.Slabs ?? new List<RateSlabDto>())
                    .OrderBy(s => s.FromValue)
                    .Select(s => new RateSlab
                    {
                        OrganizationId = organizationId,
                        FromValue = s.FromValue,
                        ToValue = s.ToValue,
                        RatePerUnit = s.RatePerUnit,
                        FixedCharge = s.FixedCharge,
                        UnitType = string.IsNullOrWhiteSpace(s.UnitType) ? "KG" : s.UnitType.Trim().ToUpperInvariant(),
                        CreatedBy = actor,
                        UpdatedBy = actor,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    }).ToList()
            };

            _context.LogisticsRateCards.Add(entity);
            await _context.SaveChangesAsync();

            var created = (await GetRateCardByIdAsync(organizationId, entity.Id))!;
            await _auditLogService.LogCreateAsync("LogisticsMasters", nameof(RateCard), entity.Id.ToString(),
                $"Created rate card {entity.RateCardCode}", created, user: user);
            return created;
        }

        public async Task<RateCardDto> UpdateRateCardAsync(int organizationId, int id, string actor, SaveRateCardDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsRateCards
                .Include(r => r.Slabs)
                .FirstOrDefaultAsync(r => r.OrganizationId == organizationId && r.Id == id && !r.IsDeleted)
                ?? throw new KeyNotFoundException("Rate card not found.");

            ValidateRateCardAndSlabs(dto);
            await EnsureNoOverlappingRateCardAsync(organizationId, id, dto);

            var code = string.IsNullOrWhiteSpace(dto.RateCardCode)
                ? entity.RateCardCode
                : LogisticsTenantHelper.NormalizeCode(dto.RateCardCode);

            if (await _context.LogisticsRateCards.AnyAsync(r => r.OrganizationId == organizationId && !r.IsDeleted && r.Id != id && r.RateCardCode == code))
                throw new InvalidOperationException($"Rate card code '{code}' already exists.");

            var oldSnapshot = new { entity.RateCardCode, entity.RateCardName, entity.BaseRate, entity.EffectiveFrom, entity.EffectiveTo, entity.IsActive };

            entity.RateCardCode = code;
            entity.RateCardName = dto.RateCardName.Trim();
            entity.CustomerId = dto.CustomerId;
            entity.RouteId = dto.RouteId;
            entity.VehicleTypeId = dto.VehicleTypeId;
            entity.MaterialCategoryId = dto.MaterialCategoryId;
            entity.PricingModel = dto.PricingModel.Trim().ToUpperInvariant();
            entity.BaseRate = dto.BaseRate;
            entity.MinimumCharge = dto.MinimumCharge;
            entity.Currency = string.IsNullOrWhiteSpace(dto.Currency) ? "INR" : dto.Currency.Trim().ToUpperInvariant();
            entity.EffectiveFrom = dto.EffectiveFrom.Date;
            entity.EffectiveTo = dto.EffectiveTo?.Date;
            entity.Priority = dto.Priority;
            entity.Notes = LogisticsTenantHelper.TrimOrNull(dto.Notes);
            entity.IsActive = dto.IsActive;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            _context.LogisticsRateSlabs.RemoveRange(entity.Slabs);
            entity.Slabs = (dto.Slabs ?? new List<RateSlabDto>())
                .OrderBy(s => s.FromValue)
                .Select(s => new RateSlab
                {
                    OrganizationId = organizationId,
                    RateCardId = entity.Id,
                    FromValue = s.FromValue,
                    ToValue = s.ToValue,
                    RatePerUnit = s.RatePerUnit,
                    FixedCharge = s.FixedCharge,
                    UnitType = string.IsNullOrWhiteSpace(s.UnitType) ? "KG" : s.UnitType.Trim().ToUpperInvariant(),
                    CreatedBy = actor,
                    UpdatedBy = actor,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                }).ToList();

            await _context.SaveChangesAsync();

            var updated = (await GetRateCardByIdAsync(organizationId, entity.Id))!;
            await _auditLogService.LogUpdateAsync("LogisticsMasters", nameof(RateCard), entity.Id.ToString(),
                $"Updated rate card {entity.RateCardCode}", oldSnapshot, updated, user: user);
            return updated;
        }

        public async Task DeleteRateCardAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsRateCards
                .FirstOrDefaultAsync(r => r.OrganizationId == organizationId && r.Id == id && !r.IsDeleted)
                ?? throw new KeyNotFoundException("Rate card not found.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("LogisticsMasters", nameof(RateCard), entity.Id.ToString(),
                $"Deleted rate card {entity.RateCardCode}", new { entity.Id, entity.RateCardCode }, user: user);
        }

        public async Task<List<TaxChargeConfigDto>> GetTaxChargesAsync(int organizationId)
        {
            return await _context.LogisticsTaxChargeConfigs
                .AsNoTracking()
                .Where(t => t.OrganizationId == organizationId && !t.IsDeleted)
                .OrderBy(t => t.ChargeType)
                .ThenBy(t => t.Name)
                .Select(t => MapTaxCharge(t))
                .ToListAsync();
        }

        public async Task<TaxChargeConfigDto?> GetTaxChargeByIdAsync(int organizationId, int id)
        {
            var t = await _context.LogisticsTaxChargeConfigs
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == id && !x.IsDeleted);
            return t == null ? null : MapTaxCharge(t);
        }

        public async Task<TaxChargeConfigDto> CreateTaxChargeAsync(int organizationId, string actor, SaveTaxChargeConfigDto dto, ClaimsPrincipal? user = null)
        {
            var code = LogisticsTenantHelper.NormalizeCode(dto.Code);
            if (await _context.LogisticsTaxChargeConfigs.AnyAsync(t => t.OrganizationId == organizationId && !t.IsDeleted && t.Code == code))
                throw new InvalidOperationException($"Tax/charge code '{code}' already exists.");

            var entity = new TaxChargeConfig
            {
                OrganizationId = organizationId,
                Code = code,
                Name = dto.Name.Trim(),
                ChargeType = dto.ChargeType.Trim().ToUpperInvariant(),
                CalculationMode = dto.CalculationMode.Trim().ToUpperInvariant(),
                RateValue = dto.RateValue,
                AppliesOn = string.IsNullOrWhiteSpace(dto.AppliesOn) ? "BASE_PLUS_SLAB" : dto.AppliesOn.Trim().ToUpperInvariant(),
                IsDefault = dto.IsDefault,
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsTaxChargeConfigs.Add(entity);
            await _context.SaveChangesAsync();

            var mapped = MapTaxCharge(entity);
            await _auditLogService.LogCreateAsync("LogisticsMasters", nameof(TaxChargeConfig), entity.Id.ToString(),
                $"Created tax/charge {entity.Code}", mapped, user: user);
            return mapped;
        }

        public async Task<TaxChargeConfigDto> UpdateTaxChargeAsync(int organizationId, int id, string actor, SaveTaxChargeConfigDto dto, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsTaxChargeConfigs
                .FirstOrDefaultAsync(t => t.OrganizationId == organizationId && t.Id == id && !t.IsDeleted)
                ?? throw new KeyNotFoundException("Tax/charge configuration not found.");

            var code = LogisticsTenantHelper.NormalizeCode(dto.Code);
            if (await _context.LogisticsTaxChargeConfigs.AnyAsync(t => t.OrganizationId == organizationId && !t.IsDeleted && t.Id != id && t.Code == code))
                throw new InvalidOperationException($"Tax/charge code '{code}' already exists.");

            var oldDto = MapTaxCharge(entity);
            entity.Code = code;
            entity.Name = dto.Name.Trim();
            entity.ChargeType = dto.ChargeType.Trim().ToUpperInvariant();
            entity.CalculationMode = dto.CalculationMode.Trim().ToUpperInvariant();
            entity.RateValue = dto.RateValue;
            entity.AppliesOn = string.IsNullOrWhiteSpace(dto.AppliesOn) ? "BASE_PLUS_SLAB" : dto.AppliesOn.Trim().ToUpperInvariant();
            entity.IsDefault = dto.IsDefault;
            entity.IsActive = dto.IsActive;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            var newDto = MapTaxCharge(entity);
            await _auditLogService.LogUpdateAsync("LogisticsMasters", nameof(TaxChargeConfig), entity.Id.ToString(),
                $"Updated tax/charge {entity.Code}", oldDto, newDto, user: user);
            return newDto;
        }

        public async Task DeleteTaxChargeAsync(int organizationId, int id, string actor, ClaimsPrincipal? user = null)
        {
            var entity = await _context.LogisticsTaxChargeConfigs
                .FirstOrDefaultAsync(t => t.OrganizationId == organizationId && t.Id == id && !t.IsDeleted)
                ?? throw new KeyNotFoundException("Tax/charge configuration not found.");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.UpdatedBy = actor;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _auditLogService.LogDeleteAsync("LogisticsMasters", nameof(TaxChargeConfig), entity.Id.ToString(),
                $"Deleted tax/charge {entity.Code}", MapTaxCharge(entity), user: user);
        }

        public async Task<List<RateOverrideAuditDto>> GetRateOverrideAuditsAsync(int organizationId)
        {
            return await _context.LogisticsRateOverrideAudits
                .AsNoTracking()
                .Where(a => a.OrganizationId == organizationId)
                .OrderByDescending(a => a.OverriddenAt)
                .Take(200)
                .Select(a => new RateOverrideAuditDto
                {
                    Id = a.Id,
                    RateCardId = a.RateCardId,
                    ReferenceType = a.ReferenceType,
                    ReferenceId = a.ReferenceId,
                    QuotedAmount = a.QuotedAmount,
                    OverriddenAmount = a.OverriddenAmount,
                    OverrideReason = a.OverrideReason,
                    ApprovedBy = a.ApprovedBy,
                    OverriddenBy = a.OverriddenBy,
                    OverriddenAt = a.OverriddenAt
                })
                .ToListAsync();
        }

        public async Task<RateOverrideAuditDto> RecordRateOverrideAuditAsync(
            int organizationId,
            string actor,
            CreateRateOverrideAuditDto dto,
            ClaimsPrincipal? user = null)
        {
            var audit = new RateOverrideAudit
            {
                OrganizationId = organizationId,
                RateCardId = dto.RateCardId,
                ReferenceType = dto.ReferenceType.Trim(),
                ReferenceId = LogisticsTenantHelper.TrimOrNull(dto.ReferenceId),
                QuotedAmount = dto.QuotedAmount,
                OverriddenAmount = dto.OverriddenAmount,
                OverrideReason = dto.OverrideReason.Trim(),
                ApprovedBy = LogisticsTenantHelper.TrimOrNull(dto.ApprovedBy) ?? actor,
                OverriddenBy = actor,
                OverriddenAt = DateTime.UtcNow,
                CreatedBy = actor,
                UpdatedBy = actor,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.LogisticsRateOverrideAudits.Add(audit);
            await _context.SaveChangesAsync();

            var result = new RateOverrideAuditDto
            {
                Id = audit.Id,
                RateCardId = audit.RateCardId,
                ReferenceType = audit.ReferenceType,
                ReferenceId = audit.ReferenceId,
                QuotedAmount = audit.QuotedAmount,
                OverriddenAmount = audit.OverriddenAmount,
                OverrideReason = audit.OverrideReason,
                ApprovedBy = audit.ApprovedBy,
                OverriddenBy = audit.OverriddenBy,
                OverriddenAt = audit.OverriddenAt
            };

            await _auditLogService.LogActionAsync("RATE_OVERRIDE", "LogisticsMasters", nameof(RateOverrideAudit),
                audit.Id.ToString(),
                $"Rate overridden from {audit.QuotedAmount} to {audit.OverriddenAmount}: {audit.OverrideReason}",
                newValues: result,
                user: user);

            return result;
        }

        private static void ValidateRateCardAndSlabs(SaveRateCardDto dto)
        {
            if (dto.EffectiveTo.HasValue && dto.EffectiveTo.Value.Date < dto.EffectiveFrom.Date)
                throw new InvalidOperationException("EffectiveTo date must be on or after EffectiveFrom date.");

            var slabs = (dto.Slabs ?? new List<RateSlabDto>()).OrderBy(s => s.FromValue).ToList();
            for (int i = 0; i < slabs.Count; i++)
            {
                if (slabs[i].FromValue > slabs[i].ToValue)
                    throw new InvalidOperationException($"Rate slab #{i + 1} has FromValue > ToValue.");

                if (i > 0 && slabs[i].FromValue <= slabs[i - 1].ToValue)
                    throw new InvalidOperationException("Rate slab ranges must not overlap.");
            }
        }

        private async Task EnsureNoOverlappingRateCardAsync(int organizationId, int? excludeId, SaveRateCardDto dto)
        {
            if (!dto.IsActive) return;

            var newStart = dto.EffectiveFrom.Date;
            var newEnd = dto.EffectiveTo?.Date ?? DateTime.MaxValue.Date;

            var sameDimension = await _context.LogisticsRateCards
                .AsNoTracking()
                .Where(r => r.OrganizationId == organizationId
                            && !r.IsDeleted
                            && r.IsActive
                            && (!excludeId.HasValue || r.Id != excludeId.Value)
                            && r.CustomerId == dto.CustomerId
                            && r.RouteId == dto.RouteId
                            && r.VehicleTypeId == dto.VehicleTypeId
                            && r.MaterialCategoryId == dto.MaterialCategoryId)
                .ToListAsync();

            foreach (var existing in sameDimension)
            {
                var exStart = existing.EffectiveFrom.Date;
                var exEnd = existing.EffectiveTo?.Date ?? DateTime.MaxValue.Date;
                if (newStart <= exEnd && exStart <= newEnd)
                {
                    throw new InvalidOperationException(
                        $"Active rate card '{existing.RateCardCode}' already covers an overlapping effective date window for the same Customer/Route/VehicleType/MaterialCategory.");
                }
            }
        }

        private static RateCardDto MapRateCard(
            RateCard r,
            Dictionary<int, string> customers,
            Dictionary<int, string> routes,
            Dictionary<int, string> vehicleTypes,
            Dictionary<int, string> categories) => new()
        {
            Id = r.Id,
            RateCardCode = r.RateCardCode,
            RateCardName = r.RateCardName,
            CustomerId = r.CustomerId,
            CustomerName = r.CustomerId.HasValue && customers.TryGetValue(r.CustomerId.Value, out var cn) ? cn : null,
            RouteId = r.RouteId,
            RouteName = r.RouteId.HasValue && routes.TryGetValue(r.RouteId.Value, out var rn) ? rn : null,
            VehicleTypeId = r.VehicleTypeId,
            VehicleTypeName = r.VehicleTypeId.HasValue && vehicleTypes.TryGetValue(r.VehicleTypeId.Value, out var vn) ? vn : null,
            MaterialCategoryId = r.MaterialCategoryId,
            MaterialCategoryName = r.MaterialCategoryId.HasValue && categories.TryGetValue(r.MaterialCategoryId.Value, out var mn) ? mn : null,
            PricingModel = r.PricingModel,
            BaseRate = r.BaseRate,
            MinimumCharge = r.MinimumCharge,
            Currency = r.Currency,
            EffectiveFrom = r.EffectiveFrom,
            EffectiveTo = r.EffectiveTo,
            Priority = r.Priority,
            Notes = r.Notes,
            IsActive = r.IsActive,
            Slabs = (r.Slabs ?? Array.Empty<RateSlab>()).OrderBy(s => s.FromValue).Select(s => new RateSlabDto
            {
                Id = s.Id,
                FromValue = s.FromValue,
                ToValue = s.ToValue,
                RatePerUnit = s.RatePerUnit,
                FixedCharge = s.FixedCharge,
                UnitType = s.UnitType
            }).ToList()
        };

        private static TaxChargeConfigDto MapTaxCharge(TaxChargeConfig t) => new()
        {
            Id = t.Id,
            Code = t.Code,
            Name = t.Name,
            ChargeType = t.ChargeType,
            CalculationMode = t.CalculationMode,
            RateValue = t.RateValue,
            AppliesOn = t.AppliesOn,
            IsDefault = t.IsDefault,
            IsActive = t.IsActive
        };
    }
}
