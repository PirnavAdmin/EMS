import {
  LOGISTICS_API,
  extractCollection,
  logisticsGet,
  logisticsGetBlob,
  logisticsPatch,
  logisticsPost,
  requestWithMockFallback,
} from "./logisticsApiClient";

/**
 * @typedef {{
 *   id: string,
 *   driverId: string,
 *   driverName: string,
 *   vehiclePlate: string,
 *   tripId: string,
 *   tripNumber: string,
 *   routeName: string,
 *   status: "ON_TRIP"|"CHECKED_IN"|"INSPECTION_PENDING"|"OFF_DUTY",
 *   checkInTime: string,
 *   inspectionResult: "PASSED"|"PENDING"|"FAILED"
 * }} DriverActivityRow
 *
 * @typedef {{
 *   id: string,
 *   idempotencyKey: string,
 *   tripNumber: string,
 *   stopName: string,
 *   consignee: string,
 *   proofTypes: string[],
 *   deliveredItems: number,
 *   totalItems: number,
 *   status: "DELIVERED"|"PARTIAL_DELIVERY",
 *   capturedAt: string
 * }} PodRecord
 *
 * @typedef {{
 *   id: string,
 *   idempotencyKey: string,
 *   tripNumber: string,
 *   stopName: string,
 *   consignee: string,
 *   proofSummary: string,
 *   proofTypes: string[],
 *   deliveredItems: number,
 *   totalItems: number,
 *   status: "QUEUED"|"FAILED"|"SYNCED",
 *   attempts: number,
 *   lastError: string
 * }} OfflineQueueItem
 *
 * @typedef {{
 *   id: string,
 *   exceptionNo: string,
 *   tripNumber: string,
 *   type: "DAMAGE"|"SHORTAGE"|"DELAY"|"TEMP_BREACH",
 *   severity: string,
 *   description: string,
 *   emsTicketNumber: string,
 *   status: "OPEN"|"LINKED",
 *   reportedAt: string
 * }} LogisticsExceptionRecord
 */

const STORAGE_KEY = "ems_logistics_driver_app_v1";
const delay = (ms = 130) => new Promise((resolve) => setTimeout(resolve, ms));

const SEED_AVAILABLE_EMS_TICKETS = [
  { ticketNo: "EMS-TKT-8812", subject: "Damaged secondary cartons on dock unload", priority: "High" },
  { ticketNo: "EMS-TKT-8824", subject: "Reefer logger excursion alert (+9.4°C)", priority: "Critical" },
  { ticketNo: "EMS-TKT-8831", subject: "Missing 2 pallets at Chakan receiving bay", priority: "High" },
  { ticketNo: "EMS-TKT-8840", subject: "Highway toll congestion detention > 4 hrs", priority: "Medium" },
];

const SEED_ELIGIBLE_DRIVERS = [
  { id: "DRV-101", name: "Rajesh Kumar", vehiclePlate: "MH-04-LP-4410" },
  { id: "DRV-102", name: "Imran Shaikh", vehiclePlate: "MH-12-RF-3019" },
  { id: "DRV-103", name: "Suresh Nair", vehiclePlate: "KA-01-TR-8821" },
  { id: "DRV-104", name: "Vikram Solanki", vehiclePlate: "TN-09-MK-2190" },
  { id: "DRV-105", name: "Deepak Hegde", vehiclePlate: "KA-01-BL-6620" },
];

function createSeedState() {
  const today = new Date().toISOString().slice(0, 10);

  return {
    nextPodSeq: 405,
    nextTicketSeq: 8851,
    activity: [
      {
        id: "act-1",
        driverId: "DRV-101",
        driverName: "Rajesh Kumar",
        vehiclePlate: "MH-04-LP-4410",
        tripId: "TRP-2026-0203",
        tripNumber: "TRP-2026-0203",
        routeName: "Mumbai ↔ Pune Express",
        status: "ON_TRIP",
        checkInTime: "08:15",
        inspectionResult: "PASSED",
      },
      {
        id: "act-2",
        driverId: "DRV-103",
        driverName: "Suresh Nair",
        vehiclePlate: "KA-01-TR-8821",
        tripId: "TRP-2026-0204",
        tripNumber: "TRP-2026-0204",
        routeName: "Delhi Manesar ↔ Mumbai",
        status: "ON_TRIP",
        checkInTime: "06:05",
        inspectionResult: "PASSED",
      },
      {
        id: "act-3",
        driverId: "DRV-102",
        driverName: "Imran Shaikh",
        vehiclePlate: "MH-12-RF-3019",
        tripId: "TRP-2026-0201",
        tripNumber: "TRP-2026-0201",
        routeName: "Mumbai ↔ Bengaluru Trunk",
        status: "INSPECTION_PENDING",
        checkInTime: "09:42",
        inspectionResult: "PENDING",
      },
      {
        id: "act-4",
        driverId: "DRV-104",
        driverName: "Vikram Solanki",
        vehiclePlate: "TN-09-MK-2190",
        tripId: "TRP-2026-0209",
        tripNumber: "TRP-2026-0209",
        routeName: "Chennai ↔ Bengaluru",
        status: "CHECKED_IN",
        checkInTime: "10:10",
        inspectionResult: "PASSED",
      },
      {
        id: "act-5",
        driverId: "DRV-105",
        driverName: "Deepak Hegde",
        vehiclePlate: "KA-01-BL-6620",
        tripId: "TRP-2026-0212",
        tripNumber: "TRP-2026-0212",
        routeName: "Bengaluru ↔ Chennai",
        status: "ON_TRIP",
        checkInTime: "07:50",
        inspectionResult: "PASSED",
      },
    ],
    mobileTrips: [
      {
        id: "TRP-2026-0203",
        tripNumber: "TRP-2026-0203",
        routeName: "Mumbai → Pune Chakan",
        stopsCount: 2,
        weightKg: 2070,
        activeStop: {
          name: "Pune Chakan Dock B",
          eta: "Today 14:20",
          consignee: "Apex Retail Distribution",
        },
        items: [
          { id: "itm-1", sku: "APX-440", name: "Apparel Cartons", orderedQty: 48, deliveredQty: 48 },
          { id: "itm-2", sku: "APX-441", name: "POS Display Stands", orderedQty: 12, deliveredQty: 12 },
        ],
      },
      {
        id: "TRP-2026-0201",
        tripNumber: "TRP-2026-0201",
        routeName: "Mumbai → Bengaluru",
        stopsCount: 3,
        weightKg: 2100,
        activeStop: {
          name: "Bengaluru Nelamangala Hub",
          eta: "Tomorrow 08:00",
          consignee: "Zenith Pharma Depot",
        },
        items: [
          { id: "itm-3", sku: "ZNP-901", name: "Thermal Biologics Totes", orderedQty: 32, deliveredQty: 32 },
        ],
      },
    ],
    pods: [
      {
        id: "pod-401",
        idempotencyKey: "IDEM-TRP205-BLR-01",
        tripNumber: "TRP-2026-0205",
        stopName: "Bengaluru Nelamangala Hub",
        consignee: "Orion Auto Assembly",
        proofTypes: ["Signature", "OTP"],
        deliveredItems: 16,
        totalItems: 16,
        status: "DELIVERED",
        capturedAt: `${today} 13:45`,
      },
      {
        id: "pod-402",
        idempotencyKey: "IDEM-TRP199-HYD-02",
        tripNumber: "TRP-2026-0199",
        stopName: "Hyderabad Shamshabad Bay 3",
        consignee: "Kaveri Agri Stores",
        proofTypes: ["Signature", "Photo"],
        deliveredItems: 104,
        totalItems: 110,
        status: "PARTIAL_DELIVERY",
        capturedAt: `${today} 11:20`,
      },
      {
        id: "pod-403",
        idempotencyKey: "IDEM-TRP198-PUN-01",
        tripNumber: "TRP-2026-0198",
        stopName: "Pune Chakan Gate 2",
        consignee: "Apex Retail Distribution",
        proofTypes: ["Signature", "Photo", "OTP"],
        deliveredItems: 60,
        totalItems: 60,
        status: "DELIVERED",
        capturedAt: `${today} 09:50`,
      },
    ],
    offlineQueue: [
      {
        id: "oq-1",
        idempotencyKey: "IDEM-TRP207-SAT-01",
        tripNumber: "TRP-2026-0207",
        stopName: "Satara NH-48 Transfer Dock",
        consignee: "Deccan Logistics Partner",
        proofSummary: "Signature + OTP (4821)",
        proofTypes: ["Signature", "OTP"],
        deliveredItems: 24,
        totalItems: 24,
        status: "QUEUED",
        attempts: 0,
        lastError: "",
      },
      {
        id: "oq-2",
        idempotencyKey: "IDEM-TRP208-SUR-01",
        tripNumber: "TRP-2026-0208",
        stopName: "Surat GIDC Unload Bay",
        consignee: "Western Polymers Ltd",
        proofSummary: "Photo + OTP (1904)",
        proofTypes: ["Photo", "OTP"],
        deliveredItems: 18,
        totalItems: 20,
        status: "FAILED",
        attempts: 2,
        lastError: "503 Edge Gateway timeout",
      },
      {
        id: "oq-3",
        idempotencyKey: "IDEM-TRP205-BLR-01",
        tripNumber: "TRP-2026-0205",
        stopName: "Bengaluru Nelamangala Hub",
        consignee: "Orion Auto Assembly",
        proofSummary: "Signature + OTP",
        proofTypes: ["Signature", "OTP"],
        deliveredItems: 16,
        totalItems: 16,
        status: "SYNCED",
        attempts: 1,
        lastError: "",
      },
    ],
    exceptions: [
      {
        id: "exc-1",
        exceptionNo: "EXC-2026-091",
        tripNumber: "TRP-2026-0199",
        type: "SHORTAGE",
        severity: "HIGH",
        description: "6 rice bags short on unload at Hyderabad Shamshabad Bay 3.",
        emsTicketNumber: "",
        status: "OPEN",
        reportedAt: `${today} 11:25`,
      },
      {
        id: "exc-2",
        exceptionNo: "EXC-2026-092",
        tripNumber: "TRP-2026-0207",
        type: "DELAY",
        severity: "MEDIUM",
        description: "Highway congestion near Kolhapur delayed arrival by 95 min.",
        emsTicketNumber: "",
        status: "OPEN",
        reportedAt: `${today} 12:40`,
      },
      {
        id: "exc-3",
        exceptionNo: "EXC-2026-089",
        tripNumber: "TRP-2026-0202",
        type: "TEMP_BREACH",
        severity: "CRITICAL",
        description: "Thermal sensor spiked to +9.4°C for 14 min near Satara.",
        emsTicketNumber: "EMS-TKT-8824",
        status: "LINKED",
        reportedAt: `${today} 09:10`,
      },
      {
        id: "exc-4",
        exceptionNo: "EXC-2026-088",
        tripNumber: "TRP-2026-0195",
        type: "DAMAGE",
        severity: "HIGH",
        description: "Outer shrink-wrap torn on 2 retail display pallets.",
        emsTicketNumber: "EMS-TKT-8812",
        status: "LINKED",
        reportedAt: `${today} 08:05`,
      },
    ],
  };
}

function readState() {
  if (typeof window === "undefined") return createSeedState();
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY);
    if (!raw) {
      const seed = createSeedState();
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(seed));
      return seed;
    }
    const parsed = JSON.parse(raw);
    if (!Array.isArray(parsed?.activity)) {
      const seed = createSeedState();
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(seed));
      return seed;
    }
    return parsed;
  } catch {
    return createSeedState();
  }
}

function writeState(nextState) {
  if (typeof window !== "undefined") {
    try {
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(nextState));
    } catch {
      // Ignore storage quota issues.
    }
  }
  return nextState;
}

function nowTimeLabel() {
  const now = new Date();
  return `${now.toISOString().slice(0, 10)} ${now.toTimeString().slice(0, 5)}`;
}

function mapMobileTripDto(raw = {}) {
  const stops = Array.isArray(raw.stops)
    ? [...raw.stops].sort((a, b) => Number(a.stopOrder || 0) - Number(b.stopOrder || 0))
    : [];
  const nextStop =
    stops.find((s) => String(s.status || "").toUpperCase() === "PENDING") ||
    stops[stops.length - 1] ||
    null;
  const firstConsignment = raw.consignments?.[0]?.consignment || null;
  const statusUpper = String(raw.status || "Assigned").toUpperCase();
  const normalizedStatus =
    statusUpper === "INTRANSIT" || statusUpper === "IN_TRANSIT"
      ? "ON_TRIP"
      : statusUpper === "INSPECTIONPENDING"
        ? "INSPECTION_PENDING"
        : statusUpper === "CANCELLED"
          ? "OFF_DUTY"
          : "CHECKED_IN";

  return {
    id: raw.id,
    tripNumber: raw.tripNumber || `TRP-${raw.id}`,
    routeName: raw.route?.routeName || `Route #${raw.routeId || 1}`,
    status: normalizedStatus,
    rawStatus: raw.status || "Assigned",
    driverProfileId: raw.driverProfileId ?? null,
    vehicleId: raw.vehicleId ?? null,
    stopsCount: stops.length || 2,
    stops,
    consignments: Array.isArray(raw.consignments) ? raw.consignments : [],
    preTripInspections: Array.isArray(raw.preTripInspections) ? raw.preTripInspections : [],
    weightKg: Number(firstConsignment?.totalWeightKg || 50),
    activeStop: {
      id: nextStop?.id ?? null,
      locationId: nextStop?.locationId ?? null,
      stopType: nextStop?.stopType || "Destination",
      name: nextStop?.location?.name || `Stop #${nextStop?.stopOrder || 1} (Loc #${nextStop?.locationId || 1})`,
      eta: nextStop?.plannedArrivalUtc || raw.plannedStartUtc || "Scheduled",
      consignee: firstConsignment?.consigneeLocationSnapshot || "Consignee Receiver",
    },
    items: [
      {
        id: `itm-${raw.id}-1`,
        sku: "CARGO-01",
        name: "Assigned Freight Cartons",
        orderedQty: Number(firstConsignment?.totalPackages || 10),
        deliveredQty: Number(firstConsignment?.totalPackages || 10),
      },
    ],
  };
}

function normalizePodDto(raw = {}) {
  const proofTypes = [];
  if (raw.signatureCaptured) proofTypes.push("Signature");
  if (raw.otpVerified) proofTypes.push("OTP");
  if ((Array.isArray(raw.media) && raw.media.length > 0) || Number(raw.mediaCount || 0) > 0) {
    proofTypes.push("Photo");
  }
  if (proofTypes.length === 0) proofTypes.push("Signature");

  const itemsList = Array.isArray(raw.items) ? raw.items : [];
  const totalItems =
    itemsList.reduce((s, it) => s + Number(it.orderedQuantity ?? it.expectedQuantity ?? it.quantity ?? 1), 0) ||
    Number(raw.itemCount || 0) ||
    1;
  const deliveredItems =
    itemsList.reduce((s, it) => s + Number(it.deliveredQuantity ?? it.quantity ?? 1), 0) ||
    totalItems;
  const outcomeUpper = String(raw.deliveryOutcome || "Delivered").toUpperCase();

  return {
    ...raw,
    id: raw.id,
    idempotencyKey: raw.clientOperationId || `POD-${raw.id}`,
    tripId: raw.tripId,
    tripNumber: raw.tripNumber || raw.trip?.tripNumber || `TRP-${raw.tripId}`,
    stopName: raw.tripStop?.location?.name || (raw.consignmentId ? `Consignment #${raw.consignmentId}` : "Delivery Stop"),
    consignee: raw.recipientName || "Consignee",
    proofTypes,
    deliveredItems,
    totalItems,
    status: outcomeUpper.includes("PARTIAL") ? "PARTIAL_DELIVERY" : "DELIVERED",
    capturedAt: String(raw.deliveredAtUtc || raw.createdAtUtc || "").slice(0, 16).replace("T", " "),
  };
}

function normalizeOfflineQueueDto(raw = {}) {
  const rawStatus = String(raw.status || "QUEUED").toUpperCase();
  const normalizedStatus =
    rawStatus === "APPLIED"
      ? "SYNCED"
      : rawStatus === "REJECTED" || rawStatus === "CONFLICT"
        ? "FAILED"
        : rawStatus;

  return {
    ...raw,
    id: raw.id,
    idempotencyKey: raw.clientOperationId || raw.idempotencyKey || `OP-${raw.id}`,
    tripNumber: raw.tripNumber || (raw.resultEntityId ? `TRP-${raw.resultEntityId}` : raw.driverName || "Queued Op"),
    proofSummary: raw.proofSummary || raw.operationType || "Sync Operation",
    status: normalizedStatus,
    lastError: raw.lastError || (normalizedStatus === "FAILED" ? raw.resultMessage || "Sync rejected" : ""),
  };
}

function normalizeExceptionDto(raw = {}) {
  const rawType = String(raw.exceptionType || raw.type || "DAMAGE").toUpperCase();
  const type = rawType.includes("SHORT")
    ? "SHORTAGE"
    : rawType.includes("DELAY")
      ? "DELAY"
      : rawType.includes("TEMP")
        ? "TEMP_BREACH"
        : "DAMAGE";
  const hasTicket = Boolean(raw.ticketNumber || raw.linkedTicketId || raw.emsTicketNumber);

  return {
    ...raw,
    id: raw.id,
    exceptionNo: raw.clientOperationId || raw.exceptionNo || `EXC-${raw.id}`,
    tripId: raw.tripId,
    tripNumber: raw.trip?.tripNumber || (raw.tripId ? `TRP-${raw.tripId}` : "—"),
    type,
    severity: String(raw.severity || "MEDIUM").toUpperCase(),
    description: raw.description || "",
    emsTicketNumber: raw.ticketNumber || raw.emsTicketNumber || "",
    status: hasTicket || String(raw.status || "").toUpperCase() === "LINKED" ? "LINKED" : "OPEN",
    ticketIntegrationStatus: raw.ticketIntegrationStatus || "",
    ticketIntegrationMessage: raw.ticketIntegrationMessage || "",
    reportedAt: String(raw.createdAtUtc || raw.reportedAt || "").slice(0, 16).replace("T", " "),
  };
}

const driverAppService = {
  /** Tenant-wide dispatcher view; backend requires Driver Mobile App View permission. */
  getDriverActivity: async ({ page = 1, pageSize = 20, status = "", search = "" } = {}) => {
    const params = { page, pageSize };
    if (status && status !== "ALL") params.status = status;
    if (search.trim()) params.search = search.trim();
    const res = await logisticsGet(LOGISTICS_API.DRIVER_APP_ADMIN.ACTIVITY, params);
    const activityRows = Array.isArray(res?.activity) ? res.activity : extractCollection(res);
    const activity = activityRows.map((row) => ({
      ...row,
      id: row.id ?? row.tripId ?? row.activityId ?? `${row.driverProfileId}-${row.tripId}`,
      tripId: row.tripId ?? row.id,
      driverId: row.driverId ?? row.driverProfileId,
      driverName: row.driverName ?? row.employeeName ?? "Unassigned",
      vehicleId: row.vehicleId ?? null,
      vehiclePlate: row.vehiclePlate ?? row.vehicleRegistrationNumber ?? "—",
      tripNumber: row.tripNumber ?? "—",
      routeName: row.routeName ?? row.route?.routeName ?? "—",
      status: String(row.status ?? "OFF_DUTY").replace(/\s+/g, "_").toUpperCase(),
      checkInTime: row.checkInTime ?? row.actualStartUtc ?? row.checkedInAtUtc ?? "—",
      inspectionResult: String(row.inspectionResult ?? row.preTripInspectionResult ?? "PENDING").toUpperCase(),
    }));
    const rawDrivers = Array.isArray(res?.drivers) ? res.drivers : [];
    const drivers = rawDrivers.map((d) => ({
      ...d,
      id: d.id ?? d.driverId,
      driverId: d.driverId ?? d.id,
      name: d.name ?? d.driverName ?? d.driverCode ?? "Driver",
      driverName: d.driverName ?? d.name ?? d.driverCode ?? "Driver",
      vehicleId: d.vehicleId ?? null,
      vehiclePlate: d.vehiclePlate ?? "Unassigned",
    }));
    return { activity, drivers, totalCount: Number(res?.totalCount ?? activity.length), isMockData: false };
  },

  /** Returns sample data only for the admin phone-frame preview; never calls the driver API. */
  getPreviewTrips: () => createSeedState().mobileTrips,

  /** Driver self-service: this endpoint intentionally preserves DRIVER_PROFILE_REQUIRED 403s. */
  getMyTrips: async ({ page = 1, pageSize = 20, status = "" } = {}) => {
    const params = { page, pageSize };
    if (status && status !== "ALL") params.status = status;
    const res = await logisticsGet(LOGISTICS_API.DRIVER_MOBILE.MY_TRIPS, params);
    return { items: extractCollection(res).map(mapMobileTripDto), totalCount: Number(res?.totalCount ?? extractCollection(res).length), isMockData: false };
  },
  /**
   * Lists driver-mobile trips via GET /api/logistics/driver-mobile/trips?page=1&pageSize=20&status=
   */
  getDriverMobileTrips: async ({ page = 1, pageSize = 20, status = "" } = {}) => {
    const query = { page, pageSize };
    if (status && String(status).toUpperCase() !== "ALL") query.status = status;

    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsGet(LOGISTICS_API.DRIVER_MOBILE.TRIPS, query);
        const items = extractCollection(res).map(mapMobileTripDto);
        return {
          items,
          totalCount: Number(res?.totalCount ?? items.length),
          page: Number(res?.page ?? page),
          pageSize: Number(res?.pageSize ?? pageSize),
        };
      },
      mock: async () => {
        await delay(120);
        const state = readState();
        return {
          items: state.mobileTrips,
          totalCount: state.mobileTrips.length,
          page,
          pageSize,
        };
      },
    });
    return { ...data, isMockData };
  },

  /**
   * Fetches single driver-mobile trip via GET /api/logistics/driver-mobile/trips/{tripId}
   */
  getDriverMobileTripById: async (tripId) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsGet(LOGISTICS_API.DRIVER_MOBILE.TRIP_BY_ID(tripId));
        return mapMobileTripDto(res || {});
      },
      mock: async () => {
        await delay(100);
        const state = readState();
        return (
          state.mobileTrips.find((t) => String(t.id) === String(tripId)) ||
          state.mobileTrips[0] ||
          null
        );
      },
    });
    return { item: data, isMockData };
  },

  /**
   * Submits pre-trip vehicle inspection via
   * POST /api/logistics/driver-mobile/trips/{tripId}/pre-trip-inspection
   */
  submitPreTripInspection: async (
    tripId,
    { tiresOk = true, brakesOk = true, lightsOk = true, documentsOk = true, odometerReadingKm = 12500, remarks = "All OK" } = {}
  ) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () =>
        logisticsPost(LOGISTICS_API.DRIVER_MOBILE.PRE_TRIP_INSPECTION(tripId), {
          tiresOk: Boolean(tiresOk),
          brakesOk: Boolean(brakesOk),
          lightsOk: Boolean(lightsOk),
          documentsOk: Boolean(documentsOk),
          odometerReadingKm: Number(odometerReadingKm || 0),
          remarks,
        }),
      mock: async () => {
        await delay(110);
        return { id: Date.now(), tripId, outcome: "Passed", tiresOk, brakesOk, lightsOk, documentsOk };
      },
    });
    return { data, isMockData };
  },

  /**
   * Starts a driver trip via POST /api/logistics/driver-mobile/trips/{tripId}/start
   */
  startDriverTrip: async (tripId) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () => logisticsPost(LOGISTICS_API.DRIVER_MOBILE.START_TRIP(tripId), {}),
      mock: async () => {
        await delay(110);
        return { id: tripId, status: "InTransit", actualStartUtc: new Date().toISOString() };
      },
    });
    return { data, isMockData };
  },

  /**
   * Marks arrival at a trip stop via
   * POST /api/logistics/driver-mobile/trips/{tripId}/stops/{stopId}/arrive
   */
  markStopArrival: async (tripId, stopId, arrivedAtUtc = new Date().toISOString()) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () =>
        logisticsPost(LOGISTICS_API.DRIVER_MOBILE.STOP_ARRIVE(tripId, stopId), {
          arrivedAtUtc,
        }),
      mock: async () => {
        await delay(110);
        return { id: stopId, tripId, status: "Arrived", actualArrivalUtc: arrivedAtUtc };
      },
    });
    return { data, isMockData };
  },

  /**
   * Confirms pickup at a trip stop via
   * POST /api/logistics/driver-mobile/trips/{tripId}/stops/{stopId}/confirm-pickup
   */
  confirmStopPickup: async (tripId, stopId, pickupNotes = "Picked up") => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () =>
        logisticsPost(LOGISTICS_API.DRIVER_MOBILE.STOP_CONFIRM_PICKUP(tripId, stopId), {
          pickupNotes,
        }),
      mock: async () => {
        await delay(110);
        return { id: stopId, tripId, status: "PickedUp", pickupNotes, pickupConfirmedAtUtc: new Date().toISOString() };
      },
    });
    return { data, isMockData };
  },

  /**
   * Sends single GPS ping via POST /api/logistics/driver-mobile/trips/{tripId}/gps
   */
  sendGpsPing: async (tripId, point = {}) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () =>
        logisticsPost(LOGISTICS_API.DRIVER_MOBILE.GPS(tripId), {
          clientOperationId: point.clientOperationId || `GPS-${Date.now()}`,
          latitude: Number(point.latitude || 0),
          longitude: Number(point.longitude || 0),
          speedKmh: Number(point.speedKmh || 0),
          recordedAtUtc: point.recordedAtUtc || new Date().toISOString(),
        }),
      mock: async () => {
        await delay(90);
        return { id: Date.now(), tripId, ...point };
      },
    });
    return { data, isMockData };
  },

  /**
   * Sends batched GPS points via POST /api/logistics/driver-mobile/trips/{tripId}/gps/batch
   */
  sendGpsBatch: async (tripId, points = []) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () =>
        logisticsPost(LOGISTICS_API.DRIVER_MOBILE.GPS_BATCH(tripId), { points }),
      mock: async () => {
        await delay(110);
        return { tripId, acceptedCount: points.length, duplicateCount: 0, rejectedCount: 0 };
      },
    });
    return { data, isMockData };
  },

  /**
   * Issues recipient OTP challenge via POST /api/logistics/driver-mobile/trips/{tripId}/pod/otp/issue
   */
  issuePodOtp: async (tripId, { consignmentId, recipientPhone } = {}) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () =>
        logisticsPost(LOGISTICS_API.DRIVER_MOBILE.POD_OTP_ISSUE(tripId), {
          consignmentId: Number(consignmentId || 1),
          recipientPhone: String(recipientPhone || ""),
        }),
      mock: async () => {
        await delay(100);
        return { challengeId: 1, expiresAtUtc: new Date(Date.now() + 600000).toISOString(), maxAttempts: 5, deliveryChannelStatus: "Issued" };
      },
    });
    return { data, isMockData };
  },

  /**
   * Verifies recipient OTP challenge via POST /api/logistics/driver-mobile/trips/{tripId}/pod/otp/verify
   */
  verifyPodOtp: async (tripId, { challengeId, otpCode } = {}) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () =>
        logisticsPost(LOGISTICS_API.DRIVER_MOBILE.POD_OTP_VERIFY(tripId), {
          challengeId: Number(challengeId),
          otpCode: String(otpCode || ""),
        }),
      mock: async () => {
        await delay(100);
        return { challengeId, verified: String(otpCode || "").length >= 4, status: "Verified", remainingAttempts: 5 };
      },
    });
    return { data, isMockData };
  },

  assignDriverToRow: async (rowOrTripId, driver) => {
    const isRowObj = rowOrTripId && typeof rowOrTripId === "object";
    const tripId = isRowObj ? (rowOrTripId.tripId ?? rowOrTripId.id) : rowOrTripId;
    const driverProfileId = Number(driver?.id ?? driver?.driverId);
    const vehicleId = Number((isRowObj ? rowOrTripId.vehicleId : null) || driver?.vehicleId || 0);

    const { data, isMockData } = await requestWithMockFallback({
      request: () => {
        if (!tripId || !driverProfileId) {
          throw new Error("A valid trip and driver selection are required.");
        }
        if (!vehicleId) {
          throw new Error("A vehicle must be assigned to the trip or linked to the driver before assigning via Dispatch.");
        }
        return logisticsPost(LOGISTICS_API.TRIPS.ASSIGN(tripId), {
          vehicleId,
          driverProfileId,
        });
      },
      mock: async () => {
        await delay(120);
        const state = readState();
        const updated = state.activity.map((row) =>
          row.id === tripId
            ? {
              ...row,
              driverId: driver.id,
              driverName: driver.name || driver.driverName,
              vehiclePlate: driver.vehiclePlate,
            }
            : row
        );
        writeState({ ...state, activity: updated });
        return updated.find((r) => r.id === tripId);
      },
    });
    return { data, isMockData };
  },

  submitDriverPod: async ({
    tripId = 9,
    consignmentId = 1,
    tripNumber,
    stopName,
    consignee,
    proofTypes,
    deliveredItems,
    totalItems,
    otp,
    offline,
    idempotencyKey,
  }) => {
    const key =
      idempotencyKey ||
      `POD-${String(tripNumber || tripId).replace(/[^A-Z0-9]/gi, "")}-${Date.now().toString(36).toUpperCase()}`;
    const isPartial = Number(deliveredItems) < Number(totalItems);

    if (offline) {
      const state = readState();
      const alreadyQueued = state.offlineQueue.some((q) => q.idempotencyKey === key);
      if (!alreadyQueued) {
        const proofSummary = [
          ...proofTypes.filter((p) => p !== "OTP"),
          otp ? `OTP (${otp})` : null,
        ]
          .filter(Boolean)
          .join(" + ");

        const queueItem = {
          id: `oq-${Date.now()}`,
          idempotencyKey: key,
          tripId: Number(tripId) || 9,
          tripNumber,
          stopName,
          consignee,
          proofSummary: proofSummary || "Proof attached",
          proofTypes,
          deliveredItems,
          totalItems,
          status: "QUEUED",
          attempts: 0,
          lastError: "",
        };
        writeState({
          ...state,
          offlineQueue: [queueItem, ...state.offlineQueue],
        });
      }
      return { syncedOnline: false, idempotencyKey: key, isMockData: true };
    }

    const { data, isMockData } = await requestWithMockFallback({
      request: () =>
        logisticsPost(LOGISTICS_API.DRIVER_MOBILE.POD(tripId), {
          clientOperationId: key,
          consignmentId: Number(consignmentId || 1),
          deliveryOutcome: isPartial ? "Partial" : "Delivered",
          recipientName: consignee || "Consignee",
          recipientPhone: "9876543210",
          remarks: `Delivered ${deliveredItems}/${totalItems} items`,
          signatureCaptured: proofTypes.includes("Signature"),
          items: [],
        }),
      mock: async () => {
        await delay(140);
        const state = readState();
        if (state.pods.some((p) => p.idempotencyKey === key)) {
          return { syncedOnline: true, idempotencyKey: key, deduplicated: true };
        }
        const pod = {
          id: `pod-${state.nextPodSeq || 405}`,
          idempotencyKey: key,
          tripNumber,
          stopName,
          consignee,
          proofTypes,
          deliveredItems,
          totalItems,
          status: isPartial ? "PARTIAL_DELIVERY" : "DELIVERED",
          capturedAt: nowTimeLabel(),
        };
        writeState({
          ...state,
          nextPodSeq: (state.nextPodSeq || 405) + 1,
          pods: [pod, ...state.pods],
        });
        return { syncedOnline: true, idempotencyKey: key, pod };
      },
    });
    return { ...data, syncedOnline: true, isMockData };
  },

  /**
   * Fetches a single POD record via GET /api/logistics/pod/{podId}.
   */
  getPodById: async (podId) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsGet(LOGISTICS_API.POD.BY_ID(podId));
        return normalizePodDto(res || {});
      },
      mock: async () => {
        await delay(100);
        return readState().pods.find((p) => String(p.id) === String(podId)) || readState().pods[0] || null;
      },
    });
    return { pod: data, isMockData };
  },

  /**
   * Uploads POD media attachment via POST /api/logistics/pod/{podId}/media?mediaType=photo.
   */
  uploadPodMedia: async (podId, file, mediaType = "photo") => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () => {
        const formData = new FormData();
        formData.append("file", file);
        return logisticsPost(
          `${LOGISTICS_API.POD.MEDIA_UPLOAD(podId)}?mediaType=${encodeURIComponent(mediaType)}`,
          formData,
          { headers: { "Content-Type": "multipart/form-data" } }
        );
      },
      mock: async () => {
        await delay(120);
        return {
          id: Date.now(),
          proofOfDeliveryId: Number(podId),
          mediaType,
          originalFileName: file?.name || "pod-photo.png",
          contentType: file?.type || "image/png",
          fileSizeBytes: file?.size || 0,
          createdAtUtc: new Date().toISOString(),
        };
      },
    });
    return { media: data, isMockData };
  },

  /**
   * Downloads POD media binary via GET /api/logistics/pod/{podId}/media/{mediaId}.
   */
  downloadPodMedia: async (podId, mediaId) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () => logisticsGetBlob(LOGISTICS_API.POD.MEDIA_BY_ID(podId, mediaId)),
      mock: async () => {
        await delay(90);
        return {
          blob: new Blob(["Offline POD Media Preview"], { type: "text/plain" }),
          filename: `pod-${podId}-media-${mediaId}.txt`,
          contentType: "text/plain",
        };
      },
    });
    return { ...data, isMockData };
  },

  getPods: async (params = { page: 1, pageSize: 20 }) => {
    const res = await logisticsGet(LOGISTICS_API.DRIVER_APP_ADMIN.PODS, params);
    return { pods: extractCollection(res).map(normalizePodDto), totalCount: Number(res?.totalCount ?? extractCollection(res).length), isMockData: false };
  },

  getOfflineQueue: async (params = { page: 1, pageSize: 20 }) => {
    const res = await logisticsGet(LOGISTICS_API.DRIVER_APP_ADMIN.OFFLINE_QUEUE, params);
    const items = extractCollection(res).map(normalizeOfflineQueueDto);
    return { queue: items, totalCount: Number(res?.totalCount ?? items.length), isMockData: false };
  },

  /**
   * Idempotently syncs queued/failed operations via
   * POST /api/logistics/driver-mobile/offline-sync ({ operations }).
   * Resubmitting the same clientOperationId never creates a duplicate POD.
   */
  syncQueue: async (queueItemId = null) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () => {
        const state = readState();
        const targetItems = state.offlineQueue.filter((item) =>
          queueItemId
            ? item.id === queueItemId && item.status !== "SYNCED"
            : item.status === "QUEUED" || item.status === "FAILED"
        );
        const operations = targetItems.map((item) => ({
          clientOperationId: item.idempotencyKey,
          operationType: "GpsPoint",
          tripId: Number(item.tripId || 9),
          gpsPoint: {
            clientOperationId: `${item.idempotencyKey}-GPS`,
            latitude: 17.35,
            longitude: 78.48,
            speedKmh: 0,
            recordedAtUtc: new Date().toISOString(),
          },
        }));
        return logisticsPost(LOGISTICS_API.DRIVER_MOBILE.OFFLINE_SYNC, {
          operations,
        });
      },
      mock: async () => {
        await delay(200);
        const state = readState();
        const existingKeys = new Set(state.pods.map((p) => p.idempotencyKey));
        let nextSeq = state.nextPodSeq || 405;
        const addedPods = [];
        let deduplicatedCount = 0;

        const nextQueue = state.offlineQueue.map((item) => {
          const shouldSync = queueItemId
            ? item.id === queueItemId && item.status !== "SYNCED"
            : item.status === "QUEUED" || item.status === "FAILED";

          if (!shouldSync) return item;

          if (existingKeys.has(item.idempotencyKey)) {
            deduplicatedCount += 1;
          } else {
            existingKeys.add(item.idempotencyKey);
            const isPartial = Number(item.deliveredItems) < Number(item.totalItems);
            addedPods.push({
              id: `pod-${nextSeq}`,
              idempotencyKey: item.idempotencyKey,
              tripNumber: item.tripNumber,
              stopName: item.stopName,
              consignee: item.consignee || "Consignee Receiver",
              proofTypes: item.proofTypes || ["OTP"],
              deliveredItems: item.deliveredItems,
              totalItems: item.totalItems,
              status: isPartial ? "PARTIAL_DELIVERY" : "DELIVERED",
              capturedAt: nowTimeLabel(),
            });
            nextSeq += 1;
          }

          return {
            ...item,
            status: "SYNCED",
            attempts: Number(item.attempts || 0) + 1,
            lastError: "",
          };
        });

        writeState({
          ...state,
          nextPodSeq: nextSeq,
          pods: [...addedPods, ...state.pods],
          offlineQueue: nextQueue,
        });

        return {
          syncedCount: addedPods.length + deduplicatedCount,
          createdPodsCount: addedPods.length,
          deduplicatedCount,
        };
      },
    });
    return { ...data, isMockData };
  },

  /**
   * Lists POD / transit exceptions via GET /api/logistics/pod/exceptions?tripId=&consignmentId=.
   */
  getExceptions: async ({ tripId, consignmentId } = {}) => {
    const query = {};
    if (tripId != null && tripId !== "") query.tripId = Number(tripId);
    if (consignmentId != null && consignmentId !== "") query.consignmentId = Number(consignmentId);

    const res = await logisticsGet(LOGISTICS_API.DRIVER_APP_ADMIN.EXCEPTIONS, query);
    return {
      exceptions: extractCollection(res).map(normalizeExceptionDto),
      availableTickets: res?.availableTickets || [],
      isMockData: false,
    };
  },

  /**
   * Creates a transit/POD exception via POST /api/logistics/pod/exceptions.
   */
  createException: async ({
    clientOperationId,
    tripId,
    consignmentId,
    exceptionType = "DamagedGoods",
    severity = "Medium",
    description = "",
    createEmsTicket = true,
  } = {}) => {
    const opId = clientOperationId || `EXC-${Date.now().toString(36).toUpperCase()}`;
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsPost(LOGISTICS_API.POD.EXCEPTIONS, {
          clientOperationId: opId,
          tripId: Number(tripId || 1),
          consignmentId: Number(consignmentId || 1),
          exceptionType,
          severity,
          description,
          createEmsTicket: Boolean(createEmsTicket),
        });
        return normalizeExceptionDto(res || {});
      },
      mock: async () => {
        await delay(130);
        const created = normalizeExceptionDto({
          id: Date.now(),
          clientOperationId: opId,
          tripId,
          consignmentId,
          exceptionType,
          severity,
          description,
          status: "Open",
          createdAtUtc: new Date().toISOString(),
        });
        const state = readState();
        writeState({ ...state, exceptions: [created, ...state.exceptions] });
        return created;
      },
    });
    return { exception: data, isMockData };
  },

  /**
   * Retries EMS ticket creation via POST /api/logistics/pod/exceptions/{exceptionId}/retry-ticket.
   */
  createTicket: async (exceptionId) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsPost(
          LOGISTICS_API.POD.RETRY_EXCEPTION_TICKET(exceptionId),
          {}
        );
        return normalizeExceptionDto(res || {});
      },
      mock: async () => {
        await delay(180);
        const state = readState();
        const ticketSeq = state.nextTicketSeq || 8851;
        const generatedTicketNo = `EMS-TKT-${ticketSeq}`;
        let updatedRow = null;

        const nextExceptions = state.exceptions.map((exc) => {
          if (exc.id !== exceptionId) return exc;
          updatedRow = {
            ...exc,
            emsTicketNumber: generatedTicketNo,
            status: "LINKED",
          };
          return updatedRow;
        });

        writeState({
          ...state,
          nextTicketSeq: ticketSeq + 1,
          exceptions: nextExceptions,
        });
        return updatedRow;
      },
    });
    return { data, isMockData };
  },

  linkTicket: async (exceptionId, ticketNumber) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () =>
        logisticsPatch(`/logistics/exceptions/${exceptionId}/link-ticket`, {
          ticketNumber,
        }),
      mock: async () => {
        await delay(140);
        const state = readState();
        let updatedRow = null;
        const nextExceptions = state.exceptions.map((exc) => {
          if (exc.id !== exceptionId) return exc;
          updatedRow = {
            ...exc,
            emsTicketNumber: ticketNumber,
            status: "LINKED",
          };
          return updatedRow;
        });
        writeState({ ...state, exceptions: nextExceptions });
        return updatedRow;
      },
    });
    return { data, isMockData };
  },

  resetMockData: () => writeState(createSeedState()),
};

export default driverAppService;

