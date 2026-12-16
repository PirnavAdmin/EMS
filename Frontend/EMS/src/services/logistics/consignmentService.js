import { API } from "../../api/endpoints";
import { extractCollection } from "../../utils/collections";
import {
  logisticsGet,
  logisticsGetBlob,
  logisticsPost,
  requestWithMockFallback,
} from "./logisticsApiClient";
import { buildClientPdfBlob } from "./pdfDocumentBuilder";

const LOGISTICS_API = API.LOGISTICS;

/**
 * @typedef {{
 *   id: number|string,
 *   organizationId?: number,
 *   bookingId: number,
 *   lrNumber: string,
 *   status: string,
 *   consignorNameSnapshot: string,
 *   consigneeLocationSnapshot: string,
 *   originCitySnapshot: string,
 *   destinationCitySnapshot: string,
 *   totalWeightKg: number,
 *   totalPackages: number,
 *   freightAmount: number,
 *   currencyCode: string,
 *   pdfGenerationStatus: string,
 *   lastPdfGeneratedAtUtc?: string|null,
 *   lastPdfError?: string|null,
 *   createdAtUtc?: string,
 *   updatedAtUtc?: string,
 * }} ConsignmentRecord
 */

const STORAGE_KEY = "ems_logistics_consignments_v1";
const delay = (ms = 130) => new Promise((resolve) => setTimeout(resolve, ms));

/**
 * Normalizes a backend Swagger ConsignmentDto (GET /api/logistics/consignments
 * and POST /api/logistics/consignments) into the typed frontend contract.
 */
function normalizeConsignment(raw = {}) {
  return {
    ...raw,
    id: raw.id,
    organizationId: raw.organizationId ?? null,
    bookingId: raw.bookingId ?? raw.booking?.id ?? null,
    lrNumber: raw.lrNumber || `LR-2026-${String(raw.id || 1).padStart(6, "0")}`,
    status: raw.status || "Assigned",
    consignorNameSnapshot: raw.consignorNameSnapshot || raw.booking?.customerName || "Consignor",
    consigneeLocationSnapshot: raw.consigneeLocationSnapshot || "Consignee Destination",
    originCitySnapshot: raw.originCitySnapshot || "Origin",
    destinationCitySnapshot: raw.destinationCitySnapshot || "Destination",
    totalWeightKg: Number(raw.totalWeightKg ?? 0),
    totalPackages: Number(raw.totalPackages ?? 0),
    freightAmount: Number(raw.freightAmount ?? 0),
    currencyCode: raw.currencyCode || raw.currency || "INR",
    pdfGenerationStatus: raw.pdfGenerationStatus || "Pending",
    lastPdfGeneratedAtUtc: raw.lastPdfGeneratedAtUtc || null,
    lastPdfError: raw.lastPdfError || null,
    createdAtUtc: raw.createdAtUtc || new Date().toISOString(),
    updatedAtUtc: raw.updatedAtUtc || new Date().toISOString(),
  };
}

function createSeedConsignments() {
  return {
    nextId: 2,
    items: [
      normalizeConsignment({
        id: 1,
        organizationId: 4,
        bookingId: 1,
        lrNumber: "LR-2026-000001",
        status: "Assigned",
        consignorNameSnapshot: "Acme Logistics Test Pvt Ltd",
        consigneeLocationSnapshot: "Bengaluru North Hub",
        originCitySnapshot: "Hyderabad",
        destinationCitySnapshot: "Bengaluru",
        totalWeightKg: 250,
        totalPackages: 10,
        freightAmount: 5000,
        currencyCode: "INR",
        pdfGenerationStatus: "Pending",
        lastPdfGeneratedAtUtc: null,
        lastPdfError: null,
        createdAtUtc: "2026-12-10T18:33:49.249873",
        updatedAtUtc: "2026-12-10T18:42:01.36396",
      }),
    ],
  };
}

function readMockState() {
  if (typeof window === "undefined") return createSeedConsignments();
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY);
    if (!raw) {
      const seed = createSeedConsignments();
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(seed));
      return seed;
    }
    const parsed = JSON.parse(raw);
    if (!Array.isArray(parsed?.items)) return createSeedConsignments();
    return parsed;
  } catch {
    return createSeedConsignments();
  }
}

function writeMockState(nextState) {
  if (typeof window !== "undefined") {
    try {
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(nextState));
    } catch {
      // Ignore storage quota errors
    }
  }
  return nextState;
}

/**
 * Builds an offline LR PDF fallback via shared pdfDocumentBuilder.
 */
function buildFallbackLrPdfBlob(consignment) {
  const c = normalizeConsignment(consignment);
  return buildClientPdfBlob({
    title: `LORRY RECEIPT / CONSIGNMENT NOTE: ${c.lrNumber}`,
    lines: [
      `Booking ID: #${c.bookingId} | Status: ${c.status}`,
      `Consignor: ${c.consignorNameSnapshot}`,
      `Consignee: ${c.consigneeLocationSnapshot}`,
      `Route: ${c.originCitySnapshot} -> ${c.destinationCitySnapshot}`,
      `Weight: ${c.totalWeightKg} kg | Packages: ${c.totalPackages}`,
      `Freight: ${c.currencyCode} ${c.freightAmount}`,
    ],
  });
}

const consignmentService = {
  /**
   * Lists consignments with pagination, search, and status filtering:
   * GET /api/logistics/consignments?page=1&pageSize=20&search=&status=
   */
  listConsignments: async ({ page = 1, pageSize = 20, search = "", status = "ALL" } = {}) => {
    const reqPage = Math.max(1, Number(page || 1));
    const reqSize = Math.max(1, Number(pageSize || 20));
    const params = { page: reqPage, pageSize: reqSize };
    if (search && String(search).trim()) params.search = String(search).trim();
    if (status && String(status).toUpperCase() !== "ALL") params.status = status;

    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsGet(LOGISTICS_API.CONSIGNMENTS.LIST, params);
        const items = extractCollection(res).map(normalizeConsignment);
        return {
          items,
          totalCount: Number(res?.totalCount ?? items.length),
          page: Number(res?.page ?? reqPage),
          pageSize: Number(res?.pageSize ?? reqSize),
        };
      },
      mock: async () => {
        await delay(140);
        const state = readMockState();
        const q = String(search || "").trim().toLowerCase();
        const stFilter = String(status || "ALL").toUpperCase();
        const filtered = state.items
          .map(normalizeConsignment)
          .filter((item) => {
            if (stFilter !== "ALL" && String(item.status).toUpperCase() !== stFilter) return false;
            if (!q) return true;
            return [
              item.lrNumber,
              item.bookingId,
              item.consignorNameSnapshot,
              item.consigneeLocationSnapshot,
              item.originCitySnapshot,
              item.destinationCitySnapshot,
            ]
              .join(" ")
              .toLowerCase()
              .includes(q);
          });
        return {
          items: filtered,
          totalCount: filtered.length,
          page: reqPage,
          pageSize: reqSize,
        };
      },
    });
    return { ...data, isMockData };
  },

  /**
   * Fetches a single consignment by ID:
   * GET /api/logistics/consignments/{id}
   */
  getConsignmentById: async (id) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsGet(LOGISTICS_API.CONSIGNMENTS.BY_ID(id));
        return normalizeConsignment(res);
      },
      mock: async () => {
        await delay(100);
        const state = readMockState();
        const found = state.items.find((c) => Number(c.id) === Number(id));
        if (!found) throw new Error(`Consignment #${id} not found.`);
        return normalizeConsignment(found);
      },
    });
    return { item: data, isMockData };
  },

  /**
   * Creates a consignment / Lorry Receipt from an existing booking:
   * POST /api/logistics/consignments with body { bookingId }
   */
  createConsignment: async (bookingId, bookingPreview = null) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsPost(LOGISTICS_API.CONSIGNMENTS.CREATE, {
          bookingId: Number(bookingId),
        });
        return normalizeConsignment(res);
      },
      mock: async () => {
        await delay(160);
        const state = readMockState();
        const existing = state.items.find((c) => Number(c.bookingId) === Number(bookingId));
        if (existing) return normalizeConsignment(existing);

        const nextId = Number(state.nextId || state.items.length + 1);
        const created = normalizeConsignment({
          id: nextId,
          organizationId: 4,
          bookingId: Number(bookingId),
          lrNumber: `LR-2026-${String(nextId).padStart(6, "0")}`,
          status: "Assigned",
          consignorNameSnapshot: bookingPreview?.customerName || "Acme Logistics Test Pvt Ltd",
          consigneeLocationSnapshot: bookingPreview?.destinationName || "Destination Hub",
          originCitySnapshot: bookingPreview?.originName || "Origin City",
          destinationCitySnapshot: bookingPreview?.destinationName || "Destination City",
          totalWeightKg: bookingPreview?.totalWeightKg || 250,
          totalPackages: bookingPreview?.totalQuantity || 10,
          freightAmount: bookingPreview?.freightAmount || 5000,
          currencyCode: bookingPreview?.currency || "INR",
          pdfGenerationStatus: "Pending",
          lastPdfGeneratedAtUtc: null,
        });

        writeMockState({
          nextId: nextId + 1,
          items: [created, ...state.items],
        });
        return created;
      },
    });
    return { item: data, isMockData };
  },

  /**
   * Downloads / previews the Lorry Receipt PDF stream for a consignment:
   * GET /api/logistics/consignments/{id}/lr-pdf
   */
  fetchLrPdf: async (consignment) => {
    const id = consignment?.id;
    const fallbackFilename = `${consignment?.lrNumber || `LR-${id}`}.pdf`;

    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const result = await logisticsGetBlob(LOGISTICS_API.CONSIGNMENTS.LR_PDF(id));
        return {
          blob: result.blob,
          filename: result.filename || fallbackFilename,
          contentType: result.contentType,
        };
      },
      mock: async () => {
        await delay(140);
        const state = readMockState();
        const updated = state.items.map((item) =>
          Number(item.id) === Number(id)
            ? {
                ...item,
                pdfGenerationStatus: "Generated",
                lastPdfGeneratedAtUtc: new Date().toISOString(),
              }
            : item
        );
        writeMockState({ ...state, items: updated });
        return {
          blob: buildFallbackLrPdfBlob(normalizeConsignment(consignment)),
          filename: fallbackFilename,
          contentType: "application/pdf",
        };
      },
    });
    return { ...data, isMockData };
  },
};

export default consignmentService;

