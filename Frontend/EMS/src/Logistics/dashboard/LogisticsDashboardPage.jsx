import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import {
  Bar, BarChart, CartesianGrid, Legend, ResponsiveContainer, Tooltip, XAxis, YAxis,
} from "recharts";
import {
  FaBell, FaCalendarAlt, FaChartLine, FaCheckCircle, FaClock,
  FaFileExport, FaFilter, FaSyncAlt, FaTruck, FaUsers, FaWarehouse,
} from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { TableSkeleton } from "../../components/Skeletons";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsShell from "../components/LogisticsShell";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import LogisticsModal from "../components/LogisticsModal";
import useLogisticsPermissions from "../hooks/useLogisticsPermissions";
import logisticsDashboardService from "../services/logisticsDashboardService";
import { downloadReportBlob } from "../logisticsReportExports";
import "./logisticsDashboard.css";

const MODULE_ID = 1001;
const MODULE_NAME = "Logistics Dashboard";
const PAGE_SIZE = 8;
const COLORS = ["#147d70", "#2588bd", "#e9a23b", "#8564ba", "#d65f6f", "#4e9e75"];
const TABLE_DEFINITIONS = {
  trips: {
    title: "Recent trips", icon: FaTruck, route: "/logistics/dispatch",
    fields: [["tripNumber", "Trip"], ["tripDate", "Date"], ["branchName", "Branch"], ["driverName", "Driver"], ["vehicleNumber", "Vehicle"], ["originName", "Origin"], ["destinationName", "Destination"], ["tripStatus", "Status"], ["expectedArrivalDate", "Expected arrival"], ["isDelayed", "Delayed"]],
  },
  dispatches: {
    title: "Active dispatch board", icon: FaTruck, route: "/logistics/dispatch",
    fields: [["dispatchNumber", "Dispatch"], ["tripNumber", "Trip"], ["dispatchedAt", "Dispatched"], ["branchName", "Branch"], ["driverName", "Driver"], ["vehicleNumber", "Vehicle"], ["origin", "Origin"], ["destination", "Destination"], ["dispatchStatus", "Status"], ["expectedDeliveryDate", "Expected arrival"], ["isDelayed", "Delayed"]],
  },
  vehicles: {
    title: "Fleet availability", icon: FaWarehouse, route: "/logistics/fleet",
    fields: [["registrationNumber", "Vehicle"], ["vehicleTypeName", "Type"], ["branchName", "Branch"], ["currentStatus", "Status"], ["assignedDriverName", "Assigned driver"], ["activeTripNumber", "Current trip"], ["isActive", "Active"]],
  },
  drivers: {
    title: "Driver availability", icon: FaUsers, route: "/logistics/drivers",
    fields: [["driverName", "Driver"], ["driverCode", "Driver code"], ["branchName", "Branch"], ["availabilityStatus", "Availability"], ["assignedVehicleNumber", "Vehicle"], ["activeTripNumber", "Current trip"]],
  },
  deliveries: {
    title: "Pending deliveries", icon: FaCheckCircle, route: "/logistics/dispatch",
    fields: [["shipmentNumber", "Delivery"], ["tripNumber", "Trip"], ["customerName", "Customer"], ["branchName", "Branch"], ["origin", "Origin"], ["destination", "Destination"], ["driverName", "Driver"], ["vehicleNumber", "Vehicle"], ["expectedDeliveryDate", "Expected"], ["deliveryStatus", "Status"], ["isOnTime", "On time"]],
  },
  alerts: {
    title: "Operational alerts", icon: FaBell,
    fields: [["severity", "Severity"], ["alertType", "Type"], ["description", "Description"], ["referenceNumber", "Reference"], ["branchName", "Branch"], ["createdDateTime", "Created"]],
  },
  activities: {
    title: "Recent activity", icon: FaClock,
    fields: [["eventType", "Event"], ["description", "Activity"], ["referenceNumber", "Reference"], ["actor", "Actor"], ["eventDateTime", "Date / time"], ["branchName", "Branch"], ["status", "Status"]],
  },
};
const KPI_GROUPS = [
  { key: "tripMetrics", title: "Trips", icon: FaTruck, metrics: [["totalTrips", "Total trips"], ["tripsCreatedToday", "Created today"], ["activeTrips", "Active trips"], ["tripsInProgress", "In progress"], ["pendingTrips", "Pending trips"], ["completedTrips", "Completed trips"], ["delayedTrips", "Delayed trips"], ["cancelledTrips", "Cancelled trips"], ["tripsAwaitingDispatch", "Awaiting dispatch"], ["tripsAwaitingDeliveryCompletion", "Awaiting delivery completion"]] },
  { key: "dispatchMetrics", title: "Dispatches", icon: FaTruck, metrics: [["totalDispatches", "Total dispatches"], ["pendingDispatches", "Pending dispatches"], ["approvedDispatches", "Approved dispatches"], ["dispatchedToday", "Dispatched today"], ["activeDispatches", "Active dispatches"], ["dispatchesCompleted", "Completed"], ["dispatchesDelayed", "Delayed"], ["dispatchesAwaitingAssignment", "Awaiting assignment"]] },
  { key: "fleetMetrics", title: "Fleet", icon: FaWarehouse, metrics: [["totalVehicles", "Total vehicles"], ["availableVehicles", "Available"], ["vehiclesAssigned", "Assigned"], ["vehiclesInTransit", "In transit"], ["vehiclesUnderMaintenance", "Under maintenance"], ["inactiveVehicles", "Inactive"], ["blockedVehicles", "Blocked"], ["vehicleUtilizationPercentage", "Vehicle utilization"]] },
  { key: "driverMetrics", title: "Drivers", icon: FaUsers, metrics: [["totalDrivers", "Total drivers"], ["availableDrivers", "Available"], ["assignedDrivers", "Assigned"], ["driversOnTrip", "On trip"], ["driversInactive", "Inactive"], ["driversUnavailable", "Unavailable"]] },
  { key: "deliveryMetrics", title: "Deliveries", icon: FaCheckCircle, metrics: [["totalDeliveries", "Total deliveries"], ["pendingDeliveries", "Pending"], ["inTransitDeliveries", "In transit"], ["deliveredSuccessfully", "Delivered"], ["delayedDeliveries", "Delayed"], ["failedDeliveries", "Failed"], ["onTimeDeliveryPercentage", "On-time delivery"]] },
  { key: "performanceMetrics", title: "Operational performance", icon: FaChartLine, metrics: [["onTimeDispatchPercentage", "On-time dispatch"], ["onTimeDeliveryPercentage", "On-time delivery"], ["averageTripDurationHours", "Average trip duration"], ["averageDeliveryDelayMinutes", "Average delivery delay"], ["vehicleUtilizationPercentage", "Vehicle utilization"], ["tripCompletionPercentage", "Trip completion"], ["dispatchCompletionPercentage", "Dispatch completion"], ["deliverySuccessPercentage", "Delivery success"]] },
];
const dateOnly = (date) => {
  const local = new Date(date.getTime() - date.getTimezoneOffset() * 60000);
  return local.toISOString().slice(0, 10);
};
const initialFilters = () => ({ FromDate: `${new Date().getFullYear()}-01-01`, ToDate: dateOnly(new Date()), BranchId: "", TripStatus: "", DispatchStatus: "", DeliveryStatus: "", DriverId: "", VehicleId: "", CustomerId: "", Search: "" });
const toIsoStart = (value) => value ? `${value}T00:00:00.000Z` : undefined;
const toIsoEnd = (value) => value ? `${value}T23:59:59.999Z` : undefined;
const valueOf = (record, name) => {
  if (!record) return undefined;
  if (record[name] !== undefined) return record[name];
  const match = Object.keys(record).find((key) => key.toLowerCase() === name.toLowerCase());
  return match ? record[match] : undefined;
};
const cleanError = (error) => {
  const body = error?.response?.data;
  const validation = body?.errors && typeof body.errors === "object" ? Object.values(body.errors).flat().filter(Boolean).join(" ") : "";
  return body?.message || body?.detail || body?.title || validation || error?.message || "The dashboard request failed.";
};
const isAbort = (error, signal) => signal?.aborted || error?.name === "CanceledError" || error?.code === "ERR_CANCELED";
const dateLabel = (value, includeTime = false) => {
  if (!value) return "0 count";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return String(value);
  return date.toLocaleString("en-IN", includeTime ? { day: "2-digit", month: "short", hour: "2-digit", minute: "2-digit" } : { day: "2-digit", month: "short", year: "numeric" });
};
const metricDisplay = (metric) => {
  if (!metric || valueOf(metric, "isAvailable") === false) return "Not available";
  const value = valueOf(metric, "value");
  if (value === undefined || value === null || value === "") return "0 count";
  const unit = String(valueOf(metric, "unit") || "").trim();
  const num = Number(value);
  const formatted = Number.isFinite(num) ? num.toLocaleString("en-IN", { maximumFractionDigits: 2 }) : String(value);
  if (unit === "%" || /percent(age)?/i.test(unit)) return `${formatted}${unit === "%" ? "" : " "}${unit}`;
  return unit ? `${formatted} ${unit}` : formatted;
};
const displayValue = (key, value) => {
  if (value === undefined || value === null || value === "") return "0 count";
  if (/(date|time|at)$/i.test(key)) return dateLabel(value, /time|at/i.test(key));
  if (typeof value === "boolean") return value ? "Yes" : "No";
  if (typeof value === "number") return value.toLocaleString("en-IN", { maximumFractionDigits: 2 });
  return String(value);
};

function useDashboardRequest(fetcher, params, reloadKey, inFlightRef) {
  const [result, setResult] = useState({ data: null, error: "", requestKey: "" });
  const paramsKey = JSON.stringify(params);
  const requestKey = `${reloadKey}:${paramsKey}`;

  useEffect(() => {
    const controller = new AbortController();
    const { signal } = controller;
    let current = true;
    inFlightRef.current += 1;
    fetcher(JSON.parse(paramsKey), signal).then((data) => {
      if (current) setResult({ data, error: "", requestKey });
    }).catch((error) => {
      if (!isAbort(error, signal) && current) setResult((previous) => ({ ...previous, error: cleanError(error), requestKey }));
    }).finally(() => {
      inFlightRef.current = Math.max(0, inFlightRef.current - 1);
    });
    return () => { current = false; controller.abort(); };
  }, [fetcher, inFlightRef, paramsKey, requestKey]);

  const loading = result.requestKey !== requestKey;
  return { ...result, loading, error: loading ? "" : result.error };
}

function KpiCard({ label, metric, Icon }) {
  const reason = valueOf(metric, "unavailableReason");
  const previous = valueOf(metric, "previousValue");
  const change = valueOf(metric, "changePercentage");
  const available = valueOf(metric, "isAvailable") !== false && valueOf(metric, "value") !== undefined && valueOf(metric, "value") !== null;
  return <article className="logistics-card ld-kpi" title={reason || valueOf(metric, "formula") || label}>
    <span className="ld-kpi-icon">{React.createElement(Icon)}</span>
    <span className="ld-kpi-label">{label}</span>
    <strong>{available ? metricDisplay(metric) : "0 count"}</strong>
    <small>{available && previous !== undefined && previous !== null ? `Previous: ${metricDisplay({ value: previous, unit: valueOf(metric, "unit") })}` : reason || "No comparison returned"}</small>
    {available && change !== undefined && change !== null && <span className={`ld-kpi-change ${Number(change) < 0 ? "is-negative" : "is-positive"}`}>{Number(change) > 0 ? "+" : ""}{Number(change).toLocaleString("en-IN", { maximumFractionDigits: 2 })}%</span>}
  </article>;
}

function FilterField({ label, name, type = "text", value, onChange, options = [], placeholder, min, max }) {
  return <label className="ld-field"><span>{label}</span>{options.length ? <select className="logistics-select" name={name} value={value} onChange={(event) => onChange(name, event.target.value)}><option value="">All branches</option>{options.map((option) => <option key={valueOf(option, "branchId") ?? valueOf(option, "id")} value={valueOf(option, "branchId") ?? valueOf(option, "id")}>{valueOf(option, "branchName") || valueOf(option, "name") || valueOf(option, "branchCode")}</option>)}</select> : <input className="logistics-input" name={name} type={type} value={value} onChange={(event) => onChange(name, event.target.value)} placeholder={placeholder} min={min} max={max} />}</label>;
}

function Pagination({ pagination, page, onPage, loading }) {
  if (!pagination) return null;
  const current = Number(valueOf(pagination, "pageNumber") || page || 1);
  const total = Number(valueOf(pagination, "totalPages") || 1);
  const records = valueOf(pagination, "totalRecords");
  return <div className="ld-pagination"><span>Page {current} of {total}{records !== undefined ? ` Â· ${Number(records).toLocaleString("en-IN")} records` : ""}</span><div><button className="logistics-btn logistics-btn-sm" type="button" onClick={() => onPage(Math.max(1, current - 1))} disabled={loading || current <= 1}>Previous</button><button className="logistics-btn logistics-btn-sm" type="button" onClick={() => onPage(Math.min(total, current + 1))} disabled={loading || current >= total}>Next</button></div></div>;
}

function DataSection({ sectionKey, rows = [], pagination, page, setPage, loading, error, navigate }) {
  const config = TABLE_DEFINITIONS[sectionKey];
  const Icon = config.icon;
  const fields = config.fields;
  return <section className="logistics-card ld-section">
    <header className="ld-section-heading"><div className="ld-heading-title"><span><Icon /></span><div><h2>{config.title}</h2><p>Live records returned by the Logistics Dashboard API.</p></div></div>{config.route && <button className="logistics-btn logistics-btn-sm" type="button" onClick={() => navigate(config.route)}>Open module</button>}</header>
    {error && <div className="ld-error" role="alert">{error}</div>}
    {loading && !rows.length ? <TableSkeleton rows={4} columns={fields.length} /> : rows.length ? <div className="logistics-table-wrap"><table className="logistics-table ld-table"><thead><tr>{fields.map(([key, label]) => <th key={key}>{label}</th>)}</tr></thead><tbody>{rows.map((row, index) => <tr key={valueOf(row, "tripId") ?? valueOf(row, "dispatchId") ?? valueOf(row, "vehicleId") ?? valueOf(row, "driverId") ?? valueOf(row, "shipmentId") ?? valueOf(row, "referenceId") ?? index}>{fields.map(([key]) => { const value = valueOf(row, key); return <td key={key}>{/(status|severity)$/i.test(key) ? <LogisticsStatusBadge status={value} /> : displayValue(key, value)}</td>; })}</tr>)}</tbody></table></div> : !error && <EmptyState message="No records returned for these filters." />}
    {pagination && <Pagination pagination={pagination} page={page} onPage={setPage} loading={loading} />}
  </section>;
}

function KpiBars({ title, data, loading }) {
  const valid = data.filter((item) => Number.isFinite(Number(item.value)) && item.value !== null && item.value !== undefined);
  return <section className="logistics-card ld-chart-card"><h2>{title}</h2>{loading && !valid.length ? <div className="ld-chart-empty">Loading chart dataâ€¦</div> : valid.length ? <ResponsiveContainer width="100%" height={250}><BarChart data={valid} margin={{ top: 10, right: 12, bottom: 30, left: 0 }}><CartesianGrid strokeDasharray="3 3" /><XAxis dataKey="name" interval={0} angle={-22} textAnchor="end" height={64} /><YAxis allowDecimals={false} /><Tooltip formatter={(value) => Number(value).toLocaleString("en-IN")} /><Legend /><Bar dataKey="value" name="API value" fill={COLORS[0]} radius={[4, 4, 0, 0]} /></BarChart></ResponsiveContainer> : <div className="ld-chart-empty">No comparable KPI values were returned.</div>}</section>;
}

function BranchChart({ rows, loading }) {
  const data = rows.map((row) => ({ name: valueOf(row, "branchName") || String(valueOf(row, "branchId") || "Branch"), totalTrips: valueOf(row, "totalTrips"), completedTrips: valueOf(row, "completedTrips"), delayedTrips: valueOf(row, "delayedTrips") })).filter((row) => row.totalTrips !== undefined || row.completedTrips !== undefined || row.delayedTrips !== undefined);
  return <section className="logistics-card ld-chart-card"><h2>Branch operations</h2>{loading && !data.length ? <div className="ld-chart-empty">Loading branch dataâ€¦</div> : data.length ? <ResponsiveContainer width="100%" height={260}><BarChart data={data} margin={{ top: 10, right: 10, bottom: 35, left: 0 }}><CartesianGrid strokeDasharray="3 3" /><XAxis dataKey="name" interval={0} angle={-20} textAnchor="end" height={60} /><YAxis allowDecimals={false} /><Tooltip /><Legend /><Bar dataKey="totalTrips" name="Trips" fill={COLORS[0]} /><Bar dataKey="completedTrips" name="Completed" fill={COLORS[1]} /><Bar dataKey="delayedTrips" name="Delayed" fill={COLORS[2]} /></BarChart></ResponsiveContainer> : <div className="ld-chart-empty">No branch metrics were returned.</div>}</section>;
}

function ExportDialog({ onClose, onExport, busy }) {
  const [reportType, setReportType] = useState("");
  const [format, setFormat] = useState("");
  const [error, setError] = useState("");
  const submit = async (event, action) => {
    event.preventDefault();
    if (!reportType.trim()) { setError("Enter the reportType value supported by your Logistics Dashboard API."); return; }
    setError("");
    try { await onExport(action, reportType.trim(), format.trim()); }
    catch (requestError) { setError(cleanError(requestError)); }
  };
  return (
    <LogisticsModal open busy={busy} onClose={onClose} backdropClassName="ld-modal-layer" modalClassName="ld-export-modal">
      {({ requestClose }) => (
        <>
          <header className="logistics-modal-header"><h2 id="ld-export-title" className="logistics-card-title">Dashboard export</h2><button className="logistics-btn logistics-btn-sm" type="button" onClick={requestClose} disabled={busy}>Close</button></header>
          <form onSubmit={(event) => submit(event, "export")}>
            <div className="logistics-modal-body"><p className="ld-muted">Swagger documents the export route and query fields, but does not enumerate valid reportType or Format values. Enter values documented for your backend; the dashboard will send them unchanged. Leave Format blank to use the API default.</p><label className="ld-field"><span>Report type</span><input className="logistics-input" value={reportType} onChange={(event) => setReportType(event.target.value)} required /></label><label className="ld-field"><span>Format (optional)</span><input className="logistics-input" value={format} onChange={(event) => setFormat(event.target.value)} /></label>{error && <div className="ld-error" role="alert">{error}</div>}</div>
            <footer className="logistics-modal-footer"><button className="logistics-btn" type="button" onClick={onClose} disabled={busy}>Cancel</button><button className="logistics-btn" type="submit" disabled={busy}>{busy ? "Exporting…" : "Export"}</button><button className="logistics-btn logistics-btn-primary" type="button" disabled={busy || !reportType.trim()} onClick={(event) => submit(event, "download")}>{busy ? "Downloading…" : "Download"}</button></footer>
          </form>
        </>
      )}
    </LogisticsModal>
  );
}

function LogisticsDashboardPage() {
  const navigate = useNavigate();
  const permissions = useLogisticsPermissions(MODULE_ID, MODULE_NAME);
  const tripsPermission = useLogisticsPermissions(1006, "Dispatch & Trips");
  const fleetPermission = useLogisticsPermissions(1003, "Fleet Management");
  const driversPermission = useLogisticsPermissions(1004, "Driver Management");
  const billingPermission = useLogisticsPermissions(1011, "Freight & Billing");
  const expensesPermission = useLogisticsPermissions(1010, "Expenses & Settlements");
  const [draftFilters, setDraftFilters] = useState(initialFilters);
  const [appliedFilters, setAppliedFilters] = useState(initialFilters);
  const [pages, setPages] = useState({ trips: 1, dispatches: 1, vehicles: 1, drivers: 1, deliveries: 1, alerts: 1, activities: 1 });
  const [reloadKey, setReloadKey] = useState(0);
  const [branchOptions, setBranchOptions] = useState([]);
  const [filterError, setFilterError] = useState("");
  const [exportOpen, setExportOpen] = useState(false);
  const [exportBusy, setExportBusy] = useState(false);
  const [lastRefresh, setLastRefresh] = useState(null);
  const inflight = useRef(0);
  const reportPermission = useLogisticsPermissions(1013, "Logistics Reports");

  const query = useMemo(() => {
    const params = {
      FromDate: toIsoStart(appliedFilters.FromDate),
      ToDate: toIsoEnd(appliedFilters.ToDate),
      BranchId: appliedFilters.BranchId ? Number(appliedFilters.BranchId) : undefined,
      TripStatus: appliedFilters.TripStatus.trim() || undefined,
      DispatchStatus: appliedFilters.DispatchStatus.trim() || undefined,
      DeliveryStatus: appliedFilters.DeliveryStatus.trim() || undefined,
      DriverId: appliedFilters.DriverId ? Number(appliedFilters.DriverId) : undefined,
      VehicleId: appliedFilters.VehicleId ? Number(appliedFilters.VehicleId) : undefined,
      CustomerId: appliedFilters.CustomerId ? Number(appliedFilters.CustomerId) : undefined,
      Search: appliedFilters.Search.trim() || undefined,
      PageSize: PAGE_SIZE,
    };
    return Object.fromEntries(Object.entries(params).filter(([, value]) => value !== undefined && value !== ""));
  }, [appliedFilters]);

  const tripsParams = useMemo(() => ({ ...query, PageNumber: pages.trips }), [query, pages.trips]);
  const dispatchesParams = useMemo(() => ({ ...query, PageNumber: pages.dispatches }), [query, pages.dispatches]);
  const vehiclesParams = useMemo(() => ({ ...query, PageNumber: pages.vehicles }), [query, pages.vehicles]);
  const driversParams = useMemo(() => ({ ...query, PageNumber: pages.drivers }), [query, pages.drivers]);
  const deliveriesParams = useMemo(() => ({ ...query, PageNumber: pages.deliveries }), [query, pages.deliveries]);
  const alertsParams = useMemo(() => ({ ...query, PageNumber: pages.alerts }), [query, pages.alerts]);
  const activitiesParams = useMemo(() => ({ ...query, PageNumber: pages.activities }), [query, pages.activities]);
  const tripsRequest = useDashboardRequest(logisticsDashboardService.recentTrips, tripsParams, reloadKey, inflight);
  const dispatchesRequest = useDashboardRequest(logisticsDashboardService.activeDispatches, dispatchesParams, reloadKey, inflight);
  const vehiclesRequest = useDashboardRequest(logisticsDashboardService.fleetAvailability, vehiclesParams, reloadKey, inflight);
  const driversRequest = useDashboardRequest(logisticsDashboardService.driverAvailability, driversParams, reloadKey, inflight);
  const deliveriesRequest = useDashboardRequest(logisticsDashboardService.pendingDeliveries, deliveriesParams, reloadKey, inflight);
  const alertsRequest = useDashboardRequest(logisticsDashboardService.alerts, alertsParams, reloadKey, inflight);
  const activitiesRequest = useDashboardRequest(logisticsDashboardService.recentActivities, activitiesParams, reloadKey, inflight);
  const branchesRequest = useDashboardRequest(logisticsDashboardService.branchPerformance, query, reloadKey, inflight);
  const summaryRequest = useDashboardRequest(logisticsDashboardService.summary, query, reloadKey, inflight);

  useEffect(() => { if (branchesRequest.data?.length) setBranchOptions(branchesRequest.data); }, [branchesRequest.data]);
  useEffect(() => { if (summaryRequest.data?.generatedAt) setLastRefresh(summaryRequest.data.generatedAt); }, [summaryRequest.data]);

  const refresh = useCallback(() => {
    if (inflight.current > 0) return;
    setReloadKey((current) => current + 1);
  }, []);

  const refreshSeconds = Number(valueOf(valueOf(summaryRequest.data, "overview"), "recommendedRefreshSeconds"));
  useEffect(() => {
    if (!Number.isFinite(refreshSeconds) || refreshSeconds <= 0) return undefined;
    const delay = Math.max(10, Math.min(refreshSeconds, 3600)) * 1000;
    const timer = window.setInterval(() => {
      if (inflight.current === 0) setReloadKey((current) => current + 1);
    }, delay);
    return () => window.clearInterval(timer);
  }, [refreshSeconds]);

  const setPage = (section, page) => setPages((current) => ({ ...current, [section]: page }));
  const updateFilter = (name, value) => setDraftFilters((current) => ({ ...current, [name]: value }));
  const applyFilters = (event) => {
    event.preventDefault();
    if (draftFilters.FromDate && draftFilters.ToDate && draftFilters.FromDate > draftFilters.ToDate) { setFilterError("From date must be before or the same as To date."); return; }
    if (["BranchId", "DriverId", "VehicleId", "CustomerId"].some((key) => draftFilters[key] && (!Number.isInteger(Number(draftFilters[key])) || Number(draftFilters[key]) <= 0))) { setFilterError("Branch, driver, vehicle, and customer IDs must be positive integers."); return; }
    setFilterError("");
    setPages({ trips: 1, dispatches: 1, vehicles: 1, drivers: 1, deliveries: 1, alerts: 1, activities: 1 });
    setAppliedFilters({ ...draftFilters });
  };
  const resetFilters = () => {
    const reset = initialFilters();
    setDraftFilters(reset);
    setAppliedFilters(reset);
    setPages({ trips: 1, dispatches: 1, vehicles: 1, drivers: 1, deliveries: 1, alerts: 1, activities: 1 });
    setFilterError("");
  };

  const exportDashboard = async (action, reportType, format) => {
    if (!permissions.canExport || !permissions.canDownload) throw new Error("Export and Download permissions are both required.");
    setExportBusy(true);
    try {
      const params = { ...query, Format: format || undefined };
      const file = await logisticsDashboardService[action](reportType, params);
      const extension = /pdf/i.test(file.contentType) ? "pdf" : /csv/i.test(file.contentType) ? "csv" : /spreadsheet|excel/i.test(file.contentType) ? "xlsx" : "bin";
      downloadReportBlob(file.blob, file.filename || `logistics-dashboard-${reportType}.${extension}`);
      toastSuccess(`${action === "export" ? "Export" : "Download"} completed.`);
    } catch (error) { toastError(cleanError(error)); throw error; }
    finally { setExportBusy(false); }
  };

  const dashboardData = summaryRequest.data;
  const overview = valueOf(dashboardData, "overview") || {};
  const alertSummary = valueOf(dashboardData, "alertSummary") || {};
  const summaryError = summaryRequest.error;
  const allLoading = [summaryRequest, tripsRequest, dispatchesRequest, vehiclesRequest, driversRequest, deliveriesRequest, alertsRequest, activitiesRequest, branchesRequest].some((request) => request.loading);
  const tripChartData = [["activeTrips", "Active"], ["pendingTrips", "Pending"], ["completedTrips", "Completed"], ["delayedTrips", "Delayed"], ["cancelledTrips", "Cancelled"]].map(([key, name]) => ({ name, value: valueOf(valueOf(dashboardData, "tripMetrics") || {}, key) && valueOf(valueOf(valueOf(dashboardData, "tripMetrics") || {}, key), "value") })).filter((item) => item.value !== undefined && item.value !== null);
  const deliveryChartData = [["pendingDeliveries", "Pending"], ["inTransitDeliveries", "In transit"], ["deliveredSuccessfully", "Delivered"], ["delayedDeliveries", "Delayed"], ["failedDeliveries", "Failed"]].map(([key, name]) => ({ name, value: valueOf(valueOf(dashboardData, "deliveryMetrics") || {}, key) && valueOf(valueOf(valueOf(dashboardData, "deliveryMetrics") || {}, key), "value") })).filter((item) => item.value !== undefined && item.value !== null);
  const canExport = permissions.canExport && permissions.canDownload;
  const shortcuts = [
    ["Trips & dispatches", "/logistics/dispatch", tripsPermission.canView],
    ["Fleet & vehicles", "/logistics/fleet", fleetPermission.canView],
    ["Drivers", "/logistics/drivers", driversPermission.canView],
    ["Freight & Billing", "/logistics/billing", billingPermission.canView],
    ["Expenses & Settlements", "/logistics/expenses", expensesPermission.canView],
    ["Logistics reports", "/logistics/reports", reportPermission.canView],
  ].filter(([, , canView]) => canView);

  if (!permissions.loadingTenantFeatures && !permissions.isLogisticsEnabled && !permissions.isSuperAdminUser) return <main className="logistics-card ld-denied"><h1>Logistics is disabled</h1><p>Enable the Logistics tenant feature to access the dashboard.</p></main>;
  if (!permissions.loadingTenantFeatures && !permissions.canView) return <main className="logistics-card ld-denied"><h1>Access denied</h1><p>View permission is required for the Logistics Dashboard.</p></main>;

  return <LogisticsShell moduleId={MODULE_ID} title={MODULE_NAME} subtitle="A live view of trips, dispatches, fleet, drivers, deliveries, and branch operations." icon={FaChartLine}>
    <section className="ld-toolbar logistics-card">
      <div className="ld-today"><FaCalendarAlt /><span>Today, {new Date().toLocaleDateString("en-IN", { weekday: "long", day: "2-digit", month: "long", year: "numeric" })}</span><span className="ld-refresh-time">Last refreshed: {lastRefresh ? dateLabel(lastRefresh, true) : "Not returned by API"}</span></div>
      <div className="ld-toolbar-actions"><span className="ld-refresh-mode">{valueOf(overview, "refreshMode") ? `API refresh mode: ${valueOf(overview, "refreshMode")}` : "Manual refresh"}</span><button className="logistics-btn" type="button" onClick={refresh} disabled={allLoading}><FaSyncAlt className={allLoading ? "ld-spinning" : ""} /> Refresh</button>{canExport && <button className="logistics-btn logistics-btn-primary" type="button" onClick={() => setExportOpen(true)}><FaFileExport /> Export / Download</button>}</div>
    </section>

    <form className="logistics-card ld-filters" onSubmit={applyFilters}>
      <header className="ld-section-heading"><div className="ld-heading-title"><span><FaFilter /></span><div><h2>Dashboard filters</h2><p>Filters are sent to each dashboard endpoint using the Swagger query names.</p></div></div><div className="ld-filter-actions"><button className="logistics-btn logistics-btn-sm" type="button" onClick={resetFilters}>Reset</button><button className="logistics-btn logistics-btn-primary logistics-btn-sm" type="submit">Apply filters</button></div></header>
      <div className="ld-filter-grid">
        <FilterField label="From date" name="FromDate" type="date" value={draftFilters.FromDate} onChange={updateFilter} />
        <FilterField label="To date" name="ToDate" type="date" value={draftFilters.ToDate} onChange={updateFilter} />
        <FilterField label="Branch" name="BranchId" value={draftFilters.BranchId} onChange={updateFilter} options={branchOptions} placeholder="Branch ID" />
        <FilterField label="Trip status" name="TripStatus" value={draftFilters.TripStatus} onChange={updateFilter} placeholder="API status value" />
        <FilterField label="Dispatch status" name="DispatchStatus" value={draftFilters.DispatchStatus} onChange={updateFilter} placeholder="API status value" />
        <FilterField label="Delivery status" name="DeliveryStatus" value={draftFilters.DeliveryStatus} onChange={updateFilter} placeholder="API status value" />
        <FilterField label="Driver ID" name="DriverId" type="number" min="1" value={draftFilters.DriverId} onChange={updateFilter} />
        <FilterField label="Vehicle ID" name="VehicleId" type="number" min="1" value={draftFilters.VehicleId} onChange={updateFilter} />
        <FilterField label="Customer ID" name="CustomerId" type="number" min="1" value={draftFilters.CustomerId} onChange={updateFilter} />
        <FilterField label="Search" name="Search" value={draftFilters.Search} onChange={updateFilter} placeholder="Search dashboard records" />
      </div>
      {filterError && <div className="ld-error" role="alert">{filterError}</div>}
      {branchesRequest.error && <div className="ld-error" role="alert">Branch options: {branchesRequest.error}</div>}
    </form>

    {summaryError && <div className="ld-error ld-main-error" role="alert">Dashboard summary failed: {summaryError}<button className="logistics-btn logistics-btn-sm" type="button" onClick={refresh}>Retry</button></div>}
    <section className="ld-overview-strip">
      {[["Active operations", "totalActiveOperations", FaTruck], ["Open alerts", "openOperationalAlerts", FaBell], ["Created today", "tripsCreatedToday", FaClock], ["Dispatched today", "dispatchedToday", FaCheckCircle], ["Vehicles available", "vehiclesAvailable", FaWarehouse], ["Drivers available", "driversAvailable", FaUsers]].map(([label, key, Icon]) => <article className="logistics-card ld-overview-item" key={key}>{React.createElement(Icon)}<span>{label}</span><strong>{valueOf(overview, key) === undefined ? "0 count" : Number(valueOf(overview, key)).toLocaleString("en-IN")}</strong></article>)}
    </section>

    <div className="ld-kpi-sections">
      {KPI_GROUPS.map((group) => <section className="logistics-card ld-kpi-group" key={group.key}><header className="ld-section-heading"><div className="ld-heading-title"><span><group.icon /></span><div><h2>{group.title} KPIs</h2><p>Values and comparisons returned by the dashboard API.</p></div></div></header><div className="ld-kpi-grid">{group.metrics.map(([key, label]) => <KpiCard key={key} label={label} metric={valueOf(valueOf(dashboardData, group.key), key)} Icon={group.icon} />)}</div></section>)}
    </div>

    <div className="ld-chart-grid">
      <KpiBars title="Trip status metrics" data={tripChartData} loading={summaryRequest.loading} />
      <KpiBars title="Delivery status metrics" data={deliveryChartData} loading={summaryRequest.loading} />
      <BranchChart rows={branchesRequest.data || []} loading={branchesRequest.loading} />
      <section className="logistics-card ld-chart-card"><h2>Operational alerts summary</h2>{Object.keys(alertSummary).length ? <div className="ld-alert-summary">{[["Critical", "criticalCount"], ["High", "highCount"], ["Warnings", "warningCount"], ["Information", "infoCount"], ["Delayed trips", "delayedTripsCount"], ["Overdue deliveries", "overdueDeliveriesCount"], ["Pending dispatches", "pendingDispatchesCount"], ["Maintenance unavailable", "maintenanceUnavailableCount"], ["Unassigned active trips", "unassignedActiveTripsCount"], ["Driver conflicts / expiry", "driverConflictsOrExpiryAlertsCount"]].map(([label, key]) => valueOf(alertSummary, key) !== undefined && <div key={key}><span>{label}</span><strong>{Number(valueOf(alertSummary, key)).toLocaleString("en-IN")}</strong></div>)}</div> : <div className="ld-chart-empty">No alert summary returned.</div>}</section>
    </div>

    <div className="ld-table-grid">
      {Object.entries({ trips: tripsRequest, dispatches: dispatchesRequest, vehicles: vehiclesRequest, drivers: driversRequest, deliveries: deliveriesRequest }).map(([key, request]) => <DataSection key={key} sectionKey={key} rows={request.data?.rows || []} pagination={request.data?.pagination} page={pages[key]} setPage={(page) => setPage(key, page)} loading={request.loading} error={request.error} navigate={navigate} />)}
      {Object.entries({ alerts: alertsRequest, activities: activitiesRequest }).map(([key, request]) => <DataSection key={key} sectionKey={key} rows={request.data?.rows || []} pagination={request.data?.pagination} page={pages[key]} setPage={(page) => setPage(key, page)} loading={request.loading} error={request.error} navigate={navigate} />)}
    </div>

    <section className="logistics-card ld-shortcuts"><header className="ld-section-heading"><div className="ld-heading-title"><span><FaTruck /></span><div><h2>Quick navigation</h2><p>Only modules with view access are shown.</p></div></div></header><div className="ld-shortcut-list">{shortcuts.map(([label, route]) => <button className="logistics-btn" key={route} type="button" onClick={() => navigate(route)}>{label}</button>)}</div></section>
    {exportOpen && <ExportDialog onClose={() => setExportOpen(false)} onExport={exportDashboard} busy={exportBusy} />}
  </LogisticsShell>;
}

export default LogisticsDashboardPage;
