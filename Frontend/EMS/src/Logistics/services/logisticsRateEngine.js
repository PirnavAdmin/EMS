/**
 * Deterministic RateCard matching & freight quote calculator.
 * Shared across Booking Create Form and CSV Bulk Import validation.
 */

const round2 = (value) => Math.round((Number(value || 0) + Number.EPSILON) * 100) / 100;

function isWithinEffectiveWindow(rateCard, referenceDateIso) {
  const ref = String(referenceDateIso || new Date().toISOString()).slice(0, 10);
  const from = rateCard.effectiveFrom ? String(rateCard.effectiveFrom).slice(0, 10) : null;
  const to = rateCard.effectiveTo ? String(rateCard.effectiveTo).slice(0, 10) : null;

  if (from && ref < from) return false;
  if (to && ref > to) return false;
  return true;
}

function scoreRateCardMatch(rateCard, criteria) {
  if (!rateCard || rateCard.isActive === false) return -1;
  if (!isWithinEffectiveWindow(rateCard, criteria.referenceDate)) return -1;

  let score = 0;

  if (rateCard.customerId != null) {
    if (Number(rateCard.customerId) !== Number(criteria.customerId)) return -1;
    score += 80;
  }

  if (rateCard.routeId != null) {
    if (Number(rateCard.routeId) !== Number(criteria.routeId)) return -1;
    score += 60;
  }

  if (rateCard.vehicleTypeId != null) {
    if (Number(rateCard.vehicleTypeId) !== Number(criteria.vehicleTypeId)) return -1;
    score += 40;
  }

  if (rateCard.materialCategoryId != null) {
    if (Number(rateCard.materialCategoryId) !== Number(criteria.materialCategoryId)) return -1;
    score += 20;
  }

  return score;
}

function describeMatchScope(rateCard) {
  const scopes = [];
  if (rateCard.customerId != null) scopes.push("Customer");
  if (rateCard.routeId != null) scopes.push("Route");
  if (rateCard.vehicleTypeId != null) scopes.push("Vehicle Type");
  if (rateCard.materialCategoryId != null) scopes.push("Material");
  return scopes.length > 0 ? `${scopes.join(" + ")} Specific` : "Global Default";
}

/**
 * Calculates itemized freight quote from active RateCards and TaxCharges.
 * @param {{
 *   customerId?: number|null,
 *   routeId?: number|null,
 *   vehicleTypeId?: number|null,
 *   materialCategoryId?: number|null,
 *   distanceKm?: number,
 *   weightKg?: number,
 *   manualOverrideAmount?: number|null,
 *   overrideReason?: string|null,
 *   referenceDate?: string,
 *   rateCards: import("../types/logisticsContracts").RateCardSummary[],
 *   taxCharges?: Array<Object>
 * }} params
 * @returns {import("../types/logisticsContracts").FreightQuoteBreakdown}
 */
export function calculateFreightFromRateCards({
  customerId = null,
  routeId = null,
  vehicleTypeId = null,
  materialCategoryId = null,
  distanceKm = 0,
  weightKg = 0,
  manualOverrideAmount = null,
  overrideReason = "",
  referenceDate,
  rateCards = [],
  taxCharges = [],
}) {
  const safeDistance = Math.max(0, Number(distanceKm || 0));
  const safeWeight = Math.max(0, Number(weightKg || 0));

  const ranked = rateCards
    .map((rc) => ({
      rateCard: rc,
      score: scoreRateCardMatch(rc, {
        customerId,
        routeId,
        vehicleTypeId,
        materialCategoryId,
        referenceDate,
      }),
    }))
    .filter((entry) => entry.score >= 0)
    .sort((a, b) => {
      if (b.score !== a.score) return b.score - a.score;
      return Number(a.rateCard.priority || 99) - Number(b.rateCard.priority || 99);
    });

  const best = ranked[0]?.rateCard || null;

  if (!best) {
    const fallbackAmount = round2(Math.max(1500, safeDistance * 32 + safeWeight * 1.25));
    const overrideNum =
      manualOverrideAmount !== null && manualOverrideAmount !== "" && Number.isFinite(Number(manualOverrideAmount))
        ? round2(Number(manualOverrideAmount))
        : null;
    return {
      rateCardId: null,
      rateCardCode: "DEFAULT-EST",
      rateCardName: "Standard Fallback Tariff",
      pricingModel: "PER_KM",
      matchScope: "Fallback Estimate",
      currency: "INR",
      distanceKm: safeDistance,
      chargeableWeightKg: safeWeight,
      baseAmount: fallbackAmount,
      slabAmount: 0,
      minimumApplied: false,
      minimumCharge: 1500,
      freightSubtotal: fallbackAmount,
      taxLines: [],
      totalTaxAndCharges: 0,
      quotedTotal: fallbackAmount,
      finalTotal: overrideNum !== null ? overrideNum : fallbackAmount,
      wasOverridden: overrideNum !== null,
      overrideReason: overrideNum !== null ? String(overrideReason || "").trim() : "",
      warning: "No active RateCard matched exact criteria; fallback estimate applied.",
    };
  }

  let baseAmount = 0;
  let slabAmount = 0;
  let slabRatePerUnit = 0;
  const slabs = Array.isArray(best.slabs) ? best.slabs : [];

  switch (best.pricingModel) {
    case "PER_KM":
      baseAmount = round2(safeDistance * Number(best.baseRate || 0));
      break;
    case "PER_KG":
      slabRatePerUnit = Number(best.baseRate || 0);
      baseAmount = round2(safeWeight * Number(best.baseRate || 0));
      break;
    case "FLAT":
      baseAmount = round2(Number(best.baseRate || 0));
      break;
    case "SLAB_WEIGHT": {
      baseAmount = round2(Number(best.baseRate || 0));
      const matchedSlab =
        slabs.find((s) => safeWeight >= Number(s.fromValue) && safeWeight <= Number(s.toValue)) ||
        slabs[slabs.length - 1];
      if (matchedSlab) {
        slabRatePerUnit = Number(matchedSlab.ratePerUnit || 0);
        slabAmount = round2(
          Number(matchedSlab.fixedCharge || 0) + safeWeight * Number(matchedSlab.ratePerUnit || 0)
        );
      }
      break;
    }
    case "SLAB_DISTANCE": {
      baseAmount = round2(Number(best.baseRate || 0));
      const matchedSlab =
        slabs.find((s) => safeDistance >= Number(s.fromValue) && safeDistance <= Number(s.toValue)) ||
        slabs[slabs.length - 1];
      if (matchedSlab) {
        slabAmount = round2(
          Number(matchedSlab.fixedCharge || 0) + safeDistance * Number(matchedSlab.ratePerUnit || 0)
        );
      }
      break;
    }
    default:
      baseAmount = round2(Number(best.baseRate || 0));
      break;
  }

  const rawSubtotal = round2(baseAmount + slabAmount);
  const minimumCharge = round2(Number(best.minimumCharge || 0));
  const minimumApplied = minimumCharge > 0 && rawSubtotal < minimumCharge;
  const freightSubtotal = minimumApplied ? minimumCharge : rawSubtotal;

  const activeTaxes = (taxCharges || []).filter((t) => t.isActive !== false);
  const taxLines = activeTaxes.map((tax) => {
    const rate = Number(tax.rate || 0);
    const amount =
      tax.calculationType === "FLAT"
        ? round2(rate)
        : round2((freightSubtotal * rate) / 100);
    return {
      code: tax.code,
      name: tax.name,
      calculationType: tax.calculationType,
      rate,
      amount,
    };
  });

  const totalTaxAndCharges = round2(taxLines.reduce((sum, line) => sum + line.amount, 0));
  const quotedTotal = round2(freightSubtotal + totalTaxAndCharges);

  const overrideNum =
    manualOverrideAmount !== null && manualOverrideAmount !== "" && Number.isFinite(Number(manualOverrideAmount))
      ? round2(Number(manualOverrideAmount))
      : null;
  const wasOverridden = overrideNum !== null && overrideNum !== quotedTotal;

  return {
    rateCardId: best.id,
    rateCardCode: best.rateCardCode,
    rateCardName: best.rateCardName,
    pricingModel: best.pricingModel,
    matchScope: describeMatchScope(best),
    currency: best.currency || "INR",
    distanceKm: safeDistance,
    chargeableWeightKg: safeWeight,
    baseRate: Number(best.baseRate || 0),
    slabRatePerUnit,
    effectiveRatePerKg: safeWeight > 0 ? round2(freightSubtotal / safeWeight) : 0,
    baseAmount,
    slabAmount,
    minimumApplied,
    minimumCharge,
    freightSubtotal,
    taxLines,
    totalTaxAndCharges,
    quotedTotal,
    finalTotal: wasOverridden ? overrideNum : quotedTotal,
    wasOverridden,
    overrideReason: wasOverridden ? String(overrideReason || "").trim() : "",
  };
}
