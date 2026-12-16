import React, { useCallback, useEffect, useMemo, useState } from "react";
import {
  FaCheckCircle,
  FaDownload,
  FaEdit,
  FaFilePdf,
  FaHistory,
  FaMapMarkerAlt,
  FaPlay,
  FaPlus,
  FaRedo,
  FaRoute,
  FaTimesCircle,
  FaTrash,
  FaTruck,
  FaUserTie,
} from "react-icons/fa";
import {
  AppShell,
  DataTable,
  EmptyState,
  ErrorBoundary,
  FormDrawer,
  KanbanBoard,
  KpiCard,
  LogisticsModuleHeader,
  StatusPill,
  Timeline,
  Toast,
  logisticsToast,
} from "../../Logistics/components/shared";
import { getLogisticsErrorMessage } from "../../Logistics/services/logisticsHttp";
import useLogisticsPermissions from "../../Logistics/hooks/useLogisticsPermissions";
import dispatchService from "../../services/logistics/dispatchService";
import documentsService, { triggerPdfDownload } from "../../services/logistics/documentsService";

const KANBAN_COLUMNS = [
  { key: "UNASSIGNED", label: "Unassigned", status: "UNASSIGNED", tone: "warn" },
  { key: "ASSIGNED", label: "Assigned", status: "ASSIGNED", tone: "accent" },
  { key: "IN_TRANSIT", label: "In transit", status: "IN_TRANSIT", tone: "accent" },
  { key: "COMPLETED", label: "Completed", status: "COMPLETED", tone: "ok" },
];

const HISTORY_STATUS_FILTERS = [
  { value: "ALL", label: "All Transitions" },
  { value: "UNASSIGNED", label: "Unassigned" },
  { value: "ASSIGNED", label: "Assigned" },
  { value: "IN_TRANSIT", label: "In Transit" },
  { value: "COMPLETED", label: "Completed" },
];

function exportHistoryCsv(rows) {
  const headers = [
    "Trip #",
    "Booking #",
    "From Status",
    "To Status",
    "Vehicle",
    "Driver",
    "Location",
    "Changed By",
    "Changed At",
    "Notes",
  ];
  const lines = [
    headers.join(","),
    ...rows.map((r) =>
      [
        r.tripNumber,
        r.bookingNumber,
        r.fromStatus,
        r.toStatus,
        r.vehicleRegNo,
        r.driverName,
        r.location,
        r.changedBy,
        r.changedAt,
        String(r.notes || "").replace(/,/g, " "),
      ].join(",")
    ),
  ];
  const blob = new Blob([lines.join("\n")], { type: "text/csv;charset=utf-8;" });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = "logistics-dispatch-history.csv";
  link.click();
  URL.revokeObjectURL(url);
}

/**
 * Dispatch & Trips workspace (Module #1006):
 * - Slim Module PageHeader preserving module identity and role action chips
 * - KPI row + 4-lane Kanban Board (Unassigned / Assigned / In transit / Completed)
 * - Assign vehicle & driver drawer with live eligibility check & stop editing
 * - TripStatusHistory DataTable and stop Timeline detail view
 */
function DispatchPageView() {
  const perms = useLogisticsPermissions(1006, "Dispatch & Trips");

  const [trips, setTrips] = useState([]);
  const [history, setHistory] = useState([]);
  const [vehicles, setVehicles] = useState([]);
  const [drivers, setDrivers] = useState([]);
  const [isMockData, setIsMockData] = useState(false);

  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState("");
  const [busyId, setBusyId] = useState(null);

  const [laneFilter, setLaneFilter] = useState("ALL");
  const [historySearch, setHistorySearch] = useState("");
  const [historyStatusFilter, setHistoryStatusFilter] = useState("ALL");

  // Assign vehicle & driver drawer state
  const [assignDrawerOpen, setAssignDrawerOpen] = useState(false);
  const [assignTripId, setAssignTripId] = useState("");
  const [assignVehicleId, setAssignVehicleId] = useState("");
  const [assignDriverId, setAssignDriverId] = useState("");
  const [assignStops, setAssignStops] = useState([]);
  const [assignNotes, setAssignNotes] = useState("");
  const [eligibility, setEligibility] = useState(null);
  const [savingAssign, setSavingAssign] = useState(false);

  // Create load drawer state (gated by canAdd)
  const [newLoadOpen, setNewLoadOpen] = useState(false);
  const [newLoadForm, setNewLoadForm] = useState({
    bookingNumber: "",
    customerName: "Apex Retail Logistics",
    originName: "Mumbai Bhiwandi Hub",
    destinationName: "Pune Chakan DC",
    distanceKm: "150",
    weightKg: "1800",
    priority: "STANDARD",
    notes: "",
  });

  // Detail & timeline drawer
  const [selectedTrip, setSelectedTrip] = useState(null);
  const [attachConsignmentId, setAttachConsignmentId] = useState("");

  const loadBoard = useCallback(async () => {
    setLoading(true);
    setLoadError("");
    try {
      const res = await dispatchService.getDispatchBoard();
      setTrips(Array.isArray(res?.trips) ? res.trips : []);
      setHistory(Array.isArray(res?.history) ? res.history : []);
      setVehicles(Array.isArray(res?.vehicles) ? res.vehicles : []);
      setDrivers(Array.isArray(res?.drivers) ? res.drivers : []);
      setIsMockData(Boolean(res?.isMockData));
    } catch (err) {
      const msg = getLogisticsErrorMessage(err, "Failed to load Dispatch & Trips board.");
      setLoadError(msg);
      logisticsToast.error(msg);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    loadBoard();
  }, [loadBoard]);

  const kpis = useMemo(() => {
    return {
      unassigned: trips.filter((t) => t.status === "UNASSIGNED").length,
      assigned: trips.filter((t) => t.status === "ASSIGNED").length,
      inTransit: trips.filter((t) => t.status === "IN_TRANSIT").length,
      completed: trips.filter((t) => t.status === "COMPLETED").length,
    };
  }, [trips]);

  const displayedTrips = useMemo(() => {
    if (laneFilter === "ALL") return trips;
    return trips.filter((t) => t.status === laneFilter);
  }, [laneFilter, trips]);

  const filteredHistory = useMemo(() => {
    const q = historySearch.trim().toLowerCase();
    return history.filter((row) => {
      if (historyStatusFilter !== "ALL" && row.toStatus !== historyStatusFilter) {
        return false;
      }
      if (!q) return true;
      return [
        row.tripNumber,
        row.bookingNumber,
        row.vehicleRegNo,
        row.driverName,
        row.location,
        row.notes,
      ]
        .join(" ")
        .toLowerCase()
        .includes(q);
    });
  }, [history, historySearch, historyStatusFilter]);

  const openAssignDrawer = (trip = null) => {
    const fallbackTrip =
      trip || trips.find((t) => t.status === "UNASSIGNED") || trips[0] || null;
    if (!fallbackTrip) {
      logisticsToast.info("Create or queue an unassigned load before assigning a vehicle.");
      return;
    }
    const defaultVehicle =
      vehicles.find((v) => Number(v.id) === Number(fallbackTrip.vehicleId)) ||
      vehicles.find((v) => v.status === "AVAILABLE") ||
      vehicles[0];
    const defaultDriver =
      drivers.find((d) => Number(d.id) === Number(fallbackTrip.driverId)) ||
      drivers.find((d) => d.status === "AVAILABLE") ||
      drivers[0];

    setAssignTripId(String(fallbackTrip.id));
    setAssignVehicleId(defaultVehicle ? String(defaultVehicle.id) : "");
    setAssignDriverId(defaultDriver ? String(defaultDriver.id) : "");
    setAssignStops(
      Array.isArray(fallbackTrip.stops)
        ? fallbackTrip.stops.map((s) => ({ ...s }))
        : []
    );
    setAssignNotes(fallbackTrip.notes || "");
    setEligibility(null);
    setAssignDrawerOpen(true);
  };

  useEffect(() => {
    if (!assignDrawerOpen || !assignTripId) return undefined;
    const trip = trips.find((t) => String(t.id) === String(assignTripId));
    const vehicle = vehicles.find((v) => String(v.id) === String(assignVehicleId));
    const driver = drivers.find((d) => String(d.id) === String(assignDriverId));
    let cancelled = false;
    dispatchService
      .checkEligibility({ trip, vehicle, driver })
      .then((res) => {
        if (!cancelled) setEligibility(res);
      })
      .catch(() => {
        if (!cancelled) setEligibility(null);
      });
    return () => {
      cancelled = true;
    };
  }, [assignDrawerOpen, assignDriverId, assignTripId, assignVehicleId, drivers, trips, vehicles]);

  const handleConfirmAssign = async (e) => {
    e.preventDefault();
    const trip = trips.find((t) => String(t.id) === String(assignTripId));
    const vehicle = vehicles.find((v) => String(v.id) === String(assignVehicleId));
    const driver = drivers.find((d) => String(d.id) === String(assignDriverId));

    if (!trip || !vehicle || !driver) {
      logisticsToast.error("Select trip, vehicle, and driver to continue.");
      return;
    }
    if (eligibility?.eligible === false) {
      logisticsToast.error(eligibility.blockers?.[0] || "Eligibility checks failed.");
      return;
    }

    setSavingAssign(true);
    try {
      await dispatchService.assignVehicleAndDriver({
        tripId: trip.id,
        vehicle,
        driver,
        stops: assignStops,
        notes: assignNotes,
      });
      logisticsToast.success(`Assigned ${vehicle.registrationNo} & ${driver.name} to ${trip.tripNumber}.`);
      setAssignDrawerOpen(false);
      await loadBoard();
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Assignment failed."));
    } finally {
      setSavingAssign(false);
    }
  };

  const handleTransition = async (tripId, targetStatus, opts = {}) => {
    const trip = trips.find((t) => String(t.id) === String(tripId));
    if (!trip || trip.status === targetStatus) return;

    if (targetStatus === "ASSIGNED" && !trip.vehicleRegNo) {
      if (perms.canAssign) {
        openAssignDrawer(trip);
      } else {
        logisticsToast.warning("You need Assign permission to move an unassigned load.");
      }
      return;
    }

    if (targetStatus === "IN_TRANSIT" && !perms.canDispatch && !perms.canEdit) {
      logisticsToast.warning("Current role lacks Dispatch permission.");
      return;
    }
    if (targetStatus === "COMPLETED" && !perms.canClose && !perms.canEdit) {
      logisticsToast.warning("Current role lacks Close permission.");
      return;
    }

    setBusyId(tripId);
    try {
      await dispatchService.transitionTripStatus(tripId, targetStatus, opts);
      logisticsToast.success(
        `${trip.tripNumber} moved to ${targetStatus.replace("_", " ")}.`
      );
      await loadBoard();
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Status transition failed."));
    } finally {
      setBusyId(null);
    }
  };

  const handleCreateLoad = async (e) => {
    e.preventDefault();
    setSavingAssign(true);
    try {
      await dispatchService.createLoad(newLoadForm);
      logisticsToast.success("New dispatch load queued in Unassigned lane.");
      setNewLoadOpen(false);
      setNewLoadForm({
        bookingNumber: "",
        customerName: "Apex Retail Logistics",
        originName: "Mumbai Bhiwandi Hub",
        destinationName: "Pune Chakan DC",
        distanceKm: "150",
        weightKg: "1800",
        priority: "STANDARD",
        notes: "",
      });
      await loadBoard();
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Failed to queue dispatch load."));
    } finally {
      setSavingAssign(false);
    }
  };

  const handleDeleteTrip = async (trip) => {
    setBusyId(trip.id);
    try {
      await dispatchService.cancelTrip(trip.id, "Cancelled from Dispatch board");
      logisticsToast.success(`${trip.tripNumber} cancelled.`);
      await loadBoard();
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Failed to cancel trip."));
    } finally {
      setBusyId(null);
    }
  };

  /**
   * Opens the Trip Detail Drawer immediately and refreshes live stops, consignments,
   * and statusHistory via GET /api/logistics/trips/{id}.
   */
  const handleOpenTripDetail = (trip) => {
    setSelectedTrip(trip);
    setAttachConsignmentId("");
    dispatchService
      .getTripById(trip.id)
      .then((res) => {
        if (res?.item?.id && Number(res.item.id) === Number(trip.id)) {
          setSelectedTrip(res.item);
        }
      })
      .catch(() => {
        // Keep Kanban snapshot if live detail refresh fails
      });
  };

  /**
   * Attaches a consignment ID to the selected trip via POST /api/logistics/trips/{id}/consignments.
   */
  const handleAttachConsignment = async (e) => {
    e.preventDefault();
    const cId = Number(attachConsignmentId);
    if (!selectedTrip || !Number.isFinite(cId) || cId <= 0) {
      logisticsToast.error("Enter a valid numeric Consignment ID.");
      return;
    }
    setBusyId(selectedTrip.id);
    try {
      const res = await dispatchService.assignConsignmentsToTrip(selectedTrip.id, [cId]);
      if (res?.item) setSelectedTrip(res.item);
      setAttachConsignmentId("");
      logisticsToast.success(`Consignment #${cId} linked to ${selectedTrip.tripNumber}.`);
      await loadBoard();
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Failed to link consignment."));
    } finally {
      setBusyId(null);
    }
  };

  /**
   * Downloads the Trip Sheet PDF via GET /api/logistics/documents/trip-sheet/{tripId}.
   */
  const handleDownloadTripSheet = async (trip) => {
    setBusyId(trip.id);
    try {
      const res = await documentsService.fetchTripSheetPdf(trip.id, trip);
      triggerPdfDownload(res.blob, res.filename);
      logisticsToast.success(`Downloaded ${res.filename}.`);
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Failed to download Trip Sheet PDF."));
    } finally {
      setBusyId(null);
    }
  };

  const historyColumns = [
    {
      key: "tripNumber",
      label: "Trip #",
      sortable: true,
      render: (r) => (
        <div>
          <strong>{r.tripNumber}</strong>
          <div className="log-muted" style={{ fontSize: "11.5px" }}>
            {r.bookingNumber}
          </div>
        </div>
      ),
    },
    {
      key: "toStatus",
      label: "Status Transition",
      sortable: true,
      render: (r) => (
        <div style={{ display: "flex", alignItems: "center", gap: "6px", flexWrap: "wrap" }}>
          <StatusPill status={r.toStatus} size="sm" />
          <span className="log-muted" style={{ fontSize: "11px" }}>
            from {r.fromStatus?.replace("_", " ")}
          </span>
        </div>
      ),
    },
    {
      key: "vehicleRegNo",
      label: "Vehicle & Driver",
      render: (r) => (
        <div>
          <div style={{ fontWeight: 600 }}>{r.vehicleRegNo || "—"}</div>
          <div className="log-muted" style={{ fontSize: "11.5px" }}>
            {r.driverName || "—"}
          </div>
        </div>
      ),
    },
    {
      key: "location",
      label: "Checkpoint",
      sortable: true,
    },
    {
      key: "changedAt",
      label: "Timestamp",
      sortable: true,
    },
    {
      key: "notes",
      label: "Notes",
      render: (r) => (
        <div>
          <div>{r.notes}</div>
          <div className="log-muted" style={{ fontSize: "11px" }}>
            By {r.changedBy}
          </div>
        </div>
      ),
    },
  ];

  const selectedTripHistoryTimeline = useMemo(() => {
    if (!selectedTrip) return [];
    return history
      .filter((h) => Number(h.tripId) === Number(selectedTrip.id))
      .map((h) => ({
        id: h.id,
        title: `${h.fromStatus?.replace("_", " ")} → ${h.toStatus?.replace("_", " ")}`,
        status: h.toStatus,
        timestamp: h.changedAt,
        location: h.location,
        actor: h.changedBy,
        notes: h.notes,
      }));
  }, [history, selectedTrip]);

  return (
    <AppShell>
      <LogisticsModuleHeader
        showHeader={false}
        moduleId={1006}
        moduleName="Dispatch & Trips"
        description="Assign loads to eligible vehicles and drivers, manage kanban trip transitions, and inspect trip status history."
        icon={FaRoute}
        badge={
          isMockData ? (
            <StatusPill status="OPEN" tone="accent" label="Mock Fallback Active" size="sm" />
          ) : null
        }
        actions={
          <>
            <button type="button" className="log-btn" onClick={loadBoard} disabled={loading}>
              <FaRedo /> Refresh
            </button>
            {(perms.canExport || perms.canDownload) && (
              <button
                type="button"
                className="log-btn"
                disabled={filteredHistory.length === 0}
                onClick={() => exportHistoryCsv(filteredHistory)}
              >
                <FaDownload /> Export History
              </button>
            )}
            {perms.canAdd && (
              <button type="button" className="log-btn" onClick={() => setNewLoadOpen(true)}>
                <FaPlus /> New Load
              </button>
            )}
            {perms.canAssign && (
              <button
                type="button"
                className="log-btn log-btn-primary"
                onClick={() => openAssignDrawer(null)}
              >
                <FaTruck /> Assign vehicle and driver
              </button>
            )}
          </>
        }
        banner={
          isMockData ? (
            <Toast
              variant="accent"
              title="Dispatch API fallback mode"
              message="Using local mock dispatch store (/api/logistics/dispatch/* endpoints unavailable)."
              action={
                <button
                  type="button"
                  className="log-btn log-btn-sm"
                  onClick={() => {
                    dispatchService.resetMockData();
                    loadBoard();
                    logisticsToast.info("Dispatch board mock data reset.");
                  }}
                >
                  Reset Mock Data
                </button>
              }
            />
          ) : null
        }
      />

      <div className="log-kpi-grid" aria-label="Dispatch summary KPIs">
        <KpiCard
          label="Unassigned"
          value={kpis.unassigned}
          hint="Needs vehicle & driver"
          icon={FaRoute}
          tone="warn"
          loading={loading}
          active={laneFilter === "UNASSIGNED"}
          onClick={() => setLaneFilter((prev) => (prev === "UNASSIGNED" ? "ALL" : "UNASSIGNED"))}
        />
        <KpiCard
          label="Assigned"
          value={kpis.assigned}
          hint="Ready for gate-out"
          icon={FaTruck}
          tone="accent"
          loading={loading}
          active={laneFilter === "ASSIGNED"}
          onClick={() => setLaneFilter((prev) => (prev === "ASSIGNED" ? "ALL" : "ASSIGNED"))}
        />
        <KpiCard
          label="In Transit"
          value={kpis.inTransit}
          hint="Active corridor runs"
          icon={FaPlay}
          tone="accent"
          loading={loading}
          active={laneFilter === "IN_TRANSIT"}
          onClick={() => setLaneFilter((prev) => (prev === "IN_TRANSIT" ? "ALL" : "IN_TRANSIT"))}
        />
        <KpiCard
          label="Completed"
          value={kpis.completed}
          hint="Closed with POD"
          icon={FaCheckCircle}
          tone="ok"
          loading={loading}
          active={laneFilter === "COMPLETED"}
          onClick={() => setLaneFilter((prev) => (prev === "COMPLETED" ? "ALL" : "COMPLETED"))}
        />
      </div>

      {loadError && (
        <div style={{ marginBottom: "14px" }}>
          <Toast
            variant="bad"
            title="Unable to load dispatch trips"
            message={loadError}
            action={
              <button type="button" className="log-btn log-btn-sm" onClick={loadBoard}>
                <FaRedo /> Retry
              </button>
            }
          />
        </div>
      )}

      {isMockData && (
        <Toast
          variant="accent"
          title="Dispatch API fallback mode"
          message="Using local mock dispatch store (/api/logistics/dispatch/* endpoints unavailable)."
          action={
            <button
              type="button"
              className="log-btn log-btn-sm"
              onClick={() => { dispatchService.resetMockData(); loadBoard(); logisticsToast.info("Dispatch board mock data reset."); }}
            >
              Reset Mock Data
            </button>
          }
        />
      )}

      <section className="log-card" style={{ marginBottom: "16px" }} aria-label="Trip dispatch kanban">
        <div className="log-card-header">
          <div>
            <h2 className="log-card-title">Dispatch Kanban Board</h2>
            <p className="log-card-subtitle">
              Drag trip cards across lanes or use role-permitted buttons to assign, approve, dispatch, and close trips.
            </p>
          </div>
          <div style={{ display: "flex", flexWrap: "wrap", justifyContent: "flex-end", gap: "8px" }}>
            <button type="button" className="log-btn" onClick={loadBoard} disabled={loading}>
              <FaRedo /> Refresh
            </button>
            {(perms.canExport || perms.canDownload) && (
              <button type="button" className="log-btn" disabled={filteredHistory.length === 0} onClick={() => exportHistoryCsv(filteredHistory)}>
                <FaDownload /> Export History
              </button>
            )}
            {perms.canAdd && (
              <button type="button" className="log-btn" onClick={() => setNewLoadOpen(true)}>
                <FaPlus /> New Load
              </button>
            )}
            {perms.canAssign && (
              <button type="button" className="log-btn log-btn-primary" onClick={() => openAssignDrawer(null)}>
                <FaTruck /> Assign vehicle and driver
              </button>
            )}
            {laneFilter !== "ALL" && (
              <button type="button" className="log-btn log-btn-sm" onClick={() => setLaneFilter("ALL")}>
                Show All 4 Lanes
              </button>
            )}
          </div>
        </div>

        {loading ? (
          <div className="log-kanban-grid">
            {KANBAN_COLUMNS.map((c) => (
              <div key={c.key} className="log-kanban-col">
                <div className="log-skeleton" style={{ height: "24px", width: "60%" }} />
                <div className="log-skeleton" style={{ height: "110px", width: "100%" }} />
                <div className="log-skeleton" style={{ height: "110px", width: "100%" }} />
              </div>
            ))}
          </div>
        ) : trips.length === 0 ? (
          <EmptyState
            icon={FaRoute}
            title="No dispatch trips in queue"
            message="Queue a new load or refresh to fetch pending confirmed bookings."
            actionLabel="Retry / Reload"
            onAction={loadBoard}
          />
        ) : (
          <KanbanBoard
            columns={KANBAN_COLUMNS}
            items={displayedTrips}
            getColumnKey={(t) => t.status}
            getItemKey={(t) => t.id}
            onMoveItem={(tripKey, targetCol) => handleTransition(tripKey, targetCol)}
            emptyColumnText="No trips in this stage"
            renderCard={(trip) => {
              const isBusy = busyId === trip.id;
              return (
                <>
                  <div style={{ display: "flex", justifyContent: "space-between", gap: "6px", alignItems: "center" }}>
                    <strong style={{ fontSize: "13px" }}>{trip.tripNumber}</strong>
                    <StatusPill status={trip.priority || "STANDARD"} size="sm" dot={false} />
                  </div>

                  <div style={{ fontSize: "12.5px", fontWeight: 600 }}>{trip.customerName}</div>
                  <div className="log-muted" style={{ fontSize: "12px" }}>
                    {trip.originName} → {trip.destinationName}
                  </div>

                  <div style={{ display: "flex", flexWrap: "wrap", gap: "6px", fontSize: "11.5px" }}>
                    <StatusPill
                      status="INFO"
                      tone="muted"
                      label={`${trip.weightKg} kg`}
                      size="sm"
                      dot={false}
                    />
                    <StatusPill
                      status="INFO"
                      tone="muted"
                      label={`${(trip.stops || []).length} stop(s)`}
                      size="sm"
                      dot={false}
                    />
                  </div>

                  <div
                    className="log-muted"
                    style={{
                      fontSize: "12px",
                      display: "flex",
                      flexDirection: "column",
                      gap: "2px",
                      borderTop: "1px solid var(--log-border)",
                      paddingTop: "6px",
                    }}
                  >
                    <span>
                      <FaTruck aria-hidden="true" style={{ marginRight: "5px" }} />
                      {trip.vehicleRegNo || "No vehicle assigned"}
                    </span>
                    <span>
                      <FaUserTie aria-hidden="true" style={{ marginRight: "5px" }} />
                      {trip.driverName || "No driver assigned"}
                    </span>
                  </div>

                  <div style={{ display: "flex", flexWrap: "wrap", gap: "6px", marginTop: "2px" }}>
                    {trip.status === "UNASSIGNED" && perms.canAssign && (
                      <button
                        type="button"
                        className="log-btn log-btn-primary log-btn-sm"
                        disabled={isBusy}
                        onClick={() => openAssignDrawer(trip)}
                      >
                        <FaTruck /> Assign
                      </button>
                    )}

                    {trip.status === "ASSIGNED" && !trip.approvedForDispatch && perms.canApprove && (
                      <button
                        type="button"
                        className="log-btn log-btn-ok log-btn-sm"
                        disabled={isBusy}
                        onClick={() =>
                          handleTransition(trip.id, "ASSIGNED", {
                            approvedForDispatch: true,
                            notes: "Pre-dispatch clearance approved.",
                          })
                        }
                      >
                        <FaCheckCircle /> Approve
                      </button>
                    )}

                    {trip.status === "ASSIGNED" && perms.canApprove && trip.approvedForDispatch && perms.canReject && (
                      <button
                        type="button"
                        className="log-btn log-btn-sm"
                        disabled={isBusy}
                        onClick={() =>
                          handleTransition(trip.id, "UNASSIGNED", {
                            approvedForDispatch: false,
                            notes: "Returned to Unassigned lane by approver.",
                          })
                        }
                      >
                        <FaTimesCircle /> Reject
                      </button>
                    )}

                    {trip.status === "ASSIGNED" && perms.canDispatch && (
                      <button
                        type="button"
                        className="log-btn log-btn-primary log-btn-sm"
                        disabled={isBusy}
                        onClick={() => handleTransition(trip.id, "IN_TRANSIT")}
                      >
                        <FaPlay /> Dispatch
                      </button>
                    )}

                    {trip.status === "IN_TRANSIT" && perms.canClose && (
                      <button
                        type="button"
                        className="log-btn log-btn-ok log-btn-sm"
                        disabled={isBusy}
                        onClick={() => handleTransition(trip.id, "COMPLETED")}
                      >
                        <FaCheckCircle /> Close Trip
                      </button>
                    )}

                    {perms.canEdit && trip.status !== "COMPLETED" && (
                      <button
                        type="button"
                        className="log-btn log-btn-sm"
                        disabled={isBusy}
                        onClick={() => openAssignDrawer(trip)}
                        aria-label={`Edit stops and assignment for ${trip.tripNumber}`}
                      >
                        <FaEdit />
                      </button>
                    )}

                    {perms.canDelete && trip.status === "UNASSIGNED" && (
                      <button
                        type="button"
                        className="log-btn log-btn-bad log-btn-sm"
                        disabled={isBusy}
                        onClick={() => handleDeleteTrip(trip)}
                        aria-label={`Remove ${trip.tripNumber}`}
                      >
                        <FaTrash />
                      </button>
                    )}

                    {(perms.canDownload || perms.canExport || perms.canView) && (
                      <button
                        type="button"
                        className="log-btn log-btn-sm"
                        disabled={isBusy}
                        onClick={() => handleDownloadTripSheet(trip)}
                        title="Download Trip Sheet PDF"
                      >
                        <FaFilePdf /> Trip Sheet
                      </button>
                    )}

                    <button
                      type="button"
                      className="log-btn log-btn-sm"
                      onClick={() => handleOpenTripDetail(trip)}
                    >
                      <FaHistory /> Stops & History
                    </button>
                  </div>
                </>
              );
            }}
          />
        )}
      </section>

      <section className="log-card" aria-label="Trip status history log">
        <div className="log-card-header">
          <div>
            <h2 className="log-card-title">TripStatusHistory</h2>
            <p className="log-card-subtitle">
              Chronological transition audit across Unassigned, Assigned, In transit, and Completed states.
            </p>
          </div>
        </div>

        <DataTable
          ariaLabel="Trip status history table"
          columns={historyColumns}
          rows={filteredHistory}
          loading={loading}
          error={loadError}
          onRetry={loadBoard}
          searchValue={historySearch}
          onSearchChange={setHistorySearch}
          searchPlaceholder="Search trip #, vehicle, driver, checkpoint..."
          filters={[
            {
              key: "toStatus",
              label: "Transition status",
              value: historyStatusFilter,
              onChange: setHistoryStatusFilter,
              options: HISTORY_STATUS_FILTERS,
            },
          ]}
          onRowClick={(row) => {
            const matched = trips.find((t) => Number(t.id) === Number(row.tripId));
            if (matched) setSelectedTrip(matched);
          }}
          emptyState={{
            icon: FaHistory,
            title: "No trip history entries",
            message: "Assign or dispatch a load to record its first status transition.",
          }}
        />
      </section>

      {/* Assign Vehicle & Driver Drawer */}
      <FormDrawer
        open={assignDrawerOpen}
        size="md"
        busy={savingAssign}
        title="Assign Vehicle & Driver"
        subtitle="Select fleet unit, verify commercial licence eligibility, and review planned stops."
        onClose={() => setAssignDrawerOpen(false)}
        footer={
          <>
            <button
              type="button"
              className="log-btn"
              onClick={() => setAssignDrawerOpen(false)}
              disabled={savingAssign}
            >
              Cancel
            </button>
            <button
              type="submit"
              form="dispatch-assign-form"
              className="log-btn log-btn-primary"
              disabled={savingAssign || eligibility?.eligible === false}
            >
              {savingAssign ? "Assigning..." : "Confirm Assignment"}
            </button>
          </>
        }
      >
        <form id="dispatch-assign-form" onSubmit={handleConfirmAssign} style={{ display: "flex", flexDirection: "column", gap: "14px" }}>
          <label className="log-field">
            <span className="log-field-label">Trip / Load</span>
            <select
              className="log-select"
              value={assignTripId}
              onChange={(e) => {
                const nextTrip = trips.find((t) => String(t.id) === e.target.value);
                setAssignTripId(e.target.value);
                if (nextTrip) {
                  setAssignStops((nextTrip.stops || []).map((s) => ({ ...s })));
                  setAssignNotes(nextTrip.notes || "");
                }
              }}
            >
              {trips.map((t) => (
                <option key={t.id} value={t.id}>
                  {t.tripNumber} — {t.customerName} ({t.weightKg} kg)
                </option>
              ))}
            </select>
          </label>

          <div className="log-grid-2">
            <label className="log-field">
              <span className="log-field-label">Eligible Vehicle</span>
              <select
                className="log-select"
                value={assignVehicleId}
                onChange={(e) => setAssignVehicleId(e.target.value)}
              >
                {vehicles.map((v) => (
                  <option key={v.id} value={v.id}>
                    {v.registrationNo} · {v.vehicleType} ({v.maxWeightKg} kg)
                  </option>
                ))}
              </select>
            </label>

            <label className="log-field">
              <span className="log-field-label">Driver</span>
              <select
                className="log-select"
                value={assignDriverId}
                onChange={(e) => setAssignDriverId(e.target.value)}
              >
                {drivers.map((d) => (
                  <option key={d.id} value={d.id}>
                    {d.name} ({d.licenceNo})
                  </option>
                ))}
              </select>
            </label>
          </div>

          {eligibility && eligibility.blockers?.length > 0 && (
            <Toast
              variant="bad"
              title="Eligibility Check Blocked"
              message={eligibility.blockers.join(" ")}
            />
          )}
          {eligibility && eligibility.blockers?.length === 0 && eligibility.warnings?.length > 0 && (
            <Toast
              variant="warn"
              title="Dispatch Advisory"
              message={eligibility.warnings.join(" ")}
            />
          )}
          {eligibility && eligibility.blockers?.length === 0 && eligibility.warnings?.length === 0 && (
            <Toast
              variant="ok"
              title="Eligibility Verified"
              message="Vehicle payload capacity and driver licence checks passed."
            />
          )}

          <div className="log-section-box">
            <div className="log-section-title">
              <span>Planned Corridor Stops ({assignStops.length})</span>
            </div>
            {assignStops.map((stop, idx) => (
              <div key={stop.seq || idx} className="log-grid-2">
                <label className="log-field">
                  <span className="log-field-label">
                    Stop #{idx + 1} ({stop.type})
                  </span>
                  <input
                    className="log-input"
                    value={stop.name}
                    onChange={(e) =>
                      setAssignStops((prev) =>
                        prev.map((item, i) => (i === idx ? { ...item, name: e.target.value } : item))
                      )
                    }
                  />
                </label>
                <label className="log-field">
                  <span className="log-field-label">Target ETA</span>
                  <input
                    className="log-input"
                    value={stop.eta}
                    onChange={(e) =>
                      setAssignStops((prev) =>
                        prev.map((item, i) => (i === idx ? { ...item, eta: e.target.value } : item))
                      )
                    }
                  />
                </label>
              </div>
            ))}
          </div>

          <label className="log-field">
            <span className="log-field-label">Dispatch Instructions</span>
            <textarea
              rows={2}
              className="log-textarea"
              value={assignNotes}
              onChange={(e) => setAssignNotes(e.target.value)}
              placeholder="Seal #, cold-chain logger instruction, dock slot..."
            />
          </label>
        </form>
      </FormDrawer>

      {/* Create Unassigned Load Drawer */}
      <FormDrawer
        open={newLoadOpen}
        size="md"
        busy={savingAssign}
        title="Queue New Dispatch Load"
        subtitle="Add an unassigned freight load onto the dispatch board."
        onClose={() => setNewLoadOpen(false)}
        footer={
          <>
            <button type="button" className="log-btn" onClick={() => setNewLoadOpen(false)}>
              Cancel
            </button>
            <button type="submit" form="dispatch-new-load-form" className="log-btn log-btn-primary">
              Queue Load
            </button>
          </>
        }
      >
        <form id="dispatch-new-load-form" onSubmit={handleCreateLoad} style={{ display: "flex", flexDirection: "column", gap: "12px" }}>
          <label className="log-field">
            <span className="log-field-label">Booking Reference</span>
            <input
              className="log-input"
              value={newLoadForm.bookingNumber}
              onChange={(e) => setNewLoadForm((p) => ({ ...p, bookingNumber: e.target.value }))}
              placeholder="e.g. BK-2026-0115"
            />
          </label>
          <label className="log-field">
            <span className="log-field-label">Customer Name</span>
            <input
              className="log-input"
              required
              value={newLoadForm.customerName}
              onChange={(e) => setNewLoadForm((p) => ({ ...p, customerName: e.target.value }))}
            />
          </label>
          <div className="log-grid-2">
            <label className="log-field">
              <span className="log-field-label">Origin Hub</span>
              <input
                className="log-input"
                required
                value={newLoadForm.originName}
                onChange={(e) => setNewLoadForm((p) => ({ ...p, originName: e.target.value }))}
              />
            </label>
            <label className="log-field">
              <span className="log-field-label">Destination Hub</span>
              <input
                className="log-input"
                required
                value={newLoadForm.destinationName}
                onChange={(e) => setNewLoadForm((p) => ({ ...p, destinationName: e.target.value }))}
              />
            </label>
          </div>
          <div className="log-grid-2">
            <label className="log-field">
              <span className="log-field-label">Payload Weight (kg)</span>
              <input
                type="number"
                min="1"
                className="log-input"
                value={newLoadForm.weightKg}
                onChange={(e) => setNewLoadForm((p) => ({ ...p, weightKg: e.target.value }))}
              />
            </label>
            <label className="log-field">
              <span className="log-field-label">Priority</span>
              <select
                className="log-select"
                value={newLoadForm.priority}
                onChange={(e) => setNewLoadForm((p) => ({ ...p, priority: e.target.value }))}
              >
                <option value="STANDARD">STANDARD</option>
                <option value="URGENT">URGENT</option>
                <option value="CRITICAL">CRITICAL</option>
              </select>
            </label>
          </div>
        </form>
      </FormDrawer>

      {/* Trip Detail & Timeline Drawer */}
      <FormDrawer
        open={Boolean(selectedTrip)}
        size="md"
        title={selectedTrip ? `${selectedTrip.tripNumber} · Trip Details` : "Trip Details"}
        subtitle={selectedTrip ? `${selectedTrip.routeName} · ${selectedTrip.bookingNumber}` : ""}
        onClose={() => setSelectedTrip(null)}
        footer={
          <>
            {(perms.canDownload || perms.canExport || perms.canView) && selectedTrip && (
              <button
                type="button"
                className="log-btn"
                disabled={busyId === selectedTrip.id}
                onClick={() => handleDownloadTripSheet(selectedTrip)}
              >
                <FaFilePdf /> Trip Sheet PDF
              </button>
            )}
            <button type="button" className="log-btn log-btn-primary" onClick={() => setSelectedTrip(null)}>
              Close
            </button>
          </>
        }
      >
        {selectedTrip && (
          <div style={{ display: "flex", flexDirection: "column", gap: "16px" }}>
            <div className="log-section-box">
              <div className="log-section-title">
                <span>Planned Stops</span>
                <StatusPill status={selectedTrip.status} size="sm" />
              </div>
              <div style={{ display: "flex", flexDirection: "column", gap: "8px" }}>
                {(selectedTrip.stops || []).map((st) => (
                  <div
                    key={st.seq}
                    style={{
                      display: "flex",
                      justifyContent: "space-between",
                      alignItems: "center",
                      gap: "10px",
                      fontSize: "13px",
                    }}
                  >
                    <span>
                      <FaMapMarkerAlt aria-hidden="true" style={{ marginRight: "6px" }} />
                      <strong>{st.name}</strong> ({st.type})
                    </span>
                    <StatusPill status={st.status || "PENDING"} label={`ETA ${st.eta}`} size="sm" />
                  </div>
                ))}
              </div>
            </div>

            <div className="log-section-box">
              <div className="log-section-title">
                <span>Linked Consignments ({(selectedTrip.consignments || []).length})</span>
              </div>
              {(selectedTrip.consignments || []).length > 0 ? (
                <div style={{ display: "flex", flexWrap: "wrap", gap: "6px", marginBottom: "8px" }}>
                  {(selectedTrip.consignments || []).map((c, idx) => (
                    <StatusPill
                      key={c.id || c.consignmentId || idx}
                      status="ACTIVE"
                      tone="accent"
                      label={c.consignment?.lrNumber || `Consignment #${c.consignmentId}`}
                      size="sm"
                      dot={false}
                    />
                  ))}
                </div>
              ) : (
                <p className="log-muted" style={{ fontSize: "12.5px", margin: "0 0 8px" }}>
                  No consignments attached to this trip yet.
                </p>
              )}

              {(perms.canAssign || perms.canEdit) && (
                <form
                  onSubmit={handleAttachConsignment}
                  style={{ display: "flex", gap: "8px", alignItems: "center", flexWrap: "wrap" }}
                >
                  <input
                    type="number"
                    min="1"
                    className="log-input"
                    style={{ maxWidth: "170px" }}
                    placeholder="Consignment ID (e.g. 7)"
                    value={attachConsignmentId}
                    onChange={(e) => setAttachConsignmentId(e.target.value)}
                  />
                  <button
                    type="submit"
                    className="log-btn log-btn-sm log-btn-primary"
                    disabled={busyId === selectedTrip.id}
                  >
                    Attach Consignment
                  </button>
                </form>
              )}
            </div>

            <div className="log-section-box">
              <div className="log-section-title">
                <span>TripStatusHistory Timeline</span>
              </div>
              <Timeline items={selectedTripHistoryTimeline} />
            </div>
          </div>
        )}
      </FormDrawer>
    </AppShell>
  );
}

function DispatchPage() {
  return (
    <ErrorBoundary moduleName="Dispatch & Trips">
      <DispatchPageView />
    </ErrorBoundary>
  );
}

export default DispatchPage;

