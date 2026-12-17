import React, { useCallback, useEffect, useMemo, useState } from "react";
import {
  Bar,
  BarChart,
  CartesianGrid,
  Cell,
  Legend,
  Line,
  LineChart,
  Pie,
  PieChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";
import {
  FaCalendarAlt,
  FaChevronLeft,
  FaChevronRight,
  FaEye,
  FaFileExcel,
  FaFilePdf,
  FaFilter,
  FaPrint,
  FaSearch,
  FaSyncAlt,
} from "react-icons/fa";
import {
  formatLogisticsReportValue,
  LOGISTICS_REPORTS,
} from "./logisticsReportsData";
import { downloadReportBlob } from "./logisticsReportExports";
import logisticsReportService from "./services/logisticsReportService";
import { useLogisticsPermissions } from "./hooks/useLogisticsPermissions";
import useModalBehavior from "./hooks/useModalBehavior";
import "./LogisticsReports.css";

const INITIAL_FILTERS = {
  fromDate: `${new Date().getFullYear()}-01-01`,
  toDate: new Date().toISOString().slice(0, 10),
  branch: "",
  transporter: "",
  vehicle: "",
  driver: "",
  customer: "",
  status: "",
};

const CHART_COLORS = ["#2563eb", "#0ea5a4", "#f59e0b", "#8b5cf6", "#ef6473"];
const STATUS_COLORS = {
  Delivered: "#16a36a",
  "In Transit": "#2563eb",
  Pending: "#f59e0b",
  Delayed: "#e65a5a",
  "Out for Delivery": "#7c5ce7",
};

const money = (value) => `₹${Number(value || 0).toLocaleString("en-IN", { maximumFractionDigits: 0 })}`;
const compactMoney = (value) => {
  const amount = Number(value || 0);
  if (amount >= 10000000) return `₹${(amount / 10000000).toFixed(1)}Cr`;
  if (amount >= 100000) return `₹${(amount / 100000).toFixed(1)}L`;
  if (amount >= 1000) return `₹${(amount / 1000).toFixed(0)}k`;
  return `₹${amount}`;
};

const makeFilterSummary = (filters) =>
  `${filters.fromDate || "Any date"} to ${filters.toDate || "Any date"} · ${filters.branch || "All branches"}`;

function ChartCard({ title, subtitle, children, className = "" }) {
  return (
    <section className={`lr-card lr-chart-card ${className}`}>
      <div className="lr-card-heading">
        <div><h2>{title}</h2><p>{subtitle}</p></div>
      </div>
      {children}
    </section>
  );
}

function EmptyChart() {
  return <div className="lr-chart-empty"><span>No chart data for the current filters.</span></div>;
}

const EMPTY_FILTER_OPTIONS = { branches: [], transporters: [], vehicles: [], drivers: [], customers: [], statuses: [] };
const EMPTY_REPORT_ROWS = [];
const asOptionList = (value, fields) => (Array.isArray(value) ? value : []).map((item) => {
  if (typeof item === "string" || typeof item === "number") return String(item);
  const name = fields.map((field) => item?.[field]).find((entry) => entry !== undefined && entry !== null);
  return name === undefined ? "" : String(name);
}).filter(Boolean);
const asRows = (value) => {
  if (Array.isArray(value)) return value;
  if (!value || typeof value !== "object") return [];
  for (const key of ["data", "items", "rows", "results", "records"]) if (Array.isArray(value[key])) return value[key];
  return [];
};
const REPORT_LOADERS = {
  shipments: "getShipments",
  expenses: "getTripExpenses",
  drivers: "getDriverPerformance",
  vehicles: "getVehicleUtilization",
  customers: "getCustomerPerformance",
  transporters: "getTransporterPerformance",
  profitability: "getProfitability",
  pending: "getPendingDeliveries",
};

const REPORT_FIELD_ALIASES = {
  id: ["shipmentId", "shipmentNumber", "waybillNumber", "bookingId"],
  bookingDate: ["shipmentDate", "bookingDate", "createdAt"],
  customer: ["customerName", "customer", "partyName"],
  origin: ["origin", "originLocation", "fromLocation", "from"],
  destination: ["destination", "destinationLocation", "toLocation", "to"],
  vehicle: ["vehicleNumber", "registrationNumber", "vehicle"],
  driver: ["driverName", "employeeName", "driver"],
  status: ["shipmentStatus", "deliveryStatus", "status"],
  deliveryDate: ["actualDeliveryDate", "deliveredAt", "deliveryDate"],
  tripId: ["tripNumber", "tripId", "tripCode"],
  totalTrips: ["tripCount", "totalTrips"],
  completedTrips: ["completedTripCount", "completedTrips"],
  delayedTrips: ["delayedTripCount", "delayedTrips"],
  onTimeDelivery: ["onTimeDeliveryPercent", "onTimePercentage", "onTimeDelivery"],
  totalDistance: ["distanceTravelled", "totalDistance", "distance"],
  vehicleType: ["type", "vehicleType"],
  utilization: ["utilizationPercent", "utilizationPercentage", "utilization"],
  vehicleStatus: ["status", "vehicleStatus"],
  totalShipments: ["shipmentCount", "totalShipments"],
  completedShipments: ["completedCount", "completedShipments"],
  pendingShipments: ["pendingCount", "pendingShipments"],
  totalRevenue: ["revenue", "totalRevenue", "totalFreight"],
  outstanding: ["outstandingAmount", "balanceDue", "outstanding"],
  transporter: ["transporterName", "vendorName", "transporter"],
  pendingTrips: ["pendingTripCount", "pendingTrips"],
  totalFreight: ["freightAmount", "totalFreight", "totalRevenue"],
  period: ["month", "period", "date"],
  totalExpenses: ["expenses", "totalExpenses", "expenseAmount"],
  grossProfit: ["profit", "grossProfit", "netProfit"],
  profitMargin: ["profitMarginPercent", "marginPercent", "profitMargin"],
  expectedDelivery: ["expectedDeliveryDate", "deliveryDate", "expectedDelivery"],
  delayDuration: ["delay", "delayDuration", "delayDays"],
};

const mapReportRow = (row) => {
  if (!row || typeof row !== "object") return {};
  const mapped = { ...row };
  Object.entries(REPORT_FIELD_ALIASES).forEach(([field, aliases]) => {
    if (mapped[field] !== undefined && mapped[field] !== null) return;
    const value = aliases.map((alias) => row[alias]).find((candidate) => candidate !== undefined && candidate !== null);
    if (value !== undefined) mapped[field] = value;
  });
  ["totalTrips", "completedTrips", "delayedTrips", "totalDistance", "utilization", "totalShipments", "completedShipments", "pendingShipments", "totalRevenue", "outstanding", "totalFreight", "totalExpenses", "grossProfit", "profitMargin", "onTimeDelivery"].forEach((key) => {
    if (mapped[key] !== undefined && mapped[key] !== "" && Number.isFinite(Number(mapped[key]))) mapped[key] = Number(mapped[key]);
  });
  return mapped;
};

const reportFilters = (filters) => Object.fromEntries(
  Object.entries({
    fromDate: filters.fromDate,
    toDate: filters.toDate,
    branch: filters.branch,
    transporter: filters.transporter,
    vehicle: filters.vehicle,
    driver: filters.driver,
    customer: filters.customer,
    status: filters.status,
  }).filter(([, value]) => value !== "" && value !== null && value !== undefined),
);

function LogisticsReports() {
  const { canExport, canDownload } = useLogisticsPermissions(1013, "Logistics Reports");
  const [filterOptions, setFilterOptions] = useState(EMPTY_FILTER_OPTIONS);
  const [optionsError, setOptionsError] = useState("");
  const [draftFilters, setDraftFilters] = useState(INITIAL_FILTERS);
  const [appliedFilters, setAppliedFilters] = useState(INITIAL_FILTERS);
  const [reportId, setReportId] = useState("shipments");
  const [search, setSearch] = useState("");
  const [sort, setSort] = useState({ key: "bookingDate", direction: "desc" });
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(10);
  const [filterError, setFilterError] = useState("");
  const [selectedRecord, setSelectedRecord] = useState(null);
  const [reportRows, setReportRows] = useState(EMPTY_REPORT_ROWS);
  const [reportLoading, setReportLoading] = useState(false);
  const [reportError, setReportError] = useState("");
  const [reportRefreshKey, setReportRefreshKey] = useState(0);
  const [analytics, setAnalytics] = useState({ monthly: [], statusDistribution: [], vehicleUtilization: [], driverPerformance: [] });
  const [dashboardSummary, setDashboardSummary] = useState({});

  const loadFilterOptions = useCallback(async () => {
    try {
      const response = await logisticsReportService.getFilters();
      const options = response?.filters || response || {};
      setFilterOptions({
        branches: asOptionList(options.branches, ["branchName", "name", "branchCode"]),
        customers: asOptionList(options.customers, ["customerName", "name", "customerCode"]),
        vehicles: asOptionList(options.vehicles, ["registrationNumber", "vehicleNumber", "vehicleCode", "name"]),
        drivers: asOptionList(options.drivers, ["driverName", "employeeName", "name"]),
        transporters: asOptionList(options.transporters, ["transporterName", "name", "transporterCode"]),
        statuses: asOptionList(options.statuses || options.shipmentStatuses, ["status", "name", "label"]),
      });
      setOptionsError("");
    } catch (error) {
      setFilterOptions(EMPTY_FILTER_OPTIONS);
      setOptionsError(error?.response?.data?.message || error?.message || "Report filters could not be loaded. Retry to try again.");
    }
  }, []);

  useEffect(() => {
    const request = window.setTimeout(() => { loadFilterOptions(); }, 0);
    return () => window.clearTimeout(request);
  }, [loadFilterOptions]);

  const loadReport = useCallback(async () => {
    const method = REPORT_LOADERS[reportId];
    if (!method || typeof logisticsReportService[method] !== "function") {
      setReportRows([]);
      setReportError("This report is not supported by the Logistics API.");
      return;
    }
    setReportLoading(true);
    setReportError("");
    try {
      const response = await logisticsReportService[method](reportFilters(appliedFilters));
      const rows = Array.isArray(response) ? response : response?.data;
      setReportRows((Array.isArray(rows) ? rows : []).map(mapReportRow));
    } catch (error) {
      setReportRows([]);
      setReportError(error?.response?.data?.message || error?.message || "Could not load this report.");
    } finally {
      setReportLoading(false);
    }
  }, [appliedFilters, reportId, reportRefreshKey]);

  useEffect(() => { loadReport(); }, [loadReport]);

  const loadAnalytics = useCallback(async () => {
    const params = reportFilters(appliedFilters);
    const requests = await Promise.allSettled([
      logisticsReportService.getDashboard(params),
      logisticsReportService.getShipmentTrends(params),
      logisticsReportService.getRevenueExpenses(params),
      logisticsReportService.getShipmentStatus(params),
      logisticsReportService.getVehicleUtilization(params),
      logisticsReportService.getDriverPerformance(params),
      logisticsReportService.getDeliveryPerformance(params),
    ]);
    const value = (index) => requests[index].status === "fulfilled" ? requests[index].value : null;
    const dashboard = value(0);
    const summary = dashboard?.summary || dashboard?.kpis || dashboard?.data || dashboard || {};
    setDashboardSummary(Array.isArray(summary) ? {} : summary);
    const trends = asRows(value(1));
    const revenue = asRows(value(2));
    const status = asRows(value(3));
    const vehicles = asRows(value(4));
    const drivers = asRows(value(5));
    const delivery = asRows(value(6));
    const revenueByMonth = new Map(revenue.map((row) => [row.month ?? row.period ?? row.label, row]));
    const deliveryByMonth = new Map(delivery.map((row) => [row.month ?? row.period ?? row.label, row]));
    setAnalytics({
      monthly: (trends.length ? trends : revenue).map((row) => {
        const finance = revenueByMonth.get(row.month ?? row.period ?? row.label) || {};
        return {
          ...row,
          month: row.month ?? row.period ?? row.label,
          shipments: Number(row.shipments ?? row.shipmentCount ?? row.totalShipments ?? 0),
          delivered: Number(row.delivered ?? row.deliveredCount ?? row.completedShipments ?? deliveryByMonth.get(row.month ?? row.period ?? row.label)?.delivered ?? 0),
          delayed: Number(row.delayed ?? row.delayedCount ?? row.delayedShipments ?? deliveryByMonth.get(row.month ?? row.period ?? row.label)?.delayed ?? 0),
          revenue: Number(row.revenue ?? row.totalRevenue ?? finance.revenue ?? finance.totalRevenue ?? 0),
          expenses: Number(row.expenses ?? row.totalExpenses ?? finance.expenses ?? finance.totalExpenses ?? 0),
        };
      }),
      statusDistribution: status.map((row) => ({ ...row, name: row.name ?? row.status ?? row.label, value: Number(row.value ?? row.count ?? row.shipmentCount ?? 0) })),
      vehicleUtilization: vehicles.map((row) => ({ ...row, vehicle: row.vehicle ?? row.vehicleNumber ?? row.registrationNumber, utilization: Number(row.utilization ?? row.utilizationPercent ?? row.utilizationPercentage ?? 0) })),
      driverPerformance: drivers.map((row) => ({ ...row, driver: row.driver ?? row.driverName ?? row.employeeName, onTime: Number(row.onTime ?? row.onTimeDelivery ?? row.onTimePercentage ?? row.onTimeDeliveryPercent ?? 0), trips: Number(row.trips ?? row.totalTrips ?? row.tripCount ?? 0) })),
    });
  }, [appliedFilters, reportRefreshKey]);

  useEffect(() => { loadAnalytics(); }, [loadAnalytics]);

  const kpis = Object.entries(dashboardSummary)
    .filter(([, value]) => value !== null && value !== undefined && ["string", "number"].includes(typeof value))
    .slice(0, 6)
    .map(([key, value]) => ({ id: key, label: key.replace(/([A-Z])/g, " $1").replace(/^./, (letter) => letter.toUpperCase()), value }));
  const activeReport = LOGISTICS_REPORTS.find((report) => report.id === reportId) || LOGISTICS_REPORTS[0];

  const filteredRows = useMemo(() => {
    const query = search.trim().toLowerCase();
    const searched = query
      ? reportRows.filter((row) =>
        activeReport.columns.some(([key]) => String(row[key] ?? "").toLowerCase().includes(query)),
      )
      : reportRows;
    const direction = sort.direction === "asc" ? 1 : -1;
    return [...searched].sort((first, second) => {
      const left = first[sort.key] ?? "";
      const right = second[sort.key] ?? "";
      if (typeof left === "number" && typeof right === "number") return (left - right) * direction;
      return String(left).localeCompare(String(right), undefined, { numeric: true, sensitivity: "base" }) * direction;
    });
  }, [activeReport.columns, reportRows, search, sort]);

  const pageCount = Math.max(1, Math.ceil(filteredRows.length / pageSize));
  const pageRows = filteredRows.slice((page - 1) * pageSize, page * pageSize);

  const setDraftFilter = (key, value) => {
    setDraftFilters((current) => ({ ...current, [key]: value }));
  };

  const applyFilters = () => {
    if (draftFilters.fromDate && draftFilters.toDate && draftFilters.fromDate > draftFilters.toDate) {
      setFilterError("From Date must be on or before To Date.");
      return;
    }
    setFilterError("");
    setPage(1);
    setAppliedFilters({ ...draftFilters });
  };

  const resetFilters = () => {
    setDraftFilters(INITIAL_FILTERS);
    setAppliedFilters(INITIAL_FILTERS);
    setFilterError("");
    setSearch("");
    setPage(1);
  };

  const refresh = () => {
    loadFilterOptions();
    setReportRefreshKey((key) => key + 1);
  };

  const selectPreset = (preset) => {
    if (preset === "custom") return;
    const end = new Date();
    end.setHours(0, 0, 0, 0);
    let start = new Date(end);
    if (preset === "7days") start.setUTCDate(start.getUTCDate() - 6);
    if (preset === "30days") start.setUTCDate(start.getUTCDate() - 29);
    if (preset === "quarter") start = new Date(Date.UTC(end.getFullYear(), Math.floor(end.getMonth() / 3) * 3, 1));
    if (preset === "year") start = new Date(Date.UTC(end.getFullYear(), 0, 1));
    setDraftFilters((current) => ({
      ...current,
      fromDate: start.toISOString().slice(0, 10),
      toDate: end.toISOString().slice(0, 10),
    }));
  };

  const toggleSort = (key) => {
    setSort((current) => ({
      key,
      direction: current.key === key && current.direction === "asc" ? "desc" : "asc",
    }));
    setPage(1);
  };

  const exportExcel = () => {
    if (!filteredRows.length) return;
    logisticsReportService.exportExcel({ ...reportFilters(appliedFilters), reportType: activeReport.id })
      .then((blob) => downloadReportBlob(blob, `Logistics-${activeReport.id}-report.xlsx`))
      .catch((error) => setReportError(error?.response?.data?.message || error?.message || "Excel export failed."));
  };

  const exportPdf = () => {
    if (!filteredRows.length) return;
    logisticsReportService.exportPdf({ ...reportFilters(appliedFilters), reportType: activeReport.id })
      .then((blob) => downloadReportBlob(blob, `Logistics-${activeReport.id}-report.pdf`))
      .catch((error) => setReportError(error?.response?.data?.message || error?.message || "PDF export failed."));
  };

  const renderCell = (row, column) => {
    const [key, , type] = column;
    if (type === "status") {
      const status = String(row[key] ?? "");
      return <span className={`lr-status lr-status-${status.toLowerCase().replace(/[^a-z]+/g, "-")}`}>{status || "—"}</span>;
    }
    return formatLogisticsReportValue(row[key], type);
  };

  return (
    <div className="logistics-reports page-shell">
      <header className="lr-page-header">
        <div>
          <div className="lr-breadcrumb">Logistics <span>/</span> Analytics</div>
          <h1>Logistics Reports</h1>
          <p>Monitor logistics operations, shipments, expenses, revenue, and delivery performance.</p>
        </div>
        <div className="lr-header-actions">
          <label className="lr-range-picker">
            <FaCalendarAlt aria-hidden="true" />
            <span className="sr-only">Date range preset</span>
            <select defaultValue="year" onChange={(event) => selectPreset(event.target.value)}>
              <option value="today">Today</option>
              <option value="7days">Last 7 days</option>
              <option value="30days">Last 30 days</option>
              <option value="quarter">This quarter</option>
              <option value="year">This year</option>
              <option value="custom">Custom range</option>
            </select>
          </label>
          <button type="button" className="lr-button lr-button-light" onClick={refresh}>
            <FaSyncAlt /> Refresh
          </button>
          <button type="button" className="lr-button lr-button-light" onClick={exportExcel} disabled={!canExport || !canDownload || !filteredRows.length}>
            <FaFileExcel /> Export Excel
          </button>
          <button type="button" className="lr-button lr-button-light" onClick={exportPdf} disabled={!canExport || !canDownload || !filteredRows.length}>
            <FaFilePdf /> Export PDF
          </button>
          <button type="button" className="lr-button lr-button-primary" onClick={() => window.print()}>
            <FaPrint /> Print
          </button>
        </div>
      </header>

      {optionsError && <div className="lr-filter-error" role="alert">{optionsError} <button type="button" className="lr-reset-link" onClick={loadFilterOptions}>Retry</button></div>}

      <section className="lr-card lr-filter-card" aria-labelledby="lr-filter-heading">
        <div className="lr-card-heading lr-filter-heading">
          <div><h2 id="lr-filter-heading"><FaFilter /> Report Filters</h2><p>Filters are sent with the selected report request.</p></div>
          <button type="button" className="lr-reset-link" onClick={resetFilters}>Reset filters</button>
        </div>
        <div className="lr-filter-grid">
          <label className="lr-field">
            <span>From Date</span>
            <input type="date" value={draftFilters.fromDate} onChange={(event) => setDraftFilter("fromDate", event.target.value)} />
          </label>
          <label className="lr-field">
            <span>To Date</span>
            <input type="date" value={draftFilters.toDate} onChange={(event) => setDraftFilter("toDate", event.target.value)} />
          </label>
          <label className="lr-field">
            <span>Branch</span>
            <select value={draftFilters.branch} onChange={(event) => setDraftFilter("branch", event.target.value)}>
              <option value="">All Branches</option>{filterOptions.branches.map((value) => <option key={value}>{value}</option>)}
            </select>
          </label>
          <label className="lr-field">
            <span>Transporter</span>
            <select value={draftFilters.transporter} onChange={(event) => setDraftFilter("transporter", event.target.value)}>
              <option value="">All Transporters</option>{filterOptions.transporters.map((value) => <option key={value}>{value}</option>)}
            </select>
          </label>
          <label className="lr-field">
            <span>Vehicle Number</span>
            <select value={draftFilters.vehicle} onChange={(event) => setDraftFilter("vehicle", event.target.value)}>
              <option value="">All Vehicles</option>{filterOptions.vehicles.map((value) => <option key={value}>{value}</option>)}
            </select>
          </label>
          <label className="lr-field">
            <span>Driver</span>
            <select value={draftFilters.driver} onChange={(event) => setDraftFilter("driver", event.target.value)}>
              <option value="">All Drivers</option>{filterOptions.drivers.map((value) => <option key={value}>{value}</option>)}
            </select>
          </label>
          <label className="lr-field">
            <span>Customer</span>
            <select value={draftFilters.customer} onChange={(event) => setDraftFilter("customer", event.target.value)}>
              <option value="">All Customers</option>{filterOptions.customers.map((value) => <option key={value}>{value}</option>)}
            </select>
          </label>
          <label className="lr-field">
            <span>Shipment Status</span>
            <select value={draftFilters.status} onChange={(event) => setDraftFilter("status", event.target.value)}>
              <option value="">All Statuses</option>{filterOptions.statuses.map((value) => <option key={value}>{value}</option>)}
            </select>
          </label>
        </div>
        {filterError && <p className="lr-filter-error" role="alert">{filterError}</p>}
        <div className="lr-filter-actions">
          <button type="button" className="lr-button lr-button-primary" onClick={applyFilters}>
            <FaFilter /> Apply Filters
          </button>
          <button type="button" className="lr-button lr-button-light" onClick={resetFilters}>
            Reset
          </button>
        </div>
      </section>

      <div className="lr-section-title">
        <div><h2>Operational Overview</h2><p>Summary charts are shown where report data is available.</p></div>
        <span className="lr-updated"><FaCalendarAlt /> {reportLoading ? "Updating…" : `${reportRows.length} report rows`}</span>
      </div>
      <section className="lr-kpi-grid" aria-label="Logistics KPI cards">
        {kpis.map((kpi) => {
          return (
            <article key={kpi.id} className={`lr-kpi-card lr-kpi-${kpi.id}`}>
              <div className="lr-kpi-top">
                <span>{kpi.label}</span>
                <i aria-hidden="true" />
              </div>
              <strong className="lr-kpi-value">{typeof kpi.value === "number" ? kpi.value.toLocaleString("en-IN") : kpi.value}</strong>
            </article>
          );
        })}
      </section>

      <div className="lr-section-title lr-chart-section-title">
        <div><h2>Analytics & Trends</h2><p>Charts respond to the applied date and operational filters.</p></div>
      </div>
      <section className="lr-chart-grid">
        <ChartCard title="Monthly Shipment Trends" subtitle="Shipment count by booking month">
          {analytics.monthly.length ? <ResponsiveContainer width="100%" height={235}>
            <LineChart data={analytics.monthly} margin={{ top: 8, right: 12, bottom: 2, left: -12 }}>
              <CartesianGrid strokeDasharray="3 3" vertical={false} stroke="var(--border-soft, #e2e8f0)" />
              <XAxis dataKey="month" tick={{ fontSize: 10, fill: "var(--text-muted, #64748b)" }} />
              <YAxis allowDecimals={false} tick={{ fontSize: 10, fill: "var(--text-muted, #64748b)" }} />
              <Tooltip />
              <Line type="monotone" dataKey="shipments" name="Shipments" stroke="#2563eb" strokeWidth={2.5} dot={{ r: 3 }} activeDot={{ r: 5 }} />
            </LineChart>
          </ResponsiveContainer> : <EmptyChart />}
        </ChartCard>

        <ChartCard title="Revenue vs Expenses" subtitle="Monthly financial overview">
          {analytics.monthly.length ? <ResponsiveContainer width="100%" height={235}>
            <BarChart data={analytics.monthly} margin={{ top: 8, right: 10, bottom: 2, left: -14 }}>
              <CartesianGrid strokeDasharray="3 3" vertical={false} stroke="var(--border-soft, #e2e8f0)" />
              <XAxis dataKey="month" tick={{ fontSize: 10, fill: "var(--text-muted, #64748b)" }} />
              <YAxis tickFormatter={compactMoney} tick={{ fontSize: 9, fill: "var(--text-muted, #64748b)" }} />
              <Tooltip formatter={(value) => money(value)} />
              <Legend wrapperStyle={{ fontSize: 10 }} />
              <Bar dataKey="revenue" name="Revenue" fill="#2563eb" radius={[4, 4, 0, 0]} />
              <Bar dataKey="expenses" name="Expenses" fill="#f59e0b" radius={[4, 4, 0, 0]} />
            </BarChart>
          </ResponsiveContainer> : <EmptyChart />}
        </ChartCard>

        <ChartCard title="Shipment Status Distribution" subtitle="Current status mix in the filtered shipments">
          {analytics.statusDistribution.length ? <ResponsiveContainer width="100%" height={235}>
            <PieChart>
              <Pie data={analytics.statusDistribution} dataKey="value" nameKey="name" cx="50%" cy="48%" innerRadius={56} outerRadius={84} paddingAngle={3} label={({ name, value }) => `${name}: ${value}`}>
                {analytics.statusDistribution.map((entry, index) => <Cell key={entry.name} fill={STATUS_COLORS[entry.name] || CHART_COLORS[index % CHART_COLORS.length]} />)}
              </Pie>
              <Tooltip />
              <Legend wrapperStyle={{ fontSize: 9 }} />
            </PieChart>
          </ResponsiveContainer> : <EmptyChart />}
        </ChartCard>

        <ChartCard title="Vehicle Utilization" subtitle="Average utilization by active fleet vehicle">
          {analytics.vehicleUtilization.length ? <ResponsiveContainer width="100%" height={235}>
            <BarChart data={analytics.vehicleUtilization} margin={{ top: 8, right: 12, bottom: 2, left: -12 }}>
              <CartesianGrid strokeDasharray="3 3" vertical={false} stroke="var(--border-soft, #e2e8f0)" />
              <XAxis dataKey="vehicle" tick={{ fontSize: 9, fill: "var(--text-muted, #64748b)" }} />
              <YAxis domain={[0, 100]} unit="%" tick={{ fontSize: 10, fill: "var(--text-muted, #64748b)" }} />
              <Tooltip formatter={(value) => `${value}%`} />
              <Bar dataKey="utilization" name="Utilization" fill="#0ea5a4" radius={[4, 4, 0, 0]} />
            </BarChart>
          </ResponsiveContainer> : <EmptyChart />}
        </ChartCard>

        <ChartCard title="Driver Performance" subtitle="On-time delivery rate by driver">
          {analytics.driverPerformance.length ? <ResponsiveContainer width="100%" height={235}>
            <BarChart data={analytics.driverPerformance} margin={{ top: 8, right: 12, bottom: 2, left: -12 }}>
              <CartesianGrid strokeDasharray="3 3" vertical={false} stroke="var(--border-soft, #e2e8f0)" />
              <XAxis dataKey="driver" tick={{ fontSize: 9, fill: "var(--text-muted, #64748b)" }} />
              <YAxis domain={[0, 100]} unit="%" tick={{ fontSize: 10, fill: "var(--text-muted, #64748b)" }} />
              <Tooltip formatter={(value, name, item) => [`${Number(value).toFixed(1)}% · ${item.payload.trips} trips`, "On time"]} />
              <Bar dataKey="onTime" name="On time" fill="#7c5ce7" radius={[4, 4, 0, 0]} />
            </BarChart>
          </ResponsiveContainer> : <EmptyChart />}
        </ChartCard>

        <ChartCard title="Delivery Performance" subtitle="Delivered and delayed shipments by month">
          {analytics.monthly.length ? <ResponsiveContainer width="100%" height={235}>
            <LineChart data={analytics.monthly} margin={{ top: 8, right: 12, bottom: 2, left: -12 }}>
              <CartesianGrid strokeDasharray="3 3" vertical={false} stroke="var(--border-soft, #e2e8f0)" />
              <XAxis dataKey="month" tick={{ fontSize: 10, fill: "var(--text-muted, #64748b)" }} />
              <YAxis allowDecimals={false} tick={{ fontSize: 10, fill: "var(--text-muted, #64748b)" }} />
              <Tooltip />
              <Legend wrapperStyle={{ fontSize: 10 }} />
              <Line type="monotone" dataKey="delivered" name="Delivered" stroke="#16a36a" strokeWidth={2.5} dot={{ r: 3 }} />
              <Line type="monotone" dataKey="delayed" name="Delayed" stroke="#e65a5a" strokeWidth={2} dot={{ r: 3 }} />
            </LineChart>
          </ResponsiveContainer> : <EmptyChart />}
        </ChartCard>
      </section>

      <section className="lr-card lr-report-section" aria-labelledby="lr-reports-heading">
        <div className="lr-report-title-row">
          <div className="lr-card-heading">
            <div><h2 id="lr-reports-heading">Detailed Reports</h2><p>{reportError || (reportLoading ? "Loading report records…" : "Live records returned by the Logistics API.")}</p></div>
          </div>
          <div className="lr-inline-export">
            <button type="button" onClick={exportExcel} disabled={!canExport || !canDownload || !filteredRows.length}><FaFileExcel /> Excel</button>
            <button type="button" onClick={exportPdf} disabled={!canExport || !canDownload || !filteredRows.length}><FaFilePdf /> PDF</button>
            <button type="button" onClick={() => window.print()}><FaPrint /> Print</button>
          </div>
        </div>
        <div className="lr-report-tabs" role="tablist" aria-label="Logistics report type">
          {LOGISTICS_REPORTS.map((report) => (
            <button
              type="button"
              role="tab"
              aria-selected={reportId === report.id}
              key={report.id}
              className={reportId === report.id ? "is-active" : ""}
              onClick={() => {
                setReportId(report.id);
                setSort({ key: report.columns[0][0], direction: "asc" });
                setPage(1);
                setSearch("");
              }}
            >
              {report.label}
            </button>
          ))}
        </div>
        <div className="lr-table-toolbar">
          <div className="lr-record-count"><strong>{filteredRows.length}</strong> records <span>· API data</span></div>
          <label className="lr-search">
            <FaSearch aria-hidden="true" />
            <span className="sr-only">Search selected report</span>
            <input type="search" value={search} onChange={(event) => { setSearch(event.target.value); setPage(1); }} placeholder={`Search ${activeReport.label.toLowerCase()}...`} />
          </label>
        </div>
        <div className="lr-table-scroll" aria-live="polite">
          {filteredRows.length ? (
            <table className="lr-table">
              <thead><tr>
                {activeReport.columns.map(([key, label]) => (
                  <th key={key} aria-sort={sort.key === key ? (sort.direction === "asc" ? "ascending" : "descending") : "none"}>
                    <button type="button" className="lr-sort-button" onClick={() => toggleSort(key)}>{label}<span>{sort.key === key ? (sort.direction === "asc" ? "↑" : "↓") : "↕"}</span></button>
                  </th>
                ))}
                <th className="lr-actions-heading">Action</th>
              </tr></thead>
              <tbody>
                {pageRows.map((row, rowIndex) => (
                  <tr key={row.id || row.tripId || `${row.driver || row.vehicle || row.customer || row.transporter || row.period}-${rowIndex}`}>
                    {activeReport.columns.map((column) => <td key={column[0]}>{renderCell(row, column)}</td>)}
                    <td><button type="button" className="lr-view-button" onClick={() => setSelectedRecord(row)} aria-label={`View details for ${row.id || row.tripId || row.driver || row.vehicle || row.customer || row.transporter || "record"}`}><FaEye /> View</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          ) : (
            <div className="lr-empty-state"><span><FaSearch /></span><strong>{reportLoading ? "Loading report" : reportError ? "Report could not be loaded" : "No report records"}</strong><p>{reportError || (reportLoading ? "Fetching records from the Logistics API." : "No records match the selected filters.")}</p>{reportError && <button type="button" className="lr-reset-link" onClick={refresh}>Retry</button>}</div>
          )}
        </div>
        <div className="lr-table-footer">
          <label>Rows per page
            <select value={pageSize} onChange={(event) => { setPageSize(Number(event.target.value)); setPage(1); }}>
              {[10, 25, 50].map((size) => <option value={size} key={size}>{size}</option>)}
            </select>
          </label>
          <span>Page {page} of {pageCount}</span>
          <div><button type="button" onClick={() => setPage((current) => Math.max(1, current - 1))} disabled={page <= 1} aria-label="Previous page"><FaChevronLeft /></button><button type="button" onClick={() => setPage((current) => Math.min(pageCount, current + 1))} disabled={page >= pageCount} aria-label="Next page"><FaChevronRight /></button></div>
        </div>
      </section>

      {selectedRecord && (
        <LogisticsReportDetailModal
          selectedRecord={selectedRecord}
          activeReport={activeReport}
          onClose={() => setSelectedRecord(null)}
        />
      )}
    </div>
  );
}

function LogisticsReportDetailModal({ selectedRecord, activeReport, onClose }) {
  const { backdropProps, containerProps, requestClose } = useModalBehavior({
    open: Boolean(selectedRecord),
    trackFormDirty: false,
    onClose,
  });

  return (
    <div className="lr-modal-backdrop" role="presentation" {...backdropProps}>
      <section {...containerProps} className="lr-details-modal" role="dialog" aria-modal="true" aria-labelledby="lr-details-title">
        <div className="lr-modal-heading"><div><span>Record details</span><h2 id="lr-details-title">{selectedRecord.id || selectedRecord.tripId || selectedRecord.driver || selectedRecord.vehicle || selectedRecord.customer || selectedRecord.transporter || selectedRecord.period}</h2></div><button type="button" onClick={requestClose} aria-label="Close details">×</button></div>
        <dl>{activeReport.columns.map(([key, label, type]) => <div key={key}><dt>{label}</dt><dd>{formatLogisticsReportValue(selectedRecord[key], type)}</dd></div>)}</dl>
        <div className="lr-modal-actions"><button type="button" className="lr-button lr-button-light" onClick={requestClose}>Close</button></div>
      </section>
    </div>
  );
}

export default LogisticsReports;
