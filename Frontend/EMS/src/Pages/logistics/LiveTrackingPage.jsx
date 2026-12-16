import React, { useCallback, useEffect, useMemo, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import {
  FaBell,
  FaDownload,
  FaExclamationTriangle,
  FaExternalLinkAlt,
  FaMapMarkedAlt,
  FaPause,
  FaPhone,
  FaPlay,
  FaRedo,
  FaRoute,
  FaSearch,
  FaShareAlt,
  FaTruck,
} from "react-icons/fa";
import {
  AppShell,
  DataTable,
  EmptyState,
  ErrorBoundary,
  FormDrawer,
  KpiCard,
  LogisticsModuleHeader,
  MapPanel,
  ProgressBar,
  StatusPill,
  Timeline,
  Toast,
  logisticsToast,
} from "../../Logistics/components/shared";
import { getLogisticsErrorMessage } from "../../Logistics/services/logisticsHttp";
import useLogisticsPermissions from "../../Logistics/hooks/useLogisticsPermissions";
import trackingService, {
  DEFAULT_STALE_GPS_LIMIT_MINUTES,
  getConfiguredStaleLimitMinutes,
} from "../../services/logistics/trackingService";

function formatTimeShort(iso) {
  if (!iso) return "—";
  const dt = new Date(iso);
  if (Number.isNaN(dt.getTime())) return String(iso);
  return dt.toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
}

function exportTelemetryCsv(vehicles) {
  const headers = [
    "Plate",
    "Trip #",
    "Driver",
    "Phone",
    "Route",
    "Speed (km/h)",
    "Status",
    "Minutes Since Ping",
    "ETA",
    "Lat",
    "Lng",
  ];
  const lines = [
    headers.join(","),
    ...vehicles.map((v) =>
      [
        v.plate,
        v.tripNumber,
        v.driverName,
        v.driverPhone,
        v.routeName,
        v.speedKmh,
        v.isStale ? "Stale GPS" : "Live",
        v.minutesSincePing,
        v.eta,
        v.lat,
        v.lng,
      ].join(",")
    ),
  ];
  const blob = new Blob([lines.join("\n")], { type: "text/csv;charset=utf-8;" });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = "logistics-live-tracking.csv";
  a.click();
  URL.revokeObjectURL(url);
}

/**
 * Live Tracking Workspace (Module #1007):
 * - Slim Module PageHeader (#1007, tenant & category pills, Granted Actions chips)
 * - 4 KPI cards (Vehicles live, On trip, Stale GPS, Geofence events today)
 * - Stale-GPS (>10 min configurable) alert banner
 * - 1.8fr / 1fr Leaflet OpenStreetMap + Filterable Vehicle List
 * - Second row: Selected Vehicle card with trail-replay slider & Geofence Events table
 */
function LiveTrackingView() {
  const perms = useLogisticsPermissions(1007, "Live Tracking");
  const [searchParams, setSearchParams] = useSearchParams();
  const initialTripParam = React.useRef(searchParams.get("trip"));

  const [vehicles, setVehicles] = useState([]);
  const [geofences, setGeofences] = useState([]);
  const [routes, setRoutes] = useState([]);
  const [geofenceEvents, setGeofenceEvents] = useState([]);
  const [staleLimitMinutes, setStaleLimitMinutes] = useState(DEFAULT_STALE_GPS_LIMIT_MINUTES);
  const [isMockData, setIsMockData] = useState(false);

  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState("");
  const [isTabHidden, setIsTabHidden] = useState(() =>
    typeof document !== "undefined" ? Boolean(document.hidden) : false
  );

  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("ALL");
  const [selectedVehicleId, setSelectedVehicleId] = useState("");

  // Selected vehicle trail & scrubber replay
  const [trailPoints, setTrailPoints] = useState([]);
  const [replayIndex, setReplayIndex] = useState(0);
  const [replayPlaying, setReplayPlaying] = useState(false);
  const [tripDrawerOpen, setTripDrawerOpen] = useState(false);

  const loadTelemetry = useCallback(async (silent = false) => {
    if (!silent) {
      setLoading(true);
      setLoadError("");
    }
    try {
      const configuredLimit = await getConfiguredStaleLimitMinutes();
      const posRes = await trackingService.getVehiclePositions({
        staleLimitMinutes: configuredLimit,
      });

      const nextVehicles = Array.isArray(posRes?.vehicles) ? posRes.vehicles : [];
      const nextGeofences = Array.isArray(posRes?.geofences) ? posRes.geofences : [];
      const eventsRes = await trackingService.getGeofenceEvents(null, {
        vehicles: nextVehicles,
        geofences: nextGeofences,
      });

      setVehicles(nextVehicles);
      setGeofences(nextGeofences);
      setRoutes(Array.isArray(posRes?.routes) ? posRes.routes : []);
      setStaleLimitMinutes(Number(posRes?.staleLimitMinutes || DEFAULT_STALE_GPS_LIMIT_MINUTES));
      setGeofenceEvents(Array.isArray(eventsRes?.events) ? eventsRes.events : []);
      setIsMockData(Boolean(posRes?.isMockData || eventsRes?.isMockData));

      const tripQuery = initialTripParam.current;
      setSelectedVehicleId((prev) => {
        if (prev && nextVehicles.some((v) => String(v.id) === String(prev))) {
          return prev;
        }
        if (tripQuery) {
          const fromQuery = nextVehicles.find((v) => v.tripNumber === tripQuery);
          if (fromQuery) return String(fromQuery.id);
        }
        return nextVehicles[0] ? String(nextVehicles[0].id) : "";
      });
    } catch (err) {
      const msg = getLogisticsErrorMessage(err, "Failed to load vehicle telemetry.");
      if (!silent) {
        setLoadError(msg);
        logisticsToast.error(msg);
      }
    } finally {
      if (!silent) setLoading(false);
    }
  }, []);

  useEffect(() => {
    loadTelemetry(false);
  }, [loadTelemetry]);

  // Pause 10-second polling while tab is hidden; resume immediately on return
  useEffect(() => {
    const onVisibilityChange = () => {
      const hidden = Boolean(document.hidden);
      setIsTabHidden(hidden);
      if (!hidden) {
        loadTelemetry(true);
      }
    };
    document.addEventListener("visibilitychange", onVisibilityChange);

    const intervalId = window.setInterval(() => {
      if (!document.hidden) {
        loadTelemetry(true);
      }
    }, 10000);

    return () => {
      document.removeEventListener("visibilitychange", onVisibilityChange);
      window.clearInterval(intervalId);
    };
  }, [loadTelemetry]);

  const staleVehicles = useMemo(
    () => vehicles.filter((v) => v.isStale),
    [vehicles]
  );

  const kpis = useMemo(
    () => ({
      liveCount: vehicles.filter((v) => !v.isStale).length,
      onTripCount: vehicles.filter((v) => v.onTrip).length,
      staleCount: staleVehicles.length,
      geofenceTodayCount: geofenceEvents.length,
    }),
    [geofenceEvents.length, staleVehicles.length, vehicles]
  );

  const filteredVehicles = useMemo(() => {
    const q = search.trim().toLowerCase();
    return vehicles.filter((v) => {
      if (statusFilter === "LIVE" && v.isStale) return false;
      if (statusFilter === "STALE" && !v.isStale) return false;
      if (!q) return true;
      return [v.plate, v.driverName, v.tripNumber, v.routeName, v.vehicleType]
        .join(" ")
        .toLowerCase()
        .includes(q);
    });
  }, [search, statusFilter, vehicles]);

  const selectedVehicle = useMemo(
    () =>
      filteredVehicles.find((v) => String(v.id) === String(selectedVehicleId)) ||
      vehicles.find((v) => String(v.id) === String(selectedVehicleId)) ||
      filteredVehicles[0] ||
      null,
    [filteredVehicles, selectedVehicleId, vehicles]
  );

  const selectedTripId = selectedVehicle?.tripId || "";
  const selectedVehicleRef = React.useRef(selectedVehicle);
  useEffect(() => {
    selectedVehicleRef.current = selectedVehicle;
  }, [selectedVehicle]);

  // Load selected vehicle's GPS trail when active trip changes
  useEffect(() => {
    if (!selectedTripId) return undefined;
    let cancelled = false;
    trackingService
      .getVehicleTrail(selectedTripId, selectedVehicleRef.current)
      .then((res) => {
        if (cancelled) return;
        const pts = Array.isArray(res?.points) ? res.points : [];
        setTrailPoints(pts);
        setReplayIndex(Math.max(0, pts.length - 1));
        setReplayPlaying(false);
      })
      .catch(() => {
        if (!cancelled) {
          setTrailPoints([]);
          setReplayIndex(0);
        }
      });
    return () => {
      cancelled = true;
    };
  }, [selectedTripId]);

  // Step trail-replay slider automatically while playing
  useEffect(() => {
    if (!replayPlaying || trailPoints.length <= 1) return undefined;
    const timer = window.setInterval(() => {
      setReplayIndex((idx) => {
        if (idx >= trailPoints.length - 1) {
          setReplayPlaying(false);
          return idx;
        }
        return idx + 1;
      });
    }, 1100);
    return () => window.clearInterval(timer);
  }, [replayPlaying, trailPoints.length]);

  const activeReplayPoint = trailPoints[replayIndex] || null;

  const mapMarkers = useMemo(
    () =>
      filteredVehicles.map((v) => ({
        id: v.id,
        lat: v.lat,
        lng: v.lng,
        shortCode: v.plate.slice(0, 2),
        label: v.plate,
        tone: v.isStale ? "bad" : "ok",
        tooltip: `${v.plate} · ${v.driverName} · ${v.isStale ? "Stale GPS" : `${v.speedKmh} km/h`}`,
      })),
    [filteredVehicles]
  );

  const handleSelectVehicle = (veh) => {
    setSelectedVehicleId(String(veh.id));
    if (veh.tripNumber) {
      setSearchParams({ trip: veh.tripNumber }, { replace: true });
    }
  };

  const handleShareLink = async () => {
    if (!selectedVehicle) return;
    const shareUrl = `${window.location.origin}/logistics/tracking?trip=${encodeURIComponent(
      selectedVehicle.tripNumber
    )}`;
    try {
      await navigator.clipboard?.writeText(shareUrl);
      logisticsToast.success(`Tracking link copied for ${selectedVehicle.plate}.`);
    } catch {
      logisticsToast.info(`Share link: ${shareUrl}`);
    }
  };

  const handleCallDriver = () => {
    if (!selectedVehicle?.driverPhone) return;
    logisticsToast.info(`Calling ${selectedVehicle.driverName}: ${selectedVehicle.driverPhone}`);
    window.location.href = `tel:${selectedVehicle.driverPhone.replace(/\s+/g, "")}`;
  };

  const geofenceColumns = [
    {
      key: "time",
      label: "Time",
      sortable: true,
      render: (r) => <strong>{r.time}</strong>,
    },
    {
      key: "vehiclePlate",
      label: "Vehicle",
      sortable: true,
      render: (r) => (
        <div>
          <div style={{ fontWeight: 600 }}>{r.vehiclePlate}</div>
          <div className="log-muted" style={{ fontSize: "11.5px" }}>
            {r.tripNumber}
          </div>
        </div>
      ),
    },
    {
      key: "event",
      label: "Event",
      sortable: true,
      render: (r) => (
        <StatusPill
          status={r.event === "ENTERED" ? "DELIVERED" : "OPEN"}
          tone={r.event === "ENTERED" ? "ok" : "accent"}
          label={r.event === "ENTERED" ? "Entered" : "Exited"}
          size="sm"
        />
      ),
    },
    {
      key: "geofenceName",
      label: "Geofence",
      sortable: true,
    },
  ];

  const trailTimeline = useMemo(
    () =>
      trailPoints.map((pt) => ({
        id: `tp-${pt.seq}`,
        title: pt.locationLabel,
        status: pt.speedKmh === 0 ? "WARN" : "ACTIVE",
        statusLabel: `${pt.speedKmh} km/h`,
        timestamp: formatTimeShort(pt.timestamp),
        notes: pt.eventNote,
      })),
    [trailPoints]
  );

  return (
    <AppShell>
      <LogisticsModuleHeader
        showHeader={false}
        moduleId={1007}
        moduleName="Live Tracking"
        description="Monitor live GPS telemetry, geofence checkpoints, stale-signal alerts, and trip trail replay."
        icon={FaMapMarkedAlt}
        badge={
          <StatusPill
            status={isTabHidden ? "PAUSED" : "LIVE"}
            tone={isTabHidden ? "muted" : "ok"}
            label={isTabHidden ? "Polling Paused (Tab Hidden)" : "Auto-Poll: 10s"}
            size="sm"
          />
        }
        banner={
          isMockData ? (
            <Toast
              variant="accent"
              title="Telemetry API fallback mode"
              message="Using simulated GPS feed (/api/logistics/tracking/* unavailable). Live vehicles update every 10 seconds while tab is visible."
            />
          ) : null
        }
      />

      {/* KPI Row */}
      <div className="log-kpi-grid" aria-label="Live tracking KPIs">
        <KpiCard
          label="Vehicles live"
          value={kpis.liveCount}
          hint={`Pinged within ${staleLimitMinutes} min`}
          icon={FaTruck}
          tone="ok"
          loading={loading}
          active={statusFilter === "LIVE"}
          onClick={() => setStatusFilter((p) => (p === "LIVE" ? "ALL" : "LIVE"))}
        />
        <KpiCard
          label="On trip"
          value={kpis.onTripCount}
          hint="Active freight dispatches"
          icon={FaRoute}
          tone="accent"
          loading={loading}
        />
        <KpiCard
          label="Stale GPS"
          value={kpis.staleCount}
          hint={`No ping > ${staleLimitMinutes} min`}
          icon={FaBell}
          tone={kpis.staleCount > 0 ? "bad" : "ok"}
          loading={loading}
          active={statusFilter === "STALE"}
          onClick={() => setStatusFilter((p) => (p === "STALE" ? "ALL" : "STALE"))}
        />
        <KpiCard
          label="Geofence events today"
          value={kpis.geofenceTodayCount}
          hint="Hub entries & exits"
          icon={FaMapMarkedAlt}
          tone="accent"
          loading={loading}
        />
      </div>

      {loadError && vehicles.length === 0 ? (
        <section className="log-card log-empty" role="alert" style={{ marginBottom: "16px" }}>
          <div className="log-empty-icon" aria-hidden="true">
            <FaExclamationTriangle />
          </div>
          <h2 className="log-empty-title">Unable to load Live Tracking</h2>
          <p className="log-empty-msg">{loadError}</p>
          <button
            type="button"
            className="log-btn log-btn-primary"
            onClick={() => loadTelemetry(false)}
          >
            <FaRedo /> Retry
          </button>
        </section>
      ) : null}

      {loadError && vehicles.length > 0 && (
        <div style={{ marginBottom: "14px" }}>
          <Toast
            variant="bad"
            title="Background telemetry refresh failed"
            message={loadError}
            action={
              <button type="button" className="log-btn log-btn-sm" onClick={() => loadTelemetry(false)}>
                <FaRedo /> Retry
              </button>
            }
          />
        </div>
      )}

      {/* Stale-GPS Alert Banner */}
      {!loading && staleVehicles.length > 0 && (
        <div style={{ marginBottom: "16px" }}>
          <Toast
            variant="bad"
            title={`Stale GPS Alert (${staleVehicles.length} vehicle${staleVehicles.length > 1 ? "s" : ""} offline > ${staleLimitMinutes} min)`}
            message={staleVehicles
              .map((v) => `${v.plate} (${v.minutesSincePing} min ago)`)
              .join(" · ")}
            action={
              <button
                type="button"
                className="log-btn log-btn-sm"
                onClick={() => setStatusFilter(statusFilter === "STALE" ? "ALL" : "STALE")}
              >
                {statusFilter === "STALE" ? "Show All" : "Filter Stale"}
              </button>
            }
          />
        </div>
      )}

      {/* Row 1: 1.8fr Map Card + 1fr Vehicle List Card */}
      <div className="log-tracking-split">
        <MapPanel
          title="Corridor Telemetry Map"
          subtitle={`${filteredVehicles.length} vehicle(s) plotted · ${geofences.length} hub geofences`}
          routes={routes}
          geofences={geofences}
          markers={mapMarkers}
          trailPoints={trailPoints}
          activeReplayPoint={activeReplayPoint}
          selectedMarkerId={selectedVehicle?.id ?? null}
          onSelectMarker={(marker) => {
            const matched = vehicles.find((v) => String(v.id) === String(marker.id));
            if (matched) handleSelectVehicle(matched);
          }}
          fitKey={`${statusFilter}|${search}`}
          height={420}
          toolbar={
            <div style={{ display: "flex", flexWrap: "wrap", gap: "8px", alignItems: "center" }}>
              <div className="log-search-box" style={{ flex: "1 1 200px" }}>
                <FaSearch className="log-search-icon" aria-hidden="true" />
                <input
                  type="search"
                  className="log-input log-search-input"
                  value={search}
                  onChange={(e) => setSearch(e.target.value)}
                  placeholder="Search vehicle, driver, trip..."
                  aria-label="Search vehicle, driver, or trip"
                />
              </div>

              <select
                className="log-select"
                style={{ width: "auto", minWidth: "130px" }}
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value)}
                aria-label="Filter GPS status"
              >
                <option value="ALL">All Status ({vehicles.length})</option>
                <option value="LIVE">Live ({kpis.liveCount})</option>
                <option value="STALE">Stale GPS ({kpis.staleCount})</option>
              </select>

              <button
                type="button"
                className="log-btn log-btn-sm"
                onClick={() => loadTelemetry(false)}
                disabled={loading}
              >
                <FaRedo /> Refresh
              </button>
              <span className="log-muted" style={{ fontSize: "12px", whiteSpace: "nowrap" }}>
                Auto-refresh: 10s
              </span>

              {(perms.canExport || perms.canDownload) && (
                <button
                  type="button"
                  className="log-btn log-btn-sm"
                  disabled={filteredVehicles.length === 0}
                  onClick={() => exportTelemetryCsv(filteredVehicles)}
                >
                  <FaDownload /> Export
                </button>
              )}
            </div>
          }
        />

        <section className="log-card" aria-label="Tracked vehicles list">
          <div className="log-card-header">
            <div>
              <h2 className="log-card-title">Fleet Telemetry List</h2>
              <p className="log-card-subtitle">Select a vehicle row to focus map & trail</p>
            </div>
            <StatusPill status="INFO" tone="muted" label={`${filteredVehicles.length}`} size="sm" dot={false} />
          </div>

          {loading ? (
            <div style={{ display: "flex", flexDirection: "column", gap: "10px" }}>
              {[1, 2, 3, 4].map((k) => (
                <div key={k} className="log-skeleton" style={{ height: "54px", width: "100%" }} />
              ))}
            </div>
          ) : filteredVehicles.length === 0 ? (
            <EmptyState
              variant="compact"
              icon={FaTruck}
              title="No vehicles on trip"
              message="No fleet vehicles match your current search or GPS filter."
              actionLabel={search || statusFilter !== "ALL" ? "Reset Filters" : "Retry"}
              onAction={() => {
                if (search || statusFilter !== "ALL") {
                  setSearch("");
                  setStatusFilter("ALL");
                } else {
                  loadTelemetry(false);
                }
              }}
            />
          ) : (
            <ul className="log-vehicle-list" aria-label="Vehicles">
              {filteredVehicles.map((v) => {
                const isSelected = String(v.id) === String(selectedVehicle?.id);
                return (
                  <li key={v.id}>
                    <button
                      type="button"
                      aria-pressed={isSelected}
                      className={`log-vehicle-row ${isSelected ? "is-selected" : ""}`.trim()}
                      onClick={() => handleSelectVehicle(v)}
                    >
                      <div style={{ display: "flex", alignItems: "center", gap: "10px", minWidth: 0 }}>
                        <span
                          className={`log-status-dot ${v.isStale ? "is-stale" : ""}`.trim()}
                          aria-hidden="true"
                        />
                        <div style={{ minWidth: 0 }}>
                          <div style={{ fontWeight: 700, fontSize: "13px" }}>{v.plate}</div>
                          <div className="log-muted" style={{ fontSize: "12px", whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis" }}>
                            {v.routeName}
                          </div>
                          <div className="log-muted" style={{ fontSize: "11px" }}>
                            {v.driverName} · Ping {v.minutesSincePing}m ago
                          </div>
                        </div>
                      </div>

                      <StatusPill
                        status={v.isStale ? "CRITICAL" : "ACTIVE"}
                        tone={v.isStale ? "bad" : "ok"}
                        label={v.isStale ? "Stale GPS" : `${v.speedKmh} km/h`}
                        size="sm"
                        dot={false}
                      />
                    </button>
                  </li>
                );
              })}
            </ul>
          )}
        </section>
      </div>

      {/* Row 2: Selected Vehicle Details Card + Geofence Events Table */}
      <div className="log-tracking-bottom-grid">
        <section className="log-card" aria-label="Selected vehicle telemetry details">
          <div className="log-card-header">
            <div>
              <h2 className="log-card-title">
                {selectedVehicle ? `${selectedVehicle.plate} · ${selectedVehicle.tripNumber}` : "Selected Vehicle"}
              </h2>
              <p className="log-card-subtitle">
                {selectedVehicle
                  ? `${selectedVehicle.vehicleType} · ${selectedVehicle.routeName}`
                  : "Choose a vehicle from the map or fleet list"}
              </p>
            </div>
            {selectedVehicle && (
              <StatusPill
                status={selectedVehicle.isStale ? "FAILED" : "DELIVERED"}
                tone={selectedVehicle.isStale ? "bad" : "ok"}
                label={selectedVehicle.isStale ? "Stale GPS" : "Live"}
                size="sm"
              />
            )}
          </div>

          {selectedVehicle ? (
            <div style={{ display: "flex", flexDirection: "column", gap: "14px" }}>
              <div className="log-grid-2">
                <div className="log-section-box" style={{ gap: "4px" }}>
                  <span className="log-field-label">Driver</span>
                  <strong>{selectedVehicle.driverName}</strong>
                  <span className="log-muted" style={{ fontSize: "12px" }}>
                    {selectedVehicle.driverPhone}
                  </span>
                </div>
                <div className="log-section-box" style={{ gap: "4px" }}>
                  <span className="log-field-label">Route &amp; ETA</span>
                  <strong>{selectedVehicle.eta}</strong>
                  <span className="log-muted" style={{ fontSize: "12px" }}>
                    {selectedVehicle.originName} → {selectedVehicle.destinationName}
                  </span>
                </div>
              </div>

              <div className="log-grid-2">
                <div className="log-section-box" style={{ gap: "4px" }}>
                  <span className="log-field-label">Last Ping</span>
                  <strong>
                    {selectedVehicle.minutesSincePing} min ago ({formatTimeShort(selectedVehicle.lastPingAt)})
                  </strong>
                </div>
                <div className="log-section-box" style={{ gap: "4px" }}>
                  <span className="log-field-label">Current Speed</span>
                  <strong>{selectedVehicle.speedKmh} km/h</strong>
                </div>
              </div>

              <ProgressBar
                value={selectedVehicle.progressPercent}
                max={100}
                label="Trip Route Completion"
                rightLabel={`${selectedVehicle.progressPercent}%`}
                tone={selectedVehicle.isStale ? "warn" : "ok"}
              />

              {/* Trail-Replay Slider */}
              <div className="log-section-box">
                <div className="log-section-title">
                  <span>GPS Trail Replay ({trailPoints.length} pings)</span>
                  <button
                    type="button"
                    className="log-btn log-btn-sm"
                    disabled={trailPoints.length <= 1}
                    onClick={() => {
                      if (!replayPlaying && replayIndex >= trailPoints.length - 1) {
                        setReplayIndex(0);
                      }
                      setReplayPlaying((p) => !p);
                    }}
                  >
                    {replayPlaying ? (
                      <>
                        <FaPause aria-hidden="true" /> Pause
                      </>
                    ) : (
                      <>
                        <FaPlay aria-hidden="true" /> Replay
                      </>
                    )}
                  </button>
                </div>

                <input
                  type="range"
                  className="log-range-input"
                  min={0}
                  max={Math.max(0, trailPoints.length - 1)}
                  value={Math.min(replayIndex, Math.max(0, trailPoints.length - 1))}
                  disabled={trailPoints.length === 0}
                  aria-label="Replay GPS history slider"
                  onChange={(e) => {
                    setReplayPlaying(false);
                    setReplayIndex(Number(e.target.value));
                  }}
                />

                {activeReplayPoint && (
                  <div
                    style={{
                      display: "flex",
                      justifyContent: "space-between",
                      flexWrap: "wrap",
                      gap: "8px",
                      fontSize: "12px",
                    }}
                  >
                    <span>
                      <strong>{activeReplayPoint.locationLabel}</strong> · {activeReplayPoint.speedKmh} km/h
                    </span>
                    <span className="log-muted">{formatTimeShort(activeReplayPoint.timestamp)}</span>
                  </div>
                )}
              </div>

              <div style={{ display: "flex", flexWrap: "wrap", gap: "8px" }}>
                <button
                  type="button"
                  className="log-btn log-btn-primary log-btn-sm"
                  onClick={() => setTripDrawerOpen(true)}
                >
                  <FaRoute aria-hidden="true" /> View trip
                </button>
                <button
                  type="button"
                  className="log-btn log-btn-sm"
                  onClick={handleCallDriver}
                >
                  <FaPhone aria-hidden="true" /> Call driver
                </button>
                <button
                  type="button"
                  className="log-btn log-btn-sm"
                  onClick={handleShareLink}
                >
                  <FaShareAlt aria-hidden="true" /> Share tracking link
                </button>
              </div>
            </div>
          ) : (
            <EmptyState
              variant="compact"
              icon={FaTruck}
              title="No vehicles on trip"
              message="Select a tracked vehicle from the map or list to inspect trail history."
            />
          )}
        </section>

        <section className="log-card" aria-label="Geofence events table">
          <div className="log-card-header">
            <div>
              <h2 className="log-card-title">Geofence Events</h2>
              <p className="log-card-subtitle">Automated hub entry and exit telemetry triggers</p>
            </div>
          </div>

          <DataTable
            ariaLabel="Geofence events log"
            columns={geofenceColumns}
            rows={geofenceEvents}
            loading={loading}
            error={loadError}
            onRetry={() => loadTelemetry(false)}
            defaultPageSize={6}
            emptyState={{
              icon: FaMapMarkedAlt,
              title: "No geofence events recorded",
              message: "Hub entry and exit events will appear as vehicles cross geofence rings.",
            }}
          />
        </section>
      </div>

      {/* Trip Snapshot Drawer */}
      <FormDrawer
        open={tripDrawerOpen}
        size="md"
        title={selectedVehicle ? `${selectedVehicle.tripNumber} · Telemetry Trail` : "Trip Snapshot"}
        subtitle={selectedVehicle ? `${selectedVehicle.plate} · ${selectedVehicle.routeName}` : ""}
        onClose={() => setTripDrawerOpen(false)}
        footer={
          <>
            <Link to="/logistics/dispatch" className="log-btn log-btn-sm">
              <FaExternalLinkAlt aria-hidden="true" /> Open Dispatch Board
            </Link>
            <button
              type="button"
              className="log-btn log-btn-primary log-btn-sm"
              onClick={() => setTripDrawerOpen(false)}
            >
              Close
            </button>
          </>
        }
      >
        <Timeline items={trailTimeline} emptyText="No GPS breadcrumbs recorded for this trip." />
      </FormDrawer>
    </AppShell>
  );
}

function LiveTrackingPage() {
  return (
    <ErrorBoundary moduleName="Live Tracking">
      <LiveTrackingView />
    </ErrorBoundary>
  );
}

export default LiveTrackingPage;
