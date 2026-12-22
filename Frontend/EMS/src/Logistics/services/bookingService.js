import { API } from "../../api/endpoints";
const LOGISTICS_API = API.LOGISTICS;
import { extractCollection } from "../../utils/collections";
import {
  logisticsDelete,
  logisticsGet,
  logisticsPatch,
  logisticsPost,
  logisticsPut,
  requestWithMockFallback,
} from "./logisticsHttp";
import { calculateFreightFromRateCards } from "./logisticsRateEngine";
import { logisticsMockStore } from "./mock/logisticsMockStore";

const delay = (ms = 180) => new Promise((resolve) => setTimeout(resolve, ms));

const CSV_TEMPLATE_HEADERS = [
  "bookingRef",
  "customerCode",
  "routeCode",
  "vehicleTypeCode",
  "scheduledPickupAt",
  "serviceType",
  "paymentMode",
  "itemSku",
  "itemDescription",
  "materialCategoryCode",
  "quantity",
  "unitType",
  "weightKg",
  "volumeCbm",
  "notes",
];

const VALID_SERVICE_TYPES = new Set(["FTL", "LTL", "EXPRESS", "COLD_CHAIN"]);
const VALID_PAYMENT_MODES = new Set(["CREDIT", "PREPAID", "TO_PAY"]);
const VALID_UNIT_TYPES = new Set(["BOX", "PALLET", "CARTON", "UNIT", "BAG"]);

/**
 * RFC-4180 aware CSV line parser supporting quoted fields and escaped quotes.
 * @param {string} csvText
 * @returns {{ headers: string[], rows: Array<Record<string, string>> }}
 */
export function parseCsvText(csvText) {
  const text = String(csvText || "").replace(/^\uFEFF/, "").trim();
  if (!text) return { headers: [], rows: [] };

  const parseLine = (line) => {
    const cells = [];
    let current = "";
    let inQuotes = false;

    for (let i = 0; i < line.length; i += 1) {
      const ch = line[i];
      if (ch === '"') {
        if (inQuotes && line[i + 1] === '"') {
          current += '"';
          i += 1;
        } else {
          inQuotes = !inQuotes;
        }
      } else if (ch === "," && !inQuotes) {
        cells.push(current.trim());
        current = "";
      } else {
        current += ch;
      }
    }
    cells.push(current.trim());
    return cells;
  };

  const rawLines = text
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter((line) => line.length > 0);

  if (rawLines.length === 0) return { headers: [], rows: [] };

  const headers = parseLine(rawLines[0]);
  const rows = rawLines.slice(1).map((line, index) => {
    const values = parseLine(line);
    const record = { __rowNumber: index + 2 };
    headers.forEach((header, colIdx) => {
      record[header] = values[colIdx] ?? "";
    });
    return record;
  });

  return { headers, rows };
}

const BATCH_MOCK_STORAGE_KEY = "ems_logistics_import_batches_v1";

/**
 * Maps UI booking form fields into the POST /api/logistics/bookings request DTO.
 */
function toSwaggerBookingCreatePayload(payload = {}) {
  return {
    externalReference:
      payload.externalReference ||
      payload.bookingNumber ||
      `ORD-${Date.now().toString(36).toUpperCase()}`,
    customerId: Number(payload.customerId),
    routeId: Number(payload.routeId),
    pickupLocationId: Number(payload.pickupLocationId || 1),
    deliveryLocationId: Number(payload.deliveryLocationId || 2),
    vehicleType: String(
      payload.vehicleType || payload.vehicleTypeCode || payload.vehicleTypeName || "Truck-14FT"
    ).trim(),
    notes: String(payload.notes || "").trim(),
    items: (Array.isArray(payload.items) ? payload.items : []).map((item) => ({
      itemDescription: String(item.itemDescription || item.description || "Cargo Item").trim(),
      skuCode: String(item.skuCode || "").trim() || undefined,
      quantity: Math.max(1, Number(item.quantity || 1)),
      weightKg: Math.max(0.1, Number(item.weightKg || 1)),
    })),
  };
}

/**
 * Maps UI booking form fields into the PUT /api/logistics/bookings/{id} request DTO.
 */
function toSwaggerBookingUpdatePayload(payload = {}) {
  return {
    routeId: Number(payload.routeId),
    pickupLocationId: Number(payload.pickupLocationId || 1),
    deliveryLocationId: Number(payload.deliveryLocationId || 2),
    vehicleType: String(
      payload.vehicleType || payload.vehicleTypeCode || payload.vehicleTypeName || "Truck-14FT"
    ).trim(),
    notes: String(payload.notes || "").trim(),
    items: (Array.isArray(payload.items) ? payload.items : []).map((item) => ({
      itemDescription: String(item.itemDescription || item.description || "Cargo Item").trim(),
      skuCode: String(item.skuCode || "").trim() || undefined,
      quantity: Math.max(1, Number(item.quantity || 1)),
      weightKg: Math.max(0.1, Number(item.weightKg || 1)),
    })),
  };
}

/**
 * Normalizes a backend Bulk Import Batch DTO into consistent UI fields.
 */
function normalizeBulkImportBatch(raw = {}) {
  return {
    ...raw,
    id: raw.id,
    clientBatchId: raw.clientBatchId || raw.batchCode || `BATCH-${raw.id}`,
    originalFileName: raw.originalFileName || raw.fileName || "bulk-import.json",
    status: raw.status || "Completed",
    totalRows: Number(raw.totalRows ?? 0),
    successCount: Number(raw.successCount ?? raw.importedCount ?? 0),
    failureCount: Number(raw.failureCount ?? 0),
    rowErrors: Array.isArray(raw.rowErrors) ? raw.rowErrors : [],
    createdAtUtc: raw.createdAtUtc || raw.createdAt || "",
    completedAtUtc: raw.completedAtUtc || "",
  };
}

/**
 * Normalizes a backend Swagger BookingDto (GET /api/logistics/bookings) or local mock booking
 * into the consistent UI BookingRecord contract.
 * When EF Core omits nested nav properties (customer: null, route: null), resolves friendly names
 * from Customer / Route lookup maps before falling back to Customer/Route ID labels.
 */
function normalizeBookingRecord(raw = {}, lookup = {}) {
  const customerMap = lookup.customerMap || new Map();
  const routeMap = lookup.routeMap || new Map();

  const matchedCustomer = customerMap.get(Number(raw.customerId));
  const matchedRoute = routeMap.get(Number(raw.routeId));

  const bookingDate =
    raw.bookingDate ||
    String(raw.createdAtUtc || raw.pricedAtUtc || raw.updatedAtUtc || "").slice(0, 10) ||
    new Date().toISOString().slice(0, 10);

  const normalizedStatus = String(raw.status || "DRAFT").trim();
  const statusUpper = normalizedStatus.toUpperCase();

  const freightAmount = Number(
    raw.freightAmount ?? raw.calculatedFreightAmount ?? raw.quote?.finalTotal ?? 0
  );
  const currency = raw.currency || raw.currencyCode || raw.quote?.currency || "INR";

  const items = Array.isArray(raw.items)
    ? raw.items.map((item, idx) => ({
        id: item.id || `itm-${raw.id || idx}-${idx}`,
        lineNo: item.lineNo ?? item.lineNumber ?? idx + 1,
        skuCode: item.skuCode || "",
        description: item.description || item.itemDescription || "Cargo Item",
        materialCategoryId: item.materialCategoryId ?? null,
        quantity: Number(item.quantity ?? 1),
        unitType: item.unitType || item.packageType || "BOX",
        weightKg: Number(item.weightKg ?? 0),
        volumeCbm: Number(item.volumeCbm ?? 0),
        declaredValue: Number(item.declaredValue ?? 0),
        isFragile: Boolean(item.isFragile),
      }))
    : [];

  const totalPackages =
    raw.totalQuantity ??
    raw.totalPackages ??
    items.reduce((sum, item) => sum + Number(item.quantity || 0), 0);

  const quote = raw.quote || {
    rateCardId: raw.rateCardId ?? null,
    rateCardCode: raw.rateCardCodeSnapshot || raw.rateCard?.rateCardCode || "RATE",
    rateCardName:
      raw.rateCardNameSnapshot || raw.rateCard?.rateCardName || "Applied RateCard Tariff",
    pricingModel: "FLAT",
    matchScope: "Snapshot Tariff",
    currency,
    baseAmount: Number(raw.tierFlatAmountSnapshot ?? freightAmount),
    minimumCharge: Number(raw.minChargeSnapshot ?? 0),
    freightSubtotal: freightAmount,
    taxLines: [],
    finalTotal: freightAmount,
    quotedTotal: freightAmount,
    wasOverridden: false,
  };

  // Bookings in "Consigned" state already have an associated LR consignment linked
  const consignmentCount =
    raw.consignmentCount != null
      ? Number(raw.consignmentCount)
      : statusUpper === "CONSIGNED"
        ? 1
        : 0;

  return {
    ...raw,
    id: raw.id,
    bookingNumber: raw.bookingNumber || `BK-${raw.id}`,
    externalReference: raw.externalReference || "",
    bookingDate,
    scheduledPickupAt: raw.scheduledPickupAt || raw.pricedAtUtc || `${bookingDate}T10:00`,
    customerId: raw.customerId,
    customerCode:
      raw.customerCode ||
      raw.customer?.customerCode ||
      matchedCustomer?.customerCode ||
      (raw.customerId != null ? `CUST-${raw.customerId}` : ""),
    customerName:
      raw.customerName ||
      raw.customer?.customerName ||
      matchedCustomer?.customerName ||
      (raw.customerId != null ? `Customer #${raw.customerId}` : "Walk-in Customer"),
    routeId: raw.routeId,
    routeCode: raw.routeCode || raw.route?.routeCode || matchedRoute?.routeCode || "",
    routeName:
      raw.routeName ||
      raw.route?.routeName ||
      matchedRoute?.routeName ||
      (raw.routeId != null ? `Route #${raw.routeId}` : "Point-to-Point Corridor"),
    originName: raw.originName || raw.pickupLocation?.name || matchedRoute?.originName || "Origin Hub",
    destinationName:
      raw.destinationName ||
      raw.deliveryLocation?.name ||
      matchedRoute?.destinationName ||
      "Destination Hub",
    distanceKm: Number(raw.distanceKm ?? matchedRoute?.totalDistanceKm ?? 0),
    vehicleTypeName: raw.vehicleTypeName || raw.vehicleType || "Unassigned",
    serviceType: raw.serviceType || "FTL",
    paymentMode: raw.paymentMode || "CREDIT",
    status: normalizedStatus,
    items,
    totalQuantity: Number(totalPackages),
    totalWeightKg: Number(raw.totalWeightKg ?? 0),
    totalVolumeCbm: Number(raw.totalVolumeCbm ?? 0),
    quote,
    freightAmount,
    currency,
    consignmentCount,
    notes: raw.notes || "",
  };
}

function computeKpis(bookings = []) {
  const todayIso = new Date().toISOString().slice(0, 10);
  const isClosed = (s) => {
    const up = String(s || "").toUpperCase();
    return up === "CANCELLED" || up === "COMPLETED";
  };

  const active = bookings.filter((b) => String(b.status || "").toUpperCase() !== "CANCELLED");
  const open = bookings.filter((b) => !isClosed(b.status));
  const today = bookings.filter(
    (b) =>
      String(b.bookingDate || "").slice(0, 10) === todayIso ||
      String(b.scheduledPickupAt || "").slice(0, 10) === todayIso
  );
  const unassigned = open.filter(
    (b) =>
      Number(b.consignmentCount || 0) === 0 &&
      String(b.status || "").toUpperCase() !== "CONSIGNED"
  );

  return {
    totalBookings: bookings.length,
    openCount: open.length,
    todayCount: today.length,
    unassignedCount: unassigned.length,
    pendingCount: bookings.filter((b) => String(b.status || "").toUpperCase() === "PENDING_APPROVAL").length,
    confirmedCount: bookings.filter((b) => {
      const up = String(b.status || "").toUpperCase();
      return up === "CONFIRMED" || up === "CONSIGNED";
    }).length,
    totalFreightValue: Math.round(active.reduce((sum, b) => sum + Number(b.freightAmount || 0), 0)),
    currency: bookings[0]?.currency || "INR",
  };
}

function buildBookingEntityFromPayload(payload, state, existing = null) {
  const customer = state.customers.find((c) => Number(c.id) === Number(payload.customerId));
  const route = state.routes.find((r) => Number(r.id) === Number(payload.routeId));
  const vehicleType =
    state.vehicleTypes.find((v) => Number(v.id) === Number(payload.vehicleTypeId)) || null;

  if (!customer) throw new Error("Selected customer does not exist.");
  if (!route) throw new Error("Selected route does not exist.");

  const itemsInput = Array.isArray(payload.items) ? payload.items : [];
  if (itemsInput.length === 0) throw new Error("At least one cargo item is required.");

  const bookingDate = existing?.bookingDate || new Date().toISOString().slice(0, 10);
  const normalizedItems = itemsInput.map((item, idx) => {
    const mat =
      state.materialCategories.find((m) => Number(m.id) === Number(item.materialCategoryId)) ||
      state.materialCategories[0];
    return {
      id: item.id || `itm-${Date.now()}-${idx + 1}`,
      lineNo: idx + 1,
      skuCode: String(item.skuCode || "").trim() || `SKU-${idx + 1}`,
      description: String(item.description || "").trim(),
      materialCategoryId: mat?.id ?? null,
      materialCategoryCode: mat?.code ?? "",
      materialCategoryName: mat?.name ?? "General Cargo",
      quantity: Math.max(1, Number(item.quantity || 1)),
      unitType: item.unitType || "BOX",
      weightKg: Math.max(0.1, Number(item.weightKg || 0)),
      volumeCbm: Math.max(0, Number(item.volumeCbm || 0)),
      declaredValue: Math.max(0, Number(item.declaredValue || 0)),
      isFragile: Boolean(item.isFragile),
      isHazmat: Boolean(item.isHazmat || mat?.isHazmat),
    };
  });

  const totalQuantity = normalizedItems.reduce((s, x) => s + x.quantity, 0);
  const totalWeightKg = Math.round(normalizedItems.reduce((s, x) => s + x.weightKg, 0) * 100) / 100;
  const totalVolumeCbm = Math.round(normalizedItems.reduce((s, x) => s + x.volumeCbm, 0) * 100) / 100;

  const quote = calculateFreightFromRateCards({
    customerId: customer.id,
    routeId: route.id,
    vehicleTypeId: vehicleType?.id ?? null,
    materialCategoryId: normalizedItems[0]?.materialCategoryId ?? null,
    distanceKm: route.totalDistanceKm,
    weightKg: totalWeightKg,
    manualOverrideAmount: payload.manualOverrideAmount,
    overrideReason: payload.overrideReason,
    referenceDate: bookingDate,
    rateCards: state.rateCards,
    taxCharges: state.taxCharges,
  });

  const nowIso = new Date().toISOString();
  const id = existing?.id || state.nextBookingId;
  const bookingNumber =
    existing?.bookingNumber ||
    payload.bookingNumber ||
    `BK-2026-${String(state.nextBookingSeq).padStart(4, "0")}`;

  return {
    id,
    bookingNumber,
    bookingDate,
    scheduledPickupAt: payload.scheduledPickupAt || `${bookingDate}T10:00`,
    expectedDeliveryAt: payload.expectedDeliveryAt || null,
    customerId: customer.id,
    customerCode: customer.customerCode,
    customerName: customer.customerName,
    customerAddressId: payload.customerAddressId ? Number(payload.customerAddressId) : null,
    pickupAddress: payload.pickupAddress || `${route.originName}`,
    deliveryAddress: payload.deliveryAddress || `${route.destinationName}`,
    routeId: route.id,
    routeCode: route.routeCode,
    routeName: route.routeName,
    originName: route.originName,
    destinationName: route.destinationName,
    distanceKm: route.totalDistanceKm,
    vehicleTypeId: vehicleType?.id ?? null,
    vehicleTypeCode: vehicleType?.code ?? "",
    vehicleTypeName: vehicleType?.name ?? "Unassigned",
    serviceType: payload.serviceType || "FTL",
    priority: payload.priority || "STANDARD",
    paymentMode: payload.paymentMode || "CREDIT",
    status: payload.status || existing?.status || "PENDING_APPROVAL",
    items: normalizedItems,
    totalQuantity,
    totalWeightKg,
    totalVolumeCbm,
    quote,
    freightAmount: quote.finalTotal,
    currency: quote.currency,
    notes: String(payload.notes || "").trim(),
    consignmentCount: existing?.consignmentCount ?? 0,
    createdBy: existing?.createdBy || "ops.user@peoplehrsync.com",
    createdAt: existing?.createdAt || nowIso,
    updatedAt: nowIso,
  };
}

function validateCsvRowsLocally(parsedRows, state) {
  const errors = [];
  const validGroups = new Map();
  const seenRefs = new Set(state.bookings.map((b) => String(b.bookingNumber).toUpperCase()));

  parsedRows.forEach((raw, idx) => {
    const rowNumber = raw.__rowNumber || idx + 2;
    const bookingRef = String(raw.bookingRef || `AUTO-ROW-${rowNumber}`).trim();
    const rowErrors = [];

    const addErr = (field, value, message, severity = "error") => {
      const entry = { rowNumber, bookingRef, field, value: String(value ?? ""), message, severity };
      rowErrors.push(entry);
      errors.push(entry);
    };

    if (raw.bookingRef && seenRefs.has(bookingRef.toUpperCase())) {
      addErr("bookingRef", bookingRef, "Booking reference already exists in system.");
    }

    const customer = state.customers.find(
      (c) => String(c.customerCode).toUpperCase() === String(raw.customerCode || "").trim().toUpperCase()
    );
    if (!String(raw.customerCode || "").trim()) {
      addErr("customerCode", raw.customerCode, "customerCode is required.");
    } else if (!customer) {
      addErr("customerCode", raw.customerCode, "Unknown customerCode (not found in Customer Master).");
    }

    const route = state.routes.find(
      (r) => String(r.routeCode).toUpperCase() === String(raw.routeCode || "").trim().toUpperCase()
    );
    if (!String(raw.routeCode || "").trim()) {
      addErr("routeCode", raw.routeCode, "routeCode is required.");
    } else if (!route) {
      addErr("routeCode", raw.routeCode, "Unknown routeCode (not found in Route Master).");
    }

    const vtCode = String(raw.vehicleTypeCode || "").trim().toUpperCase();
    const vehicleType = vtCode
      ? state.vehicleTypes.find((v) => String(v.code).toUpperCase() === vtCode)
      : state.vehicleTypes[0];
    if (vtCode && !vehicleType) {
      addErr("vehicleTypeCode", raw.vehicleTypeCode, "Unknown vehicleTypeCode.");
    }

    const matCode = String(raw.materialCategoryCode || "").trim().toUpperCase();
    const material = matCode
      ? state.materialCategories.find((m) => String(m.code).toUpperCase() === matCode)
      : state.materialCategories[0];
    if (matCode && !material) {
      addErr("materialCategoryCode", raw.materialCategoryCode, "Unknown materialCategoryCode.");
    }

    if (!String(raw.itemDescription || "").trim()) {
      addErr("itemDescription", raw.itemDescription, "itemDescription is required.");
    }

    const quantity = Number(raw.quantity);
    if (!Number.isFinite(quantity) || quantity <= 0) {
      addErr("quantity", raw.quantity, "quantity must be a positive number.");
    }

    const weightKg = Number(raw.weightKg);
    if (!Number.isFinite(weightKg) || weightKg <= 0) {
      addErr("weightKg", raw.weightKg, "weightKg must be greater than 0.");
    }

    const serviceType = String(raw.serviceType || "FTL").trim().toUpperCase();
    if (!VALID_SERVICE_TYPES.has(serviceType)) {
      addErr("serviceType", raw.serviceType, "serviceType must be FTL, LTL, EXPRESS, or COLD_CHAIN.");
    }

    const paymentMode = String(raw.paymentMode || "CREDIT").trim().toUpperCase();
    if (!VALID_PAYMENT_MODES.has(paymentMode)) {
      addErr("paymentMode", raw.paymentMode, "paymentMode must be CREDIT, PREPAID, or TO_PAY.");
    }

    const unitType = String(raw.unitType || "BOX").trim().toUpperCase();
    if (!VALID_UNIT_TYPES.has(unitType)) {
      addErr("unitType", raw.unitType, "unitType must be BOX, PALLET, CARTON, UNIT, or BAG.");
    }

    const pickupAt = String(raw.scheduledPickupAt || "").trim();
    if (pickupAt && Number.isNaN(Date.parse(pickupAt))) {
      addErr("scheduledPickupAt", pickupAt, "scheduledPickupAt must be a valid ISO date/time.");
    }

    const hasBlockingError = rowErrors.some((e) => e.severity === "error");
    if (!hasBlockingError && customer && route) {
      const groupKey = raw.bookingRef ? bookingRef.toUpperCase() : `ROW-${rowNumber}`;
      const existingGroup = validGroups.get(groupKey) || {
        bookingRef,
        customerId: customer.id,
        customerName: customer.customerName,
        routeId: route.id,
        routeName: route.routeName,
        distanceKm: route.totalDistanceKm,
        vehicleTypeId: vehicleType?.id ?? null,
        vehicleTypeName: vehicleType?.name ?? "Auto",
        scheduledPickupAt: pickupAt || `${new Date().toISOString().slice(0, 10)}T10:00`,
        serviceType,
        paymentMode,
        notes: raw.notes || "",
        items: [],
      };

      existingGroup.items.push({
        skuCode: raw.itemSku || `CSV-${rowNumber}`,
        description: raw.itemDescription,
        materialCategoryId: material?.id ?? 1,
        quantity,
        unitType,
        weightKg,
        volumeCbm: Number(raw.volumeCbm || 1),
        declaredValue: 0,
      });

      validGroups.set(groupKey, existingGroup);
    }
  });

  const validBookingsPreview = Array.from(validGroups.values()).map((group) => {
    const totalWeightKg = group.items.reduce((s, item) => s + item.weightKg, 0);
    const quote = calculateFreightFromRateCards({
      customerId: group.customerId,
      routeId: group.routeId,
      vehicleTypeId: group.vehicleTypeId,
      materialCategoryId: group.items[0]?.materialCategoryId ?? null,
      distanceKm: group.distanceKm,
      weightKg: totalWeightKg,
      rateCards: state.rateCards,
      taxCharges: state.taxCharges,
    });
    return {
      ...group,
      totalWeightKg,
      totalQuantity: group.items.reduce((s, item) => s + item.quantity, 0),
      freightAmount: quote.finalTotal,
      rateCardCode: quote.rateCardCode,
      currency: quote.currency,
    };
  });

  const errorRowNumbers = new Set(errors.filter((e) => e.severity === "error").map((e) => e.rowNumber));

  return {
    totalRows: parsedRows.length,
    validRowCount: Math.max(0, parsedRows.length - errorRowNumbers.size),
    errorRowCount: errorRowNumbers.size,
    validBookingCount: validBookingsPreview.length,
    projectedFreightTotal: Math.round(validBookingsPreview.reduce((s, b) => s + b.freightAmount, 0)),
    currency: "INR",
    errors,
    validBookingsPreview,
  };
}

const bookingService = {
  /**
   * Loads master reference options for Booking creation & filtering.
   */
  getBookingReferenceData: async () => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const [customers, routes, vehicleTypes, materialCategories, rateCards, taxCharges] =
          await Promise.all([
            logisticsGet(LOGISTICS_API.MASTERS.CUSTOMERS.LIST),
            logisticsGet(LOGISTICS_API.MASTERS.ROUTES.LIST),
            logisticsGet(LOGISTICS_API.MASTERS.VEHICLE_TYPES.LIST),
            logisticsGet(LOGISTICS_API.MASTERS.MATERIAL_CATEGORIES.LIST),
            logisticsGet(LOGISTICS_API.MASTERS.RATE_CARDS.LIST),
            logisticsGet(LOGISTICS_API.MASTERS.TAX_CHARGES.LIST),
          ]);
        return {
          customers: extractCollection(customers),
          routes: extractCollection(routes),
          vehicleTypes: extractCollection(vehicleTypes),
          materialCategories: extractCollection(materialCategories),
          rateCards: extractCollection(rateCards),
          taxCharges: extractCollection(taxCharges),
        };
      },
      mock: async () => {
        await delay(140);
        const state = logisticsMockStore.getState();
        return {
          customers: state.customers,
          routes: state.routes,
          vehicleTypes: state.vehicleTypes,
          materialCategories: state.materialCategories,
          rateCards: state.rateCards,
          taxCharges: state.taxCharges,
        };
      },
    });
    return { ...data, isMockData };
  },

  /**
   * Lists bookings via GET /api/logistics/bookings?page=1&pageSize=20&search=&status=
   * with fallback to local mock data when offline or endpoint is unavailable.
   * @param {{ page?: number, pageSize?: number, status?: string, serviceType?: string, search?: string }} [filters]
   * @returns {Promise<import("../types/logisticsContracts").BookingListResult>}
   */
  listBookings: async (filters = {}) => {
    const page = Math.max(1, Number(filters.page || 1));
    const pageSize = Math.max(1, Number(filters.pageSize || 20));
    const queryParams = {
      page,
      pageSize,
    };
    if (filters.search && String(filters.search).trim()) {
      queryParams.search = String(filters.search).trim();
    }
    if (filters.status && String(filters.status).toUpperCase() !== "ALL") {
      queryParams.status = filters.status;
    }

    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const [res, customersRes, routesRes] = await Promise.all([
          logisticsGet(LOGISTICS_API.BOOKINGS.LIST, queryParams),
          logisticsGet(LOGISTICS_API.MASTERS.CUSTOMERS.LIST).catch(() => []),
          logisticsGet(LOGISTICS_API.MASTERS.ROUTES.LIST).catch(() => []),
        ]);

        const customerMap = new Map(
          extractCollection(customersRes).map((c) => [Number(c.id), c])
        );
        const routeMap = new Map(
          extractCollection(routesRes).map((r) => [Number(r.id), r])
        );

        const rawItems = extractCollection(res);
        const items = rawItems.map((row) =>
          normalizeBookingRecord(row, { customerMap, routeMap })
        );

        return {
          items,
          totalCount: Number(res?.totalCount ?? items.length),
          page: Number(res?.page ?? page),
          pageSize: Number(res?.pageSize ?? pageSize),
          kpis: res?.kpis || computeKpis(items),
        };
      },
      mock: async () => {
        await delay(220);
        const state = logisticsMockStore.getState();
        const all = state.bookings.map((b) => normalizeBookingRecord(b));
        const statusFilter = String(filters.status || "ALL").toUpperCase();
        const serviceFilter = String(filters.serviceType || "ALL").toUpperCase();
        const query = String(filters.search || "").trim().toLowerCase();

        const filtered = all.filter((b) => {
          if (statusFilter !== "ALL" && String(b.status || "").toUpperCase() !== statusFilter) {
            return false;
          }
          if (serviceFilter !== "ALL" && String(b.serviceType || "").toUpperCase() !== serviceFilter) {
            return false;
          }
          if (query) {
            const haystack = [
              b.bookingNumber,
              b.externalReference,
              b.customerName,
              b.customerCode,
              b.routeName,
              b.originName,
              b.destinationName,
              ...(b.items || []).map((i) => `${i.skuCode} ${i.description}`),
            ]
              .join(" ")
              .toLowerCase();
            if (!haystack.includes(query)) return false;
          }
          return true;
        });

        return {
          items: filtered,
          totalCount: filtered.length,
          page,
          pageSize,
          kpis: computeKpis(all),
        };
      },
    });
    return { ...data, isMockData };
  },

  /**
   * Lists CSV bulk-import batch execution history via
   * GET /api/logistics/bookings/bulk-import/batches?page=1&pageSize=20 (supports page=0).
   * @param {{ page?: number, pageSize?: number }} [params]
   */
  getBulkImportBatches: async ({ page = 1, pageSize = 20 } = {}) => {
    const reqPage = Number.isFinite(Number(page)) ? Math.max(0, Number(page)) : 1;
    const reqSize = Math.max(1, Number(pageSize || 20));

    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsGet(LOGISTICS_API.BOOKINGS.BULK_IMPORT_BATCHES, {
          page: reqPage,
          pageSize: reqSize,
        });
        const rawItems = Array.isArray(res?.items) ? res.items : extractCollection(res);
        const items = rawItems.map(normalizeBulkImportBatch);
        return {
          items,
          totalCount: Number(res?.totalCount ?? items.length),
          page: Number(res?.page ?? Math.max(1, reqPage)),
          pageSize: Number(res?.pageSize ?? reqSize),
        };
      },
      mock: async () => {
        await delay(120);
        let batches = [];
        if (typeof window !== "undefined") {
          try {
            const saved = JSON.parse(window.localStorage.getItem(BATCH_MOCK_STORAGE_KEY) || "[]");
            if (Array.isArray(saved)) batches = saved.map(normalizeBulkImportBatch);
          } catch {
            batches = [];
          }
        }
        return {
          items: batches,
          totalCount: batches.length,
          page: Math.max(1, reqPage),
          pageSize: reqSize,
        };
      },
    });
    return { ...data, isMockData };
  },

  /**
   * Fetches single bulk-import batch status and rowErrors via
   * GET /api/logistics/bookings/bulk-import/batches/{batchId}.
   * @param {number|string} batchId
   */
  getBulkImportBatchById: async (batchId) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsGet(LOGISTICS_API.BOOKINGS.BULK_IMPORT_BATCH_BY_ID(batchId));
        return normalizeBulkImportBatch(res || {});
      },
      mock: async () => {
        await delay(100);
        if (typeof window !== "undefined") {
          try {
            const saved = JSON.parse(window.localStorage.getItem(BATCH_MOCK_STORAGE_KEY) || "[]");
            const found = Array.isArray(saved)
              ? saved.find((b) => String(b.id) === String(batchId))
              : null;
            if (found) return normalizeBulkImportBatch(found);
          } catch {
            // ignore storage errors
          }
        }
        return normalizeBulkImportBatch({ id: batchId, status: "Completed" });
      },
    });
    return { ...data, isMockData };
  },

  /**
   * Fetches single booking details via GET /api/logistics/bookings/{id}.
   * @param {number|string} id
   */
  getBookingById: async (id) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const [res, customersRes, routesRes] = await Promise.all([
          logisticsGet(LOGISTICS_API.BOOKINGS.BY_ID(id)),
          logisticsGet(LOGISTICS_API.MASTERS.CUSTOMERS.LIST).catch(() => []),
          logisticsGet(LOGISTICS_API.MASTERS.ROUTES.LIST).catch(() => []),
        ]);
        const customerMap = new Map(extractCollection(customersRes).map((c) => [Number(c.id), c]));
        const routeMap = new Map(extractCollection(routesRes).map((r) => [Number(r.id), r]));
        return normalizeBookingRecord(res || {}, { customerMap, routeMap });
      },
      mock: async () => {
        await delay(100);
        const state = logisticsMockStore.getState();
        const found = state.bookings.find((b) => Number(b.id) === Number(id));
        if (!found) throw new Error("Booking not found.");
        return normalizeBookingRecord(found);
      },
    });
    return { ...data, isMockData };
  },

  /**
   * Auto-calculates freight from RateCard masters.
   * @param {Object} quoteInput
   * @returns {Promise<import("../types/logisticsContracts").FreightQuoteBreakdown>}
   */
  calculateFreight: async (quoteInput) => {
    const { data } = await requestWithMockFallback({
      request: () => logisticsPost(LOGISTICS_API.BOOKINGS.CALCULATE_FREIGHT, quoteInput),
      mock: async () => {
        await delay(100);
        const state = logisticsMockStore.getState();
        return calculateFreightFromRateCards({
          ...quoteInput,
          rateCards: state.rateCards,
          taxCharges: state.taxCharges,
        });
      },
    });
    return data;
  },

  /**
   * Creates a new booking via POST /api/logistics/bookings (201 Created).
   */
  createBooking: async (payload) => {
    const { data } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsPost(
          LOGISTICS_API.BOOKINGS.CREATE,
          toSwaggerBookingCreatePayload(payload)
        );
        return normalizeBookingRecord(res || {});
      },
      mock: async () => {
        await delay(240);
        let created = null;
        logisticsMockStore.updateState((state) => {
          created = buildBookingEntityFromPayload(payload, state, null);
          return {
            ...state,
            nextBookingId: state.nextBookingId + 1,
            nextBookingSeq: state.nextBookingSeq + 1,
            bookings: [created, ...state.bookings],
          };
        });
        return created;
      },
    });
    return data;
  },

  /**
   * Updates an existing booking via PUT /api/logistics/bookings/{id}.
   */
  updateBooking: async (id, payload) => {
    const { data } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsPut(
          LOGISTICS_API.BOOKINGS.UPDATE(id),
          toSwaggerBookingUpdatePayload(payload)
        );
        return normalizeBookingRecord(res || {});
      },
      mock: async () => {
        await delay(220);
        let updated = null;
        logisticsMockStore.updateState((state) => {
          const existing = state.bookings.find((b) => Number(b.id) === Number(id));
          if (!existing) throw new Error("Booking not found.");
          updated = buildBookingEntityFromPayload(payload, state, existing);
          return {
            ...state,
            bookings: state.bookings.map((b) => (Number(b.id) === Number(id) ? updated : b)),
          };
        });
        return updated;
      },
    });
    return data;
  },

  /**
   * Cancels a booking via POST /api/logistics/bookings/{id}/cancel (204 No Content).
   */
  cancelBooking: async (id, reason = "") => {
    const { data } = await requestWithMockFallback({
      request: async () => {
        await logisticsPost(LOGISTICS_API.BOOKINGS.CANCEL(id), {});
        return { id, status: "Cancelled", cancelled: true };
      },
      mock: async () => {
        await delay(180);
        let updated = null;
        logisticsMockStore.updateState((state) => {
          const existing = state.bookings.find((b) => Number(b.id) === Number(id));
          if (!existing) throw new Error("Booking not found.");
          updated = {
            ...existing,
            status: "Cancelled",
            notes: reason ? `${existing.notes ? `${existing.notes} | ` : ""}${reason}` : existing.notes,
            updatedAt: new Date().toISOString(),
          };
          return {
            ...state,
            bookings: state.bookings.map((b) => (Number(b.id) === Number(id) ? updated : b)),
          };
        });
        return updated;
      },
    });
    return data;
  },

  /**
   * Transitions booking status; delegates CANCELLED to POST /api/logistics/bookings/{id}/cancel.
   */
  updateBookingStatus: async (id, status, reason = "") => {
    if (String(status || "").toUpperCase() === "CANCELLED") {
      return bookingService.cancelBooking(id, reason);
    }

    const { data } = await requestWithMockFallback({
      request: () => logisticsPatch(LOGISTICS_API.BOOKINGS.STATUS(id), { status, reason }),
      mock: async () => {
        await delay(180);
        let updated = null;
        logisticsMockStore.updateState((state) => {
          const existing = state.bookings.find((b) => Number(b.id) === Number(id));
          if (!existing) throw new Error("Booking not found.");
          updated = {
            ...existing,
            status,
            notes: reason ? `${existing.notes ? `${existing.notes} | ` : ""}${reason}` : existing.notes,
            updatedAt: new Date().toISOString(),
          };
          return {
            ...state,
            bookings: state.bookings.map((b) => (Number(b.id) === Number(id) ? updated : b)),
          };
        });
        return updated;
      },
    });
    return data;
  },

  /**
   * Deletes a draft/cancelled booking.
   */
  deleteBooking: async (id) => {
    const { data } = await requestWithMockFallback({
      request: () => logisticsDelete(LOGISTICS_API.BOOKINGS.DELETE(id)),
      mock: async () => {
        await delay(180);
        logisticsMockStore.updateState((state) => ({
          ...state,
          bookings: state.bookings.filter((b) => Number(b.id) !== Number(id)),
        }));
        return { deleted: true, id };
      },
    });
    return data;
  },

  /**
   * Validates parsed CSV rows and returns row-level errors + valid preview with calculated freight.
   * @param {Array<Record<string, string>>} parsedRows
   * @returns {Promise<import("../types/logisticsContracts").CsvImportValidationResult>}
   */
  validateCsvImport: async (parsedRows) => {
    const { data } = await requestWithMockFallback({
      request: () => logisticsPost(LOGISTICS_API.BOOKINGS.IMPORT_VALIDATE, { rows: parsedRows }),
      mock: async () => {
        await delay(160);
        const state = logisticsMockStore.getState();
        return validateCsvRowsLocally(parsedRows, state);
      },
    });
    return data;
  },

  /**
   * Uploads a multipart CSV/Excel file via POST /api/logistics/bookings/bulk-import.
   * @param {File} file
   * @param {string} [clientBatchId]
   */
  bulkImportFile: async (file, clientBatchId = `BATCH-${Date.now().toString(36).toUpperCase()}`) => {
    const { data } = await requestWithMockFallback({
      request: async () => {
        const formData = new FormData();
        formData.append("clientBatchId", clientBatchId);
        formData.append("file", file);
        const res = await logisticsPost(LOGISTICS_API.BOOKINGS.BULK_IMPORT, formData, {
          headers: { "Content-Type": "multipart/form-data" },
        });
        return normalizeBulkImportBatch(res || {});
      },
      mock: async () => {
        await delay(220);
        return normalizeBulkImportBatch({
          id: Date.now(),
          clientBatchId,
          originalFileName: file?.name || "upload.csv",
          status: "Completed",
          totalRows: 1,
          successCount: 1,
          failureCount: 0,
          createdAtUtc: new Date().toISOString(),
        });
      },
    });
    return data;
  },

  /**
   * Submits structured JSON bulk-import rows via POST /api/logistics/bookings/bulk-import/json.
   * @param {{ clientBatchId?: string, originalFileName?: string, rows: Array<Object> }} payload
   */
  bulkImportJson: async ({ clientBatchId, originalFileName = "bulk-import.json", rows = [] } = {}) => {
    const batchKey = clientBatchId || `BATCH-${Date.now().toString(36).toUpperCase()}`;
    const { data } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsPost(LOGISTICS_API.BOOKINGS.BULK_IMPORT_JSON, {
          clientBatchId: batchKey,
          originalFileName,
          rows,
        });
        return normalizeBulkImportBatch(res || {});
      },
      mock: async () => {
        await delay(220);
        return normalizeBulkImportBatch({
          id: Date.now(),
          clientBatchId: batchKey,
          originalFileName,
          status: "Completed",
          totalRows: rows.length,
          successCount: rows.length,
          failureCount: 0,
          createdAtUtc: new Date().toISOString(),
        });
      },
    });
    return data;
  },

  /**
   * Commits validated bookings via POST /api/logistics/bookings/bulk-import (if file provided)
   * or POST /api/logistics/bookings/bulk-import/json.
   */
  importValidatedBookings: async (validBookingsPreview = [], options = {}) => {
    const batchId = options.clientBatchId || `BATCH-${Date.now().toString(36).toUpperCase()}`;
    const { data } = await requestWithMockFallback({
      request: async () => {
        if (options.file) {
          const batchRes = await bookingService.bulkImportFile(options.file, batchId);
          return {
            ...batchRes,
            importedCount: Number(batchRes.successCount ?? validBookingsPreview.length),
            bookingNumbers: validBookingsPreview.map((b) => b.bookingRef),
          };
        }

        const state = logisticsMockStore.getState();
        const rows = validBookingsPreview.map((group, idx) => {
          const customer = state.customers.find((c) => Number(c.id) === Number(group.customerId));
          const route = state.routes.find((r) => Number(r.id) === Number(group.routeId));
          const firstItem = group.items?.[0] || {};
          return {
            rowNumber: idx + 1,
            externalReference: group.bookingRef || `BLK-${Date.now().toString(36)}-${idx + 1}`,
            customerCode: customer?.customerCode || "CUST-TEST-001",
            pickupLocationCode: route?.originCode || "LOC-HYD-01",
            deliveryLocationCode: route?.destinationCode || "LOC-BLR-01",
            routeCode: route?.routeCode || "RTE-HYD-BLR-01",
            vehicleType: group.vehicleTypeName || "Truck-14FT",
            itemDescription: firstItem.description || "Bulk Box",
            quantity: Number(firstItem.quantity || group.totalQuantity || 1),
            weightKg: Number(firstItem.weightKg || group.totalWeightKg || 1),
          };
        });

        const batchRes = await logisticsPost(LOGISTICS_API.BOOKINGS.BULK_IMPORT_JSON, {
          clientBatchId: batchId,
          originalFileName: options.fileName || "bulk-import.json",
          rows,
        });
        const normalized = normalizeBulkImportBatch(batchRes || {});
        return {
          ...normalized,
          importedCount: Number(normalized.successCount ?? rows.length),
          bookingNumbers: validBookingsPreview.map((b) => b.bookingRef),
        };
      },
      mock: async () => {
        await delay(260);
        const createdBookings = [];
        logisticsMockStore.updateState((state) => {
          let nextId = state.nextBookingId;
          let nextSeq = state.nextBookingSeq;
          const workingState = { ...state };

          validBookingsPreview.forEach((group) => {
            const entity = buildBookingEntityFromPayload(
              {
                bookingNumber:
                  group.bookingRef && !String(group.bookingRef).startsWith("AUTO-ROW")
                    ? group.bookingRef
                    : undefined,
                customerId: group.customerId,
                routeId: group.routeId,
                vehicleTypeId: group.vehicleTypeId,
                scheduledPickupAt: group.scheduledPickupAt,
                serviceType: group.serviceType,
                paymentMode: group.paymentMode,
                status: "PENDING_APPROVAL",
                notes: group.notes || "Imported via CSV bulk upload",
                items: group.items,
              },
              { ...workingState, nextBookingId: nextId, nextBookingSeq: nextSeq },
              null
            );
            nextId += 1;
            nextSeq += 1;
            createdBookings.push(entity);
          });

          return {
            ...state,
            nextBookingId: nextId,
            nextBookingSeq: nextSeq,
            bookings: [...createdBookings, ...state.bookings],
          };
        });

        if (typeof window !== "undefined") {
          try {
            const prev = JSON.parse(window.localStorage.getItem(BATCH_MOCK_STORAGE_KEY) || "[]");
            const nextBatch = {
              id: Date.now(),
              batchCode: `IMP-${Date.now().toString(36).toUpperCase()}`,
              totalRows: validBookingsPreview.length,
              importedCount: createdBookings.length,
              status: "Completed",
              createdAtUtc: new Date().toISOString(),
            };
            window.localStorage.setItem(
              BATCH_MOCK_STORAGE_KEY,
              JSON.stringify([nextBatch, ...(Array.isArray(prev) ? prev : [])])
            );
          } catch {
            // Ignore local storage errors
          }
        }

        return {
          importedCount: createdBookings.length,
          bookingNumbers: createdBookings.map((b) => b.bookingNumber),
        };
      },
    });
    return data;
  },

  getCsvTemplateContent: () => {
    const rows = [
      CSV_TEMPLATE_HEADERS.join(","),
      "BK-IMP-201,CUST-APX,RT-MUM-PUN,VT-14FT,2026-12-12T09:30,EXPRESS,CREDIT,SKU-101,Retail Cartons Batch A,MAT-FMCG,40,CARTON,1200,5.2,Morning dock slot",
      "BK-IMP-202,CUST-ZNP,RT-MUM-BLR,VT-REEF,2026-12-12T14:00,COLD_CHAIN,CREDIT,SKU-902,Insulin Cold Totes,MAT-PHRM,25,BOX,1600,8.4,Maintain 2-8C",
    ];
    return rows.join("\n");
  },

  getSampleCsvWithErrorsContent: () => {
    const rows = [
      CSV_TEMPLATE_HEADERS.join(","),
      "BK-IMP-301,CUST-APX,RT-MUM-PUN,VT-14FT,2026-12-12T09:30,EXPRESS,CREDIT,SKU-101,Retail Cartons Batch A,MAT-FMCG,40,CARTON,1200,5.2,Valid row 1",
      "BK-IMP-302,CUST-UNKNOWN,RT-MUM-BLR,VT-20FT,2026-12-12T11:00,FTL,CREDIT,SKU-102,Spare Parts,MAT-AUTO,20,PALLET,2400,9.1,Invalid customer code",
      "BK-IMP-303,CUST-ZNP,RT-BAD-99,VT-REEF,not-a-date,INVALID_SVC,CREDIT,SKU-103,,MAT-PHRM,0,BOX,-50,3.0,Multiple row validation errors",
      "BK-IMP-304,CUST-ORN,RT-CHE-BLR,VT-20FT,2026-12-13T08:00,FTL,PREPAID,SKU-550,Machined Shafts,MAT-AUTO,18,PALLET,4200,14.5,Valid row 2",
    ];
    return rows.join("\n");
  },
};

export default bookingService;
