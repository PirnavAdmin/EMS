using System;
using System.Collections.Generic;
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
    public sealed class LogisticsRateCardService : LogisticsServiceBase, ILogisticsRateCardService
    {
        private readonly LogisticsOpsDbContext _logisticsDb;

        public LogisticsRateCardService(
            LogisticsOpsDbContext logisticsDb,
            ILogisticsConnectionResolver connectionResolver,
            ILogisticsFeatureFlagService featureFlagService,
            IHttpContextAccessor httpContextAccessor)
            : base(connectionResolver, featureFlagService, httpContextAccessor)
        {
            _logisticsDb = logisticsDb;
        }

        public async Task<LogisticsPagedResult<LogisticsRateCard>> GetAllAsync(
            int page = 1,
            int pageSize = 20,
            string? search = null,
            bool? isActive = null,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var (normalizedPage, normalizedSize) = NormalizePaging(page, pageSize);

            var query = _logisticsDb.RateCards
                .AsNoTracking()
                .Include(rc => rc.Slabs.OrderBy(s => s.MinWeightKg))
                .Where(rc => rc.OrganizationId == tenant.OrganizationId && !rc.IsDeleted);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(rc =>
                    rc.RateCardCode.ToLower().Contains(term) ||
                    rc.RateCardName.ToLower().Contains(term));
            }

            if (isActive.HasValue)
            {
                query = query.Where(rc => rc.IsActive == isActive.Value);
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderBy(rc => rc.RateCardName)
                .Skip((normalizedPage - 1) * normalizedSize)
                .Take(normalizedSize)
                .ToListAsync(cancellationToken);

            return new LogisticsPagedResult<LogisticsRateCard>
            {
                Items = items,
                TotalCount = total,
                Page = normalizedPage,
                PageSize = normalizedSize
            };
        }

        public async Task<LogisticsRateCard?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            return await _logisticsDb.RateCards
                .AsNoTracking()
                .Include(rc => rc.Slabs.OrderBy(s => s.MinWeightKg))
                .FirstOrDefaultAsync(rc => rc.OrganizationId == tenant.OrganizationId && rc.Id == id && !rc.IsDeleted, cancellationToken);
        }

        public async Task<LogisticsRateCard> CreateAsync(CreateLogisticsRateCardDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var code = dto.RateCardCode.Trim().ToUpperInvariant();

            if (string.IsNullOrWhiteSpace(code))
            {
                throw new ArgumentException("RateCardCode is required.");
            }

            var exists = await _logisticsDb.RateCards
                .AnyAsync(rc => rc.OrganizationId == tenant.OrganizationId && rc.RateCardCode == code, cancellationToken);
            if (exists)
            {
                throw new InvalidOperationException($"RateCardCode '{code}' already exists in this organization.");
            }

            await ValidateRateCardAsync(
                tenant.OrganizationId,
                dto.CustomerId,
                dto.RouteId,
                dto.OriginLocationId,
                dto.DestinationLocationId,
                dto.MinCharge,
                dto.EffectiveFromUtc,
                dto.EffectiveToUtc,
                dto.Slabs,
                cancellationToken);

            var entity = new LogisticsRateCard
            {
                OrganizationId = tenant.OrganizationId,
                RateCardCode = code,
                RateCardName = dto.RateCardName.Trim(),
                CustomerId = dto.CustomerId,
                RouteId = dto.RouteId,
                OriginLocationId = dto.OriginLocationId,
                DestinationLocationId = dto.DestinationLocationId,
                VehicleType = string.IsNullOrWhiteSpace(dto.VehicleType) ? null : dto.VehicleType.Trim(),
                MinCharge = dto.MinCharge,
                CurrencyCode = dto.CurrencyCode.Trim().ToUpperInvariant(),
                EffectiveFromUtc = dto.EffectiveFromUtc,
                EffectiveToUtc = dto.EffectiveToUtc,
                IsActive = dto.IsActive,
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = GetCurrentActorIdentifier(),
                Slabs = BuildSlabs(tenant.OrganizationId, dto.Slabs)
            };

            _logisticsDb.RateCards.Add(entity);
            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return entity;
        }

        public async Task<LogisticsRateCard?> UpdateAsync(int id, UpdateLogisticsRateCardDto dto, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var entity = await _logisticsDb.RateCards
                .Include(rc => rc.Slabs)
                .FirstOrDefaultAsync(rc => rc.OrganizationId == tenant.OrganizationId && rc.Id == id && !rc.IsDeleted, cancellationToken);

            if (entity == null)
            {
                return null;
            }

            await ValidateRateCardAsync(
                tenant.OrganizationId,
                dto.CustomerId,
                dto.RouteId,
                dto.OriginLocationId,
                dto.DestinationLocationId,
                dto.MinCharge,
                dto.EffectiveFromUtc,
                dto.EffectiveToUtc,
                dto.Slabs,
                cancellationToken);

            entity.RateCardName = dto.RateCardName.Trim();
            entity.CustomerId = dto.CustomerId;
            entity.RouteId = dto.RouteId;
            entity.OriginLocationId = dto.OriginLocationId;
            entity.DestinationLocationId = dto.DestinationLocationId;
            entity.VehicleType = string.IsNullOrWhiteSpace(dto.VehicleType) ? null : dto.VehicleType.Trim();
            entity.MinCharge = dto.MinCharge;
            entity.CurrencyCode = dto.CurrencyCode.Trim().ToUpperInvariant();
            entity.EffectiveFromUtc = dto.EffectiveFromUtc;
            entity.EffectiveToUtc = dto.EffectiveToUtc;
            entity.IsActive = dto.IsActive;
            entity.UpdatedAtUtc = DateTime.UtcNow;
            entity.UpdatedBy = GetCurrentActorIdentifier();

            _logisticsDb.RateCardSlabs.RemoveRange(entity.Slabs);
            entity.Slabs = BuildSlabs(tenant.OrganizationId, dto.Slabs);

            await _logisticsDb.SaveChangesAsync(cancellationToken);
            return entity;
        }

        public async Task<bool> SoftDeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);
            var entity = await _logisticsDb.RateCards
                .FirstOrDefaultAsync(rc => rc.OrganizationId == tenant.OrganizationId && rc.Id == id && !rc.IsDeleted, cancellationToken);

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

        public async Task<RateQuoteResultDto> CalculateQuoteAsync(
            CalculateRateQuoteRequestDto request,
            CancellationToken cancellationToken = default)
        {
            var tenant = await EnsureAuthorizedTenantAsync(cancellationToken);

            if (request.WeightKg <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(request.WeightKg), "WeightKg must be greater than zero.");
            }

            var effectiveAt = request.EffectiveAtUtc ?? DateTime.UtcNow;
            var normalizedVehicleType = string.IsNullOrWhiteSpace(request.VehicleType)
                ? null
                : request.VehicleType.Trim();

            var activeCards = await _logisticsDb.RateCards
                .AsNoTracking()
                .Include(rc => rc.Slabs)
                .Where(rc =>
                    rc.OrganizationId == tenant.OrganizationId &&
                    !rc.IsDeleted &&
                    rc.IsActive &&
                    rc.EffectiveFromUtc <= effectiveAt &&
                    (rc.EffectiveToUtc == null || rc.EffectiveToUtc > effectiveAt))
                .ToListAsync(cancellationToken);

            var candidates = new List<(LogisticsRateCard Card, int Specificity)>();

            foreach (var card in activeCards)
            {
                if (card.CustomerId.HasValue && card.CustomerId != request.CustomerId)
                    continue;
                if (card.RouteId.HasValue && card.RouteId != request.RouteId)
                    continue;
                if (card.OriginLocationId.HasValue && card.OriginLocationId != request.OriginLocationId)
                    continue;
                if (card.DestinationLocationId.HasValue && card.DestinationLocationId != request.DestinationLocationId)
                    continue;
                if (!string.IsNullOrWhiteSpace(card.VehicleType) &&
                    !string.Equals(card.VehicleType.Trim(), normalizedVehicleType, StringComparison.OrdinalIgnoreCase))
                    continue;

                int specificity = 0;
                if (card.CustomerId.HasValue) specificity += 16;
                if (card.RouteId.HasValue) specificity += 8;
                if (card.OriginLocationId.HasValue) specificity += 4;
                if (card.DestinationLocationId.HasValue) specificity += 4;
                if (!string.IsNullOrWhiteSpace(card.VehicleType)) specificity += 2;

                candidates.Add((card, specificity));
            }

            if (candidates.Count == 0)
            {
                throw new InvalidOperationException("No applicable active rate card found for the specified criteria.");
            }

            var maxSpecificity = candidates.Max(c => c.Specificity);
            var topCandidates = candidates.Where(c => c.Specificity == maxSpecificity).ToList();

            if (topCandidates.Count > 1)
            {
                throw new InvalidOperationException("Ambiguous rate card selection: multiple rate cards match with equal specificity.");
            }

            var selected = topCandidates[0].Card;

            // Slab rule: MinWeightKg <= WeightKg < MaxWeightKg (MaxWeightKg == null means unbounded)
            var matchedSlab = selected.Slabs
                .OrderBy(s => s.MinWeightKg)
                .FirstOrDefault(s =>
                    s.MinWeightKg <= request.WeightKg &&
                    (!s.MaxWeightKg.HasValue || request.WeightKg < s.MaxWeightKg.Value));

            if (matchedSlab == null)
            {
                throw new InvalidOperationException($"No weight slab on rate card '{selected.RateCardCode}' covers {request.WeightKg} kg.");
            }

            var finalCharge = Math.Max(matchedSlab.FlatAmount, selected.MinCharge);

            return new RateQuoteResultDto
            {
                RateCardId = selected.Id,
                RateCardCode = selected.RateCardCode,
                RateCardName = selected.RateCardName,
                SpecificityScore = maxSpecificity,
                CurrencyCode = selected.CurrencyCode,
                WeightKg = request.WeightKg,
                MatchedMinWeightKg = matchedSlab.MinWeightKg,
                MatchedMaxWeightKg = matchedSlab.MaxWeightKg,
                TierFlatAmount = matchedSlab.FlatAmount,
                MinCharge = selected.MinCharge,
                FinalCharge = finalCharge
            };
        }

        private async Task ValidateRateCardAsync(
            int organizationId,
            int? customerId,
            int? routeId,
            int? originLocationId,
            int? destinationLocationId,
            decimal minCharge,
            DateTime effectiveFromUtc,
            DateTime? effectiveToUtc,
            List<LogisticsRateCardSlabDto> slabs,
            CancellationToken cancellationToken)
        {
            if (minCharge < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(minCharge), "MinCharge cannot be negative.");
            }

            if (effectiveToUtc.HasValue && effectiveToUtc.Value <= effectiveFromUtc)
            {
                throw new ArgumentException("EffectiveToUtc must be greater than EffectiveFromUtc.");
            }

            if (customerId.HasValue)
            {
                var customerOk = await _logisticsDb.Customers
                    .AsNoTracking()
                    .AnyAsync(c => c.OrganizationId == organizationId && c.Id == customerId.Value && !c.IsDeleted, cancellationToken);
                if (!customerOk)
                {
                    throw new InvalidOperationException("Referenced CustomerId does not exist in this organization.");
                }
            }

            if (routeId.HasValue)
            {
                var routeOk = await _logisticsDb.Routes
                    .AsNoTracking()
                    .AnyAsync(r => r.OrganizationId == organizationId && r.Id == routeId.Value && !r.IsDeleted, cancellationToken);
                if (!routeOk)
                {
                    throw new InvalidOperationException("Referenced RouteId does not exist in this organization.");
                }
            }

            if (originLocationId.HasValue)
            {
                var originOk = await _logisticsDb.Locations
                    .AsNoTracking()
                    .AnyAsync(l => l.OrganizationId == organizationId && l.Id == originLocationId.Value && !l.IsDeleted, cancellationToken);
                if (!originOk)
                {
                    throw new InvalidOperationException("Referenced OriginLocationId does not exist in this organization.");
                }
            }

            if (destinationLocationId.HasValue)
            {
                var destOk = await _logisticsDb.Locations
                    .AsNoTracking()
                    .AnyAsync(l => l.OrganizationId == organizationId && l.Id == destinationLocationId.Value && !l.IsDeleted, cancellationToken);
                if (!destOk)
                {
                    throw new InvalidOperationException("Referenced DestinationLocationId does not exist in this organization.");
                }
            }

            ValidateSlabs(slabs);
        }

        public static void ValidateSlabs(List<LogisticsRateCardSlabDto> slabs)
        {
            if (slabs == null || slabs.Count == 0)
            {
                throw new ArgumentException("At least one rate card slab is required.");
            }

            var ordered = slabs.OrderBy(s => s.MinWeightKg).ToList();

            for (int i = 0; i < ordered.Count; i++)
            {
                var current = ordered[i];

                if (current.MinWeightKg < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(slabs), "Slab MinWeightKg cannot be negative.");
                }

                if (current.FlatAmount < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(slabs), "Slab FlatAmount cannot be negative.");
                }

                if (current.MaxWeightKg.HasValue && current.MaxWeightKg.Value <= current.MinWeightKg)
                {
                    throw new ArgumentException("Slab MaxWeightKg must be strictly greater than MinWeightKg.");
                }

                if (i < ordered.Count - 1)
                {
                    var next = ordered[i + 1];

                    if (next.MinWeightKg == current.MinWeightKg)
                    {
                        throw new ArgumentException($"Duplicate slab MinWeightKg '{current.MinWeightKg}'.");
                    }

                    if (!current.MaxWeightKg.HasValue)
                    {
                        throw new ArgumentException("Only the final slab may have a null (unbounded) MaxWeightKg.");
                    }

                    if (next.MinWeightKg < current.MaxWeightKg.Value)
                    {
                        throw new ArgumentException(
                            $"Overlapping weight slabs detected between [{current.MinWeightKg}, {current.MaxWeightKg}) and [{next.MinWeightKg}, {next.MaxWeightKg?.ToString() ?? "∞"}).");
                    }
                }
            }
        }

        private static List<LogisticsRateCardSlab> BuildSlabs(int organizationId, List<LogisticsRateCardSlabDto> slabs)
        {
            return slabs
                .OrderBy(s => s.MinWeightKg)
                .Select(s => new LogisticsRateCardSlab
                {
                    OrganizationId = organizationId,
                    MinWeightKg = s.MinWeightKg,
                    MaxWeightKg = s.MaxWeightKg,
                    FlatAmount = s.FlatAmount
                })
                .ToList();
        }
    }
}
