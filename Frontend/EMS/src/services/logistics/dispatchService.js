import { logisticsMockStore } from "../../Logistics/services/mock/logisticsMockStore";
import {
  LOGISTICS_API,
  extractCollection,
  logisticsGet,
  logisticsPatch,
  logisticsPost,
  requestWithMockFallback,
} from "./logisticsApiClient";

/**
 * @typedef {"UNASSIGNED"|"ASSIGNED"|"IN_TRANSIT"|"COMPLETED"} TripKanbanStatus
 * @typedef {{
 *   id: number|string,
 *   tripNumber: string,
 *   bookingNumber: string,
 *   customerName: string,
 *   routeCode: string,
 *   routeName: string,
 *   originName: string,
 *   destinationName: string,
 *   distanceKm: number,
 *   weightKg: number,
 *   priority: string,
 *   status: TripKanbanStatus,
 *   approvedForDispatch: boolean,
 *   vehicleId: number|null,
 *   vehicleRegNo: string,
 *   vehicleTypeName: string,
 *   driverId: number|null,
 *   driverName: string,
 *   driverPhone: string,
 *   scheduledAt: string,
 *   stops: Array<{ seq: number, name: string, type: string, eta: string, status: string }>,
 *   notes: string
 * }} DispatchTripRecord
 * @typedef {{
 *   id: string,
 *   tripId: number|string,
 *   tripNumber: string,
 *   bookingNumber: string,
 *   fromStatus: string,
 *   toStatus: TripKanbanStatus,
 *   vehicleRegNo: string,
 *   driverName: string,
 *   location: string,
 *   changedBy: string,
 *   changedAt: string,
 *   notes: string
 * }} TripStatusHistoryEntry
 */

const STORAGE_KEY = "ems_logistics_dispatch_v1";
const delay = (ms = 160) => new Promise((resolve) => setTimeout(resolve, ms));

const SEED_VEHICLES = [
  { id: 301, registrationNo: "MH-04-LP-4410", vehicleType: "14ft Eicher Canter", maxWeightKg: 3500, isRefrigerated: false, status: "AVAILABLE", location: "Mumbai Bhiwandi Hub" },
  { id: 302, registrationNo: "MH-12-RF-3019", vehicleType: "Reefer Van (2–8°C)", maxWeightKg: 5000, isRefrigerated: true, status: "AVAILABLE", location: "Mumbai Cold Dock" },
  { id: 303, registrationNo: "KA-01-TR-8821", vehicleType: "32ft SXL Multi-Axle", maxWeightKg: 15000, isRefrigerated: false, status: "ON_TRIP", location: "NH-48 Satara" },
  { id: 304, registrationNo: "DL-01-HG-7720", vehicleType: "20ft Closed Container", maxWeightKg: 7500, isRefrigerated: false, status: "AVAILABLE", location: "Delhi Manesar Hub" },
  { id: 305, registrationNo: "TN-09-MK-2190", vehicleType: "20ft Closed Container", maxWeightKg: 7500, isRefrigerated: false, status: "AVAILABLE", location: "Chennai Depot" },
];

const SEED_DRIVERS = [
  { id: 401, name: "Rajesh Kumar", code: "DRV-101", phone: "+91 98204 11220", licenceNo: "MH04-2019004421", licenceValid: true, status: "AVAILABLE" },
  { id: 402, name: "Imran Shaikh", code: "DRV-102", phone: "+91 98207 44190", licenceNo: "MH12-2018007719", licenceValid: true, status: "AVAILABLE" },
  { id: 403, name: "Suresh Nair", code: "DRV-103", phone: "+91 98450 33812", licenceNo: "KA01-2017003910", licenceValid: true, status: "ON_TRIP" },
  { id: 404, name: "Vikram Solanki", code: "DRV-104", phone: "+91 98112 66451", licenceNo: "DL01-2020001884", licenceValid: true, status: "AVAILABLE" },
];

function createSeedDispatchState() {
  const bookings = logisticsMockStore.getState()?.bookings || [];
  const today = new Date().toISOString().slice(0, 10);

  const trips = [
    {
      id: 7001,
      tripNumber: "TRP-2026-0201",
      bookingNumber: bookings[1]?.bookingNumber || "BK-2026-0102",
      customerName: bookings[1]?.customerName || "Zenith Pharma Cold Chain",
      routeCode: "RT-MUM-BLR",
      routeName: "Mumbai ↔ Bengaluru Trunk",
      originName: "Mumbai Bhiwandi Hub",
      destinationName: "Bengaluru Nelamangala Hub",
      distanceKm: 985,
      weightKg: 2100,
      priority: "CRITICAL",
      status: "UNASSIGNED",
      approvedForDispatch: false,
      vehicleId: null,
      vehicleRegNo: "",
      vehicleTypeName: "Reefer Van (2–8°C)",
      driverId: null,
      driverName: "",
      driverPhone: "",
      scheduledAt: `${today}T14:00`,
      stops: [
        { seq: 1, name: "Mumbai Cold Dock 2", type: "PICKUP", eta: "14:00", status: "PENDING" },
        { seq: 2, name: "Pune Chakan Staging", type: "WAYPOINT", eta: "17:30", status: "PENDING" },
        { seq: 3, name: "Bengaluru Nelamangala Hub", type: "DELIVERY", eta: "Next Day 08:00", status: "PENDING" },
      ],
      notes: "2–8°C temperature logger verification required before gate out.",
    },
    {
      id: 7002,
      tripNumber: "TRP-2026-0202",
      bookingNumber: bookings[3]?.bookingNumber || "BK-2026-0104",
      customerName: bookings[3]?.customerName || "Kaveri Agri Exports",
      routeCode: "RT-PUN-HYD",
      routeName: "Pune ↔ Hyderabad Line",
      originName: "Pune Chakan DC",
      destinationName: "Hyderabad Shamshabad Hub",
      distanceKm: 560,
      weightKg: 2750,
      priority: "STANDARD",
      status: "UNASSIGNED",
      approvedForDispatch: true,
      vehicleId: null,
      vehicleRegNo: "",
      vehicleTypeName: "20ft Closed Container",
      driverId: null,
      driverName: "",
      driverPhone: "",
      scheduledAt: `${today}T16:30`,
      stops: [
        { seq: 1, name: "Pune Chakan DC", type: "PICKUP", eta: "16:30", status: "PENDING" },
        { seq: 2, name: "Hyderabad Shamshabad Hub", type: "DELIVERY", eta: "Tomorrow 07:00", status: "PENDING" },
      ],
      notes: "Palletized rice bags · tarpaulin seal required.",
    },
    {
      id: 7003,
      tripNumber: "TRP-2026-0203",
      bookingNumber: bookings[0]?.bookingNumber || "BK-2026-0101",
      customerName: bookings[0]?.customerName || "Apex Retail Logistics",
      routeCode: "RT-MUM-PUN",
      routeName: "Mumbai ↔ Pune Express",
      originName: "Mumbai Bhiwandi Hub",
      destinationName: "Pune Chakan DC",
      distanceKm: 150,
      weightKg: 2070,
      priority: "URGENT",
      status: "ASSIGNED",
      approvedForDispatch: true,
      vehicleId: 301,
      vehicleRegNo: "MH-04-LP-4410",
      vehicleTypeName: "14ft Eicher Canter",
      driverId: 401,
      driverName: "Rajesh Kumar",
      driverPhone: "+91 98204 11220",
      scheduledAt: `${today}T10:00`,
      stops: [
        { seq: 1, name: "Mumbai Bhiwandi Bay 4", type: "PICKUP", eta: "10:00", status: "READY" },
        { seq: 2, name: "Khalapur Toll Checkpoint", type: "WAYPOINT", eta: "11:45", status: "PENDING" },
        { seq: 3, name: "Pune Chakan Dock B", type: "DELIVERY", eta: "14:00", status: "PENDING" },
      ],
      notes: "Gate pass pre-approved. Ready for dispatch handoff.",
    },
    {
      id: 7004,
      tripNumber: "TRP-2026-0204",
      bookingNumber: bookings[2]?.bookingNumber || "BK-2026-0103",
      customerName: bookings[2]?.customerName || "Orion Automotive Systems",
      routeCode: "RT-DEL-MUM",
      routeName: "Delhi Manesar ↔ Mumbai Corridor",
      originName: "Delhi Manesar Hub",
      destinationName: "Mumbai Bhiwandi Hub",
      distanceKm: 1380,
      weightKg: 11200,
      priority: "URGENT",
      status: "IN_TRANSIT",
      approvedForDispatch: true,
      vehicleId: 303,
      vehicleRegNo: "KA-01-TR-8821",
      vehicleTypeName: "32ft SXL Multi-Axle",
      driverId: 403,
      driverName: "Suresh Nair",
      driverPhone: "+91 98450 33812",
      scheduledAt: `${today}T06:00`,
      stops: [
        { seq: 1, name: "Delhi Manesar Gate 1", type: "PICKUP", eta: "06:00", status: "COMPLETED" },
        { seq: 2, name: "Udaipur NH-48 Checkpost", type: "WAYPOINT", eta: "17:15", status: "IN_PROGRESS" },
        { seq: 3, name: "Mumbai Bhiwandi Hub", type: "DELIVERY", eta: "+1d 11:00", status: "PENDING" },
      ],
      notes: "Escort seal #99182 active.",
    },
    {
      id: 7005,
      tripNumber: "TRP-2026-0205",
      bookingNumber: bookings[5]?.bookingNumber || "BK-2026-0106",
      customerName: bookings[5]?.customerName || "Orion Automotive Systems",
      routeCode: "RT-CHE-BLR",
      routeName: "Chennai ↔ Bengaluru Corridor",
      originName: "Chennai Sriperumbudur Depot",
      destinationName: "Bengaluru Nelamangala Hub",
      distanceKm: 345,
      weightKg: 9800,
      priority: "STANDARD",
      status: "COMPLETED",
      approvedForDispatch: true,
      vehicleId: 305,
      vehicleRegNo: "TN-09-MK-2190",
      vehicleTypeName: "20ft Closed Container",
      driverId: 404,
      driverName: "Vikram Solanki",
      driverPhone: "+91 98112 66451",
      scheduledAt: `${today}T07:00`,
      stops: [
        { seq: 1, name: "Chennai Sriperumbudur", type: "PICKUP", eta: "07:00", status: "COMPLETED" },
        { seq: 2, name: "Bengaluru Nelamangala", type: "DELIVERY", eta: "14:00", status: "COMPLETED" },
      ],
      notes: "Trip closed with verified clean POD.",
    },
  ];

  const history = [
    {
      id: "hist-1",
      tripId: 7005,
      tripNumber: "TRP-2026-0205",
      bookingNumber: trips[4].bookingNumber,
      fromStatus: "IN_TRANSIT",
      toStatus: "COMPLETED",
      vehicleRegNo: "TN-09-MK-2190",
      driverName: "Vikram Solanki",
      location: "Bengaluru Nelamangala Hub",
      changedBy: "dispatch.lead@peoplehrsync.com",
      changedAt: `${today} 14:12`,
      notes: "Signed ePOD verified; trip closed.",
    },
    {
      id: "hist-2",
      tripId: 7004,
      tripNumber: "TRP-2026-0204",
      bookingNumber: trips[3].bookingNumber,
      fromStatus: "ASSIGNED",
      toStatus: "IN_TRANSIT",
      vehicleRegNo: "KA-01-TR-8821",
      driverName: "Suresh Nair",
      location: "Delhi Manesar Gate 1",
      changedBy: "dispatch.lead@peoplehrsync.com",
      changedAt: `${today} 06:15`,
      notes: "Gate-out sealed (#99182); telemetry active.",
    },
    {
      id: "hist-3",
      tripId: 7003,
      tripNumber: "TRP-2026-0203",
      bookingNumber: trips[2].bookingNumber,
      fromStatus: "UNASSIGNED",
      toStatus: "ASSIGNED",
      vehicleRegNo: "MH-04-LP-4410",
      driverName: "Rajesh Kumar",
      location: "Mumbai Bhiwandi Hub",
      changedBy: "ops.planner@peoplehrsync.com",
      changedAt: `${today} 08:40`,
      notes: "Assigned vehicle & driver after eligibility pass.",
    },
    {
      id: "hist-4",
      tripId: 7001,
      tripNumber: "TRP-2026-0201",
      bookingNumber: trips[0].bookingNumber,
      fromStatus: "NEW",
      toStatus: "UNASSIGNED",
      vehicleRegNo: "—",
      driverName: "—",
      location: "Mumbai Cold Dock",
      changedBy: "booking.desk@peoplehrsync.com",
      changedAt: `${today} 08:05`,
      notes: "Reefer load queued for vehicle & driver allocation.",
    },
  ];

  return {
    nextTripId: 7006,
    nextTripSeq: 206,
    trips,
    history,
    vehicles: SEED_VEHICLES,
    drivers: SEED_DRIVERS,
  };
}

function readState() {
  if (typeof window === "undefined") return createSeedDispatchState();
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY);
    if (!raw) {
      const seed = createSeedDispatchState();
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(seed));
      return seed;
    }
    const parsed = JSON.parse(raw);
    if (!Array.isArray(parsed?.trips)) {
      const seed = createSeedDispatchState();
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(seed));
      return seed;
    }
    return parsed;
  } catch {
    return createSeedDispatchState();
  }
}

function writeState(nextState) {
  if (typeof window !== "undefined") {
    try {
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(nextState));
    } catch {
      // Ignore quota issues.
    }
  }
  return nextState;
}

function normalizeStatus(status) {
  const s = String(status || "UNASSIGNED").toUpperCase();
  if (s === "PLANNED" || s === "CREATED") return "UNASSIGNED";
  if (s === "DISPATCHED" || s === "IN_PROGRESS" || s === "INTRANSIT" || s === "IN_TRANSIT") {
    return "IN_TRANSIT";
  }
  if (["UNASSIGNED", "ASSIGNED", "IN_TRANSIT", "COMPLETED", "CANCELLED"].includes(s)) return s;
  return "UNASSIGNED";
}

/**
 * Normalizes a backend Swagger TripDto (GET /api/logistics/trips and /trips/{id})
 * into the Kanban DispatchTripRecord shape while resolving master names when nav props are null.
 */
function normalizeBackendTrip(raw = {}, lookup = {}) {
  const routeMap = lookup.routeMap || new Map();
  const vehicleMap = lookup.vehicleMap || new Map();
  const driverMap = lookup.driverMap || new Map();
  const locationMap = lookup.locationMap || new Map();

  const route = raw.route || routeMap.get(Number(raw.routeId)) || null;
  const vehicle = raw.vehicle || vehicleMap.get(Number(raw.vehicleId)) || null;
  const driver = raw.driverProfile || driverMap.get(Number(raw.driverProfileId)) || null;

  const stops = Array.isArray(raw.stops)
    ? [...raw.stops]
        .sort((a, b) => Number(a.stopOrder ?? a.seq ?? 0) - Number(b.stopOrder ?? b.seq ?? 0))
        .map((st, idx) => {
          const loc = st.location || locationMap.get(Number(st.locationId)) || null;
          return {
            ...st,
            seq: Number(st.stopOrder ?? st.seq ?? idx + 1),
            name:
              loc?.locationName ||
              loc?.name ||
              st.name ||
              (st.locationId != null ? `Location #${st.locationId}` : `Stop ${idx + 1}`),
            type: st.stopType || st.type || "WAYPOINT",
            eta: st.plannedArrivalUtc || st.actualArrivalUtc || st.eta || "—",
            status: String(st.status || "Pending").toUpperCase(),
          };
        })
    : [];

  const linkedConsignments = Array.isArray(raw.consignments) ? raw.consignments : [];
  const firstConsignment = linkedConsignments[0]?.consignment || null;
  const totalConsignmentWeight = linkedConsignments.reduce(
    (sum, item) => sum + Number(item?.consignment?.totalWeightKg || 0),
    0
  );

  return {
    ...raw,
    id: raw.id,
    tripNumber: raw.tripNumber || `TRP-${raw.id}`,
    bookingNumber:
      raw.bookingNumber ||
      firstConsignment?.lrNumber ||
      (linkedConsignments[0]?.consignmentId
        ? `LR-#${linkedConsignments[0].consignmentId}`
        : `Route #${raw.routeId || 1}`),
    customerName:
      raw.customerName ||
      firstConsignment?.consignorNameSnapshot ||
      route?.routeName ||
      "Logistics Dispatch",
    routeCode: raw.routeCode || route?.routeCode || `RT-${raw.routeId || 1}`,
    routeName:
      raw.routeName ||
      route?.routeName ||
      (stops.length >= 2 ? `${stops[0].name} → ${stops[stops.length - 1].name}` : `Route #${raw.routeId || 1}`),
    originName: raw.originName || route?.originName || stops[0]?.name || "Origin Hub",
    destinationName:
      raw.destinationName ||
      route?.destinationName ||
      stops[stops.length - 1]?.name ||
      "Destination Hub",
    distanceKm: Number(raw.distanceKm ?? route?.totalDistanceKm ?? 0),
    weightKg: Number(raw.weightKg ?? totalConsignmentWeight ?? 0),
    priority: raw.priority || "STANDARD",
    status: normalizeStatus(raw.status),
    approvedForDispatch: raw.approvedForDispatch ?? Boolean(raw.vehicleId && raw.driverProfileId),
    vehicleId: raw.vehicleId ?? null,
    vehicleRegNo:
      raw.vehicleRegNo ||
      vehicle?.registrationNo ||
      vehicle?.vehicleNumber ||
      (raw.vehicleId ? `VEH-#${raw.vehicleId}` : ""),
    vehicleTypeName: raw.vehicleTypeName || vehicle?.vehicleType || vehicle?.vehicleTypeName || "Standard Truck",
    driverId: raw.driverProfileId ?? raw.driverId ?? null,
    driverName:
      raw.driverName ||
      driver?.name ||
      driver?.fullName ||
      (raw.driverProfileId ? `Driver #${raw.driverProfileId}` : ""),
    driverPhone: raw.driverPhone || driver?.phone || driver?.mobileNumber || "",
    scheduledAt: raw.plannedStartUtc || raw.scheduledAt || raw.createdAtUtc || "",
    stops,
    consignments: linkedConsignments,
    statusHistory: Array.isArray(raw.statusHistory) ? raw.statusHistory : [],
    notes: raw.cancellationReason || raw.notes || "",
  };
}

function formatNowLabel() {
  const now = new Date();
  return `${now.toISOString().slice(0, 10)} ${now.toTimeString().slice(0, 5)}`;
}

const dispatchService = {
  /**
   * Fetch dispatch trips (GET /api/logistics/trips), TripStatusHistory,
   * and eligible fleet/drivers/routes/locations/consignments.
   */
  getDispatchBoard: async ({ page = 1, pageSize = 20, search = "", status = "" } = {}) => {
    const query = { page, pageSize };
    if (search && String(search).trim()) query.search = String(search).trim();
    if (status && String(status).toUpperCase() !== "ALL") query.status = status;

    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const [tripsRes, vehiclesRes, driversRes, routesRes, locationsRes] = await Promise.all([
          logisticsGet(LOGISTICS_API.TRIPS.LIST, query),
          logisticsGet(LOGISTICS_API.FLEET.VEHICLES.LIST).catch(() => []),
          logisticsGet(LOGISTICS_API.DRIVERS.LIST).catch(() => []),
          logisticsGet(LOGISTICS_API.MASTERS.ROUTES.LIST).catch(() => []),
          logisticsGet(LOGISTICS_API.MASTERS.LOCATIONS.LIST).catch(() => []),
        ]);

        const vehicles = extractCollection(vehiclesRes);
        const drivers = extractCollection(driversRes);
        const routes = extractCollection(routesRes);
        const locations = extractCollection(locationsRes);

        const lookup = {
          vehicleMap: new Map(vehicles.map((v) => [Number(v.id), v])),
          driverMap: new Map(drivers.map((d) => [Number(d.id), d])),
          routeMap: new Map(routes.map((r) => [Number(r.id), r])),
          locationMap: new Map(locations.map((l) => [Number(l.id), l])),
        };

        const trips = extractCollection(tripsRes).map((t) => normalizeBackendTrip(t, lookup));
        const history = trips
          .flatMap((t) =>
            (t.statusHistory || []).map((h, idx) => ({
              id: h.id || `hist-${t.id}-${idx}`,
              tripId: t.id,
              tripNumber: t.tripNumber,
              bookingNumber: t.bookingNumber,
              fromStatus: h.fromStatus ? normalizeStatus(h.fromStatus) : "NEW",
              toStatus: normalizeStatus(h.toStatus),
              vehicleRegNo: t.vehicleRegNo || "—",
              driverName: t.driverName || "—",
              location: t.originName || "Hub",
              changedBy: h.actorRole ? `${h.actorRole} (#${h.changedBy || ""})` : h.changedBy || "System",
              changedAt: String(h.changedAtUtc || "").slice(0, 19).replace("T", " "),
              notes: h.reason || "",
            }))
          )
          .sort((a, b) => String(b.changedAt).localeCompare(String(a.changedAt)));

        return {
          trips: trips.filter((t) => t.status !== "CANCELLED"),
          history,
          vehicles,
          drivers,
        };
      },
      mock: async () => {
        await delay(180);
        const state = readState();
        return {
          trips: state.trips,
          history: state.history,
          vehicles: state.vehicles,
          drivers: state.drivers,
        };
      },
    });
    return { ...data, isMockData };
  },

  /**
   * Fetches single trip details via GET /api/logistics/trips/{id}.
   */
  getTripById: async (tripId) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const [tripRes, vehiclesRes, driversRes, routesRes, locationsRes] = await Promise.all([
          logisticsGet(LOGISTICS_API.TRIPS.BY_ID(tripId)),
          logisticsGet(LOGISTICS_API.FLEET.VEHICLES.LIST).catch(() => []),
          logisticsGet(LOGISTICS_API.DRIVERS.LIST).catch(() => []),
          logisticsGet(LOGISTICS_API.MASTERS.ROUTES.LIST).catch(() => []),
          logisticsGet(LOGISTICS_API.MASTERS.LOCATIONS.LIST).catch(() => []),
        ]);

        const lookup = {
          vehicleMap: new Map(extractCollection(vehiclesRes).map((v) => [Number(v.id), v])),
          driverMap: new Map(extractCollection(driversRes).map((d) => [Number(d.id), d])),
          routeMap: new Map(extractCollection(routesRes).map((r) => [Number(r.id), r])),
          locationMap: new Map(extractCollection(locationsRes).map((l) => [Number(l.id), l])),
        };
        return normalizeBackendTrip(tripRes || {}, lookup);
      },
      mock: async () => {
        await delay(100);
        const state = readState();
        const found = state.trips.find((t) => Number(t.id) === Number(tripId));
        if (!found) throw new Error(`Trip #${tripId} not found.`);
        return found;
      },
    });
    return { item: data, isMockData };
  },

  /**
   * Run vehicle + driver + licence eligibility check prior to dispatch assignment.
   */
  checkEligibility: async ({ trip, vehicle, driver }) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () =>
        logisticsPost(LOGISTICS_API.ELIGIBILITY.CHECK, {
          tripId: trip?.id,
          vehicleId: vehicle?.id,
          driverId: driver?.id,
          cargoWeightKg: trip?.weightKg,
        }),
      mock: async () => {
        await delay(90);
        const warnings = [];
        const blockers = [];

        if (!vehicle) blockers.push("Select an eligible fleet vehicle.");
        if (!driver) blockers.push("Select a qualified driver.");

        if (vehicle && trip && Number(trip.weightKg || 0) > Number(vehicle.maxWeightKg || Infinity)) {
          blockers.push(
            `Load weight (${trip.weightKg} kg) exceeds ${vehicle.registrationNo} max payload (${vehicle.maxWeightKg} kg).`
          );
        }
        if (
          trip?.vehicleTypeName?.toLowerCase().includes("reefer") &&
          vehicle &&
          !vehicle.isRefrigerated
        ) {
          warnings.push("Trip prefers a refrigerated unit; selected vehicle is ambient.");
        }
        if (driver && driver.licenceValid === false) {
          blockers.push(`Driver ${driver.name} has an expired commercial licence.`);
        }
        if (vehicle?.status === "ON_TRIP") {
          warnings.push(`Vehicle ${vehicle.registrationNo} is currently completing an active run.`);
        }

        return {
          eligible: blockers.length === 0,
          blockers,
          warnings,
        };
      },
    });
    return { ...data, isMockData };
  },

  /**
   * Assign a vehicle & driver to a trip via POST /api/logistics/trips/{id}/assign
   * with body { vehicleId, driverProfileId }.
   */
  assignVehicleAndDriver: async ({ tripId, vehicle, driver, stops, notes }) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsPost(LOGISTICS_API.TRIPS.ASSIGN(tripId), {
          vehicleId: Number(vehicle?.id),
          driverProfileId: Number(driver?.id),
        });
        return normalizeBackendTrip(res || {});
      },
      mock: async () => {
        await delay(180);
        const state = readState();
        const existing = state.trips.find((t) => Number(t.id) === Number(tripId));
        if (!existing) throw new Error("Selected trip was not found.");

        const prevStatus = existing.status;
        const updatedTrip = {
          ...existing,
          status: "ASSIGNED",
          vehicleId: vehicle?.id ?? null,
          vehicleRegNo: vehicle?.registrationNo || existing.vehicleRegNo,
          vehicleTypeName: vehicle?.vehicleType || existing.vehicleTypeName,
          driverId: driver?.id ?? null,
          driverName: driver?.name || existing.driverName,
          driverPhone: driver?.phone || existing.driverPhone,
          stops: Array.isArray(stops) && stops.length > 0 ? stops : existing.stops,
          notes: notes !== undefined ? notes : existing.notes,
        };

        const historyEntry = {
          id: `hist-${Date.now()}`,
          tripId: updatedTrip.id,
          tripNumber: updatedTrip.tripNumber,
          bookingNumber: updatedTrip.bookingNumber,
          fromStatus: prevStatus,
          toStatus: "ASSIGNED",
          vehicleRegNo: updatedTrip.vehicleRegNo || "—",
          driverName: updatedTrip.driverName || "—",
          location: updatedTrip.originName,
          changedBy: "dispatch.desk@peoplehrsync.com",
          changedAt: formatNowLabel(),
          notes:
            notes ||
            `Assigned ${updatedTrip.vehicleRegNo} with driver ${updatedTrip.driverName}.`,
        };

        writeState({
          ...state,
          trips: state.trips.map((t) => (Number(t.id) === Number(tripId) ? updatedTrip : t)),
          history: [historyEntry, ...state.history],
        });
        return updatedTrip;
      },
    });
    return { data, isMockData };
  },

  /**
   * Attach one or more consignments to a trip via
   * POST /api/logistics/trips/{id}/consignments ({ consignmentIds }).
   */
  assignConsignmentsToTrip: async (tripId, consignmentIds = []) => {
    const ids = (Array.isArray(consignmentIds) ? consignmentIds : [consignmentIds])
      .map((id) => Number(id))
      .filter((id) => Number.isFinite(id) && id > 0);
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsPost(LOGISTICS_API.TRIPS.CONSIGNMENTS(tripId), {
          consignmentIds: ids,
        });
        return normalizeBackendTrip(res || {});
      },
      mock: async () => {
        await delay(140);
        const state = readState();
        const existing = state.trips.find((t) => Number(t.id) === Number(tripId));
        if (!existing) throw new Error("Trip not found.");
        const updatedTrip = {
          ...existing,
          consignments: [
            ...(existing.consignments || []),
            ...ids.map((cId) => ({ id: Date.now() + cId, tripId, consignmentId: cId, isActive: true })),
          ],
        };
        writeState({
          ...state,
          trips: state.trips.map((t) => (Number(t.id) === Number(tripId) ? updatedTrip : t)),
        });
        return updatedTrip;
      },
    });
    return { item: data, isMockData };
  },

  /**
   * Create a new planned dispatch trip via POST /api/logistics/trips
   * with body { routeId, plannedStartUtc, stops }.
   */
  createLoad: async (payload) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const stopsPayload =
          Array.isArray(payload.stops) && payload.stops.length > 0
            ? payload.stops
            : [
                {
                  locationId: Number(payload.pickupLocationId || 1),
                  stopOrder: 1,
                  stopType: "Origin",
                },
                {
                  locationId: Number(payload.deliveryLocationId || 2),
                  stopOrder: 2,
                  stopType: "Destination",
                },
              ];
        const res = await logisticsPost(LOGISTICS_API.TRIPS.CREATE, {
          routeId: Number(payload.routeId || 1),
          plannedStartUtc: payload.plannedStartUtc || new Date().toISOString(),
          stops: stopsPayload,
        });
        return normalizeBackendTrip(res || {});
      },
      mock: async () => {
        await delay(180);
        const state = readState();
        const id = state.nextTripId || 7006;
        const seq = state.nextTripSeq || 206;
        const tripNumber = `TRP-2026-0${seq}`;
        const created = {
          id,
          tripNumber,
          bookingNumber: payload.bookingNumber || `BK-2026-${seq}`,
          customerName: payload.customerName || "Apex Retail Logistics",
          routeCode: payload.routeCode || "RT-MUM-PUN",
          routeName: `${payload.originName || "Mumbai Hub"} ↔ ${payload.destinationName || "Pune DC"}`,
          originName: payload.originName || "Mumbai Bhiwandi Hub",
          destinationName: payload.destinationName || "Pune Chakan DC",
          distanceKm: Number(payload.distanceKm || 150),
          weightKg: Number(payload.weightKg || 1200),
          priority: payload.priority || "STANDARD",
          status: "UNASSIGNED",
          approvedForDispatch: false,
          vehicleId: null,
          vehicleRegNo: "",
          vehicleTypeName: payload.vehicleTypeName || "14ft Eicher Canter",
          driverId: null,
          driverName: "",
          driverPhone: "",
          scheduledAt: payload.scheduledAt || new Date().toISOString().slice(0, 16),
          stops: [
            { seq: 1, name: payload.originName || "Mumbai Bhiwandi Hub", type: "PICKUP", eta: "09:00", status: "PENDING" },
            { seq: 2, name: payload.destinationName || "Pune Chakan DC", type: "DELIVERY", eta: "14:00", status: "PENDING" },
          ],
          notes: payload.notes || "",
        };

        const historyEntry = {
          id: `hist-${Date.now()}`,
          tripId: id,
          tripNumber,
          bookingNumber: created.bookingNumber,
          fromStatus: "NEW",
          toStatus: "UNASSIGNED",
          vehicleRegNo: "—",
          driverName: "—",
          location: created.originName,
          changedBy: "dispatch.desk@peoplehrsync.com",
          changedAt: formatNowLabel(),
          notes: "New load queued in Unassigned lane.",
        };

        writeState({
          ...state,
          nextTripId: id + 1,
          nextTripSeq: seq + 1,
          trips: [created, ...state.trips],
          history: [historyEntry, ...state.history],
        });
        return created;
      },
    });
    return { data, isMockData };
  },

  /**
   * Transition a trip across Kanban columns and append a TripStatusHistory record.
   */
  transitionTripStatus: async (tripId, nextStatus, { location = "", notes = "", approvedForDispatch } = {}) => {
    const targetStatus = normalizeStatus(nextStatus);
    const { data, isMockData } = await requestWithMockFallback({
      request: () =>
        logisticsPatch(`/logistics/dispatch/trips/${tripId}/status`, {
          status: targetStatus,
          location,
          notes,
          approvedForDispatch,
        }),
      mock: async () => {
        await delay(150);
        const state = readState();
        const existing = state.trips.find((t) => Number(t.id) === Number(tripId));
        if (!existing) throw new Error("Trip not found.");

        if ((targetStatus === "IN_TRANSIT" || targetStatus === "COMPLETED") && !existing.vehicleRegNo) {
          throw new Error("Assign a vehicle and driver before dispatching this trip.");
        }

        const updatedTrip = {
          ...existing,
          status: targetStatus,
          approvedForDispatch:
            approvedForDispatch !== undefined ? Boolean(approvedForDispatch) : existing.approvedForDispatch,
          stops: (existing.stops || []).map((st, idx, arr) => {
            if (targetStatus === "COMPLETED") return { ...st, status: "COMPLETED" };
            if (targetStatus === "IN_TRANSIT" && idx === 0) return { ...st, status: "COMPLETED" };
            if (targetStatus === "IN_TRANSIT" && idx === arr.length - 1) return { ...st, status: "IN_PROGRESS" };
            return st;
          }),
        };

        const historyEntry = {
          id: `hist-${Date.now()}`,
          tripId: updatedTrip.id,
          tripNumber: updatedTrip.tripNumber,
          bookingNumber: updatedTrip.bookingNumber,
          fromStatus: existing.status,
          toStatus: targetStatus,
          vehicleRegNo: updatedTrip.vehicleRegNo || "—",
          driverName: updatedTrip.driverName || "—",
          location: location || (targetStatus === "COMPLETED" ? updatedTrip.destinationName : updatedTrip.originName),
          changedBy: "dispatch.desk@peoplehrsync.com",
          changedAt: formatNowLabel(),
          notes:
            notes ||
            `Transitioned ${existing.status.replace("_", " ")} → ${targetStatus.replace("_", " ")}.`,
        };

        writeState({
          ...state,
          trips: state.trips.map((t) => (Number(t.id) === Number(tripId) ? updatedTrip : t)),
          history: [historyEntry, ...state.history],
        });
        return updatedTrip;
      },
    });
    return { data, isMockData };
  },

  /**
   * Cancels a trip via POST /api/logistics/trips/{id}/cancel ({ reason }).
   */
  cancelTrip: async (tripId, reason = "Trip cancelled from Dispatch board") => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsPost(LOGISTICS_API.TRIPS.CANCEL(tripId), { reason });
        return normalizeBackendTrip(res || { id: tripId, status: "Cancelled" });
      },
      mock: async () => {
        await delay(140);
        const state = readState();
        writeState({
          ...state,
          trips: state.trips.filter((t) => Number(t.id) !== Number(tripId)),
        });
        return { cancelled: true, id: tripId, reason };
      },
    });
    return { data, isMockData };
  },

  deleteTrip: async (tripId, reason = "Removed from Dispatch board") =>
    dispatchService.cancelTrip(tripId, reason),

  resetMockData: () => writeState(createSeedDispatchState()),
};

export default dispatchService;

