using System.Security.Claims;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.DTOs.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Services.Logistics
{
    public class RateCalculationService : IRateCalculationService
    {
        private readonly AppDbContext _context;
        private readonly ICommercialMastersService _commercialMastersService;

        public RateCalculationService(
            AppDbContext context,
            ICommercialMastersService commercialMastersService)
        {
            _context = context;
            _commercialMastersService = commercialMastersService;
        }

        public async Task<QuoteCalculationResponseDto> CalculateQuoteAsync(
            int organizationId,
            string actor,
            QuoteCalculationRequestDto request,
            ClaimsPrincipal? user = null)
        {
            var asOf = (request.AsOfDate ?? DateTime.UtcNow).Date;

            var candidates = await _context.LogisticsRateCards
                .AsNoTracking()
                .Include(r => r.Slabs)
                .Where(r => r.OrganizationId == organizationId
                            && !r.IsDeleted
                            && r.IsActive
                            && r.EffectiveFrom <= asOf
                            && (r.EffectiveTo == null || r.EffectiveTo >= asOf))
                .ToListAsync();

            var bestCard = candidates
                .Where(c => (!c.CustomerId.HasValue || c.CustomerId == request.CustomerId)
                            && (!c.RouteId.HasValue || c.RouteId == request.RouteId)
                            && (!c.VehicleTypeId.HasValue || c.VehicleTypeId == request.VehicleTypeId)
                            && (!c.MaterialCategoryId.HasValue || c.MaterialCategoryId == request.MaterialCategoryId))
                .OrderByDescending(c =>
                    (c.CustomerId.HasValue ? 8 : 0) +
                    (c.RouteId.HasValue ? 4 : 0) +
                    (c.VehicleTypeId.HasValue ? 2 : 0) +
                    (c.MaterialCategoryId.HasValue ? 1 : 0))
                .ThenBy(c => c.Priority)
                .FirstOrDefault();

            decimal baseAmount = 0m;
            decimal slabAmount = 0m;
            string currency = "INR";
            string pricingModel = bestCard?.PricingModel ?? "NONE";

            if (bestCard != null)
            {
                currency = bestCard.Currency;
                switch (bestCard.PricingModel.ToUpperInvariant())
                {
                    case "FLAT":
                        baseAmount = bestCard.BaseRate;
                        break;
                    case "PER_KM":
                        baseAmount = bestCard.BaseRate * Math.Max(0, request.DistanceKm);
                        break;
                    case "PER_KG":
                        baseAmount = bestCard.BaseRate * Math.Max(0, request.WeightKg);
                        break;
                    case "SLAB_WEIGHT":
                    case "SLAB_DISTANCE":
                        baseAmount = bestCard.BaseRate;
                        var measure = bestCard.PricingModel.Equals("SLAB_DISTANCE", StringComparison.OrdinalIgnoreCase)
                            ? request.DistanceKm
                            : request.WeightKg;
                        var matchedSlab = bestCard.Slabs
                            .OrderBy(s => s.FromValue)
                            .FirstOrDefault(s => measure >= s.FromValue && measure <= s.ToValue)
                            ?? bestCard.Slabs.OrderByDescending(s => s.ToValue).FirstOrDefault();
                        if (matchedSlab != null)
                        {
                            slabAmount = matchedSlab.FixedCharge + (matchedSlab.RatePerUnit * Math.Max(0, measure));
                        }
                        break;
                    default:
                        baseAmount = bestCard.BaseRate;
                        break;
                }

                var rawSub = baseAmount + slabAmount;
                if (bestCard.MinimumCharge > 0 && rawSub < bestCard.MinimumCharge)
                {
                    baseAmount = bestCard.MinimumCharge;
                    slabAmount = 0m;
                }
            }

            var subtotal = Math.Round(baseAmount + slabAmount, 2);

            var activeCharges = await _context.LogisticsTaxChargeConfigs
                .AsNoTracking()
                .Where(t => t.OrganizationId == organizationId && !t.IsDeleted && t.IsActive && t.IsDefault)
                .OrderBy(t => t.ChargeType)
                .ToListAsync();

            var taxLines = new List<QuoteTaxLineDto>();
            decimal runningCharges = 0m;

            foreach (var cfg in activeCharges)
            {
                decimal amount = string.Equals(cfg.CalculationMode, "PERCENTAGE", StringComparison.OrdinalIgnoreCase)
                    ? Math.Round(subtotal * (cfg.RateValue / 100m), 2)
                    : Math.Round(cfg.RateValue, 2);

                if (string.Equals(cfg.ChargeType, "DISCOUNT", StringComparison.OrdinalIgnoreCase))
                {
                    amount = -Math.Abs(amount);
                }

                runningCharges += amount;
                taxLines.Add(new QuoteTaxLineDto
                {
                    ConfigId = cfg.Id,
                    Code = cfg.Code,
                    Name = cfg.Name,
                    ChargeType = cfg.ChargeType,
                    CalculationMode = cfg.CalculationMode,
                    RateValue = cfg.RateValue,
                    Amount = amount
                });
            }

            var quotedTotal = Math.Round(subtotal + runningCharges, 2);
            var finalTotal = quotedTotal;
            bool wasOverridden = false;

            if (request.ManualOverrideAmount.HasValue)
            {
                var settings = await _context.LogisticsSettings
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s => s.OrganizationId == organizationId);

                if (settings != null && !settings.AllowRateOverride)
                    throw new InvalidOperationException("Manual rate overrides are disabled in Logistics Settings.");

                if (string.IsNullOrWhiteSpace(request.OverrideReason))
                    throw new InvalidOperationException("OverrideReason is required when overriding a quoted rate.");

                finalTotal = Math.Round(request.ManualOverrideAmount.Value, 2);
                wasOverridden = true;

                if (request.RecordOverrideAudit)
                {
                    await _commercialMastersService.RecordRateOverrideAuditAsync(
                        organizationId,
                        actor,
                        new CreateRateOverrideAuditDto
                        {
                            RateCardId = bestCard?.Id,
                            ReferenceType = string.IsNullOrWhiteSpace(request.ReferenceType) ? "QUOTE_SIMULATION" : request.ReferenceType.Trim(),
                            ReferenceId = string.IsNullOrWhiteSpace(request.ReferenceId) ? null : request.ReferenceId.Trim(),
                            QuotedAmount = quotedTotal,
                            OverriddenAmount = finalTotal,
                            OverrideReason = request.OverrideReason.Trim(),
                            ApprovedBy = actor
                        },
                        user);
                }
            }

            return new QuoteCalculationResponseDto
            {
                RateCardId = bestCard?.Id,
                RateCardCode = bestCard?.RateCardCode,
                RateCardName = bestCard?.RateCardName,
                PricingModel = pricingModel,
                Currency = currency,
                BaseAmount = Math.Round(baseAmount, 2),
                SlabAmount = Math.Round(slabAmount, 2),
                SubtotalBeforeTax = subtotal,
                TaxLines = taxLines,
                TotalTaxAndCharges = Math.Round(runningCharges, 2),
                QuotedTotal = quotedTotal,
                FinalTotal = finalTotal,
                WasOverridden = wasOverridden,
                OverrideReason = request.OverrideReason
            };
        }
    }
}
