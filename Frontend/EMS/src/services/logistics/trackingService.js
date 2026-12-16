import {
  LOGISTICS_API,
  extractCollection,
  logisticsGet,
  logisticsPost,
  requestWithMockFallback,
} from "./logisticsApiClient";

/**
 * @typedef {{
 *   id: string,
 *   plate: string,
 *   vehicleType: string,
 *   tripId: string,
 *   tripNumber: string,
 *   bookingNumber: string,
 *   driverName: string,
 *   driverPhone: string,
 *   routeName: string,
 *   originName: string,
 *   destinationName: string,
 *   lat: number,
 *   lng: number,
 *   speedKmh: number,
 *   heading: number,
 *   lastPingAt: string,
 *   minutesSincePing: number,
 *   isStale: boolean,
 *   onTrip: boolean,
 *   statusLabel: string,
 *   eta: string,
 *   progressPercent: number
 * }} VehiclePosition
 *
 * @typedef {{
 *   seq: number,
 *   lat: number,
 *   lng: number,
 *   timestamp: string,
 *   speedKmh: number,
 *   locationLabel: string,
 *   eventNote?: string
 * }} TrailPoint
 *
 * @typedef {{
 *   id: string,
 *   time: string,
 *   timestamp: string,
 *   vehiclePlate: string,
 *   tripId: string,
 *   tripNumber: string,
 *   event: "ENTERED"|"EXITED",
 *   geofenceName: string
 * }} GeofenceEvent
 */

export const DEFAULT_STALE_GPS_LIMIT_MINUTES = 10;

let cachedStaleLimitMinutes = null;

export async function getConfiguredStaleLimitMinutes() {
  if (cachedStaleLimitMinutes != null) return cachedStaleLimitMinutes;
  try {
    const settings = await logisticsGet(LOGISTICS_API.SETTINGS.GET);
    const val = Number(
      settings?.staleGpsMinutes ??
        settings?.gpsStaleThresholdMinutes ??
        settings?.staleGpsLimitMinutes
    );
    cachedStaleLimitMinutes =
      Number.isFinite(val) && val > 0 ? val : DEFAULT_STALE_GPS_LIMIT_MINUTES;
  } catch {
    cachedStaleLimitMinutes = DEFAULT_STALE_GPS_LIMIT_MINUTES;
  }
  return cachedStaleLimitMinutes;
}

const delay = (ms = 140) => new Promise((resolve) => setTimeout(resolve, ms));

const SEED_GEOFENCES = [
  { id: "gf-bhiwandi", label: "Mumbai Bhiwandi Hub", lat: 19.2967, lng: 73.0631, radiusMeters: 4500 },
  { id: "gf-chakan", label: "Pune Chakan DC", lat: 18.7606, lng: 73.8636, radiusMeters: 4000 },
  { id: "gf-nelamangala", label: "Bengaluru Nelamangala Hub", lat: 13.0991, lng: 77.3935, radiusMeters: 4500 },
  { id: "gf-manesar", label: "Delhi Manesar Hub", lat: 28.3536, lng: 76.9355, radiusMeters: 4500 },
  { id: "gf-chennai", label: "Chennai Sriperumbudur Depot", lat: 12.9675, lng: 79.9419, radiusMeters: 4000 },
  { id: "gf-hyderabad", label: "Hyderabad Shamshabad Hub", lat: 17.2543, lng: 78.4008, radiusMeters: 4000 },
];

const SEED_ROUTES = [
  {
    id: "rt-mum-pun",
    name: "Mumbai ↔ Pune Express",
    points: [
      { lat: 19.2967, lng: 73.0631 },
      { lat: 18.7982, lng: 73.324 },
      { lat: 18.7606, lng: 73.8636 },
    ],
  },
  {
    id: "rt-mum-blr",
    name: "Mumbai ↔ Bengaluru Trunk",
    points: [
      { lat: 19.2967, lng: 73.0631 },
      { lat: 17.6599, lng: 75.9064 },
      { lat: 15.8497, lng: 74.4977 },
      { lat: 13.0991, lng: 77.3935 },
    ],
  },
  {
    id: "rt-del-mum",
    name: "Delhi Manesar ↔ Mumbai Corridor",
    points: [
      { lat: 28.3536, lng: 76.9355 },
      { lat: 26.9124, lng: 75.7873 },
      { lat: 24.5854, lng: 73.7125 },
      { lat: 22.3072, lng: 73.1812 },
      { lat: 19.2967, lng: 73.0631 },
    ],
  },
  {
    id: "rt-che-blr",
    name: "Chennai ↔ Bengaluru Corridor",
    points: [
      { lat: 12.9675, lng: 79.9419 },
      { lat: 12.9165, lng: 79.1325 },
      { lat: 13.0991, lng: 77.3935 },
    ],
  },
];

// Mutable in-memory mock telemetry state so 10s polling moves live vehicles smoothly
let mockPollTick = 0;

function minutesAgoIso(minutes) {
  return new Date(Date.now() - minutes * 60 * 1000).toISOString();
}

export function computeMinutesSincePing(lastPingAt) {
  if (!lastPingAt) return 999;
  const parsed = new Date(lastPingAt).getTime();
  if (!Number.isFinite(parsed)) return 999;
  return Math.max(0, Math.round((Date.now() - parsed) / 60000));
}

function buildMockFleet(staleLimitMinutes) {
  const jitterLat = ((mockPollTick % 5) - 2) * 0.008;
  const jitterLng = ((mockPollTick % 4) - 1.5) * 0.009;

  const baseVehicles = [
    {
      id: "veh-MH04LP4410",
      plate: "MH-04-LP-4410",
      vehicleType: "14ft Eicher Canter",
      tripId: "TRP-2026-0203",
      tripNumber: "TRP-2026-0203",
      bookingNumber: "BK-2026-0101",
      driverName: "Rajesh Kumar",
      driverPhone: "+91 98204 11220",
      routeName: "Mumbai ↔ Pune Express",
      originName: "Mumbai Bhiwandi Hub",
      destinationName: "Pune Chakan DC",
      lat: 18.812 + jitterLat,
      lng: 73.348 + jitterLng,
      speedKmh: 58,
      heading: 128,
      pingOffsetMin: 1,
      onTrip: true,
      eta: "Today 14:20",
      progressPercent: 64,
    },
    {
      id: "veh-KA01TR8821",
      plate: "KA-01-TR-8821",
      vehicleType: "32ft SXL Multi-Axle",
      tripId: "TRP-2026-0204",
      tripNumber: "TRP-2026-0204",
      bookingNumber: "BK-2026-0103",
      driverName: "Suresh Nair",
      driverPhone: "+91 98450 33812",
      routeName: "Delhi Manesar ↔ Mumbai Corridor",
      originName: "Delhi Manesar Hub",
      destinationName: "Mumbai Bhiwandi Hub",
      lat: 24.614 + jitterLat * 0.7,
      lng: 73.732 + jitterLng * 0.7,
      speedKmh: 62,
      heading: 205,
      pingOffsetMin: 2,
      onTrip: true,
      eta: "Tomorrow 11:00",
      progressPercent: 48,
    },
    {
      id: "veh-MH12RF3019",
      plate: "MH-12-RF-3019",
      vehicleType: "Reefer Van (2–8°C)",
      tripId: "TRP-2026-0206",
      tripNumber: "TRP-2026-0206",
      bookingNumber: "BK-2026-0108",
      driverName: "Imran Shaikh",
      driverPhone: "+91 98207 44190",
      routeName: "Mumbai ↔ Bengaluru Trunk",
      originName: "Mumbai Bhiwandi Hub",
      destinationName: "Bengaluru Nelamangala Hub",
      lat: 15.882 - jitterLat,
      lng: 74.521 + jitterLng,
      speedKmh: 54,
      heading: 160,
      pingOffsetMin: 1,
      onTrip: true,
      eta: "Today 21:40",
      progressPercent: 59,
    },
    {
      id: "veh-KA05DK1104",
      plate: "KA-05-DK-1104",
      vehicleType: "20ft Closed Container",
      tripId: "TRP-2026-0207",
      tripNumber: "TRP-2026-0207",
      bookingNumber: "BK-2026-0109",
      driverName: "Manjunath Gowda",
      driverPhone: "+91 98451 90311",
      routeName: "Mumbai ↔ Bengaluru Trunk",
      originName: "Mumbai Bhiwandi Hub",
      destinationName: "Bengaluru Nelamangala Hub",
      lat: 14.468,
      lng: 75.915,
      speedKmh: 0,
      heading: 155,
      pingOffsetMin: 18,
      onTrip: true,
      eta: "Delayed · +25 min",
      progressPercent: 72,
    },
    {
      id: "veh-GJ03BT5590",
      plate: "GJ-03-BT-5590",
      vehicleType: "32ft SXL Multi-Axle",
      tripId: "TRP-2026-0208",
      tripNumber: "TRP-2026-0208",
      bookingNumber: "BK-2026-0110",
      driverName: "Harishbhai Patel",
      driverPhone: "+91 98250 77812",
      routeName: "Delhi Manesar ↔ Mumbai Corridor",
      originName: "Delhi Manesar Hub",
      destinationName: "Mumbai Bhiwandi Hub",
      lat: 21.1702,
      lng: 72.8311,
      speedKmh: 0,
      heading: 180,
      pingOffsetMin: 26,
      onTrip: true,
      eta: "Delayed · Check signal",
      progressPercent: 81,
    },
    {
      id: "veh-TN09MK2190",
      plate: "TN-09-MK-2190",
      vehicleType: "20ft Closed Container",
      tripId: "TRP-2026-0209",
      tripNumber: "TRP-2026-0209",
      bookingNumber: "BK-2026-0111",
      driverName: "Vikram Solanki",
      driverPhone: "+91 98112 66451",
      routeName: "Chennai ↔ Bengaluru Corridor",
      originName: "Chennai Sriperumbudur Depot",
      destinationName: "Bengaluru Nelamangala Hub",
      lat: 12.928 + jitterLat * 0.5,
      lng: 79.118 - jitterLng * 0.5,
      speedKmh: 61,
      heading: 274,
      pingOffsetMin: 3,
      onTrip: true,
      eta: "Today 16:50",
      progressPercent: 34,
    },
    {
      id: "veh-MH46AW9012",
      plate: "MH-46-AW-9012",
      vehicleType: "14ft Eicher Canter",
      tripId: "TRP-2026-0210",
      tripNumber: "TRP-2026-0210",
      bookingNumber: "BK-2026-0112",
      driverName: "Santosh Jadhav",
      driverPhone: "+91 98212 30874",
      routeName: "Mumbai ↔ Pune Express",
      originName: "Mumbai Bhiwandi Hub",
      destinationName: "Pune Chakan DC",
      lat: 19.299,
      lng: 73.068,
      speedKmh: 24,
      heading: 112,
      pingOffsetMin: 2,
      onTrip: true,
      eta: "Today 16:10",
      progressPercent: 12,
    },
    {
      id: "veh-MH04CR3114",
      plate: "MH-04-CR-3114",
      vehicleType: "20ft Closed Container",
      tripId: "TRP-2026-0211",
      tripNumber: "TRP-2026-0211",
      bookingNumber: "BK-2026-0113",
      driverName: "Pravin More",
      driverPhone: "+91 98199 54201",
      routeName: "Mumbai Bhiwandi Staging",
      originName: "Mumbai Bhiwandi Hub",
      destinationName: "Mumbai Bhiwandi Hub",
      lat: 19.289,
      lng: 73.058,
      speedKmh: 0,
      heading: 90,
      pingOffsetMin: 4,
      onTrip: false,
      eta: "Hub Standby",
      progressPercent: 0,
    },
    {
      id: "veh-KA01BL6620",
      plate: "KA-01-BL-6620",
      vehicleType: "Reefer Van (2–8°C)",
      tripId: "TRP-2026-0212",
      tripNumber: "TRP-2026-0212",
      bookingNumber: "BK-2026-0114",
      driverName: "Deepak Hegde",
      driverPhone: "+91 98455 77109",
      routeName: "Bengaluru ↔ Chennai Reverse",
      originName: "Bengaluru Nelamangala Hub",
      destinationName: "Chennai Sriperumbudur Depot",
      lat: 13.091 - jitterLat * 0.4,
      lng: 77.412 + jitterLng * 0.4,
      speedKmh: 47,
      heading: 95,
      pingOffsetMin: 2,
      onTrip: true,
      eta: "Today 19:00",
      progressPercent: 18,
    },
    {
      id: "veh-TS07HY4108",
      plate: "TS-07-HY-4108",
      vehicleType: "20ft Closed Container",
      tripId: "TRP-2026-0213",
      tripNumber: "TRP-2026-0213",
      bookingNumber: "BK-2026-0115",
      driverName: "Karthik Reddy",
      driverPhone: "+91 98480 61233",
      routeName: "Pune ↔ Hyderabad Line",
      originName: "Pune Chakan DC",
      destinationName: "Hyderabad Shamshabad Hub",
      lat: 17.658 + jitterLat * 0.5,
      lng: 75.91 + jitterLng * 0.5,
      speedKmh: 59,
      heading: 108,
      pingOffsetMin: 3,
      onTrip: true,
      eta: "Today 20:15",
      progressPercent: 52,
    },
  ];

  return baseVehicles.map((v) => {
    const lastPingAt = minutesAgoIso(v.pingOffsetMin);
    const minutesSincePing = computeMinutesSincePing(lastPingAt);
    const isStale = minutesSincePing > staleLimitMinutes;
    return {
      ...v,
      lastPingAt,
      minutesSincePing,
      isStale,
      statusLabel: isStale ? "Stale GPS" : `${v.speedKmh} km/h`,
    };
  });
}

function interpolateTrailPoints(vehicle) {
  const originGeo =
    SEED_GEOFENCES.find((g) => vehicle?.originName?.includes(g.label.split(" ")[0])) ||
    SEED_GEOFENCES[0];

  const steps = 8;
  const points = [];
  for (let i = 0; i <= steps; i += 1) {
    const ratio = i / steps;
    const lat = originGeo.lat + (vehicle.lat - originGeo.lat) * ratio;
    const lng = originGeo.lng + (vehicle.lng - originGeo.lng) * ratio;
    const minsAgo = Math.max(vehicle.minutesSincePing, (steps - i) * 28 + vehicle.minutesSincePing);
    points.push({
      seq: i + 1,
      lat: Number(lat.toFixed(5)),
      lng: Number(lng.toFixed(5)),
      timestamp: minutesAgoIso(minsAgo),
      speedKmh: i === 0 ? 0 : Math.max(18, Math.round((vehicle.speedKmh || 46) * (0.75 + (i % 3) * 0.12))),
      locationLabel:
        i === 0
          ? vehicle.originName
          : i === steps
            ? `Current position (${vehicle.minutesSincePing}m ago)`
            : `Corridor Ping #${i}`,
      eventNote:
        i === 0
          ? `EXITED ${vehicle.originName}`
          : i === steps && vehicle.isStale
            ? "GPS telemetry heartbeat delayed"
            : "Normal corridor ping",
    });
  }
  return points;
}

function buildMockGeofenceEvents() {
  return [
    {
      id: "gfe-101",
      time: "Today 12:48",
      timestamp: minutesAgoIso(18),
      vehiclePlate: "MH-46-AW-9012",
      tripId: "TRP-2026-0210",
      tripNumber: "TRP-2026-0210",
      event: "EXITED",
      geofenceName: "Mumbai Bhiwandi Hub",
    },
    {
      id: "gfe-102",
      time: "Today 12:15",
      timestamp: minutesAgoIso(51),
      vehiclePlate: "KA-01-BL-6620",
      tripId: "TRP-2026-0212",
      tripNumber: "TRP-2026-0212",
      event: "EXITED",
      geofenceName: "Bengaluru Nelamangala Hub",
    },
    {
      id: "gfe-103",
      time: "Today 11:32",
      timestamp: minutesAgoIso(94),
      vehiclePlate: "MH-04-CR-3114",
      tripId: "TRP-2026-0211",
      tripNumber: "TRP-2026-0211",
      event: "ENTERED",
      geofenceName: "Mumbai Bhiwandi Hub",
    },
    {
      id: "gfe-104",
      time: "Today 10:08",
      timestamp: minutesAgoIso(178),
      vehiclePlate: "MH-04-LP-4410",
      tripId: "TRP-2026-0203",
      tripNumber: "TRP-2026-0203",
      event: "EXITED",
      geofenceName: "Mumbai Bhiwandi Hub",
    },
    {
      id: "gfe-105",
      time: "Today 09:40",
      timestamp: minutesAgoIso(206),
      vehiclePlate: "TN-09-MK-2190",
      tripId: "TRP-2026-0209",
      tripNumber: "TRP-2026-0209",
      event: "EXITED",
      geofenceName: "Chennai Sriperumbudur Depot",
    },
    {
      id: "gfe-106",
      time: "Today 08:15",
      timestamp: minutesAgoIso(291),
      vehiclePlate: "KA-01-TR-8821",
      tripId: "TRP-2026-0204",
      tripNumber: "TRP-2026-0204",
      event: "EXITED",
      geofenceName: "Delhi Manesar Hub",
    },
  ];
}

/**
 * Normalizes a backend GeofenceDto into map circle props.
 */
function normalizeGeofence(raw = {}) {
  return {
    id: raw.id,
    locationId: raw.locationId ?? null,
    label: raw.name || raw.label || `Geofence #${raw.id}`,
    lat: Number(raw.centerLatitude ?? raw.lat ?? 17.2403),
    lng: Number(raw.centerLongitude ?? raw.lng ?? 78.4294),
    radiusMeters: Number(raw.radiusMeters ?? 500),
    isActive: raw.isActive ?? true,
  };
}

const trackingService = {
  /**
   * Lists configured geofences via GET /api/logistics/tracking/geofences.
   */
  getGeofences: async () => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsGet(LOGISTICS_API.TRACKING.GEOFENCES);
        return extractCollection(res).map(normalizeGeofence);
      },
      mock: async () => {
        await delay(90);
        return SEED_GEOFENCES;
      },
    });
    return { geofences: data, isMockData };
  },

  /**
   * Creates a geofence via POST /api/logistics/tracking/geofences.
   */
  createGeofence: async ({ locationId = 1, name, centerLatitude, centerLongitude, radiusMeters = 500 }) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsPost(LOGISTICS_API.TRACKING.GEOFENCES, {
          locationId: Number(locationId),
          name: String(name || "").trim(),
          centerLatitude: Number(centerLatitude),
          centerLongitude: Number(centerLongitude),
          radiusMeters: Number(radiusMeters || 500),
        });
        return normalizeGeofence(res || {});
      },
      mock: async () => {
        await delay(100);
        return normalizeGeofence({
          id: Date.now(),
          locationId,
          name,
          centerLatitude,
          centerLongitude,
          radiusMeters,
          isActive: true,
        });
      },
    });
    return { geofence: data, isMockData };
  },

  /**
   * Fetch live/stale vehicle telemetry positions via:
   * - GET /api/logistics/trips
   * - GET /api/logistics/tracking/trips/{tripId}?staleThresholdMinutes=
   * - GET /api/logistics/tracking/geofences
   */
  getVehiclePositions: async ({ staleLimitMinutes = DEFAULT_STALE_GPS_LIMIT_MINUTES } = {}) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const [tripsRes, geofencesRes, vehiclesRes, driversRes] = await Promise.all([
          logisticsGet(LOGISTICS_API.TRIPS.LIST, { page: 1, pageSize: 20 }),
          logisticsGet(LOGISTICS_API.TRACKING.GEOFENCES).catch(() => []),
          logisticsGet(LOGISTICS_API.FLEET.VEHICLES.LIST).catch(() => []),
          logisticsGet(LOGISTICS_API.DRIVERS.LIST).catch(() => []),
        ]);

        const trips = extractCollection(tripsRes).filter(
          (t) => String(t.status || "").toUpperCase() !== "CANCELLED"
        );
        const vehicleMap = new Map(extractCollection(vehiclesRes).map((v) => [Number(v.id), v]));
        const driverMap = new Map(extractCollection(driversRes).map((d) => [Number(d.id), d]));
        const geofences = extractCollection(geofencesRes).map(normalizeGeofence);

        const trackingSnapshots = await Promise.all(
          trips.slice(0, 12).map((t) =>
            logisticsGet(LOGISTICS_API.TRACKING.TRIP_STATUS(t.id), {
              staleThresholdMinutes: staleLimitMinutes,
            }).catch(() => null)
          )
        );

        const trackedVehicles = trips
          .slice(0, 12)
          .map((trip, idx) => {
            const snap = trackingSnapshots[idx];
            if (!snap || snap.latestLatitude == null || snap.latestLongitude == null) {
              return null;
            }
            const veh = vehicleMap.get(Number(trip.vehicleId)) || null;
            const drv = driverMap.get(Number(trip.driverProfileId)) || null;
            const lastPingAt = snap.latestRecordedAtUtc || snap.lastReceivedAtUtc || "";
            const minutesSincePing = computeMinutesSincePing(lastPingAt);
            const isStale =
              String(snap.trackingStatus || "").toUpperCase() === "STALE" ||
              Boolean(snap.markedStaleAtUtc) ||
              minutesSincePing > staleLimitMinutes;
            const speedKmh = Number(snap.latestSpeedKmh ?? 0);

            return {
              id: `trip-${trip.id}`,
              plate:
                veh?.registrationNo ||
                veh?.vehicleNumber ||
                (trip.vehicleId ? `VEH-#${trip.vehicleId}` : trip.tripNumber),
              vehicleType: veh?.vehicleType || veh?.vehicleTypeName || "Logistics Fleet",
              tripId: trip.id,
              tripNumber: snap.tripNumber || trip.tripNumber,
              bookingNumber: `Route #${trip.routeId || 1}`,
              driverName:
                drv?.name ||
                drv?.fullName ||
                (trip.driverProfileId ? `Driver #${trip.driverProfileId}` : "Assigned Driver"),
              driverPhone: drv?.phone || drv?.mobileNumber || "",
              routeName: `Route #${trip.routeId || 1}`,
              originName: "Origin Hub",
              destinationName: "Destination Hub",
              lat: Number(snap.latestLatitude),
              lng: Number(snap.latestLongitude),
              speedKmh,
              heading: 0,
              lastPingAt,
              minutesSincePing,
              isStale,
              onTrip: true,
              statusLabel: isStale ? "Stale GPS" : `${speedKmh} km/h`,
              eta: snap.tripStatus || trip.status || "InTransit",
              progressPercent: String(snap.tripStatus || "").toUpperCase() === "COMPLETED" ? 100 : 60,
            };
          })
          .filter(Boolean);

        // If backend has trips with no GPS pings yet, fall back to mock fleet so map stays populated
        if (trackedVehicles.length === 0) {
          throw new Error("No live GPS snapshots recorded on backend yet.");
        }

        return {
          vehicles: trackedVehicles,
          geofences: geofences.length > 0 ? geofences : SEED_GEOFENCES,
          routes: SEED_ROUTES,
          staleLimitMinutes,
        };
      },
      mock: async () => {
        await delay(120);
        mockPollTick += 1;
        return {
          vehicles: buildMockFleet(staleLimitMinutes),
          geofences: SEED_GEOFENCES,
          routes: SEED_ROUTES,
          staleLimitMinutes,
        };
      },
    });
    return { ...data, isMockData };
  },

  /**
   * Fetch historical GPS trail points via
   * GET /api/logistics/tracking/trips/{tripId}/trail?limit=200.
   */
  getVehicleTrail: async (tripId, fallbackVehicle = null, limit = 200) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const res = await logisticsGet(LOGISTICS_API.TRACKING.TRIP_TRAIL(tripId), { limit });
        const rawList = extractCollection(res);
        const chronological = [...rawList].sort((a, b) =>
          String(a.recordedAtUtc || "").localeCompare(String(b.recordedAtUtc || ""))
        );
        return chronological.map((pt, idx) => ({
          seq: idx + 1,
          lat: Number(pt.latitude),
          lng: Number(pt.longitude),
          timestamp: pt.recordedAtUtc || pt.receivedAtUtc || "",
          speedKmh: Number(pt.speedKmh ?? 0),
          locationLabel: pt.clientOperationId || `GPS Point #${pt.id || idx + 1}`,
          eventNote: pt.isOutOfOrder ? "Out-of-order telemetry point" : "Corridor telemetry ping",
        }));
      },
      mock: async () => {
        await delay(90);
        const fleet = buildMockFleet(DEFAULT_STALE_GPS_LIMIT_MINUTES);
        const vehicle =
          fallbackVehicle ||
          fleet.find((v) => String(v.tripId) === String(tripId)) ||
          fleet[0];
        return interpolateTrailPoints(vehicle);
      },
    });
    return { points: data, isMockData };
  },

  /**
   * Fetch geofence entry/exit events via
   * GET /api/logistics/tracking/trips/{tripId}/geofence-events.
   */
  getGeofenceEvents: async (tripId = null, { vehicles = [], geofences = [] } = {}) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: async () => {
        const targetTrips = tripId
          ? [{ tripId, plate: vehicles.find((v) => String(v.tripId) === String(tripId))?.plate, tripNumber: vehicles.find((v) => String(v.tripId) === String(tripId))?.tripNumber }]
          : vehicles.filter((v) => Number.isFinite(Number(v.tripId))).slice(0, 5);

        if (targetTrips.length === 0) {
          return [];
        }

        const gfMap = new Map(geofences.map((g) => [Number(g.id), g.label]));
        const batches = await Promise.all(
          targetTrips.map((t) =>
            logisticsGet(LOGISTICS_API.TRACKING.TRIP_GEOFENCE_EVENTS(t.tripId))
              .then((res) =>
                extractCollection(res).map((evt) => {
                  const rawType = String(evt.eventType || "").toUpperCase();
                  const occurred = evt.occurredAtUtc || evt.createdAtUtc || "";
                  return {
                    id: `gfe-${evt.id}`,
                    time: occurred ? String(occurred).slice(0, 16).replace("T", " ") : "Just now",
                    timestamp: occurred,
                    vehiclePlate: t.plate || `Trip #${t.tripId}`,
                    tripId: evt.tripId ?? t.tripId,
                    tripNumber: t.tripNumber || `TRP-${evt.tripId ?? t.tripId}`,
                    event: rawType === "EXIT" || rawType === "EXITED" ? "EXITED" : "ENTERED",
                    geofenceName: gfMap.get(Number(evt.geofenceId)) || `Geofence #${evt.geofenceId}`,
                  };
                })
              )
              .catch(() => [])
          )
        );
        return batches
          .flat()
          .sort((a, b) => String(b.timestamp).localeCompare(String(a.timestamp)));
      },
      mock: async () => {
        await delay(100);
        return buildMockGeofenceEvents();
      },
    });
    return { events: data, isMockData };
  },
};

export default trackingService;

