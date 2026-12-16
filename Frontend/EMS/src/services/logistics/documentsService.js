import { API } from "../../api/endpoints";
import { logisticsGetBlob, requestWithMockFallback } from "./logisticsApiClient";
import { buildClientPdfBlob } from "./pdfDocumentBuilder";
import consignmentService from "./consignmentService";
import dispatchService from "./dispatchService";

const delay = (ms = 120) => new Promise((resolve) => setTimeout(resolve, ms));

const SEED_OPS_CONSUMERS = [
  {
    id: "ops-billing",
    consumer: "Freight & Billing",
    contract: "IOpsQueryService.GetBillableConsignments",
    endpoint: "/api/logistics/billing",
    lastSyncedAt: "2 min ago",
    recordsSynced: 48,
    status: "SYNCED",
  },
  {
    id: "ops-settlements",
    consumer: "Driver Settlements",
    contract: "IOpsQueryService.GetCompletedTripPayables",
    endpoint: "/api/logistics/expenses",
    lastSyncedAt: "4 min ago",
    recordsSynced: 19,
    status: "SYNCED",
  },
  {
    id: "ops-portal",
    consumer: "Customer Tracking Portal",
    contract: "IOpsQueryService.GetPublicTrackingSummary",
    endpoint: "/api/logistics/tracking/positions",
    lastSyncedAt: "Live (10s)",
    recordsSynced: 10,
    status: "ACTIVE",
  },
  {
    id: "ops-reports",
    consumer: "Operational Reports",
    contract: "IOpsQueryService.GetLogisticsKpiFeed",
    endpoint: "/api/logistics/reports",
    lastSyncedAt: "6 min ago",
    recordsSynced: 142,
    status: "SYNCED",
  },
];

/**
 * Triggers a browser file download from any binary Blob returned by document endpoints.
 * @param {Blob} blob
 * @param {string} filename
 */
export function triggerPdfDownload(blob, filename) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = filename;
  document.body.appendChild(link);
  link.click();
  document.body.removeChild(link);
  window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}

const documentsService = {
  /**
   * Loads live consignments (for LR selector), dispatch trips (for Trip Sheet selector),
   * and IOpsQueryService consumer statuses for the Documents & Contracts workspace.
   */
  getDocumentsWorkspace: async () => {
    const [consRes, dispRes] = await Promise.all([
      consignmentService.listConsignments({ page: 1, pageSize: 20 }).catch(() => ({ items: [] })),
      dispatchService.getDispatchBoard().catch(() => ({ trips: [] })),
    ]);

    return {
      consignments: Array.isArray(consRes?.items) ? consRes.items : [],
      trips: Array.isArray(dispRes?.trips) ? dispRes.trips : [],
      consumers: SEED_OPS_CONSUMERS,
      isMockData: Boolean(consRes?.isMockData || dispRes?.isMockData),
    };
  },

  /**
   * Streams Lorry Receipt (LR) PDF from:
   * GET /api/logistics/documents/lr/{consignmentId} (defined in src/api/endpoints.js).
   */
  fetchLrDocumentPdf: async (consignmentId, consignmentMeta = null) => {
    const cleanId = encodeURIComponent(String(consignmentId || 1).trim());
    const fallbackName = `${consignmentMeta?.lrNumber || `LR-${cleanId}`}.pdf`;

    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsGetBlob(API.LOGISTICS.DOCUMENTS.LR_PDF(consignmentId));
        return {
          blob: res.blob,
          filename: res.filename || fallbackName,
          contentType: res.contentType,
        };
      },
      mock: async () => {
        await delay(140);
        return {
          blob: buildClientPdfBlob({
            title: `DOCUMENT ARCHIVE · LORRY RECEIPT (${consignmentMeta?.lrNumber || `Consignment #${consignmentId}`})`,
            lines: [
              `Endpoint: ${API.LOGISTICS.DOCUMENTS.LR_PDF(consignmentId)}`,
              `Consignor: ${consignmentMeta?.consignorNameSnapshot || "Acme Logistics Test Pvt Ltd"}`,
              `Route: ${consignmentMeta?.originCitySnapshot || "Hyderabad"} -> ${consignmentMeta?.destinationCitySnapshot || "Bengaluru"}`,
              `Weight: ${consignmentMeta?.totalWeightKg ?? 250} kg · Freight: ${consignmentMeta?.currencyCode || "INR"} ${consignmentMeta?.freightAmount ?? 5000}`,
            ],
          }),
          filename: fallbackName,
          contentType: "application/pdf",
        };
      },
    });
    return { ...data, isMockData };
  },

  /**
   * Streams Trip Sheet PDF from:
   * GET /api/logistics/documents/trip-sheet/{tripId} (defined in src/api/endpoints.js).
   */
  fetchTripSheetPdf: async (tripId, tripMeta = null) => {
    const cleanId = encodeURIComponent(String(tripId || 1).trim());
    const fallbackName = `${tripMeta?.tripNumber || `TRP-${cleanId}`}-tripsheet.pdf`;

    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsGetBlob(API.LOGISTICS.DOCUMENTS.TRIP_SHEET_PDF(tripId));
        return {
          blob: res.blob,
          filename: res.filename || fallbackName,
          contentType: res.contentType,
        };
      },
      mock: async () => {
        await delay(140);
        return {
          blob: buildClientPdfBlob({
            title: `LOGISTICS TRIP SHEET: ${tripMeta?.tripNumber || `Trip #${tripId}`}`,
            lines: [
              `Endpoint: ${API.LOGISTICS.DOCUMENTS.TRIP_SHEET_PDF(tripId)}`,
              `Customer / Load: ${tripMeta?.customerName || "Apex Retail Logistics"} (${tripMeta?.bookingNumber || "BK-1"})`,
              `Route: ${tripMeta?.routeName || "Mumbai <-> Bengaluru"}`,
              `Vehicle: ${tripMeta?.vehicleRegNo || "Assigned Unit"} | Driver: ${tripMeta?.driverName || "On Duty"}`,
              `Payload Weight: ${tripMeta?.weightKg ?? 250} kg`,
            ],
          }),
          filename: fallbackName,
          contentType: "application/pdf",
        };
      },
    });
    return { ...data, isMockData };
  },

  /**
   * Generates client PDFs for warehouse documents (GRN, Packing Label, Gate Pass)
   * until their backend Swagger document endpoints are added.
   */
  generateOperationalDocFallback: async ({ docType, filename, title, lines }) => {
    await delay(120);
    return {
      blob: buildClientPdfBlob({ title: `${docType} · ${title}`, lines }),
      filename,
      contentType: "application/pdf",
      isMockData: true,
    };
  },
};

export default documentsService;

