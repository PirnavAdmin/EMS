import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { FaBalanceScale, FaChartLine, FaCheck, FaDownload, FaEdit, FaEye, FaFileExcel, FaFilePdf, FaFilter, FaPlus, FaReceipt, FaSyncAlt, FaTrash, FaTruck, FaWallet } from "react-icons/fa";
import { Bar, BarChart, CartesianGrid, Cell, Legend, Pie, PieChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import EmptyState from "../../components/EmptyState";
import { TableSkeleton } from "../../components/Skeletons";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import ConfirmActionModal from "../components/ConfirmActionModal";
import LogisticsShell from "../components/LogisticsShell";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import LogisticsTabs from "../components/LogisticsTabs";
import useLogisticsPermissions from "../hooks/useLogisticsPermissions";
import useModalBehavior from "../hooks/useModalBehavior";
import driverService from "../services/driverService";
import fleetService from "../services/fleetService";
import logisticsExpensesSettlementsService from "../services/logisticsExpensesSettlementsService";
import logisticsMastersService from "../services/logisticsMastersService";
import { downloadReportBlob } from "../logisticsReportExports";
import "./expensesSettlements.css";

const MODULE_ID = 1010;
const MODULE_NAME = "Expenses & Settlements";
const TABS = [
  { key: "dashboard", label: "Dashboard", icon: FaChartLine },
  { key: "expenses", label: "Trip Expenses", icon: FaReceipt },
  { key: "categories", label: "Expense Categories", icon: FaFilter },
  { key: "advances", label: "Driver Advances", icon: FaWallet },
  { key: "adjustments", label: "Advance Adjustments", icon: FaBalanceScale },
  { key: "settlements", label: "Driver Settlements", icon: FaCheck },
  { key: "payments", label: "Settlement Payments", icon: FaTruck },
  { key: "reports", label: "Reports", icon: FaFileExcel },
];
const REPORTS = {
  tripExpenses: ["Trip Expense Report", "trip-expenses"],
  driverExpenses: ["Driver Expense Report", "driver-expenses"],
  categories: ["Category-wise Expense Report", "categories"],
  pendingApprovals: ["Pending Expense Approval Report", "pending-approvals"],
  driverAdvances: ["Driver Advance Report", "driver-advances"],
  advanceUtilization: ["Advance Utilization Report", "advance-utilization"],
  settlements: ["Driver Settlement Report", "settlements"],
  driverPayable: ["Driver Payable Report", "driver-payable"],
  driverRecoverable: ["Driver Recoverable Report", "driver-recoverable"],
  settlementPayments: ["Settlement Payment Report", "settlement-payments"],
  branchExpenses: ["Branch-wise Expense Report", "branch-expenses"],
  monthlyExpenses: ["Monthly Expense Summary", "monthly-expenses"],
};
const REPORT_METHODS = {
  tripExpenses: "tripExpenses", driverExpenses: "driverExpenses", categories: "categories",
  pendingApprovals: "pendingApprovals", driverAdvances: "driverAdvances", advanceUtilization: "advanceUtilization",
  settlements: "settlements", driverPayable: "driverPayable", driverRecoverable: "driverRecoverable",
  settlementPayments: "settlementPayments", branchExpenses: "branchExpenses", monthlyExpenses: "monthlyExpenses",
};
const TABLES = {
  expenses: { title: "Trip Expenses", fields: [["expenseNumber", "Expense #"], ["expenseDate", "Date"], ["tripNumber", "Trip"], ["driverName", "Driver"], ["vehicleNumber", "Vehicle"], ["branchName", "Branch"], ["categoryName", "Category"], ["description", "Description"], ["amount", "Amount"], ["taxAmount", "Tax"], ["totalAmount", "Total"], ["paymentMode", "Payment mode"], ["paidBy", "Paid by"], ["approvalStatus", "Approval"], ["settlementStatus", "Settlement"], ["createdBy", "Created by"]] },
  categories: { title: "Expense Categories", fields: [["categoryCode", "Code"], ["categoryName", "Category"], ["description", "Description"], ["expenseType", "Expense type"], ["requiresReceipt", "Receipt required"], ["requiresApproval", "Approval required"], ["defaultApprovalLimit", "Approval limit"], ["isActive", "Active"]] },
  advances: { title: "Driver Advances", fields: [["advanceNumber", "Advance #"], ["advanceDate", "Date"], ["driverName", "Driver"], ["tripNumber", "Trip"], ["vehicleNumber", "Vehicle"], ["requestedAmount", "Requested"], ["approvedAmount", "Approved"], ["issuedAmount", "Issued"], ["paymentMode", "Payment mode"], ["purpose", "Purpose"], ["status", "Status"], ["requestedBy", "Requested by"], ["approvedBy", "Approved by"]] },
  adjustments: { title: "Advance Adjustments", fields: [["driverName", "Driver"], ["advanceNumber", "Advance #"], ["tripNumber", "Trip"], ["issuedAmount", "Issued"], ["adjustedAmount", "Adjusted before"], ["availableBalance", "Available"], ["expenseNumber", "Expense #"], ["adjustmentAmount", "Adjustment"], ["adjustmentDate", "Date"], ["status", "Status"]] },
  settlements: { title: "Driver Settlements", fields: [["settlementNumber", "Settlement #"], ["settlementDate", "Date"], ["tripNumber", "Trip"], ["driverName", "Driver"], ["vehicleNumber", "Vehicle"], ["totalApprovedExpenses", "Approved expenses"], ["totalAdvancesIssued", "Advances issued"], ["totalAdvanceAdjustments", "Adjustments"], ["otherRecoveries", "Other recoveries"], ["additionalPayables", "Additional payables"], ["netPayable", "Net payable"], ["netRecoverable", "Net recoverable"], ["settlementStatus", "Settlement"], ["paymentStatus", "Payment"]] },
  payments: { title: "Settlement Payments", fields: [["paymentNumber", "Payment #"], ["settlementNumber", "Settlement #"], ["driverName", "Driver"], ["paymentDate", "Date"], ["paymentType", "Type"], ["amount", "Amount"], ["paymentMode", "Payment mode"], ["transactionReference", "Transaction ref"], ["bankReference", "Bank ref"], ["status", "Status"], ["paidBy", "Paid by"]] },
};
const COLORS = ["#078574", "#1e88bd", "#f1a83b", "#8a65cc", "#d85b66", "#44a7a1"];
const today = () => new Date().toISOString().slice(0, 10);
const blankFilters = () => ({ FromDate: `${new Date().getFullYear()}-01-01`, ToDate: today(), Page: 1, PageSize: 20, SortOrder: "desc" });
const dateTime = (value) => value ? `${value}T00:00:00.000Z` : null;
const bodyOf = (response) => response?.data ?? response;
const payloadOf = (response) => {
  const body = bodyOf(response);
  if (body?.success === false) throw new Error(body.message || "Request failed.");
  return body?.data ?? body ?? null;
};
const rowsOf = (response) => {
  const body = bodyOf(response);
  if (body?.success === false) throw new Error(body.message || "Request failed.");
  const values = Array.isArray(body) ? body : body?.data ?? body?.items ?? body?.Items ?? [];
  return { rows: Array.isArray(values) ? values : [], pagination: body?.pagination ?? body?.Pagination ?? null };
};
const field = (item, key) => {
  if (!item) return undefined;
  if (item[key] !== undefined) return item[key];
  const pascal = key[0]?.toUpperCase() + key.slice(1);
  if (item[pascal] !== undefined) return item[pascal];
  const match = Object.keys(item).find((name) => name.toLowerCase() === key.toLowerCase());
  return match ? item[match] : undefined;
};
const errorText = (error, fallback = "Request failed.") => {
  const data = error?.response?.data;
  const errors = data?.errors && typeof data.errors === "object" ? Object.values(data.errors).flat().filter(Boolean).join(" ") : "";
  return data?.message || data?.detail || data?.title || errors || error?.message || fallback;
};
const currencyCode = (item) => field(item, "currencyCode") || field(item, "currency") || "INR";
const money = (amount, currency = "INR") => {
  const code = /^[A-Z]{3}$/.test(String(currency)) ? currency : "INR";
  return new Intl.NumberFormat("en-IN", { style: "currency", currency: code, maximumFractionDigits: 2 }).format(Number(amount || 0));
};
const format = (key, value, currency = "INR") => {
  if (value === null || value === undefined || value === "") return "—";
  if (/(amount|total|expense|payable|recover|balance|limit|approved|requested|issued|adjust|paid|debit|credit|tax)$/i.test(key) && typeof value === "number") return money(value, currency);
  if (/(date|at)$/i.test(key)) { const date = new Date(value); return Number.isNaN(date.getTime()) ? String(value) : date.toLocaleDateString("en-IN", { day: "2-digit", month: "short", year: "numeric" }); }
  if (typeof value === "boolean") return value ? "Yes" : "No";
  if (typeof value === "object") return JSON.stringify(value);
  return String(value);
};
const numeric = (value) => value === "" || value === null || value === undefined ? null : Number(value);
const exportBlob = (file, fallback) => downloadReportBlob(file.blob, file.filename || fallback);

function SelectInput({ label, name, value, onChange, options = [], required = false, valueKey = "id", labelKey = "name", blank = "Select" }) {
  return <label className="logistics-field">{label}<select className="logistics-select" name={name} value={value ?? ""} required={required} onChange={(event) => onChange(event.target.value)}><option value="">{blank}</option>{options.map((option, index) => { const optionValue = field(option, valueKey) ?? field(option, "id"); const optionLabel = field(option, labelKey) ?? field(option, "name") ?? field(option, "driverName") ?? field(option, "vehicleNumber") ?? field(option, "branchName") ?? optionValue; return <option key={optionValue ?? index} value={optionValue}>{optionLabel}</option>; })}</select></label>;
}

function InputField({ label, name, value, onChange, type = "text", required = false, min, step, options }) {
  if (options) return <SelectInput label={label} name={name} value={value} onChange={onChange} options={options} required={required} valueKey="value" labelKey="label" />;
  return <label className="logistics-field">{label}<input className="logistics-input" type={type} name={name} value={value ?? ""} required={required} min={min} step={step} onChange={(event) => onChange(event.target.value)} /></label>;
}

function Filters({ filters, setFilter, onApply, onReset, lookups, loading, includeCategory = true, includeStatus = true, includeTrip = true }) {
  return <section className="logistics-card es-filter-card"><div className="logistics-card-header"><div><h2 className="logistics-card-title">Filters</h2><p className="es-muted">Search and filter results on the server.</p></div><div className="es-toolbar-actions"><button className="logistics-btn" type="button" onClick={onReset} disabled={loading}>Reset</button><button className="logistics-btn logistics-btn-primary" type="button" onClick={onApply} disabled={loading}><FaFilter /> Apply</button></div></div><div className="es-filter-grid">
    <InputField label="From date" name="FromDate" type="date" value={filters.FromDate} onChange={(value) => setFilter("FromDate", value)} />
    <InputField label="To date" name="ToDate" type="date" value={filters.ToDate} onChange={(value) => setFilter("ToDate", value)} />
    <SelectInput label="Branch" value={filters.BranchId || ""} onChange={(value) => setFilter("BranchId", value)} options={lookups.branches} valueKey="branchId" labelKey="branchName" />
    <SelectInput label="Driver" value={filters.DriverId || ""} onChange={(value) => setFilter("DriverId", value)} options={lookups.drivers} valueKey="driverId" labelKey="driverName" />
    <SelectInput label="Vehicle" value={filters.VehicleId || ""} onChange={(value) => setFilter("VehicleId", value)} options={lookups.vehicles} valueKey="id" labelKey="registrationNumber" />
    {includeTrip && <InputField label="Trip ID" name="TripId" type="number" value={filters.TripId || ""} onChange={(value) => setFilter("TripId", value)} />}
    {includeCategory && <SelectInput label="Expense category" value={filters.Category || ""} onChange={(value) => setFilter("Category", value)} options={lookups.categories} valueKey="categoryName" labelKey="categoryName" />}
    {includeStatus && <InputField label="Status" name="Status" value={filters.Status || ""} onChange={(value) => setFilter("Status", value)} />}
    <InputField label="Sort by" name="SortBy" value={filters.SortBy || ""} onChange={(value) => setFilter("SortBy", value)} />
    <InputField label="Sort order" name="SortOrder" value={filters.SortOrder || ""} onChange={(value) => setFilter("SortOrder", value)} />
  </div></section>;
}

function DataTable({ rows, fields, loading, error, onRetry, onView, onEdit, canEditRecord, onDelete, canDeleteRecord, actions, pagination, onPage, emptyText, busy }) {
  return <>
    {error && <div className="es-error" role="alert">{error}<button type="button" onClick={onRetry}>Retry</button></div>}
    {loading ? <TableSkeleton rows={6} columns={Math.max(5, fields.length + 1)} /> : <div className="logistics-table-wrap"><table className="logistics-table es-table"><thead><tr>{fields.map(([key, label]) => <th key={key}>{label}</th>)}<th>Actions</th></tr></thead><tbody>{rows.length ? rows.map((row, index) => <tr key={field(row, "id") ?? index}>{fields.map(([key]) => { const value = field(row, key); return <td key={key}>{/status$/i.test(key) ? <LogisticsStatusBadge status={value} /> : format(key, value, currencyCode(row))}</td>; })}<td><div className="es-row-actions">{onView && <button className="logistics-btn logistics-btn-sm" title="View details" type="button" onClick={() => onView(row)}><FaEye /></button>}{onEdit && (!canEditRecord || canEditRecord(row)) && <button className="logistics-btn logistics-btn-sm" title="Edit" type="button" onClick={() => onEdit(row)} disabled={busy}><FaEdit /></button>}{actions?.(row)}{onDelete && (!canDeleteRecord || canDeleteRecord(row)) && <button className="logistics-btn logistics-btn-sm logistics-btn-danger" title="Delete" type="button" onClick={() => onDelete(row)} disabled={busy}><FaTrash /></button>}</div></td></tr>) : <tr><td colSpan={fields.length + 1}><EmptyState message={emptyText || "No records found."} /></td></tr>}</tbody></table></div>}
    {pagination && <div className="es-pagination"><span>Page {field(pagination, "page") || 1} of {field(pagination, "totalPages") || 1} · {field(pagination, "totalRecords") || 0} records</span><button className="logistics-btn logistics-btn-sm" type="button" disabled={loading || Number(field(pagination, "page") || 1) <= 1} onClick={() => onPage(Math.max(1, Number(field(pagination, "page") || 1) - 1))}>Previous</button><button className="logistics-btn logistics-btn-sm" type="button" disabled={loading || Number(field(pagination, "page") || 1) >= Number(field(pagination, "totalPages") || 1)} onClick={() => onPage(Number(field(pagination, "page") || 1) + 1)}>Next</button></div>}
  </>;
}

function FormDialog({ title, initial, fields, onSave, onClose, busy, allowSubmitAction = false, submitLabel = "Save" }) {
  const [form, setForm] = useState(initial);
  const [attachment, setAttachment] = useState(null);
  const [submitImmediately, setSubmitImmediately] = useState(false);
  const [error, setError] = useState("");
  const {
    backdropProps,
    containerProps,
    requestClose,
    showDiscardConfirm,
    confirmDiscard,
    cancelDiscard,
  } = useModalBehavior({
    open: true,
    busy,
    trackFormDirty: true,
    onClose,
  });
  const update = (name, value) => setForm((current) => ({ ...current, [name]: value }));
  const onSubmit = async (event) => {
    event.preventDefault();
    setError("");
    try { await onSave(form, { attachment, submitImmediately }); }
    catch (saveError) { setError(errorText(saveError)); }
  };
  return (
    <>
      <div className="logistics-modal-backdrop es-modal-layer" role="presentation" {...backdropProps}>
        <section {...containerProps} className="logistics-modal es-form-modal" role="dialog" aria-modal="true" aria-labelledby="es-form-title">
          <header className="logistics-modal-header"><h2 id="es-form-title" className="logistics-card-title">{title}</h2><button className="logistics-btn logistics-btn-sm" type="button" onClick={requestClose} disabled={busy}>Close</button></header>
          <form onSubmit={onSubmit}><div className="logistics-modal-body"><div className="es-form-grid">{fields.map((item) => item.kind === "select" ? <SelectInput key={item.name} {...item} value={form[item.name] ?? ""} onChange={(value) => update(item.name, value)} /> : item.kind === "textarea" ? <label className="logistics-field es-field-wide" key={item.name}>{item.label}<textarea className="logistics-textarea" rows="3" value={form[item.name] ?? ""} required={item.required} onChange={(event) => update(item.name, event.target.value)} /></label> : item.kind === "file" ? <label className="logistics-field es-field-wide" key={item.name}>{item.label}<input className="logistics-input" type="file" accept={item.accept} required={item.required && !attachment} onChange={(event) => setAttachment(event.target.files?.[0] || null)} />{attachment && <small>{attachment.name}</small>}</label> : item.kind === "check" ? <label className="logistics-checkbox-row" key={item.name}><input type="checkbox" checked={Boolean(form[item.name])} onChange={(event) => update(item.name, event.target.checked)} />{item.label}</label> : <InputField key={item.name} {...item} value={form[item.name] ?? ""} onChange={(value) => update(item.name, value)} />)}</div>{error && <div className="es-error" role="alert">{error}</div>}</div><footer className="logistics-modal-footer"><button type="button" className="logistics-btn" onClick={onClose} disabled={busy}>Cancel</button>{allowSubmitAction && <button type="submit" className="logistics-btn" disabled={busy} onClick={() => setSubmitImmediately(false)}>Save Draft</button>}{allowSubmitAction && <button type="submit" className="logistics-btn logistics-btn-primary" disabled={busy} onClick={() => setSubmitImmediately(true)}>Submit for Approval</button>}{!allowSubmitAction && <button type="submit" className="logistics-btn logistics-btn-primary" disabled={busy}>{busy ? "Saving…" : submitLabel}</button>}</footer></form>
        </section>
      </div>
      <ConfirmActionModal
        open={showDiscardConfirm}
        title="Discard unsaved changes?"
        message="You have unsaved edits in this form. Closing now will discard them."
        confirmLabel="Discard Changes"
        onConfirm={confirmDiscard}
        onCancel={cancelDiscard}
      />
    </>
  );
}

function DetailsDialog({ title, data, sections = [], onClose, actions, onDownloadAttachment }) {
  const { backdropProps, containerProps, requestClose } = useModalBehavior({
    open: Boolean(data),
    trackFormDirty: false,
    onClose,
  });
  if (!data) return null;
  const excluded = new Set(sections.flatMap((section) => section.items?.map(([key]) => key) || []));
  const primitives = Object.entries(data).filter(([key, value]) => !excluded.has(key) && (value === null || ["string", "number", "boolean"].includes(typeof value)));
  return <div className="logistics-modal-backdrop es-modal-layer" role="presentation" {...backdropProps}><section {...containerProps} className="logistics-modal es-detail-modal" role="dialog" aria-modal="true"><header className="logistics-modal-header"><h2 className="logistics-card-title">{title}</h2><button className="logistics-btn logistics-btn-sm" type="button" onClick={requestClose}>Close</button></header><div className="logistics-modal-body">{actions && <div className="es-toolbar-actions es-detail-actions">{actions}</div>}<dl className="es-detail-grid">{primitives.map(([key, value]) => <div key={key}><dt>{key.replace(/([A-Z])/g, " $1")}</dt><dd>{format(key, value, currencyCode(data))}</dd></div>)}</dl>{sections.map((section) => <section className="es-detail-section" key={section.title}><h3>{section.title}</h3>{section.items?.length ? <div className="es-detail-list">{section.items.map((item, index) => <div className="es-attachment-row" key={field(item, "id") ?? index}><pre>{typeof item === "object" ? JSON.stringify(item, null, 2) : String(item)}</pre>{section.title === "Receipt attachments" && <button className="logistics-btn logistics-btn-sm" type="button" onClick={() => onDownloadAttachment(item)}><FaDownload /> Download</button>}</div>)}</div> : <p className="es-muted">No records returned.</p>}</section>)}</div><footer className="logistics-modal-footer"><button className="logistics-btn" type="button" onClick={requestClose}>Close</button></footer></section></div>;
}

function ExpensesSettlementsPage() {
  const permissions = useLogisticsPermissions(MODULE_ID, MODULE_NAME);
  const [activeTab, setActiveTab] = useState("dashboard");
  const [reportKey, setReportKey] = useState("tripExpenses");
  const [filters, setFilters] = useState(blankFilters());
  const [appliedFilters, setAppliedFilters] = useState(blankFilters());
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [categoryPage, setCategoryPage] = useState(1);
  const [dashboard, setDashboard] = useState(null);
  const [monthlyRows, setMonthlyRows] = useState([]);
  const [recentAdvances, setRecentAdvances] = useState([]);
  const [outstandingBalances, setOutstandingBalances] = useState([]);
  const [rows, setRows] = useState([]);
  const [pagination, setPagination] = useState(null);
  const [lookups, setLookups] = useState({ branches: [], drivers: [], vehicles: [], categories: [], advances: [], expenses: [], settlements: [], adjustments: [] });
  const [lookupErrors, setLookupErrors] = useState([]);
  const [loading, setLoading] = useState(false);
  const [dashboardLoading, setDashboardLoading] = useState(false);
  const [busy, setBusy] = useState(false);
  const busyRef = useRef(false);
  const [error, setError] = useState("");
  const [modal, setModal] = useState(null);
  const [detail, setDetail] = useState(null);
  const [preview, setPreview] = useState(null);
  const [confirm, setConfirm] = useState(null);

  const query = useMemo(() => {
    const output = { ...appliedFilters, Page: page, PageSize: Number(appliedFilters.PageSize) || 20, Search: search || undefined };
    for (const key of ["TripId", "DriverId", "VehicleId", "BranchId"]) if (output[key]) output[key] = Number(output[key]);
    if (output.FromDate) output.FromDate = dateTime(output.FromDate);
    if (output.ToDate) output.ToDate = dateTime(output.ToDate);
    return output;
  }, [appliedFilters, page, search]);

  const loadLookups = useCallback(async () => {
    const labels = ["Branches", "Drivers", "Vehicles", "Expense categories"];
    const results = await Promise.allSettled([
      logisticsMastersService.getBranches(), driverService.getDrivers(), fleetService.getVehicles(),
      logisticsExpensesSettlementsService.categories.list({ Page: 1, PageSize: 100 }),
    ]);
    const failures = [];
    const values = results.map((result, index) => {
      if (result.status === "rejected") { failures.push(`${labels[index]}: ${errorText(result.reason)}`); return []; }
      try { return rowsOf(result.value).rows; }
      catch (listError) { failures.push(`${labels[index]}: ${errorText(listError)}`); return []; }
    });
    setLookups((current) => ({ ...current, branches: values[0], drivers: values[1], vehicles: values[2], categories: values[3] }));
    setLookupErrors((current) => [...current.filter((message) => !labels.some((label) => message.startsWith(`${label}:`))), ...failures]);
  }, []);

  const loadDashboard = useCallback(async () => {
    setDashboardLoading(true);
    setError("");
    const responses = await Promise.allSettled([
      logisticsExpensesSettlementsService.dashboard.get(appliedFilters),
      logisticsExpensesSettlementsService.reports.monthlyExpenses(appliedFilters),
      logisticsExpensesSettlementsService.advances.list({ Page: 1, PageSize: 5 }),
    ]);
    const failed = responses.find((result) => result.status === "rejected" || result.value?.success === false);
    if (responses[0].status === "fulfilled") {
      try { setDashboard(payloadOf(responses[0].value)); } catch (dashboardError) { setError(errorText(dashboardError, "Failed to load expenses dashboard.")); }
    } else setError(errorText(responses[0].reason, "Failed to load expenses dashboard."));
    if (responses[1].status === "fulfilled") {
      try { setMonthlyRows(rowsOf(responses[1].value).rows); } catch (monthlyError) { setError(errorText(monthlyError, "Failed to map monthly expense report response.")); }
    } else setError(errorText(responses[1].reason, "Monthly expense report failed."));
    if (responses[2].status === "fulfilled") { try { setRecentAdvances(rowsOf(responses[2].value).rows); } catch (advanceError) { setError(errorText(advanceError, "Failed to map recent advances response.")); } }
    else setError(errorText(responses[2].reason, "Recent advances request failed."));
    if (failed && responses[0].status === "fulfilled") setError(errorText(failed.reason || { response: { data: failed.value } }, "Some dashboard data could not be loaded."));
    setDashboardLoading(false);
  }, [appliedFilters]);

  const loadRows = useCallback(async () => {
    if (activeTab === "dashboard") return;
    setLoading(true);
    setError("");
    try {
      let response;
      if (activeTab === "expenses") response = await logisticsExpensesSettlementsService.expenses.list(query);
      else if (activeTab === "categories") response = await logisticsExpensesSettlementsService.categories.list({ ...query, Page: categoryPage });
      else if (activeTab === "advances") response = await logisticsExpensesSettlementsService.advances.list(query);
      else if (activeTab === "adjustments") response = await logisticsExpensesSettlementsService.adjustments.list(query);
      else if (activeTab === "settlements") response = await logisticsExpensesSettlementsService.settlements.list(query);
      else if (activeTab === "payments") {
        const results = await Promise.allSettled([logisticsExpensesSettlementsService.payments.list(query), logisticsExpensesSettlementsService.payments.outstanding(query)]);
        const failed = results.find((result) => result.status === "rejected");
        if (failed) throw failed.reason;
        response = results[0].value;
        setOutstandingBalances(rowsOf(results[1].value).rows);
      }
      else if (activeTab === "reports") response = await logisticsExpensesSettlementsService.reports[REPORT_METHODS[reportKey]](query);
      const result = rowsOf(response);
      setRows(result.rows);
      setPagination(result.pagination);
      if (activeTab === "advances") setLookups((current) => ({ ...current, advances: result.rows }));
      if (activeTab === "expenses") setLookups((current) => ({ ...current, expenses: result.rows }));
      if (activeTab === "settlements") setLookups((current) => ({ ...current, settlements: result.rows }));
    } catch (requestError) {
      setError(errorText(requestError, "Could not load this screen."));
      setRows([]);
      setPagination(null);
    } finally { setLoading(false); }
  }, [activeTab, categoryPage, query, reportKey]);

  useEffect(() => { const timer = window.setTimeout(() => { loadDashboard(); loadLookups(); }, 0); return () => window.clearTimeout(timer); }, [loadDashboard, loadLookups]);
  useEffect(() => { const timer = window.setTimeout(loadRows, 0); return () => window.clearTimeout(timer); }, [loadRows]);

  const setFilter = (key, value) => setFilters((current) => ({ ...current, [key]: value }));
  const applyFilters = () => { setPage(1); setCategoryPage(1); setAppliedFilters({ ...filters }); };
  const resetFilters = () => { const blank = blankFilters(); setFilters(blank); setAppliedFilters(blank); setPage(1); setCategoryPage(1); setSearch(""); };
  const switchTab = (tab) => { setActiveTab(tab); setPage(1); setCategoryPage(1); setSearch(""); setError(""); setModal(null); setDetail(null); setPreview(null); };

  const initialForm = (type, record) => {
    const baseDate = today();
    if (type === "expense") return { tripId: field(record, "tripId") || "", driverId: field(record, "driverId") || "", vehicleId: field(record, "vehicleId") || "", branchId: field(record, "branchId") || "", expenseCategoryId: field(record, "expenseCategoryId") || "", expenseCategory: field(record, "expenseCategory") || "", expenseDate: field(record, "expenseDate")?.slice(0, 10) || baseDate, description: field(record, "description") || "", amount: field(record, "amount") ?? "", taxAmount: field(record, "taxAmount") ?? 0, currencyCode: field(record, "currencyCode") || field(dashboard, "currencyCode") || "", paymentMode: field(record, "paymentMode") || "", paidBy: field(record, "paidBy") || "", vendorName: field(record, "vendorName") || "", referenceNumber: field(record, "referenceNumber") || "", receiptNumber: field(record, "receiptNumber") || "", receiptDocumentId: field(record, "receiptDocumentId") || "", remarks: field(record, "remarks") || "" };
    if (type === "category") return { categoryCode: field(record, "categoryCode") || "", categoryName: field(record, "categoryName") || "", description: field(record, "description") || "", expenseType: field(record, "expenseType") || "", isActive: field(record, "isActive") ?? true, requiresReceipt: field(record, "requiresReceipt") ?? false, requiresApproval: field(record, "requiresApproval") ?? false, defaultApprovalLimit: field(record, "defaultApprovalLimit") ?? 0 };
    if (type === "advance") return { driverId: field(record, "driverId") || "", tripId: field(record, "tripId") || "", vehicleId: field(record, "vehicleId") || "", branchId: field(record, "branchId") || "", advanceDate: field(record, "advanceDate")?.slice(0, 10) || baseDate, requestedAmount: field(record, "requestedAmount") ?? "", currencyCode: field(record, "currencyCode") || field(dashboard, "currencyCode") || "", paymentMode: field(record, "paymentMode") || "", purpose: field(record, "purpose") || "", remarks: field(record, "remarks") || "" };
    if (type === "issue") return { issuedAmount: field(record, "approvedAmount") || field(record, "requestedAmount") || "", paymentMode: field(record, "paymentMode") || "", paymentReference: "", supportingDocumentId: "", remarks: "" };
    if (type === "approveAdvance") return { approvedAmount: field(record, "requestedAmount") || "", remarks: "" };
    if (type === "adjustment") return { driverAdvanceId: "", tripExpenseId: "", adjustmentAmount: "", remarks: "" };
    if (type === "settlement") return { driverId: "", tripId: "", vehicleId: "", branchId: "", settlementDate: baseDate, periodFrom: "", periodTo: "", otherRecoveries: 0, additionalPayables: 0, remarks: "", submitImmediately: false };
    if (type === "settlementEdit") return { otherRecoveries: field(record, "otherRecoveries") ?? 0, additionalPayables: field(record, "additionalPayables") ?? 0, remarks: field(record, "remarks") || "" };
    return { settlementId: field(record, "settlementId") || "", paymentDate: baseDate, amount: "", paymentMode: "", transactionReference: "", bankReference: "", proofDocumentId: "", remarks: "", paymentType: "payment" };
  };

  const makeFields = (type, form) => {
    const trip = { label: "Trip ID", name: "tripId", type: "number", min: 1, required: type === "expense" };
    const driver = { kind: "select", label: "Driver", name: "driverId", value: form.driverId, options: lookups.drivers, valueKey: "id", labelKey: "driverName", required: ["expense", "advance", "settlement"].includes(type), blank: "Select driver" };
    const vehicle = { kind: "select", label: "Vehicle", name: "vehicleId", value: form.vehicleId, options: lookups.vehicles, valueKey: "id", labelKey: "registrationNumber", required: false, blank: "Optional vehicle" };
    const branch = { kind: "select", label: "Branch", name: "branchId", value: form.branchId, options: lookups.branches, valueKey: "id", labelKey: "branchName", required: false, blank: "Optional branch" };
    if (type === "expense") { const category = lookups.categories.find((item) => String(field(item, "id")) === String(form.expenseCategoryId)); const requiresReceipt = Boolean(field(category, "requiresReceipt")); return [trip, driver, vehicle, branch, { kind: "select", label: "Expense category", name: "expenseCategoryId", value: form.expenseCategoryId, options: lookups.categories, valueKey: "id", labelKey: "categoryName", required: false, blank: "Select category" }, { label: "Expense date", name: "expenseDate", type: "date", required: true }, { label: "Description", name: "description", required: true }, { label: "Amount", name: "amount", type: "number", min: "0.01", step: "0.01", required: true }, { label: "Tax amount", name: "taxAmount", type: "number", min: "0", step: "0.01" }, { label: "Currency", name: "currencyCode", required: true }, { label: "Payment mode", name: "paymentMode", required: true }, { label: "Paid by", name: "paidBy", required: true }, { label: "Vendor name", name: "vendorName" }, { label: "Reference number", name: "referenceNumber" }, { label: "Receipt number", name: "receiptNumber" }, { label: "Receipt attachment", name: "attachment", kind: "file", accept: ".pdf,image/*", required: requiresReceipt && !form.receiptDocumentId }, { label: "Remarks", name: "remarks", kind: "textarea" }]; }
    if (type === "category") return [{ label: "Category code", name: "categoryCode", required: true }, { label: "Category name", name: "categoryName", required: true }, { label: "Expense type", name: "expenseType", required: true }, { label: "Approval limit", name: "defaultApprovalLimit", type: "number", min: "0", step: "0.01" }, { label: "Description", name: "description", kind: "textarea" }, { label: "Requires receipt", name: "requiresReceipt", kind: "check" }, { label: "Requires approval", name: "requiresApproval", kind: "check" }, { label: "Active", name: "isActive", kind: "check" }];
    if (type === "advance") return [driver, trip, vehicle, branch, { label: "Advance date", name: "advanceDate", type: "date", required: true }, { label: "Requested amount", name: "requestedAmount", type: "number", min: "0.01", step: "0.01", required: true }, { label: "Currency", name: "currencyCode", required: true }, { label: "Payment mode", name: "paymentMode" }, { label: "Purpose", name: "purpose", required: true }, { label: "Remarks", name: "remarks", kind: "textarea" }];
    if (type === "issue") return [{ label: "Issue amount", name: "issuedAmount", type: "number", min: "0.01", step: "0.01", required: true }, { label: "Payment mode", name: "paymentMode", required: true }, { label: "Payment reference", name: "paymentReference" }, { label: "Supporting document ID", name: "supportingDocumentId", type: "number", min: "1" }, { label: "Remarks", name: "remarks", kind: "textarea" }];
    if (type === "approveAdvance") return [{ label: "Approved amount", name: "approvedAmount", type: "number", min: "0.01", step: "0.01", required: true }, { label: "Remarks", name: "remarks", kind: "textarea" }];
    if (type === "adjustment") return [{ kind: "select", label: "Issued advance", name: "driverAdvanceId", value: form.driverAdvanceId, options: eligibleAdvances, valueKey: "id", labelKey: "advanceNumber", required: true, blank: "Select issued advance" }, { kind: "select", label: "Approved expense", name: "tripExpenseId", value: form.tripExpenseId, options: eligibleExpenses, valueKey: "id", labelKey: "expenseNumber", required: true, blank: "Select approved expense" }, { label: "Adjustment amount", name: "adjustmentAmount", type: "number", min: "0.01", step: "0.01", required: true }, { label: "Remarks", name: "remarks", kind: "textarea" }];
    if (type === "settlement") return [driver, trip, vehicle, branch, { label: "Period from", name: "periodFrom", type: "date", required: true }, { label: "Period to", name: "periodTo", type: "date", required: true }, { label: "Settlement date", name: "settlementDate", type: "date", required: true }, { label: "Other recoveries", name: "otherRecoveries", type: "number", min: "0", step: "0.01" }, { label: "Additional payables", name: "additionalPayables", type: "number", min: "0", step: "0.01" }, { label: "Remarks", name: "remarks", kind: "textarea" }];
    if (type === "settlementEdit") return [{ label: "Other recoveries", name: "otherRecoveries", type: "number", min: "0", step: "0.01" }, { label: "Additional payables", name: "additionalPayables", type: "number", min: "0", step: "0.01" }, { label: "Remarks", name: "remarks", kind: "textarea" }];
    return [{ kind: "select", label: "Settlement", name: "settlementId", value: form.settlementId, options: lookups.settlements, valueKey: "id", labelKey: "settlementNumber", required: true, blank: "Select settlement" }, { kind: "select", label: "Payment type", name: "paymentType", value: form.paymentType, options: [{ value: "payment", label: "Pay driver" }, { value: "recovery", label: "Recover from driver" }], valueKey: "value", labelKey: "label", required: true }, { label: "Payment date", name: "paymentDate", type: "date", required: true }, { label: "Amount", name: "amount", type: "number", min: "0.01", step: "0.01", required: true }, { label: "Payment mode", name: "paymentMode", required: true }, { label: "Transaction reference", name: "transactionReference" }, { label: "Bank reference", name: "bankReference" }, { label: "Proof document ID", name: "proofDocumentId", type: "number", min: "1" }, { label: "Remarks", name: "remarks", kind: "textarea" }];
  };

  const openForm = async (type, record = null) => {
    if (type === "adjustment") {
      const results = await Promise.allSettled([logisticsExpensesSettlementsService.advances.list({ Page: 1, PageSize: 100 }), logisticsExpensesSettlementsService.expenses.list({ Page: 1, PageSize: 100 }), logisticsExpensesSettlementsService.adjustments.list({ Page: 1, PageSize: 100 })]);
      const failed = results.find((result) => result.status !== "fulfilled");
      if (failed) { toastError(errorText(failed.reason, "Could not load eligible advance and expense records.")); return; }
      const advances = rowsOf(results[0].value).rows;
      const expenses = rowsOf(results[1].value).rows;
      const adjustments = rowsOf(results[2].value).rows;
      setLookups((current) => ({ ...current, advances, expenses, adjustments }));
    }
    if (type === "payment") {
      try { const settlements = rowsOf(await logisticsExpensesSettlementsService.settlements.list({ Page: 1, PageSize: 100 })).rows; setLookups((current) => ({ ...current, settlements })); }
      catch (requestError) { toastError(errorText(requestError, "Could not load settlements for the payment form.")); return; }
    }
    setModal({ type, record, initial: initialForm(type, record) });
  };

  const refreshViews = async () => { await Promise.all([loadDashboard(), loadRows()]); };
  const saveForm = async (form, options) => {
    if (busyRef.current) return;
    busyRef.current = true;
    setBusy(true);
    try {
      let response;
      let receiptExpenseId = null;
      if (modal.type === "expense") {
        const payload = { ...form, tripId: Number(form.tripId), driverId: numeric(form.driverId), vehicleId: numeric(form.vehicleId), branchId: numeric(form.branchId), expenseCategoryId: numeric(form.expenseCategoryId), expenseDate: dateTime(form.expenseDate), amount: Number(form.amount), taxAmount: Number(form.taxAmount || 0), receiptDocumentId: numeric(form.receiptDocumentId), submitImmediately: options.submitImmediately };
        delete payload.attachment;
        response = modal.record ? await logisticsExpensesSettlementsService.expenses.update(field(modal.record, "id"), payload) : await logisticsExpensesSettlementsService.expenses.create(payload);
        receiptExpenseId = field(payloadOf(response), "id") || field(modal.record, "id");
      } else if (modal.type === "category") {
        const payload = { ...form, defaultApprovalLimit: Number(form.defaultApprovalLimit || 0) };
        response = modal.record ? await logisticsExpensesSettlementsService.categories.update(field(modal.record, "id"), payload) : await logisticsExpensesSettlementsService.categories.create(payload);
      } else if (modal.type === "advance") {
        const payload = { ...form, driverId: Number(form.driverId), tripId: numeric(form.tripId), vehicleId: numeric(form.vehicleId), branchId: numeric(form.branchId), advanceDate: dateTime(form.advanceDate), requestedAmount: Number(form.requestedAmount) };
        response = modal.record ? await logisticsExpensesSettlementsService.advances.update(field(modal.record, "id"), payload) : await logisticsExpensesSettlementsService.advances.create(payload);
      } else if (modal.type === "issue") {
        setModal(null);
        setConfirm({ action: "issue", record: modal.record, type: "advances", label: "Issue advance", message: "This disburses money. Confirm the approved amount and reference before proceeding.", payload: { issuedAmount: Number(form.issuedAmount), paymentMode: form.paymentMode, paymentReference: form.paymentReference || "", supportingDocumentId: numeric(form.supportingDocumentId), remarks: form.remarks || "" } });
        return;
      } else if (modal.type === "approveAdvance") {
        response = await logisticsExpensesSettlementsService.advances.approve(field(modal.record, "id"), { approvedAmount: Number(form.approvedAmount), remarks: form.remarks || "" });
      } else if (modal.type === "adjustment") {
        const selectedAdvance = eligibleAdvances.find((item) => String(field(item, "id")) === String(form.driverAdvanceId));
        const selectedExpense = eligibleExpenses.find((item) => String(field(item, "id")) === String(form.tripExpenseId));
        const amount = Number(form.adjustmentAmount);
        if (!selectedAdvance || amount > Number(field(selectedAdvance, "availableBalance") ?? (Number(field(selectedAdvance, "issuedAmount") || 0) - Number(field(selectedAdvance, "adjustedAmount") || 0)))) throw new Error("Adjustment amount exceeds the advance balance available from the API.");
        if (!selectedExpense || lookups.adjustments.some((item) => String(field(item, "driverAdvanceId")) === String(form.driverAdvanceId) && String(field(item, "tripExpenseId")) === String(form.tripExpenseId) && !String(field(item, "status") || "").toLowerCase().includes("revers"))) throw new Error("This advance and expense pair already has an active adjustment.");
        response = await logisticsExpensesSettlementsService.adjustments.create({ driverAdvanceId: Number(form.driverAdvanceId), tripExpenseId: Number(form.tripExpenseId), adjustmentAmount: amount, remarks: form.remarks || "" });
      } else if (modal.type === "settlement") {
        const payload = { ...form, driverId: Number(form.driverId), tripId: numeric(form.tripId), vehicleId: numeric(form.vehicleId), branchId: numeric(form.branchId), settlementDate: dateTime(form.settlementDate), periodFrom: dateTime(form.periodFrom), periodTo: dateTime(form.periodTo), otherRecoveries: Number(form.otherRecoveries || 0), additionalPayables: Number(form.additionalPayables || 0), submitImmediately: false };
        const previewResult = await logisticsExpensesSettlementsService.settlements.preview(payload);
        setModal(null);
        setPreview({ payload, data: payloadOf(previewResult) });
        return;
      } else if (modal.type === "settlementEdit") {
        response = await logisticsExpensesSettlementsService.settlements.update(field(modal.record, "id"), { otherRecoveries: Number(form.otherRecoveries || 0), additionalPayables: Number(form.additionalPayables || 0), remarks: form.remarks || "" });
      } else if (modal.type === "payment") {
        const payload = { settlementId: Number(form.settlementId), paymentDate: dateTime(form.paymentDate), amount: Number(form.amount), paymentMode: form.paymentMode, transactionReference: form.transactionReference || "", bankReference: form.bankReference || "", proofDocumentId: numeric(form.proofDocumentId), remarks: form.remarks || "" };
        const settlement = lookups.settlements.find((item) => String(field(item, "id")) === String(payload.settlementId));
        const outstanding = Number(field(settlement, form.paymentType === "recovery" ? "outstandingRecoverable" : "outstandingPayable"));
        if (Number.isFinite(outstanding) && outstanding >= 0 && payload.amount > outstanding) throw new Error(`Amount exceeds the API-reported outstanding ${form.paymentType === "recovery" ? "recoverable" : "payable"} balance (${money(outstanding, currencyCode(settlement))}).`);
        response = form.paymentType === "recovery" ? await logisticsExpensesSettlementsService.payments.recoverDriver(payload) : await logisticsExpensesSettlementsService.payments.payDriver(payload);
      }
      if (modal.type === "expense" && options.attachment && receiptExpenseId) {
        try { await logisticsExpensesSettlementsService.expenses.uploadAttachment(receiptExpenseId, options.attachment); }
        catch (uploadError) { toastError(`Expense saved, but the receipt upload failed: ${errorText(uploadError)}`); }
      }
      if (response) toastSuccess(modal.type === "expense" && options.submitImmediately ? "Expense submitted for approval." : "Record saved successfully.");
      setModal(null);
      await Promise.all([refreshViews(), loadLookups()]);
    } finally { busyRef.current = false; setBusy(false); }
  };

  const confirmGenerate = async () => {
    if (!preview || busyRef.current) return;
    busyRef.current = true; setBusy(true);
    try {
      const result = await logisticsExpensesSettlementsService.settlements.generate(preview.payload);
      toastSuccess("Settlement generated from the backend calculation.");
      setPreview(null);
      await refreshViews();
      setDetail({ title: "Settlement generated", data: payloadOf(result), sections: [], type: "settlements" });
    } catch (actionError) { toastError(errorText(actionError, "Settlement generation failed.")); }
    finally { busyRef.current = false; setBusy(false); }
  };

  const doAction = async (action, record, type = activeTab, payload = {}) => {
    if (busyRef.current) return;
    const id = field(record, "id");
    busyRef.current = true; setBusy(true);
    try {
      let response;
      if (type === "expenses") response = await logisticsExpensesSettlementsService.expenses[action](id, payload);
      else if (type === "advances") response = await logisticsExpensesSettlementsService.advances[action](id, payload);
      else if (type === "settlements") response = await logisticsExpensesSettlementsService.settlements[action](id, payload);
      else if (type === "adjustments") response = await logisticsExpensesSettlementsService.adjustments[action](id, payload);
      else if (type === "payments") response = await logisticsExpensesSettlementsService.payments[action](id, payload);
      if (response) toastSuccess(`${action[0].toUpperCase()}${action.slice(1)} completed.`);
      setConfirm(null);
      await refreshViews();
    } catch (actionError) { toastError(errorText(actionError, `Unable to ${action} this record.`)); }
    finally { busyRef.current = false; setBusy(false); }
  };

  const requestConfirm = (action, record, type = activeTab) => {
    let payload = {};
    if (["reject", "reverse"].includes(action)) {
      const reason = window.prompt(`Reason to ${action} this record:`) || "";
      if (!reason.trim()) return;
      payload = { reason, comments: reason, remarks: reason };
    }
    const label = action === "issue" ? "Issue advance" : action === "close" ? "Close settlement" : action[0].toUpperCase() + action.slice(1);
    setConfirm({ action, record, type, label, payload, message: action === "issue" ? "Issuing disburses money. Confirm only after checking the approved amount and payment reference." : action === "close" ? "Closing this settlement locks its financial calculation. Continue?" : `Are you sure you want to ${action} this record?` });
  };

  const openDetails = async (record, type = activeTab) => {
    setLoading(true); setError("");
    try {
      let main = record;
      let sections = [];
      const id = field(record, "id");
      if (type === "expenses") {
        const [details, history, attachments] = await Promise.all([logisticsExpensesSettlementsService.expenses.detail(id), logisticsExpensesSettlementsService.expenses.history(id), logisticsExpensesSettlementsService.expenses.attachments(id)]);
        main = payloadOf(details);
        sections = [{ title: "Approval history", items: rowsOf(history).rows }, { title: "Receipt attachments", items: rowsOf(attachments).rows }];
        if (field(main, "activeSettlementId")) { const statement = await logisticsExpensesSettlementsService.settlements.details(field(main, "activeSettlementId")); sections.push({ title: "Settlement information", items: [payloadOf(statement)] }); }
      } else if (type === "advances") {
        const [details, balance, history] = await Promise.all([logisticsExpensesSettlementsService.advances.detail(id), logisticsExpensesSettlementsService.advances.driverBalance(field(record, "driverId")), logisticsExpensesSettlementsService.advances.driverHistory(field(record, "driverId"))]);
        main = payloadOf(details);
        sections = [{ title: "Driver available balance", items: [payloadOf(balance)] }, { title: "Advance and adjustment history", items: rowsOf(history).rows }];
      } else if (type === "settlements") {
        const [details, breakdown, history, payments] = await Promise.all([logisticsExpensesSettlementsService.settlements.detail(id), logisticsExpensesSettlementsService.settlements.breakdown(id), logisticsExpensesSettlementsService.settlements.history(id), logisticsExpensesSettlementsService.payments.bySettlement(id, { Page: 1, PageSize: 100 })]);
        main = payloadOf(details);
        sections = [{ title: "Settlement line items", items: field(main, "details") || [] }, { title: "Financial breakdown", items: [payloadOf(breakdown)] }, { title: "Approval history", items: rowsOf(history).rows }, { title: "Payment history", items: rowsOf(payments).rows }];
      } else if (type === "payments") {
        main = payloadOf(await logisticsExpensesSettlementsService.payments.detail(id));
        const history = await logisticsExpensesSettlementsService.payments.history({ settlementId: field(main, "settlementId"), driverId: field(main, "driverId") });
        sections = [{ title: "Payment history", items: rowsOf(history).rows }];
      }
      setDetail({ title: field(main, "expenseNumber") || field(main, "advanceNumber") || field(main, "settlementNumber") || field(main, "paymentNumber") || "Record details", data: main, sections, type });
    } catch (detailError) { toastError(errorText(detailError, "Unable to load record details.")); }
    finally { setLoading(false); }
  };

  const deleteRecord = async (record) => {
    if (!window.confirm("Delete this eligible draft record?")) return;
    if (busyRef.current) return;
    busyRef.current = true; setBusy(true);
    try {
      await (activeTab === "expenses" ? logisticsExpensesSettlementsService.expenses.remove(field(record, "id")) : logisticsExpensesSettlementsService.categories.remove(field(record, "id")));
      toastSuccess("Record deleted."); await refreshViews();
    } catch (deleteError) { toastError(errorText(deleteError, "Delete failed.")); }
    finally { busyRef.current = false; setBusy(false); }
  };

  const uploadAndDownload = async (record) => {
    try {
      const file = await logisticsExpensesSettlementsService.expenses.receipt(field(record, "id"), field(record, "receiptDocumentId"));
      exportBlob(file, field(record, "receiptNumber") || `expense-${field(record, "id")}-receipt`);
    } catch (downloadError) { toastError(errorText(downloadError, "Receipt download failed.")); }
  };
  const downloadAttachment = async (expense, attachment) => {
    try {
      const fileId = field(attachment, "fileId") ?? field(attachment, "id") ?? field(attachment, "documentId");
      const file = await logisticsExpensesSettlementsService.expenses.receipt(field(expense, "id"), fileId);
      exportBlob(file, field(attachment, "fileName") || `expense-${field(expense, "id")}-receipt`);
    } catch (downloadError) { toastError(errorText(downloadError, "Receipt download failed.")); }
  };

  const exportReport = async () => {
    if (!permissions.canExport || !permissions.canDownload) return;
    try { const file = await logisticsExpensesSettlementsService.reports.export(REPORTS[reportKey][1], { ...query, Export: "Excel" }); exportBlob(file, `${REPORTS[reportKey][1]}.xlsx`); }
    catch (exportError) { toastError(errorText(exportError, "Report export failed.")); }
  };

  const exportList = async () => {
    if (!permissions.canExport || !permissions.canDownload) return;
    try { const file = await logisticsExpensesSettlementsService.reports.export(activeTab === "expenses" ? "trip-expenses" : activeTab, { ...query, Export: "Excel" }); exportBlob(file, `${activeTab}-export.xlsx`); }
    catch (exportError) { toastError(errorText(exportError, "Export failed.")); }
  };

  const eligibleAdvances = useMemo(() => lookups.advances.filter((item) => Number(field(item, "availableBalance") ?? (Number(field(item, "issuedAmount") || 0) - Number(field(item, "adjustedAmount") || 0))) > 0), [lookups.advances]);
  const eligibleExpenses = useMemo(() => lookups.expenses.filter((item) => String(field(item, "approvalStatus") || "").toLowerCase() === "approved" && !String(field(item, "settlementStatus") || "").toLowerCase().includes("settled")), [lookups.expenses]);

  const tableFields = useMemo(() => {
    if (activeTab === "reports" && rows.length) return Object.keys(rows[0]).filter((key) => typeof rows[0][key] !== "object").map((key) => [key, key.replace(/([A-Z])/g, " $1")]);
    return TABLES[activeTab]?.fields || [];
  }, [activeTab, rows]);

  if (!permissions.loadingTenantFeatures && !permissions.isLogisticsEnabled && !permissions.isSuperAdminUser) return <main className="logistics-card es-denied"><h1>Logistics is disabled</h1><p>Enable the Logistics tenant feature to access Expenses &amp; Settlements.</p></main>;
  if (!permissions.loadingTenantFeatures && !permissions.canView) return <main className="logistics-card es-denied"><h1>Access denied</h1><p>View permission is required for Expenses &amp; Settlements.</p></main>;

  return <LogisticsShell moduleId={MODULE_ID} showKicker={false} title={MODULE_NAME} subtitle="Manage trip expenses, driver advances, settlements, and payments." icon={FaBalanceScale}>
    {lookupErrors.length > 0 && <div className="es-error" role="alert">Lookup requests failed: {lookupErrors.join(" · ")}</div>}
    <LogisticsTabs tabs={TABS} activeTab={activeTab} onChange={switchTab} />
    {activeTab === "dashboard" && <DashboardView dashboard={dashboard} monthlyRows={monthlyRows} recentAdvances={recentAdvances} loading={dashboardLoading} error={error} onOpen={(tab) => switchTab(tab)} onViewExpense={(item) => openDetails(item, "expenses")} onViewSettlement={(item) => openDetails(item, "settlements")} />}
    {activeTab !== "dashboard" && <section className="logistics-card es-workspace">
      <header className="logistics-card-header"><div><h2 className="logistics-card-title">{activeTab === "reports" ? REPORTS[reportKey][0] : TABLES[activeTab]?.title}</h2><p className="es-muted">Live API records. Backend responses are the source of truth.</p></div><div className="es-toolbar-actions">
      {activeTab === "reports" && <select className="logistics-select es-report-select" value={reportKey} onChange={(event) => { setReportKey(event.target.value); setPage(1); }} aria-label="Report">{Object.entries(REPORTS).map(([key, [label]]) => <option key={key} value={key}>{label}</option>)}</select>}
        {(activeTab === "expenses" || activeTab === "reports") && permissions.canExport && permissions.canDownload && <button className="logistics-btn" type="button" onClick={activeTab === "reports" ? exportReport : exportList}><FaFileExcel /> Export</button>}
        {activeTab === "expenses" && permissions.canAdd && <button className="logistics-btn logistics-btn-primary" type="button" onClick={() => openForm("expense")}><FaPlus /> Add expense</button>}
        {activeTab === "categories" && permissions.canAdd && <button className="logistics-btn logistics-btn-primary" type="button" onClick={() => openForm("category")}><FaPlus /> Add category</button>}
        {activeTab === "advances" && permissions.canAdd && <button className="logistics-btn logistics-btn-primary" type="button" onClick={() => openForm("advance")}><FaPlus /> Request advance</button>}
        {activeTab === "adjustments" && permissions.canAdd && <button className="logistics-btn logistics-btn-primary" type="button" onClick={() => openForm("adjustment")}><FaPlus /> New adjustment</button>}
        {activeTab === "settlements" && permissions.canAdd && <button className="logistics-btn logistics-btn-primary" type="button" onClick={() => openForm("settlement")}><FaPlus /> Generate settlement</button>}
        {activeTab === "payments" && permissions.canAdd && <button className="logistics-btn logistics-btn-primary" type="button" onClick={() => openForm("payment")}><FaPlus /> Record payment / recovery</button>}
        <button className="logistics-btn" type="button" disabled={loading} onClick={refreshViews}><FaSyncAlt /> Refresh</button>
      </div></header>
      {activeTab !== "categories" && <Filters filters={filters} setFilter={setFilter} onApply={applyFilters} onReset={resetFilters} lookups={lookups} loading={loading} includeCategory={activeTab === "expenses" || activeTab === "reports"} includeTrip={activeTab !== "categories"} />}
      {activeTab === "payments" && <section className="logistics-card es-balance-card"><h2>Outstanding driver balances</h2><MiniTable rows={outstandingBalances} fields={[["driverName", "Driver"], ["outstandingPayable", "Payable"], ["outstandingRecoverable", "Recoverable"], ["currencyCode", "Currency"]]} /></section>}
      <div className="logistics-toolbar"><input className="logistics-input es-search" type="search" value={search} placeholder={`Search ${activeTab === "reports" ? "report" : TABLES[activeTab]?.title.toLowerCase()}`} onChange={(event) => { setSearch(event.target.value); setPage(1); }} /><span className="es-muted">{field(pagination, "totalRecords") ?? rows.length} records</span></div>
      {error && <div className="es-error" role="alert">{error}<button type="button" onClick={refreshViews}>Retry</button></div>}
      <DataTable rows={rows} fields={tableFields} loading={loading} error="" onRetry={refreshViews} pagination={pagination} onPage={activeTab === "categories" ? setCategoryPage : setPage} emptyText={`No ${activeTab === "reports" ? "report" : TABLES[activeTab]?.title.toLowerCase()} records found.`} busy={busy}
        onView={activeTab === "expenses" || activeTab === "advances" || activeTab === "settlements" || activeTab === "payments" ? openDetails : null}
        onEdit={permissions.canEdit && ["expenses", "categories", "advances", "settlements"].includes(activeTab) ? (record) => openForm(activeTab === "expenses" ? "expense" : activeTab === "categories" ? "category" : activeTab === "advances" ? "advance" : "settlementEdit", record) : null}
        canEditRecord={(record) => activeTab === "categories" || (activeTab === "expenses" && String(field(record, "approvalStatus") || "").toLowerCase() === "draft") || (activeTab === "advances" && ["draft", "requested", "rejected"].includes(String(field(record, "status") || "").toLowerCase())) || (activeTab === "settlements" && String(field(record, "settlementStatus") || "").toLowerCase() === "draft")}
        onDelete={permissions.canDelete && ["expenses", "categories"].includes(activeTab) ? deleteRecord : null}
        canDeleteRecord={(record) => activeTab === "categories" || String(field(record, "approvalStatus") || "").toLowerCase() === "draft"}
        actions={(record) => <RowActions tab={activeTab} record={record} permissions={permissions} busy={busy} onAction={doAction} onConfirm={requestConfirm} onApproveAdvance={() => openForm("approveAdvance", record)} onToggle={async () => { if (busyRef.current) return; busyRef.current = true; setBusy(true); try { await logisticsExpensesSettlementsService.categories.setStatus(field(record, "id"), { isActive: !field(record, "isActive") }); toastSuccess("Category status updated."); await refreshViews(); } catch (toggleError) { toastError(errorText(toggleError)); } finally { busyRef.current = false; setBusy(false); } }} onIssue={() => openForm("issue", record)} onReceipt={() => uploadAndDownload(record)} onStatement={async (pdf) => { try { const file = await (pdf ? logisticsExpensesSettlementsService.settlements.statementPdf(field(record, "id")) : logisticsExpensesSettlementsService.settlements.statement(field(record, "id"))); exportBlob(file, `${field(record, "settlementNumber") || "settlement"}${pdf ? ".pdf" : ""}`); } catch (statementError) { toastError(errorText(statementError)); } }} />}
      />
    </section>}
    {modal && <FormDialog title={`${modal.record ? "Edit" : "Create"} ${modal.type === "expense" ? "trip expense" : modal.type === "category" ? "expense category" : modal.type === "advance" ? "driver advance" : modal.type === "issue" ? "advance disbursement" : modal.type === "approveAdvance" ? "advance approval" : modal.type === "adjustment" ? "advance adjustment" : modal.type === "settlement" ? "driver settlement" : modal.type === "settlementEdit" ? "draft settlement" : "settlement payment"}`} initial={modal.initial} fields={makeFields(modal.type, modal.initial)} onSave={saveForm} onClose={() => setModal(null)} busy={busy} allowSubmitAction={modal.type === "expense"} />}
    {detail && <DetailsDialog title={detail.title} data={detail.data} sections={detail.sections} onClose={() => setDetail(null)} onDownloadAttachment={(attachment) => downloadAttachment(detail.data, attachment)} actions={<DetailActions detail={detail} permissions={permissions} onConfirm={requestConfirm} onDownload={uploadAndDownload} onOpenForm={openForm} />} />}
    {preview && <SettlementPreviewDialog preview={preview} busy={busy} onClose={() => setPreview(null)} onGenerate={confirmGenerate} />}
    <ConfirmActionModal open={Boolean(confirm)} title={confirm?.label} message={confirm?.message} confirmLabel={confirm?.label} loading={busy} onCancel={() => setConfirm(null)} onConfirm={() => doAction(confirm.action, confirm.record, confirm.type, confirm.payload || {})} />
  </LogisticsShell>;
}

function DashboardView({ dashboard, monthlyRows, recentAdvances, loading, error, onOpen, onViewExpense, onViewSettlement }) {
  const expense = field(dashboard, "expenseSummary") || {};
  const advance = field(dashboard, "advanceSummary") || {};
  const settlement = field(dashboard, "settlementSummary") || {};
  const approvals = field(dashboard, "pendingApprovals") || {};
  const currency = field(dashboard, "currencyCode") || "INR";
  const metrics = [
    ["Total trip expenses", "totalAmount", expense, true], ["Pending expense claims", "pendingExpensesCount", approvals], ["Approved expenses", "approvedAmount", expense, true], ["Rejected expenses", "rejectedAmount", expense, true],
    ["Advances requested", "totalRequests", advance], ["Advances issued", "totalIssuedAmount", advance, true], ["Available advance balance", "totalUnadjustedBalance", advance, true], ["Settlements pending", "pendingSettlementsCount", approvals],
    ["Total settlements", "totalSettlements", settlement], ["Settlements closed", "closedSettlements", settlement], ["Driver payables", "totalNetPayable", settlement, true], ["Driver recoverables", "totalNetRecoverable", settlement, true],
  ];
  const categories = field(expense, "byCategory") || [];
  const recentExpenses = field(dashboard, "recentExpenses") || [];
  const recentSettlements = field(dashboard, "recentSettlements") || [];
  const pendingRows = recentExpenses.filter((item) => /pending|submitted|review/i.test(String(field(item, "approvalStatus") || "")));
  const monthlyKeys = monthlyRows[0] ? Object.keys(monthlyRows[0]) : [];
  const periodKey = monthlyKeys.find((key) => /month|period|date/i.test(key)) || monthlyKeys.find((key) => typeof monthlyRows[0][key] === "string");
  const amountKey = monthlyKeys.find((key) => /expense|amount|total/i.test(key) && typeof monthlyRows[0][key] === "number");
  return <>
    {error && <div className="es-error" role="alert">{error}</div>}
    {!dashboard && !loading && <div className="es-muted logistics-card">No dashboard response data was returned by the API.</div>}
    <div className="es-kpi-grid">{metrics.map(([label, key, source, isMoney]) => <article className="logistics-card es-kpi" key={key}><span>{label}</span><strong>{loading && !dashboard ? "Loading…" : isMoney ? money(field(source, key), currency) : format(key, field(source, key), currency)}</strong></article>)}</div>
    <div className="es-dashboard-grid">
      <section className="logistics-card es-chart-card"><h2>Monthly expense trend</h2>{loading && !monthlyRows.length ? <div className="es-chart-empty">Loading monthly data…</div> : monthlyRows.length && periodKey && amountKey ? <ResponsiveContainer width="100%" height={260}><BarChart data={monthlyRows}><CartesianGrid strokeDasharray="3 3" /><XAxis dataKey={periodKey} /><YAxis /><Tooltip formatter={(value) => money(value, currency)} /><Legend /><Bar dataKey={amountKey} name="Expenses" fill="#078574" radius={[5, 5, 0, 0]} /></BarChart></ResponsiveContainer> : <div className="es-chart-empty">Monthly data is not available in the API response.</div>}</section>
      <section className="logistics-card es-chart-card"><h2>Expense category breakdown</h2>{categories.length ? <ResponsiveContainer width="100%" height={260}><PieChart><Pie data={categories} dataKey={field(categories[0], "totalAmount") !== undefined ? "totalAmount" : "baseAmount"} nameKey="categoryName" cx="50%" cy="48%" outerRadius={86} label>{categories.map((item, index) => <Cell key={field(item, "categoryId") ?? index} fill={COLORS[index % COLORS.length]} />)}</Pie><Tooltip formatter={(value) => money(value, currency)} /><Legend /></PieChart></ResponsiveContainer> : <div className="es-chart-empty">No category totals returned.</div>}</section>
      <section className="logistics-card"><header className="logistics-card-header"><h2 className="logistics-card-title">Pending approval queue</h2><button className="logistics-btn logistics-btn-sm" type="button" onClick={() => onOpen("expenses")}>View expenses</button></header><MiniTable rows={pendingRows} fields={[["expenseNumber", "Expense"], ["driverName", "Driver"], ["approvalStatus", "Status"], ["totalAmount", "Total"]]} onView={onViewExpense} currency={currency} /></section>
      <section className="logistics-card"><header className="logistics-card-header"><h2 className="logistics-card-title">Recent expenses</h2><button className="logistics-btn logistics-btn-sm" type="button" onClick={() => onOpen("expenses")}>All expenses</button></header><MiniTable rows={recentExpenses} fields={[["expenseNumber", "Expense"], ["expenseDate", "Date"], ["tripNumber", "Trip"], ["driverName", "Driver"], ["totalAmount", "Total"]]} onView={onViewExpense} currency={currency} /></section>
      <section className="logistics-card"><header className="logistics-card-header"><h2 className="logistics-card-title">Recent advances</h2><button className="logistics-btn logistics-btn-sm" type="button" onClick={() => onOpen("advances")}>All advances</button></header><MiniTable rows={recentAdvances} fields={[["advanceNumber", "Advance"], ["advanceDate", "Date"], ["driverName", "Driver"], ["requestedAmount", "Requested"], ["status", "Status"]]} currency={currency} /></section>
      <section className="logistics-card"><header className="logistics-card-header"><h2 className="logistics-card-title">Recent settlements</h2><button className="logistics-btn logistics-btn-sm" type="button" onClick={() => onOpen("settlements")}>All settlements</button></header><MiniTable rows={recentSettlements} fields={[["settlementNumber", "Settlement"], ["driverName", "Driver"], ["netPayable", "Payable"], ["netRecoverable", "Recoverable"], ["settlementStatus", "Status"]]} onView={onViewSettlement} currency={currency} /></section>
      <section className="logistics-card es-balance-card"><h2>Driver payable / recoverable balances</h2><MiniTable rows={field(dashboard, "driverPayableRecoverableSummary") || []} fields={[["driverName", "Driver"], ["outstandingPayable", "Payable"], ["outstandingRecoverable", "Recoverable"], ["availableAdvanceBalance", "Advance balance"]]} currency={currency} /></section>
      <section className="logistics-card es-chart-card"><h2>Monthly expense summary</h2><DynamicTable rows={monthlyRows} currency={currency} loading={loading} /></section>
    </div>
  </>;
}

function MiniTable({ rows = [], fields, onView, currency = "INR" }) {
  if (!rows.length) return <div className="es-chart-empty">No API records returned.</div>;
  return <div className="es-mini-table-wrap"><table className="es-mini-table"><thead><tr>{fields.map(([key, label]) => <th key={key}>{label}</th>)}{onView && <th>Details</th>}</tr></thead><tbody>{rows.slice(0, 7).map((row, index) => <tr key={field(row, "id") ?? index}>{fields.map(([key]) => <td key={key}>{/status$/i.test(key) ? <LogisticsStatusBadge status={field(row, key)} /> : format(key, field(row, key), currency)}</td>)}{onView && <td><button className="logistics-btn logistics-btn-sm" type="button" onClick={() => onView(row)}><FaEye /> View</button></td>}</tr>)}</tbody></table></div>;
}

function DynamicTable({ rows = [], currency = "INR", loading = false }) {
  if (loading) return <div className="es-chart-empty">Loading report data…</div>;
  if (!rows.length) return <div className="es-chart-empty">No monthly summary records returned.</div>;
  const columns = Object.keys(rows[0]).filter((key) => typeof rows[0][key] !== "object");
  return <div className="es-mini-table-wrap"><table className="es-mini-table"><thead><tr>{columns.map((key) => <th key={key}>{key.replace(/([A-Z])/g, " $1")}</th>)}</tr></thead><tbody>{rows.slice(0, 8).map((row, index) => <tr key={field(row, "id") ?? index}>{columns.map((key) => <td key={key}>{format(key, field(row, key), currency)}</td>)}</tr>)}</tbody></table></div>;
}

function RowActions({ tab, record, permissions, busy, onAction, onConfirm, onApproveAdvance, onToggle, onIssue, onReceipt, onStatement }) {
  const status = String(field(record, "approvalStatus") || field(record, "settlementStatus") || field(record, "paymentStatus") || field(record, "status") || "").toLowerCase().replace(/[_-]/g, " ");
  const buttons = [];
  const actionButton = (label, action, allowed, confirm = true) => { if (allowed) buttons.push(<button className="logistics-btn logistics-btn-sm" key={action} type="button" disabled={busy} onClick={() => confirm ? onConfirm(action, record, tab) : onAction(action, record, tab)}>{label}</button>); };
  if (tab === "categories") {
    if (permissions.canEdit) buttons.push(<button className="logistics-btn logistics-btn-sm" key="toggle" type="button" disabled={busy} onClick={onToggle}>{field(record, "isActive") ? "Deactivate" : "Activate"}</button>);
  } else if (tab === "expenses") {
    if (["draft", "rejected"].includes(status)) actionButton("Submit", "submit", permissions.canEdit);
    if (["pending", "submitted", "pending approval"].includes(status)) { actionButton("Approve", "approve", permissions.canApprove); actionButton("Reject", "reject", permissions.canReject); }
    if (permissions.canDownload && field(record, "receiptDocumentId")) buttons.push(<button className="logistics-btn logistics-btn-sm" key="receipt" type="button" onClick={onReceipt}><FaDownload /> Receipt</button>);
  } else if (tab === "advances") {
    if (["requested", "pending", "submitted", "pending approval"].includes(status)) {
      if (permissions.canApprove) buttons.push(<button className="logistics-btn logistics-btn-sm" key="approve" type="button" disabled={busy} onClick={onApproveAdvance}>Approve</button>);
      actionButton("Reject", "reject", permissions.canReject);
    }
    if (status === "approved" && permissions.canClose && Number(field(record, "issuedAmount") || 0) < Number(field(record, "approvedAmount") || 0)) buttons.push(<button className="logistics-btn logistics-btn-sm" key="issue" type="button" disabled={busy} onClick={onIssue}>Issue</button>);
  } else if (tab === "adjustments") {
    if (!status.includes("revers") && permissions.canClose) actionButton("Reverse", "reverse", permissions.canClose);
  } else if (tab === "settlements") {
    if (status === "draft" && permissions.canEdit) buttons.push(<span key="edit">Edit via row action</span>);
    if (["draft", "rejected"].includes(status)) actionButton("Submit", "submit", permissions.canEdit);
    if (["pending", "submitted", "pending approval"].includes(status)) { actionButton("Approve", "approve", permissions.canApprove); actionButton("Reject", "reject", permissions.canReject); }
    if (["approved", "open"].includes(status)) actionButton("Close", "close", permissions.canClose);
    if (permissions.canDownload) buttons.push(<button className="logistics-btn logistics-btn-sm" key="statement" type="button" onClick={() => onStatement(true)}><FaFilePdf /> Statement</button>);
  } else if (tab === "payments" && !status.includes("revers") && permissions.canClose) actionButton("Reverse", "reverse", permissions.canClose);
  return buttons;
}

function DetailActions({ detail, permissions, onConfirm, onDownload, onOpenForm }) {
  const type = detail.type;
  const record = detail.data;
  const status = String(field(record, "approvalStatus") || field(record, "settlementStatus") || field(record, "status") || "").toLowerCase().replace(/[_-]/g, " ");
  return <>
    {type === "expenses" && ["draft", "rejected"].includes(status) && permissions.canEdit && <button className="logistics-btn" type="button" onClick={() => onConfirm("submit", record, type)}>Submit</button>}
    {type === "expenses" && ["pending", "submitted", "pending approval"].includes(status) && permissions.canApprove && <button className="logistics-btn logistics-btn-primary" type="button" onClick={() => onConfirm("approve", record, type)}>Approve</button>}
    {type === "expenses" && ["pending", "submitted", "pending approval"].includes(status) && permissions.canReject && <button className="logistics-btn logistics-btn-danger" type="button" onClick={() => onConfirm("reject", record, type)}>Reject</button>}
    {type === "expenses" && permissions.canDownload && field(record, "receiptDocumentId") && <button className="logistics-btn" type="button" onClick={() => onDownload(record)}><FaDownload /> Receipt</button>}
    {type === "advances" && ["requested", "pending", "submitted", "pending approval"].includes(status) && permissions.canReject && <button className="logistics-btn logistics-btn-danger" type="button" onClick={() => onConfirm("reject", record, type)}>Reject</button>}
    {type === "advances" && status === "approved" && permissions.canClose && <button className="logistics-btn logistics-btn-primary" type="button" onClick={() => onOpenForm("issue", record)}>Issue</button>}
    {type === "settlements" && ["draft", "rejected"].includes(status) && permissions.canEdit && <button className="logistics-btn" type="button" onClick={() => onConfirm("submit", record, type)}>Submit</button>}
    {type === "settlements" && ["pending", "submitted", "pending approval"].includes(status) && permissions.canApprove && <button className="logistics-btn logistics-btn-primary" type="button" onClick={() => onConfirm("approve", record, type)}>Approve</button>}
    {type === "settlements" && ["pending", "submitted", "pending approval"].includes(status) && permissions.canReject && <button className="logistics-btn logistics-btn-danger" type="button" onClick={() => onConfirm("reject", record, type)}>Reject</button>}
    {type === "settlements" && ["approved", "open"].includes(status) && permissions.canClose && <button className="logistics-btn logistics-btn-primary" type="button" onClick={() => onConfirm("close", record, type)}>Close settlement</button>}
    {type === "payments" && permissions.canClose && !status.includes("revers") && <button className="logistics-btn logistics-btn-danger" type="button" onClick={() => onConfirm("reverse", record, type)}>Reverse payment</button>}
  </>;
}

function SettlementPreviewDialog({ preview, busy, onClose, onGenerate }) {
  const { backdropProps, containerProps, requestClose } = useModalBehavior({
    open: Boolean(preview?.data),
    busy,
    trackFormDirty: false,
    onClose,
  });
  const flatten = (value, prefix = "") => {
    if (value === null || value === undefined || ["string", "number", "boolean"].includes(typeof value)) return [[prefix || "Result", value]];
    if (Array.isArray(value)) return value.flatMap((item, index) => flatten(item, `${prefix} ${index + 1}`.trim()));
    return Object.entries(value).flatMap(([key, nested]) => flatten(nested, prefix ? `${prefix} / ${key}` : key));
  };
  const fields = flatten(preview.data).filter(([, value]) => value !== null && typeof value !== "object");
  return <div className="logistics-modal-backdrop es-modal-layer" role="presentation" {...backdropProps}><section {...containerProps} className="logistics-modal es-preview-modal" role="dialog" aria-modal="true"><header className="logistics-modal-header"><h2 className="logistics-card-title">Settlement calculation preview</h2><button className="logistics-btn logistics-btn-sm" type="button" onClick={requestClose} disabled={busy}>Close</button></header><div className="logistics-modal-body"><p className="es-muted">All amounts below are returned by the settlement preview API. The frontend does not recalculate the result.</p>{fields.length ? <dl className="es-detail-grid">{fields.map(([key, value]) => <div key={key}><dt>{key.replace(/([A-Z])/g, " $1")}</dt><dd>{format(key, value, field(preview.data, "currencyCode") || "INR")}</dd></div>)}</dl> : <pre>{JSON.stringify(preview.data, null, 2)}</pre>}</div><footer className="logistics-modal-footer"><button className="logistics-btn" type="button" onClick={requestClose} disabled={busy}>Cancel</button><button className="logistics-btn logistics-btn-primary" type="button" onClick={onGenerate} disabled={busy}>{busy ? "Generating…" : "Confirm and Generate"}</button></footer></section></div>;
}

export default ExpensesSettlementsPage;
