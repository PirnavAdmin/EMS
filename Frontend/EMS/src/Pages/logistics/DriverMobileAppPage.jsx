import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link } from "react-router-dom";
import {
  FaClipboardCheck,
  FaDownload,
  FaExclamationTriangle,
  FaMobileAlt,
  FaRedo,
  FaRoute,
  FaTruck,
  FaUserCheck,
  FaUserPlus,
} from "react-icons/fa";
import {
  AppShell,
  DataTable,
  ErrorBoundary,
  FormDrawer,
  KpiCard,
  LogisticsModuleHeader,
  StatusPill,
  StepFlow,
  Toast,
  logisticsToast,
} from "../../Logistics/components/shared";
import { getLogisticsErrorMessage, logLogisticsApiError } from "../../Logistics/services/logisticsHttp";
import useLogisticsPermissions from "../../Logistics/hooks/useLogisticsPermissions";
import { usePermissionScope } from "../../context/usePermissionScope";
import { isAdmin, isSuperAdmin } from "../../utils/authorization";
import driverAppService from "../../services/logistics/driverAppService";
import DriverPhonePreview from "./components/DriverPhonePreview";

function exportDriverActivityCsv(rows) {
  const headers = ["Driver", "Vehicle", "Trip", "Route", "Status", "Check-in Time", "Inspection"];
  const lines = [
    headers.join(","),
    ...rows.map((r) =>
      [r.driverName, r.vehiclePlate, r.tripNumber, r.routeName, r.status, r.checkInTime, r.inspectionResult].join(",")
    ),
  ];
  const blob = new Blob([lines.join("\n")], { type: "text/csv;charset=utf-8;" });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = "logistics-driver-activity.csv";
  a.click();
  URL.revokeObjectURL(url);
}

/**
 * Step 1 of Driver Mobile App workflow (/logistics/driver-app, Module #1008).
 */
function DriverMobileAppView() {
  const perms = useLogisticsPermissions(1008, "Driver Mobile App");
  const { authenticatedRole } = usePermissionScope();
  const isAdminView = isAdmin(authenticatedRole) || isSuperAdmin(authenticatedRole);

  const [activity, setActivity] = useState([]);
  const [mobileTrips, setMobileTrips] = useState([]);
  const [drivers, setDrivers] = useState([]);
  const [isMockData, setIsMockData] = useState(false);

  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState("");
  const [driverProfileRequired, setDriverProfileRequired] = useState(false);
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("ALL");

  // Assign driver modal (gated by canAssign)
  const [assignRow, setAssignRow] = useState(null);
  const [initialDriverId, setInitialDriverId] = useState("");
  const [selectedDriverId, setSelectedDriverId] = useState("");
  const [assignBusy, setAssignBusy] = useState(false);
  const loadingRef = useRef(false);

  const loadData = useCallback(async () => {
    if (loadingRef.current) return;
    loadingRef.current = true;
    setLoading(true);
    setLoadError("");
    setDriverProfileRequired(false);
    try {
      if (isAdminView) {
        const res = await driverAppService.getDriverActivity();
        setActivity(Array.isArray(res?.activity) ? res.activity : []);
        setMobileTrips(driverAppService.getPreviewTrips());
        setDrivers(Array.isArray(res?.drivers) ? res.drivers : []);
        setIsMockData(false);
      } else {
        const res = await driverAppService.getMyTrips();
        const trips = Array.isArray(res?.items) ? res.items : [];
        setMobileTrips(trips);
        setActivity(trips.map((trip, index) => ({
          id: `my-${trip.id ?? index}`,
          driverId: trip.driverProfileId,
          driverName: "You",
          vehiclePlate: trip.vehiclePlate || "Assigned vehicle",
          tripId: trip.id,
          tripNumber: trip.tripNumber,
          routeName: trip.routeName,
          status: trip.status,
          checkInTime: trip.checkInTime || "—",
          inspectionResult: trip.preTripInspections?.length ? "PASSED" : "PENDING",
        })));
        setDrivers([]);
        setIsMockData(false);
      }
    } catch (err) {
      const parsed = logLogisticsApiError("DriverMobileAppPage.loadData", err);
      const responseMessage = String(err?.response?.data?.message || "");
      if (
        parsed.code === "DRIVER_PROFILE_REQUIRED" ||
        (parsed.status === 403 && /driver (profile|identity) is required/i.test(responseMessage))
      ) {
        setDriverProfileRequired(true);
        setLoadError("");
        return;
      }
      const msg = getLogisticsErrorMessage(err, "Failed to load Driver Mobile App activity.");
      setLoadError(msg);
      logisticsToast.error(msg);
    } finally {
      loadingRef.current = false;
      setLoading(false);
    }
  }, [isAdminView]);

  useEffect(() => {
    loadData();
  }, [loadData]);

  const kpis = useMemo(
    () => ({
      onlineCount: activity.filter((a) => a.status !== "OFF_DUTY").length,
      inProgressCount: activity.filter((a) => a.status === "ON_TRIP").length,
      checkedInCount: activity.filter((a) => Boolean(a.checkInTime)).length,
      inspectionsPending: activity.filter((a) => a.inspectionResult === "PENDING").length,
    }),
    [activity]
  );

  const filteredActivity = useMemo(() => {
    const q = search.trim().toLowerCase();
    return activity.filter((row) => {
      if (statusFilter !== "ALL" && row.status !== statusFilter) return false;
      if (!q) return true;
      return [row.driverName, row.vehiclePlate, row.tripNumber, row.routeName]
        .join(" ")
        .toLowerCase()
        .includes(q);
    });
  }, [activity, search, statusFilter]);

  const handleAssignSubmit = async (e) => {
    e.preventDefault();
    if (!assignRow) return;
    const driver = drivers.find((d) => String(d.id) === String(selectedDriverId));
    if (!driver) return;

    setAssignBusy(true);
    try {
      await driverAppService.assignDriverToRow(assignRow, driver);
      logisticsToast.success(`Assigned ${driver.name || driver.driverName} to ${assignRow.tripNumber}.`);
      setAssignRow(null);
      await loadData();
    } catch (err) {
      logLogisticsApiError("DriverMobileAppPage.handleAssignSubmit", err);
      logisticsToast.error(getLogisticsErrorMessage(err, "Failed to assign driver."));
    } finally {
      setAssignBusy(false);
    }
  };

  const columns = [
    {
      key: "driverName",
      label: "Driver",
      sortable: true,
      render: (r) => (
        <div>
          <strong>{r.driverName}</strong>
          <div className="log-muted" style={{ fontSize: "11.5px" }}>
            {r.vehiclePlate}
          </div>
        </div>
      ),
    },
    {
      key: "tripNumber",
      label: "Trip",
      sortable: true,
      render: (r) => (
        <div>
          <div style={{ fontWeight: 600 }}>{r.tripNumber}</div>
          <div className="log-muted" style={{ fontSize: "11.5px" }}>
            {r.routeName}
          </div>
        </div>
      ),
    },
    {
      key: "status",
      label: "Status",
      sortable: true,
      render: (r) => <StatusPill status={r.status} size="sm" />,
    },
    {
      key: "checkInTime",
      label: "Check-in time",
      sortable: true,
    },
    {
      key: "inspectionResult",
      label: "Inspection result",
      sortable: true,
      render: (r) => <StatusPill status={r.inspectionResult} size="sm" />,
    },
    ...(isAdminView && perms.canAssign
      ? [
          {
            key: "actions",
            label: "Assign",
            render: (r) => (
              <button
                type="button"
                className="log-btn log-btn-sm"
                onClick={() => {
                  const defaultId = r.driverId || drivers[0]?.id || "";
                  setAssignRow(r);
                  setInitialDriverId(String(defaultId));
                  setSelectedDriverId(String(defaultId));
                }}
              >
                <FaUserPlus aria-hidden="true" /> Assign
              </button>
            ),
          },
        ]
      : []),
  ];

  return (
    <AppShell>
      <LogisticsModuleHeader
        showHeader={false}
        moduleId={1008}
        moduleName="Driver Mobile App"
        defaultCategory="Tracking & Mobile"
        description="Driver trip execution, pre-trip inspection checks, stop arrival confirmation, and mobile POD capture."
        icon={FaMobileAlt}
        badge={
          isMockData ? (
            <StatusPill status="OPEN" tone="accent" label="Mock Preview Mode" size="sm" />
          ) : null
        }
        banner={
          isMockData ? (
            <Toast
              variant="accent"
              title="Driver Mobile Preview"
              message="Using mock driver telemetry & offline sync queue (/api/logistics/driver-app/* fallback). Toggle Online/Offline in the phone simulator to test offline queueing."
            />
          ) : null
        }
      />

      <StepFlow flowId="driverApp" currentStepKey="driver-app" />

      {driverProfileRequired ? (
        <section className="log-card" role="status">
          <h2 className="log-card-title">Driver profile required</h2>
          <p className="log-card-subtitle">
            Your account is not linked to a driver profile. Ask an admin to link it in Driver Management.
          </p>
          <Link className="log-btn log-btn-primary" to="/logistics/drivers">
            Open Driver Management
          </Link>
        </section>
      ) : loadError && activity.length === 0 ? (
        <section className="log-card log-empty" role="alert">
          <div className="log-empty-icon" aria-hidden="true">
            <FaExclamationTriangle />
          </div>
          <h2 className="log-empty-title">Unable to load Driver Activity</h2>
          <p className="log-empty-msg">{loadError}</p>
          <button type="button" className="log-btn log-btn-primary" onClick={loadData}>
            <FaRedo /> Retry
          </button>
        </section>
      ) : (
        <>
          <div className="log-kpi-grid" aria-label="Driver app KPIs">
            <KpiCard
              label="Drivers online"
              value={kpis.onlineCount}
              hint="Active shift devices"
              icon={FaMobileAlt}
              tone="ok"
              loading={loading}
            />
            <KpiCard
              label="Trips in progress"
              value={kpis.inProgressCount}
              hint="Currently on corridor"
              icon={FaRoute}
              tone="accent"
              loading={loading}
              active={statusFilter === "ON_TRIP"}
              onClick={() => setStatusFilter((p) => (p === "ON_TRIP" ? "ALL" : "ON_TRIP"))}
            />
            <KpiCard
              label="Checked in today"
              value={kpis.checkedInCount}
              hint="Shift gate check-ins"
              icon={FaUserCheck}
              tone="accent"
              loading={loading}
            />
            <KpiCard
              label="Inspections pending"
              value={kpis.inspectionsPending}
              hint="Pre-trip gate holds"
              icon={FaClipboardCheck}
              tone={kpis.inspectionsPending > 0 ? "warn" : "ok"}
              loading={loading}
              active={statusFilter === "INSPECTION_PENDING"}
              onClick={() =>
                setStatusFilter((p) => (p === "INSPECTION_PENDING" ? "ALL" : "INSPECTION_PENDING"))
              }
            />
          </div>

          <div className="log-driver-split">
            <section className="log-card" aria-label="Driver activity table">
              <div className="log-card-header">
                <div>
                  <h2 className="log-card-title">Driver Trip Execution</h2>
                  <p className="log-card-subtitle">Live check-ins, pre-trip checks, and assigned runs</p>
                </div>
                <div style={{ display: "flex", gap: "8px", flexWrap: "wrap" }}>
                  <button type="button" className="log-btn log-btn-sm" onClick={loadData} disabled={loading}>
                    <FaRedo /> Refresh
                  </button>
                  {(perms.canExport || perms.canDownload) && (
                    <button
                      type="button"
                      className="log-btn log-btn-sm"
                      disabled={filteredActivity.length === 0}
                      onClick={() => exportDriverActivityCsv(filteredActivity)}
                    >
                      <FaDownload /> Export
                    </button>
                  )}
                </div>
              </div>

              <DataTable
                ariaLabel="Driver activity log"
                columns={columns}
                rows={filteredActivity}
                loading={loading}
                error={loadError}
                onRetry={loadData}
                searchValue={search}
                onSearchChange={setSearch}
                searchPlaceholder="Search driver, plate, trip..."
                filters={[
                  {
                    key: "status",
                    label: "Status",
                    value: statusFilter,
                    onChange: setStatusFilter,
                    options: [
                      { value: "ALL", label: "All Drivers" },
                      { value: "ON_TRIP", label: "On Trip" },
                      { value: "CHECKED_IN", label: "Checked In" },
                      { value: "INSPECTION_PENDING", label: "Inspection Pending" },
                    ],
                  },
                ]}
                emptyState={{
                  icon: FaTruck,
                  title: "No driver activity recorded",
                  message: "Assigned trips and mobile check-ins will appear here.",
                }}
              />
            </section>

            <section className="log-card" aria-label="Mobile simulator card">
              <div className="log-card-header" style={{ marginBottom: "10px" }}>
                <div>
                  <h2 className="log-card-title">Mobile App Preview</h2>
                  <p className="log-card-subtitle">Interactive 5-step field flow</p>
                  {isAdminView && (
                    <span className="log-muted" style={{ display: "inline-block", fontSize: "11px", marginTop: "4px" }}>
                      Preview mode: sample trips
                    </span>
                  )}
                </div>
              </div>

              <DriverPhonePreview trips={mobileTrips} onPodSubmitted={loadData} previewMode={isAdminView} />
            </section>
          </div>
        </>
      )}

      {/* Assign Driver Modal */}
      <FormDrawer
        open={Boolean(assignRow)}
        size="sm"
        busy={assignBusy}
        isDirty={Boolean(assignRow) && String(selectedDriverId) !== String(initialDriverId)}
        title={assignRow ? `Assign Driver · ${assignRow.tripNumber}` : "Assign Driver"}
        subtitle="Reassign an eligible driver to this mobile trip."
        onClose={() => setAssignRow(null)}
        footer={
          <>
            <button type="button" className="log-btn" onClick={() => setAssignRow(null)} disabled={assignBusy}>
              Cancel
            </button>
            <button
              type="submit"
              form="assign-driver-mobile-form"
              className="log-btn log-btn-primary"
              disabled={assignBusy || !selectedDriverId}
            >
              {assignBusy ? "Saving..." : "Assign Driver"}
            </button>
          </>
        }
      >
        <form id="assign-driver-mobile-form" onSubmit={handleAssignSubmit} style={{ display: "flex", flexDirection: "column", gap: "12px" }}>
          <label className="log-field">
            <span className="log-field-label">Select Driver</span>
            <select
              className="log-select"
              value={selectedDriverId}
              onChange={(e) => setSelectedDriverId(e.target.value)}
            >
              <option value="">-- Select Driver --</option>
              {drivers.map((d) => (
                <option key={d.id} value={d.id}>
                  {d.name || d.driverName} ({d.vehiclePlate || "No vehicle"})
                </option>
              ))}
            </select>
          </label>
        </form>
      </FormDrawer>
    </AppShell>
  );
}

function DriverMobileAppPage() {
  return (
    <ErrorBoundary moduleName="Driver Mobile App">
      <DriverMobileAppView />
    </ErrorBoundary>
  );
}

export default DriverMobileAppPage;

