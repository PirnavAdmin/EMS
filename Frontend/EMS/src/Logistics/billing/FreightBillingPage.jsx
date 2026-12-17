import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  Bar, BarChart, CartesianGrid, Cell, Legend, Pie, PieChart, ResponsiveContainer,
  Tooltip, XAxis, YAxis,
} from "recharts";
import {
  FaBalanceScale, FaChartLine, FaChevronLeft, FaChevronRight, FaCreditCard,
  FaDownload, FaEdit, FaEye, FaFileAlt, FaFileExcel, FaFileInvoiceDollar,
  FaFilePdf, FaFilter, FaMoneyBillWave, FaPlus, FaReceipt, FaSyncAlt,
  FaTrash, FaTruck, FaWallet,
} from "react-icons/fa";
import { TableSkeleton } from "../../components/Skeletons";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsShell from "../components/LogisticsShell";
import LogisticsTabs from "../components/LogisticsTabs";
import ConfirmActionModal from "../components/ConfirmActionModal";
import useLogisticsPermissions from "../hooks/useLogisticsPermissions";
import useModalBehavior from "../hooks/useModalBehavior";
import logisticsBillingService from "../services/logisticsBillingService";
import logisticsMastersService from "../services/logisticsMastersService";
import { downloadReportBlob } from "../logisticsReportExports";
import "./freightBilling.css";

const MODULE_ID = 1011;
const MODULE_NAME = "Freight & Billing";
const dayKey = (date = new Date()) => date.toISOString().slice(0, 10);
const blankFilters = () => ({
  FromDate: `${new Date().getFullYear()}-01-01`,
  ToDate: dayKey(),
  Page: 1,
  PageSize: 20,
  SortBy: "",
  SortOrder: "desc",
});

const TABS = [
  { key: "dashboard", label: "Dashboard", icon: FaChartLine },
  { key: "invoices", label: "Customer Invoices", icon: FaFileInvoiceDollar },
  { key: "customerPayments", label: "Payment Receipts", icon: FaReceipt },
  { key: "transporterBills", label: "Transporter Bills", icon: FaTruck },
  { key: "transporterPayments", label: "Transporter Payments", icon: FaCreditCard },
  { key: "notes", label: "Credit / Debit Notes", icon: FaFileAlt },
  { key: "receivables", label: "Receivables", icon: FaWallet },
  { key: "payables", label: "Payables", icon: FaMoneyBillWave },
  { key: "reports", label: "Billing Reports", icon: FaBalanceScale },
  { key: "tax", label: "Tax Summary", icon: FaFilter },
];

const CHART_COLORS = ["#168c78", "#1783bd", "#e49a29", "#875ad0", "#de5960"];

const TABLE_CONFIG = {
  invoices: { title: "Customer Invoices", list: "invoices", create: "invoice", fields: ["invoiceNumber", "invoiceDate", "customerName", "shipmentNumber", "tripNumber", "dueDate", "taxableAmount", "totalTax", "grandTotal", "paidAmount", "outstandingAmount", "invoiceStatus", "paymentStatus"] },
  customerPayments: { title: "Payment Receipts", list: "customerPayments", create: "customerPayment", fields: ["receiptNumber", "customerName", "paymentDate", "paymentMethod", "transactionReference", "amountReceived", "allocatedAmount", "unallocatedAmount", "paymentStatus"] },
  transporterBills: { title: "Transporter Bills", list: "transporterBills", create: "transporterBill", fields: ["billNumber", "transporterName", "vehicleNumber", "driverName", "tripNumber", "lrNumber", "billDate", "dueDate", "freightAmount", "totalPayable", "paidAmount", "outstandingAmount", "billStatus"] },
  transporterPayments: { title: "Transporter Payments", list: "transporterPayments", create: "transporterPayment", fields: ["paymentNumber", "transporterName", "paymentDate", "paymentMethod", "transactionReference", "amountPaid", "allocatedAmount", "unallocatedAmount", "paymentStatus"] },
  receivables: { title: "Outstanding Receivables", list: "receivables", fields: ["customerName", "invoiceNumber", "invoiceDate", "dueDate", "invoiceAmount", "paidAmount", "outstandingAmount", "daysOverdue", "ageingCategory"] },
  payables: { title: "Outstanding Payables", list: "payables", fields: ["transporterName", "billNumber", "billDate", "dueDate", "totalPayable", "paidAmount", "outstandingAmount", "daysOverdue", "ageingCategory"] },
};

const DYNAMIC_REPORTS = {
  customerWise: ["Customer billing", "customerWise"],
  monthly: ["Monthly billing", "monthly"],
  invoiceRegister: ["Invoice register", "invoiceRegister"],
  collection: ["Payment collection", "collection"],
  outstanding: ["Outstanding report", "outstanding"],
  overdue: ["Overdue report", "overdue"],
  transporterBills: ["Transporter bills", "transporterBills"],
  transporterPayments: ["Transporter payments", "transporterPayments"],
  gst: ["GST report", "gst"],
  creditDebitNotes: ["Credit / debit notes", "creditDebitNotes"],
  shipmentRevenue: ["Shipment revenue", "shipmentRevenue"],
  tripRevenue: ["Trip revenue", "tripRevenue"],
};

const CREATE_INVOICE_ITEM = () => ({ description: "", chargeType: "FREIGHT", quantity: 1, unit: "TRIP", rate: 0, taxRate: 0 });
const toApiDateTime = (value) => value ? `${value}T00:00:00.000Z` : null;

const apiErrorMessage = (error, fallback = "The request failed.") => {
  const body = error?.response?.data;
  const validationErrors = body?.errors && typeof body.errors === "object"
    ? Object.values(body.errors).flat().filter(Boolean).join(" ")
    : "";
  return body?.message || body?.detail || body?.title || validationErrors || error?.message || fallback;
};

const unwrap = (response) => {
  const body = response?.data ?? response;
  if (body?.success === false) throw new Error(body.message || "Billing request failed.");
  return body?.data ?? body ?? null;
};

const normalizeList = (response) => {
  const body = response?.data ?? response;
  if (body?.success === false) throw new Error(body.message || "Billing list request failed.");
  const records = Array.isArray(body) ? body : body?.data ?? body?.items ?? body?.Items ?? [];
  return {
    rows: Array.isArray(records) ? records : [],
    pagination: body?.pagination ?? body?.Pagination ?? null,
  };
};

const val = (record, key) => {
  if (!record) return undefined;
  if (record[key] !== undefined) return record[key];
  const pascal = key.charAt(0).toUpperCase() + key.slice(1);
  if (record[pascal] !== undefined) return record[pascal];
  const match = Object.keys(record).find((candidate) => candidate.toLowerCase() === key.toLowerCase());
  return match ? record[match] : undefined;
};

const money = (amount, currency = "INR") => new Intl.NumberFormat("en-IN", {
  style: "currency", currency: /^[A-Z]{3}$/.test(String(currency || "")) ? currency : "INR", maximumFractionDigits: 2,
}).format(Number(amount || 0));

const isDateField = (key) => /date|at$/i.test(key);
const isMoneyField = (key) => /(amount|total|paid|outstanding|tax|taxable|freight|payable|collected|billed|revenue|expense|discount|subtotal|cgst|sgst|igst|profit|rate)$/i.test(key);
const formatValue = (key, value, currencyCode = "INR") => {
  if (value === undefined || value === null || value === "") return "—";
  if (isDateField(key)) {
    const date = new Date(value);
    return Number.isNaN(date.getTime()) ? String(value) : date.toLocaleDateString("en-IN", { day: "2-digit", month: "short", year: "numeric" });
  }
  if (isMoneyField(key) && typeof value === "number") return money(value, currencyCode);
  if (typeof value === "boolean") return value ? "Yes" : "No";
  if (typeof value === "object") return JSON.stringify(value);
  return String(value);
};

function Dashboard({ summary, trend, paymentStatus, customers, transporters, ageing, currencyCode, loading, error }) {
  const cards = [
    ["Total Customer Invoices", "totalInvoices", FaFileInvoiceDollar], ["Total Invoice Amount", "totalInvoiceValue", FaMoneyBillWave],
    ["Paid Amount", "paidAmount", FaReceipt], ["Outstanding Receivables", "outstandingAmount", FaWallet],
    ["Overdue Amount", "overdueAmount", FaCreditCard], ["Transporter Bills", "totalTransporterBills", FaTruck],
    ["Transporter Payable", "totalTransporterPayable", FaMoneyBillWave], ["Pending Transporter Payments", "pendingTransporterPayments", FaCreditCard],
    ["Tax Collected", "totalTaxAmount", FaBalanceScale],
  ];
  return (
    <>
      {error && <div className="fb-inline-error" role="alert">{error}</div>}
      <div className="fb-kpi-grid fb-kpi-grid-3">{cards.map(([label, key, Icon]) => <article className="fb-kpi logistics-card" key={key}><span className="fb-kpi-icon">{React.createElement(Icon)}</span><span className="fb-kpi-label">{label}</span><strong>{loading && !summary ? "…" : formatValue(key, val(summary, key), currencyCode)}</strong><small>{summary ? "Billing dashboard" : "No billing data"}</small></article>)}</div>
      <div className="fb-chart-grid">
        <section className="logistics-card fb-chart-card"><h3>Monthly billing and collections</h3>{trend.length ? <ResponsiveContainer width="100%" height={250}><BarChart data={trend}><CartesianGrid strokeDasharray="3 3" /><XAxis dataKey="period" /><YAxis /><Tooltip formatter={(value) => money(value, currencyCode)} /><Legend /><Bar dataKey="totalBilled" name="Billed" fill="#148a77" /><Bar dataKey="totalCollected" name="Collected" fill="#2588bd" /></BarChart></ResponsiveContainer> : <div className="fb-chart-empty">{loading ? "Loading billing trend…" : "No monthly billing data."}</div>}</section>
        <section className="logistics-card fb-chart-card"><h3>Invoice payment status</h3>{paymentStatus.length ? <ResponsiveContainer width="100%" height={250}><PieChart><Pie data={paymentStatus} dataKey="invoiceCount" nameKey="paymentStatus" cx="50%" cy="48%" outerRadius={82} label>{paymentStatus.map((entry, index) => <Cell key={val(entry, "paymentStatus") || index} fill={CHART_COLORS[index % CHART_COLORS.length]} />)}</Pie><Tooltip /><Legend /></PieChart></ResponsiveContainer> : <div className="fb-chart-empty">{loading ? "Loading payment status…" : "No payment status data."}</div>}</section>
        <section className="logistics-card fb-chart-card"><h3>Customer billing</h3><SummaryTable rows={customers} nameKey="customerName" valueKey="totalBilled" currencyCode={currencyCode} loading={loading} /></section>
        <section className="logistics-card fb-chart-card"><h3>Transporter payable</h3><SummaryTable rows={transporters} nameKey="transporterName" valueKey="totalPayable" currencyCode={currencyCode} loading={loading} /></section>
        <section className="logistics-card fb-chart-card"><h3>Receivables ageing</h3>{ageing ? <div className="fb-ageing-grid">{[["Not Due", "notDue"], ["0–30 days", "bucket0To30Days"], ["31–60 days", "bucket31To60Days"], ["61–90 days", "bucket61To90Days"], ["Above 90 days", "bucketAbove90Days"]].map(([label, key]) => <div key={key}><span>{label}</span><b>{money(val(ageing, key), currencyCode)}</b></div>)}</div> : <div className="fb-chart-empty">{loading ? "Loading ageing…" : "No ageing data."}</div>}</section>
      </div>
    </>
  );
}

function SummaryTable({ rows, nameKey, valueKey, currencyCode, loading }) {
  if (loading && !rows.length) return <div className="fb-chart-empty">Loading…</div>;
  if (!rows.length) return <div className="fb-chart-empty">No summary data.</div>;
  return <div className="fb-summary-list">{rows.slice(0, 6).map((row, index) => <div key={val(row, "id") ?? val(row, nameKey) ?? index}><span>{val(row, nameKey) || "—"}</span><b>{money(val(row, valueKey), currencyCode)}</b></div>)}</div>;
}

function BillingFilters({ filters, onChange, onApply, onReset, loading, options }) {
  return (
    <section className="logistics-card fb-filter-card">
      <div className="fb-section-heading"><div><h2>Billing filters</h2><p>Date, status, branch, and customer filters supported by the billing API.</p></div><div className="fb-filter-actions"><button type="button" className="logistics-btn" onClick={onReset} disabled={loading}>Reset</button><button type="button" className="logistics-btn logistics-btn-primary" onClick={onApply} disabled={loading}><FaFilter /> Apply</button></div></div>
      <div className="fb-filters">
        <label className="logistics-field">From date<input className="logistics-input" type="date" value={filters.FromDate || ""} onChange={(e) => onChange("FromDate", e.target.value)} /></label>
        <label className="logistics-field">To date<input className="logistics-input" type="date" value={filters.ToDate || ""} onChange={(e) => onChange("ToDate", e.target.value)} /></label>
        <label className="logistics-field">Financial year<input className="logistics-input" value={filters.FinancialYear || ""} placeholder="e.g. 2026-27" onChange={(e) => onChange("FinancialYear", e.target.value)} /></label>
        <SelectField label="Branch" value={filters.BranchId || ""} options={options.branches} onChange={(v) => onChange("BranchId", v)} />
        <SelectField label="Customer" value={filters.CustomerId || ""} options={options.customers} onChange={(v) => onChange("CustomerId", v)} />
        <SelectField label="Transporter" value={filters.TransporterId || ""} options={options.transporters} onChange={(v) => onChange("TransporterId", v)} />
        <label className="logistics-field">Invoice status<input className="logistics-input" value={filters.Status || ""} onChange={(e) => onChange("Status", e.target.value)} /></label>
        <label className="logistics-field">Payment status<input className="logistics-input" value={filters.PaymentStatus || ""} onChange={(e) => onChange("PaymentStatus", e.target.value)} /></label>
      </div>
    </section>
  );
}

function SelectField({ label, value, options = [], onChange, required = false }) {
  const idKey = label.toLowerCase() === "customer" ? "customerId" : label.toLowerCase() === "transporter" ? "transporterId" : label.toLowerCase() === "branch" ? "branchId" : "id";
  return <label className="logistics-field">{label}<select className="logistics-select" value={value} required={required} onChange={(e) => onChange(e.target.value)}><option value="">{required ? `Select ${label.toLowerCase()}` : `All ${label.toLowerCase()}s`}</option>{options.map((item) => { const id = val(item, idKey) ?? val(item, "id"); return <option key={id} value={id}>{val(item, "name") || val(item, "customerName") || val(item, "transporterName") || val(item, "branchName") || val(item, "code") || id}</option>; })}</select></label>;
}

function DataTable({ rows, fields, loading, error, onRetry, onView, onEdit, onDelete, onWorkflow, workflowTab, onDownload, perms, pagination, onPageChange, emptyText }) {
  return <>
    {error && <div className="fb-inline-error" role="alert">{error}<button type="button" onClick={onRetry}>Retry</button></div>}
    {loading ? <TableSkeleton rows={6} columns={Math.max(5, fields.length + 1)} /> : <div className="logistics-table-wrap"><table className="logistics-table"><thead><tr>{fields.map(([key, label]) => <th key={key}>{label}</th>)}<th>Actions</th></tr></thead><tbody>
      {rows.length ? rows.map((row, index) => <tr key={val(row, "id") ?? val(row, "invoiceId") ?? val(row, "paymentId") ?? index}>{fields.map(([key]) => <td key={key}>{formatValue(key, val(row, key), val(row, "currency") || "INR")}</td>)}<td><div className="fb-row-actions">{onView && <button type="button" title="View details" onClick={() => onView(row)}><FaEye /></button>}{onEdit && perms.canEdit && <button type="button" title="Edit draft" onClick={() => onEdit(row)}><FaEdit /></button>}{onDelete && perms.canDelete && <button type="button" title="Delete draft" onClick={() => onDelete(row)}><FaTrash /></button>}{onWorkflow && <WorkflowButtons row={row} perms={perms} onAction={onWorkflow} activeTab={workflowTab} />}{onDownload && perms.canDownload && <button type="button" title="Download" onClick={() => onDownload(row)}><FaDownload /></button>}</div></td></tr>) : <tr><td colSpan={fields.length + 1}><EmptyState message={emptyText || "No records found."} /></td></tr>}
    </tbody></table></div>}
    {pagination && <div className="fb-register-footer"><span>Page {pagination.page ?? pagination.Page ?? 1} of {pagination.totalPages ?? pagination.TotalPages ?? 1} · {pagination.totalRecords ?? pagination.TotalRecords ?? 0} records</span><button className="logistics-btn logistics-btn-sm" disabled={loading || Number(pagination.page ?? pagination.Page ?? 1) <= 1} onClick={() => onPageChange(Math.max(1, Number(pagination.page ?? pagination.Page ?? 1) - 1))} type="button"><FaChevronLeft /> Previous</button><button className="logistics-btn logistics-btn-sm" disabled={loading || Number(pagination.page ?? pagination.Page ?? 1) >= Number(pagination.totalPages ?? pagination.TotalPages ?? 1)} onClick={() => onPageChange(Number(pagination.page ?? pagination.Page ?? 1) + 1)} type="button">Next <FaChevronRight /></button></div>}
  </>;
}

function WorkflowButtons({ row, perms, onAction, activeTab }) {
  const status = String(val(row, "invoiceStatus") || val(row, "billStatus") || val(row, "noteStatus") || val(row, "paymentStatus") || val(row, "workflowStatus") || val(row, "status") || "").toLowerCase();
  const actions = [];
  if (["customerPayments", "transporterPayments"].includes(activeTab)) {
    if (!status.includes("revers") && !status.includes("cancel")) actions.push(["allocate", "Allocate", perms.canEdit], ["reverse", "Reverse", perms.canClose]);
    return actions.filter(([, , allowed]) => allowed).map(([action, label]) => <button type="button" key={action} className="fb-row-action-text" onClick={() => onAction(row, action)}>{label}</button>);
  }
  if (["draft", "rejected"].includes(status)) actions.push(["submit", "Submit", perms.canEdit]);
  if (["submitted", "pending approval", "pendingapproval"].includes(status)) {
    actions.push(["approve", "Approve", perms.canApprove]);
    if (activeTab !== "notes") actions.push(["reject", "Reject", perms.canReject]);
  }
  if (["approved", "ready to post", "readytopost"].includes(status)) actions.push(["post", "Post", perms.canClose || perms.canApprove]);
  if (activeTab !== "notes" && !["posted", "cancelled", "canceled"].includes(status) && status) actions.push(["cancel", "Cancel", perms.canClose]);
  return actions.filter(([, , allowed]) => allowed).map(([action, label]) => <button type="button" key={action} className="fb-row-action-text" onClick={() => onAction(row, action)}>{label}</button>);
}

function BillingFormModal({ formType, record, lookups, onClose, onSubmit, busy }) {
  const [form, setForm] = useState(() => makeForm(formType, record));
  const [formError, setFormError] = useState("");
  const set = (key, value) => setForm((current) => ({ ...current, [key]: value }));
  const updateLine = (index, key, value) => setForm((current) => ({ ...current, items: current.items.map((item, i) => i === index ? { ...item, [key]: value } : item) }));
  const updateAlloc = (index, key, value) => setForm((current) => ({ ...current, allocations: current.allocations.map((item, i) => i === index ? { ...item, [key]: value } : item) }));

  const submit = async (event) => {
    event.preventDefault();
    setFormError("");
    if (formType === "invoice" && !form.items.some((item) => item.description.trim())) { setFormError("Add at least one invoice line with a description."); return; }
    try { await onSubmit(form); } catch (error) { setFormError(apiErrorMessage(error)); }
  };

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

  const commonInput = (label, key, type = "text", required = false) => <label className="logistics-field" key={key}>{label}<input className="logistics-input" type={type} value={form[key] ?? ""} required={required} onChange={(e) => set(key, e.target.value)} /></label>;
  const branchField = <SelectField label="Branch" key="branchId" value={form.branchId || ""} options={lookups.branches} onChange={(value) => set("branchId", value)} />;
  const customerField = <SelectField label="Customer" key="customerId" value={form.customerId || ""} options={lookups.customers} required onChange={(value) => set("customerId", value)} />;
  const transporterField = <SelectField label="Transporter" key="transporterId" value={form.transporterId || ""} options={lookups.transporters} required onChange={(value) => set("transporterId", value)} />;
  const idInput = (label, key) => commonInput(label, key, "number");
  let fields = [];
  if (formType === "invoice") fields = [customerField, branchField, commonInput("Invoice date", "invoiceDate", "date", true), commonInput("Due date", "dueDate", "date", true), commonInput("Billing address", "billingAddress"), commonInput("Customer GSTIN", "gstin"), commonInput("Company GSTIN", "companyGstin"), commonInput("GST supply type", "gstSupplyType"), idInput("Shipment ID", "shipmentId"), idInput("Trip ID", "tripId"), idInput("Booking ID", "bookingId"), commonInput("LR number", "lrNumber"), commonInput("Purchase order", "purchaseOrderNumber"), commonInput("Payment terms", "paymentTerms"), commonInput("Discount amount", "discountAmount", "number"), commonInput("Remarks", "remarks")];
  if (formType === "customerPayment") fields = [customerField, branchField, commonInput("Payment date", "paymentDate", "date", true), commonInput("Payment method", "paymentMethod", "text", true), commonInput("Transaction reference", "transactionReference"), commonInput("Bank name", "bankName"), commonInput("Amount received", "amountReceived", "number", true), commonInput("Remarks", "remarks")];
  if (formType === "transporterBill") fields = [transporterField, branchField, idInput("Vehicle ID", "vehicleId"), idInput("Driver ID", "driverId"), idInput("Trip ID", "tripId"), idInput("Shipment ID", "shipmentId"), commonInput("LR number", "lrNumber"), commonInput("Bill date", "billDate", "date", true), commonInput("Due date", "dueDate", "date", true), commonInput("Freight amount", "freightAmount", "number", true), commonInput("Additional charges", "additionalCharges", "number"), commonInput("Deductions", "deductions", "number"), commonInput("Tax rate (%)", "taxRate", "number"), commonInput("Tax amount", "taxAmount", "number"), commonInput("Notes", "notes")];
  if (formType === "transporterPayment") fields = [transporterField, branchField, commonInput("Payment date", "paymentDate", "date", true), commonInput("Payment method", "paymentMethod", "text", true), commonInput("Transaction reference", "transactionReference"), commonInput("Bank name", "bankName"), commonInput("Amount paid", "amountPaid", "number", true), commonInput("Remarks", "remarks")];
  if (formType === "note") fields = [<label className="logistics-field" key="noteType">Note type<select className="logistics-select" value={form.noteType} onChange={(e) => set("noteType", e.target.value)}><option value="credit">Credit note</option><option value="debit">Debit note</option></select></label>, commonInput("Invoice ID", "invoiceId", "number", true), commonInput("Note date", "noteDate", "date", true), commonInput("Sub total", "subTotal", "number", true), commonInput("Tax rate (%)", "taxRate", "number"), commonInput("Reason", "reason", "text", true)];

  return (
    <>
      <div className="logistics-modal-backdrop" role="presentation" {...backdropProps}>
        <section {...containerProps} className="logistics-modal fb-form-modal" role="dialog" aria-modal="true" aria-labelledby="fb-form-title">
          <div className="logistics-modal-header">
            <div><span style={{ fontSize: "12px", color: "var(--text-muted, #64748b)" }}>Freight &amp; Billing</span><h2 id="fb-form-title" className="logistics-card-title" style={{ margin: "2px 0 0" }}>{record ? `Edit ${formType}` : `Create ${formType}`}</h2></div>
            <button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose} disabled={busy} aria-label="Close">Close</button>
          </div>
          <form onSubmit={submit}>
            <div className="logistics-modal-body">
              <div className="logistics-grid-2">{fields}</div>
              {formType === "invoice" && <div className="fb-line-items" style={{ marginTop: "16px" }}><div className="fb-line-heading"><h3>Invoice line items</h3><button type="button" className="logistics-btn logistics-btn-sm" onClick={() => setForm((current) => ({ ...current, items: [...current.items, CREATE_INVOICE_ITEM()] }))}><FaPlus /> Add item</button></div>{form.items.map((line, index) => <div className="fb-line-row" key={line.id || index}>{[["description", "Description", "text"], ["chargeType", "Charge type", "text"], ["quantity", "Quantity", "number"], ["unit", "Unit", "text"], ["rate", "Rate", "number"], ["taxRate", "Tax rate %", "number"]].map(([key, label, type]) => <label className="logistics-field" key={key}>{label}<input className="logistics-input" type={type} value={line[key] ?? ""} onChange={(e) => updateLine(index, key, e.target.value)} /></label>)}<button type="button" className="logistics-btn logistics-btn-sm" onClick={() => setForm((current) => ({ ...current, items: current.items.filter((_, i) => i !== index) }))} aria-label="Remove line item"><FaTrash /></button></div>)}</div>}
              {(formType === "customerPayment" || formType === "transporterPayment") && <div className="fb-line-items" style={{ marginTop: "16px" }}><div className="fb-line-heading"><h3>Allocations</h3><button type="button" className="logistics-btn logistics-btn-sm" onClick={() => setForm((current) => ({ ...current, allocations: [...current.allocations, formType === "customerPayment" ? { invoiceId: "", allocatedAmount: "", notes: "" } : { transporterBillId: "", allocatedAmount: "", notes: "" }] }))}><FaPlus /> Add allocation</button></div>{form.allocations.map((allocation, index) => <div className="fb-line-row" key={index}><label className="logistics-field">{formType === "customerPayment" ? "Invoice" : "Transporter bill"}<select className="logistics-select" value={formType === "customerPayment" ? allocation.invoiceId : allocation.transporterBillId} onChange={(e) => updateAlloc(index, formType === "customerPayment" ? "invoiceId" : "transporterBillId", e.target.value)}><option value="">Choose record</option>{(formType === "customerPayment" ? lookups.invoices : lookups.bills).map((item) => <option key={val(item, "id")} value={val(item, "id")}>{val(item, "invoiceNumber") || val(item, "billNumber") || val(item, "id")} - {val(item, "customerName") || val(item, "transporterName") || ""}</option>)}</select></label><label className="logistics-field">Allocated amount<input className="logistics-input" type="number" min="0" step="0.01" value={allocation.allocatedAmount} onChange={(e) => updateAlloc(index, "allocatedAmount", e.target.value)} /></label><label className="logistics-field">Notes<input className="logistics-input" value={allocation.notes || ""} onChange={(e) => updateAlloc(index, "notes", e.target.value)} /></label><button type="button" className="logistics-btn logistics-btn-sm" onClick={() => setForm((current) => ({ ...current, allocations: current.allocations.filter((_, i) => i !== index) }))}><FaTrash /></button></div>)}</div>}
              {formError && <p className="fb-form-error" role="alert">{formError}</p>}
            </div>
            <div className="logistics-modal-footer"><button type="button" className="logistics-btn" onClick={onClose} disabled={busy}>Cancel</button><button type="submit" className="logistics-btn logistics-btn-primary" disabled={busy}>{busy ? "Saving…" : "Save"}</button></div>
          </form>
        </section>
      </div>
      <ConfirmActionModal
        open={showDiscardConfirm}
        title="Discard unsaved changes?"
        message="You have unsaved edits in this billing form. Closing now will discard them."
        confirmLabel="Discard Changes"
        onConfirm={confirmDiscard}
        onCancel={cancelDiscard}
      />
    </>
  );
}

function makeForm(type, record) {
  const now = dayKey();
  if (type === "invoice") return {
    customerId: val(record, "customerId") || "", branchId: val(record, "branchId") || "", invoiceDate: val(record, "invoiceDate")?.slice(0, 10) || now, dueDate: val(record, "dueDate")?.slice(0, 10) || now,
    billingAddress: val(record, "billingAddress") || "", gstin: val(record, "gstin") || "", companyGstin: val(record, "companyGstin") || "", gstSupplyType: val(record, "gstSupplyType") || "", shipmentId: val(record, "shipmentId") || "", tripId: val(record, "tripId") || "", bookingId: val(record, "bookingId") || "", lrNumber: val(record, "lrNumber") || "", purchaseOrderNumber: val(record, "purchaseOrderNumber") || "", paymentTerms: val(record, "paymentTerms") || "", discountAmount: val(record, "discountAmount") || 0, currency: val(record, "currency") || "INR", remarks: val(record, "remarks") || "", submitImmediately: false,
    items: (val(record, "items") || []).map((item) => ({ ...item })) .concat(val(record, "items")?.length ? [] : [CREATE_INVOICE_ITEM()]),
  };
  if (type === "customerPayment") return { customerId: "", branchId: "", paymentDate: now, paymentMethod: "", transactionReference: "", bankName: "", amountReceived: "", remarks: "", saveAsDraft: true, allocations: [] };
  if (type === "transporterBill") return { transporterId: "", vehicleId: "", driverId: "", tripId: "", shipmentId: "", branchId: "", lrNumber: "", billDate: now, dueDate: now, freightAmount: 0, additionalCharges: 0, deductions: 0, taxRate: 0, taxAmount: 0, notes: "", submitImmediately: false };
  if (type === "transporterPayment") return { transporterId: "", branchId: "", paymentDate: now, paymentMethod: "", transactionReference: "", bankName: "", amountPaid: "", remarks: "", allocations: [] };
  return { noteType: "credit", invoiceId: "", noteDate: now, subTotal: "", taxRate: 0, reason: "", submitImmediately: false };
}

function DetailsModal({ data, title, onClose }) {
  const { backdropProps, containerProps, requestClose } = useModalBehavior({
    open: Boolean(data),
    trackFormDirty: false,
    onClose,
  });
  if (!data) return null;
  const fields = Object.entries(data).filter(([, value]) => value === null || ["string", "number", "boolean"].includes(typeof value));
  return <div className="logistics-modal-backdrop" role="presentation" {...backdropProps}><section {...containerProps} className="logistics-modal fb-details-modal" role="dialog" aria-modal="true"><div className="logistics-modal-header"><div><span style={{ fontSize: "12px", color: "var(--text-muted, #64748b)" }}>Freight &amp; Billing</span><h2 className="logistics-card-title" style={{ margin: "2px 0 0" }}>{title}</h2></div><button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose} aria-label="Close">Close</button></div><div className="logistics-modal-body"><dl className="fb-detail-grid">{fields.map(([key, value]) => <div key={key}><dt>{key.replace(/([A-Z])/g, " $1")}</dt><dd>{formatValue(key, value, val(data, "currency") || "INR")}</dd></div>)}</dl>{Array.isArray(val(data, "items")) && val(data, "items").length > 0 && <div className="fb-detail-items"><h3>Invoice items</h3>{val(data, "items").map((item, index) => <div key={val(item, "id") || index}>{val(item, "description")} · {val(item, "quantity")} × {money(val(item, "rate"))} · Tax {money(val(item, "taxAmount"))} · Total {money(val(item, "totalAmount"))}</div>)}</div>}</div><div className="logistics-modal-footer"><button type="button" className="logistics-btn" onClick={requestClose}>Close</button></div></section></div>;
}

function FreightBillingPage() {
  const perms = useLogisticsPermissions(MODULE_ID, MODULE_NAME);
  const [activeTab, setActiveTab] = useState("dashboard");
  const [filters, setFilters] = useState(blankFilters());
  const [appliedFilters, setAppliedFilters] = useState(blankFilters());
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState("");
  const [data, setData] = useState({ summary: null, trend: [], paymentStatus: [], customers: [], transporters: [], ageing: null, rows: [], pagination: null, tax: null, reportType: "monthly" });
  const [lookups, setLookups] = useState({ customers: [], transporters: [], branches: [], invoices: [], bills: [] });
  const [lookupErrors, setLookupErrors] = useState([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");
  const [modal, setModal] = useState(null);
  const [detail, setDetail] = useState(null);
  const [busy, setBusy] = useState(false);
  const busyRef = useRef(false);
  const [reportType, setReportType] = useState("monthly");
  const [viewType, setViewType] = useState("");

  const params = useMemo(() => ({
    ...appliedFilters,
    Page: page,
    PageSize: filters.PageSize || 20,
    Search: search || undefined,
  }), [appliedFilters, filters.PageSize, page, search]);

  const loadLookups = useCallback(async () => {
    const results = await Promise.allSettled([logisticsMastersService.getBranches()]);
    const failures = [];
    const listFrom = (result, label) => {
      if (result.status !== "fulfilled") { failures.push(`${label}: ${apiErrorMessage(result.reason)}`); return []; }
      try { return normalizeList(result.value).rows; }
      catch (error) { failures.push(`${label}: ${apiErrorMessage(error)}`); return []; }
    };
    setLookups((current) => ({ ...current, branches: listFrom(results[0], "Branches") }));
    setLookupErrors(failures);
  }, []);

  const loadDashboard = useCallback(async () => {
    setLoading(true);
    setError("");
    const results = await Promise.allSettled([
      logisticsBillingService.dashboard.summary(appliedFilters),
      logisticsBillingService.dashboard.monthlyTrend(appliedFilters),
      logisticsBillingService.dashboard.paymentStatus(appliedFilters),
      logisticsBillingService.dashboard.customerSummary(appliedFilters),
      logisticsBillingService.dashboard.transporterSummary(appliedFilters),
      logisticsBillingService.dashboard.ageingSummary(appliedFilters),
    ]);
    const fail = results.find((result) => result.status === "rejected" || result.value?.success === false);
    const valOf = (index) => {
      if (results[index].status !== "fulfilled") return null;
      try { return unwrap(results[index].value); } catch { return null; }
    };
    const listOf = (index) => {
      if (results[index].status !== "fulfilled") return [];
      try { return normalizeList(results[index].value).rows; } catch { return []; }
    };
    setData((current) => ({ ...current,
      summary: valOf(0), trend: valOf(1) || [], paymentStatus: valOf(2) || [],
      customers: valOf(3) || [], transporters: valOf(4) || [], ageing: valOf(5),
    }));
    setLookups((current) => ({ ...current, customers: listOf(3), transporters: listOf(4) }));
    if (fail) setError(apiErrorMessage(fail.reason || { response: { data: fail.value } }, "Failed to load billing dashboard."));
    setLoading(false);
  }, [appliedFilters]);

  const loadTabData = useCallback(async () => {
    if (activeTab === "dashboard") return;
    setLoading(true);
    setError("");
    try {
      let response;
      if (activeTab === "invoices") response = await logisticsBillingService.invoices.list(params);
      else if (activeTab === "customerPayments") response = await logisticsBillingService.customerPayments.list(params);
      else if (activeTab === "transporterBills") response = await logisticsBillingService.transporterBills.list(params);
      else if (activeTab === "transporterPayments") response = await logisticsBillingService.transporterPayments.list(params);
      else if (activeTab === "notes") {
        const [credit, debit] = await Promise.all([logisticsBillingService.notes.credit.list(params), logisticsBillingService.notes.debit.list(params)]);
        const creditRows = normalizeList(credit).rows.map((row) => ({ ...row, noteType: "Credit" }));
        const debitRows = normalizeList(debit).rows.map((row) => ({ ...row, noteType: "Debit" }));
        response = { data: [...creditRows, ...debitRows], pagination: null };
      } else if (activeTab === "receivables") response = await (viewType === "ageing" ? logisticsBillingService.receivables.ageing(params) : viewType === "ageingDetails" ? logisticsBillingService.receivables.ageingDetails(params) : viewType === "overdue" ? logisticsBillingService.receivables.overdue(params) : viewType === "customers" ? logisticsBillingService.receivables.customers(params) : logisticsBillingService.receivables.list(params));
      else if (activeTab === "payables") response = await (viewType === "ageing" ? logisticsBillingService.payables.ageing(params) : viewType === "overdue" ? logisticsBillingService.payables.overdue(params) : viewType === "transporters" ? logisticsBillingService.payables.transporters(params) : logisticsBillingService.payables.list(params));
      else if (activeTab === "tax") response = await (viewType === "monthly" ? logisticsBillingService.tax.monthly(params) : viewType === "customerWise" ? logisticsBillingService.tax.customerWise(params) : viewType === "invoiceWise" ? logisticsBillingService.tax.invoiceWise(params) : logisticsBillingService.tax.summary(params));
      else if (activeTab === "reports") {
        const reportFn = logisticsBillingService.reports[reportType];
        response = await reportFn(params);
      }
      const result = normalizeList(response);
      setData((current) => ({ ...current, rows: result.rows, pagination: result.pagination, tax: activeTab === "tax" ? unwrap(response) : current.tax, reportType }));
    } catch (requestError) {
      setError(apiErrorMessage(requestError, "Failed to load billing records."));
      setData((current) => ({ ...current, rows: [], pagination: null }));
    } finally {
      setLoading(false);
    }
  }, [activeTab, params, reportType, viewType]);

  useEffect(() => {
    const timer = window.setTimeout(() => { loadDashboard(); loadLookups(); }, 0);
    return () => window.clearTimeout(timer);
  }, [loadDashboard, loadLookups]);

  useEffect(() => {
    const timer = window.setTimeout(() => { loadTabData(); }, 0);
    return () => window.clearTimeout(timer);
  }, [loadTabData]);

  const reload = async () => {
    await Promise.all([loadDashboard(), loadTabData(), loadLookups()]);
  };
  const setFilter = (key, value) => setFilters((current) => ({ ...current, [key]: value }));
  const applyFilters = () => { setPage(1); setAppliedFilters({ ...filters }); };
  const resetFilters = () => { const blank = blankFilters(); setFilters(blank); setPage(1); setAppliedFilters(blank); setSearch(""); };
  const switchTab = (tab) => { setActiveTab(tab); setPage(1); setSearch(""); setError(""); setViewType(""); };

  const openCreate = async (type, record = null) => {
    if (type === "invoice" || type === "transporterBill" || type === "customerPayment" || type === "transporterPayment" || type === "note") {
      if (type === "customerPayment") {
        try { const result = await logisticsBillingService.invoices.list({ Page: 1, PageSize: 100, Status: "Posted" }); setLookups((current) => ({ ...current, invoices: normalizeList(result).rows })); } catch (error) { toastError(apiErrorMessage(error, "Unable to load invoice allocation options.")); return; }
      }
      if (type === "transporterPayment") {
        try { const result = await logisticsBillingService.transporterBills.list({ Page: 1, PageSize: 100 }); setLookups((current) => ({ ...current, bills: normalizeList(result).rows })); } catch (error) { toastError(apiErrorMessage(error, "Unable to load bill allocation options.")); return; }
      }
      setModal({ type, record });
    }
  };

  const saveForm = async (form) => {
    if (busyRef.current) return;
    busyRef.current = true;
    setBusy(true);
    try {
      if (modal.type === "invoice") {
        const payload = invoicePayload(form);
        if (modal.record) {
          const updatePayload = { ...payload };
          delete updatePayload.submitImmediately;
          await logisticsBillingService.invoices.update(val(modal.record, "id"), updatePayload);
        }
        else await logisticsBillingService.invoices.create(payload);
      } else if (modal.type === "customerPayment") await logisticsBillingService.customerPayments.create(customerPaymentPayload(form));
      else if (modal.type === "transporterBill") await logisticsBillingService.transporterBills.create(transporterBillPayload(form));
      else if (modal.type === "transporterPayment") await logisticsBillingService.transporterPayments.create(transporterPaymentPayload(form));
      else if (modal.type === "note") await logisticsBillingService.notes[form.noteType.toLowerCase()].create(notePayload(form));
      toastSuccess("Billing record saved.");
      setModal(null);
      await reload();
    } catch (error) {
      toastError(apiErrorMessage(error, "Failed to save billing record."));
      throw error;
    } finally { busyRef.current = false; setBusy(false); }
  };

  const runWorkflow = async (row, action) => {
    if (busyRef.current) return;
    const id = val(row, "id");
    const noteType = String(val(row, "noteType") || "credit").toLowerCase();
    let reason = "";
    let allocationPayload;
    if (action === "allocate") {
      const linkedId = window.prompt(activeTab === "customerPayments" ? "Invoice ID to allocate to:" : "Transporter bill ID to allocate to:");
      const amount = window.prompt("Amount to allocate:");
      if (!linkedId || !amount || !Number.isFinite(Number(amount)) || Number(amount) <= 0) return;
      allocationPayload = { allocations: [activeTab === "customerPayments" ? { invoiceId: Number(linkedId), allocatedAmount: Number(amount), notes: "" } : { transporterBillId: Number(linkedId), allocatedAmount: Number(amount), notes: "" }] };
    }
    if (["reject", "cancel"].includes(action)) {
      reason = window.prompt(`Enter a reason to ${action} this record:`) || "";
      if (!reason.trim()) return;
    } else if (!window.confirm(`${action[0].toUpperCase()}${action.slice(1)} this record?`)) return;
    busyRef.current = true;
    setBusy(true);
    try {
      const payload = { reason, remarks: reason };
      if (activeTab === "invoices") await logisticsBillingService.invoices[action](id, payload);
      else if (activeTab === "transporterBills") await logisticsBillingService.transporterBills[action](id, payload);
      else if (activeTab === "notes") await logisticsBillingService.notes[noteType][action](id, payload);
      else if (activeTab === "customerPayments") await logisticsBillingService.customerPayments[action](id, action === "allocate" ? allocationPayload : payload);
      else if (activeTab === "transporterPayments") await logisticsBillingService.transporterPayments[action](id, action === "allocate" ? allocationPayload : payload);
      toastSuccess(`${action[0].toUpperCase()}${action.slice(1)} completed.`);
      await reload();
    } catch (error) { toastError(apiErrorMessage(error, `Failed to ${action} record.`)); }
    finally { busyRef.current = false; setBusy(false); }
  };

  const openDetail = async (row) => {
    const id = val(row, "id");
    try {
      let response = row;
      if (activeTab === "invoices") {
        response = unwrap(await logisticsBillingService.invoices.detail(id));
        const history = await logisticsBillingService.invoices.history(id).catch(() => null);
        if (history) response = { ...response, workflowHistory: unwrap(history) };
      }
      if (activeTab === "customerPayments") {
        response = unwrap(await logisticsBillingService.customerPayments.detail(id));
        const allocations = await logisticsBillingService.customerPayments.allocations(id).catch(() => null);
        if (allocations) response = { ...response, paymentAllocations: unwrap(allocations) };
      }
      if (activeTab === "transporterBills") {
        response = unwrap(await logisticsBillingService.transporterBills.detail(id));
        const history = await logisticsBillingService.transporterBills.history(id).catch(() => null);
        if (history) response = { ...response, workflowHistory: unwrap(history) };
      }
      if (activeTab === "transporterPayments") response = unwrap(await logisticsBillingService.transporterPayments.detail(id));
      if (activeTab === "notes") response = unwrap(await logisticsBillingService.notes[String(val(row, "noteType") || "credit").toLowerCase()].detail(id));
      if (activeTab === "receivables" && val(row, "customerId")) response = unwrap(await logisticsBillingService.receivables.customerStatement(val(row, "customerId"), params));
      if (activeTab === "payables" && val(row, "transporterId")) response = unwrap(await logisticsBillingService.payables.transporterStatement(val(row, "transporterId"), params));
      setDetail({ title: val(response, "invoiceNumber") || val(response, "billNumber") || val(response, "receiptNumber") || val(response, "paymentNumber") || val(response, "noteNumber") || "Billing details", data: response });
    } catch (error) { toastError(apiErrorMessage(error, "Could not load billing details.")); }
  };

  const deleteRecord = async (row) => {
    if (busyRef.current) return;
    const id = val(row, "id");
    if (!window.confirm("Delete this eligible draft record?")) return;
    busyRef.current = true;
    setBusy(true);
    try {
      if (activeTab === "invoices") await logisticsBillingService.invoices.remove(id);
      else if (activeTab === "transporterBills") await logisticsBillingService.transporterBills.remove(id);
      toastSuccess("Draft record deleted.");
      await reload();
    } catch (error) { toastError(apiErrorMessage(error, "Could not delete this record.")); }
    finally { busyRef.current = false; setBusy(false); }
  };

  const downloadRecord = async (row) => {
    const id = val(row, "id");
    try {
      let file;
      if (activeTab === "invoices") file = await logisticsBillingService.invoices.pdf(id);
      else if (activeTab === "transporterBills") file = await logisticsBillingService.transporterBills.pdf(id);
      else if (activeTab === "customerPayments") file = await logisticsBillingService.customerPayments.receipt(id);
      else if (activeTab === "transporterPayments") file = await logisticsBillingService.transporterPayments.voucher(id);
      else if (activeTab === "notes") file = await logisticsBillingService.notes[String(val(row, "noteType") || "credit").toLowerCase()].pdf(id);
      if (file) downloadReportBlob(file.blob, file.filename || `${activeTab}-${id}.pdf`);
    } catch (error) { toastError(apiErrorMessage(error, "Download failed.")); }
  };

  const exportCurrent = async () => {
    if (!perms.canExport || !perms.canDownload) return;
    try {
      let file;
      if (activeTab === "invoices") file = await logisticsBillingService.invoices.export({ ...params, Export: true });
      else if (activeTab === "customerPayments") file = await logisticsBillingService.customerPayments.export({ ...params, Export: true });
      else if (activeTab === "transporterBills") file = await logisticsBillingService.transporterBills.export({ ...params, Export: true });
      else if (activeTab === "transporterPayments") file = await logisticsBillingService.transporterPayments.export({ ...params, Export: true });
      else if (activeTab === "tax") file = await logisticsBillingService.tax.export({ ...params, Export: true });
      if (file) downloadReportBlob(file.blob, file.filename || `${activeTab}-export.xlsx`);
      else toastError("Export is not available for this screen.");
    } catch (error) { toastError(apiErrorMessage(error, "Export failed.")); }
  };

  const reportFields = useMemo(() => {
    if (activeTab === "reports" && data.rows.length) return Object.keys(data.rows[0]).filter((key) => typeof val(data.rows[0], key) !== "object").map((key) => [key, key.replace(/([A-Z])/g, " $1")]);
    if (activeTab === "tax" && data.rows.length) return Object.keys(data.rows[0]).map((key) => [key, key.replace(/([A-Z])/g, " $1")]);
    if (activeTab === "notes") return [["noteNumber", "Note"], ["noteType", "Type"], ["invoiceNumber", "Invoice"], ["customerName", "Customer"], ["noteDate", "Date"], ["reason", "Reason"], ["totalAmount", "Amount"], ["workflowStatus", "Status"]];
    if (activeTab === "reports") return [["period", "Period"], ["invoiceCount", "Invoices"], ["totalBilled", "Billed"], ["totalCollected", "Collected"], ["totalTax", "Tax"]];
    if (activeTab === "tax") return [["period", "Period"], ["taxableAmount", "Taxable"], ["cgst", "CGST"], ["sgst", "SGST"], ["igst", "IGST"], ["totalTax", "Total tax"]];
    return (TABLE_CONFIG[activeTab]?.fields || []).map((field) => [field, field.replace(/([A-Z])/g, " $1")]);
  }, [activeTab, data.rows]);

  const canCreate = activeTab === "invoices" || activeTab === "customerPayments" || activeTab === "transporterBills" || activeTab === "transporterPayments" || activeTab === "notes";
  const canExportCurrent = ["invoices", "customerPayments", "transporterBills", "transporterPayments", "tax"].includes(activeTab);
  const title = TABLE_CONFIG[activeTab]?.title || (activeTab === "notes" ? "Credit / Debit Notes" : activeTab === "reports" ? (DYNAMIC_REPORTS[reportType]?.[0] || "Billing Reports") : activeTab === "tax" ? "Tax Summary" : "Billing Overview");

  if (!perms.loadingTenantFeatures && !perms.isLogisticsEnabled && !perms.isSuperAdminUser) return <div className="logistics-card fb-access-denied" role="alert"><h1>Logistics is disabled</h1><p>Enable the Logistics tenant feature to access Freight &amp; Billing.</p></div>;
  if (!perms.loadingTenantFeatures && !perms.canView) return <div className="logistics-card fb-access-denied" role="alert"><h1>Access denied</h1><p>You do not have View permission for Freight &amp; Billing.</p></div>;

  return <LogisticsShell moduleId={MODULE_ID} title={MODULE_NAME} subtitle="Freight invoices, collections, transporter payables, tax, and billing reports." icon={FaMoneyBillWave}>
    {lookupErrors.length > 0 && <div className="fb-inline-error" role="alert">Some billing form options failed to load: {lookupErrors.join("; ")}</div>}
    <LogisticsTabs tabs={TABS} activeTab={activeTab} onChange={switchTab} />
    {activeTab === "dashboard" && <>
      <BillingFilters filters={filters} onChange={setFilter} onApply={applyFilters} onReset={resetFilters} loading={loading} options={{ customers: lookups.customers, transporters: lookups.transporters, branches: lookups.branches }} />
      <Dashboard summary={data.summary} trend={data.trend} paymentStatus={data.paymentStatus} customers={data.customers} transporters={data.transporters} ageing={data.ageing} currencyCode={val(data.summary, "currency") || "INR"} loading={loading} error={error} />
    </>}
    {activeTab !== "dashboard" && <section className="logistics-card fb-register">
      <div className="logistics-card-header"><div><h2 className="logistics-card-title">{title}</h2><p>Live Freight &amp; Billing API data. Financial totals are supplied by the backend.</p></div><div className="fb-header-actions">
        {activeTab === "reports" && <select className="logistics-select" value={reportType} onChange={(e) => { setReportType(e.target.value); setPage(1); }} aria-label="Billing report type">{Object.entries(DYNAMIC_REPORTS).map(([key, [label]]) => <option value={key} key={key}>{label}</option>)}</select>}
        {canExportCurrent && perms.canExport && perms.canDownload && <button type="button" className="logistics-btn logistics-btn-sm" onClick={exportCurrent}><FaFileExcel /> Export</button>}
        {canCreate && perms.canAdd && <button type="button" className="logistics-btn logistics-btn-primary" onClick={() => openCreate(activeTab === "notes" ? "note" : TABLE_CONFIG[activeTab].create)}><FaPlus /> {activeTab === "invoices" ? "Create invoice" : activeTab === "customerPayments" ? "Record payment" : activeTab === "transporterBills" ? "Create bill" : activeTab === "transporterPayments" ? "Record payment" : "Create note"}</button>}
        <button type="button" className="logistics-btn logistics-btn-sm" onClick={reload} disabled={loading}><FaSyncAlt /> Refresh</button>
      </div></div>
      <div className="logistics-toolbar"><input className="logistics-input fb-search" type="search" placeholder={`Search ${title.toLowerCase()}`} aria-label={`Search ${title}`} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} /><span className="fb-record-count">{data.pagination?.totalRecords ?? data.pagination?.TotalRecords ?? data.rows.length} records</span></div>
      {activeTab === "reports" && <div className="fb-report-subnav">{Object.entries(DYNAMIC_REPORTS).map(([key, [label]]) => <button type="button" key={key} className={reportType === key ? "is-active" : ""} onClick={() => { setReportType(key); setPage(1); }}>{label}</button>)}</div>}
      {activeTab === "receivables" && <div className="fb-report-subnav">{[["", "All receivables"], ["ageing", "Ageing"], ["ageingDetails", "Ageing details"], ["overdue", "Overdue"], ["customers", "Customer balances"]].map(([key, label]) => <button type="button" key={key || "all"} className={viewType === key ? "is-active" : ""} onClick={() => { setViewType(key); setPage(1); }}>{label}</button>)}</div>}
      {activeTab === "payables" && <div className="fb-report-subnav">{[["", "All payables"], ["ageing", "Ageing"], ["overdue", "Overdue"], ["transporters", "Transporter balances"]].map(([key, label]) => <button type="button" key={key || "all"} className={viewType === key ? "is-active" : ""} onClick={() => { setViewType(key); setPage(1); }}>{label}</button>)}</div>}
      {activeTab === "tax" && <div className="fb-report-subnav">{[["", "Tax summary"], ["monthly", "Monthly tax"], ["customerWise", "Customer tax"], ["invoiceWise", "Invoice tax"]].map(([key, label]) => <button type="button" key={key || "summary"} className={viewType === key ? "is-active" : ""} onClick={() => { setViewType(key); setPage(1); }}>{label}</button>)}</div>}
      {error && <div className="fb-inline-error" role="alert">{error}<button type="button" onClick={reload}>Retry</button></div>}
      {activeTab === "tax" && data.tax && <div className="fb-tax-summary">{Object.entries(data.tax).filter(([, value]) => typeof value === "number").map(([key, value]) => <div key={key}><span>{key.replace(/([A-Z])/g, " $1")}</span><b>{money(value, val(data.summary, "currency") || "INR")}</b></div>)}</div>}
      <DataTable rows={data.rows} fields={reportFields} loading={loading} error="" onRetry={reload} onView={openDetail} onEdit={activeTab === "invoices" || activeTab === "transporterBills" ? (row) => openCreate(activeTab === "invoices" ? "invoice" : "transporterBill", row) : null} onDelete={activeTab === "invoices" || activeTab === "transporterBills" ? deleteRecord : null} onWorkflow={activeTab === "invoices" || activeTab === "transporterBills" || activeTab === "notes" || activeTab === "customerPayments" || activeTab === "transporterPayments" ? runWorkflow : null} workflowTab={activeTab} onDownload={["invoices", "transporterBills", "customerPayments", "transporterPayments", "notes"].includes(activeTab) ? downloadRecord : null} perms={perms} pagination={data.pagination} onPageChange={setPage} emptyText={`No ${title.toLowerCase()} records found.`} />
    </section>}
    {modal && <BillingFormModal formType={modal.type} record={modal.record} lookups={lookups} onClose={() => setModal(null)} onSubmit={saveForm} busy={busy} />}
    {detail && <DetailsModal title={detail.title} data={detail.data} onClose={() => setDetail(null)} />}
  </LogisticsShell>;
}

function invoicePayload(form) {
  return {
    customerId: Number(form.customerId), branchId: form.branchId ? Number(form.branchId) : null,
    invoiceDate: toApiDateTime(form.invoiceDate), dueDate: toApiDateTime(form.dueDate),
    billingAddress: form.billingAddress, gstin: form.gstin, companyGstin: form.companyGstin, gstSupplyType: form.gstSupplyType,
    shipmentId: form.shipmentId ? Number(form.shipmentId) : null, tripId: form.tripId ? Number(form.tripId) : null, bookingId: form.bookingId ? Number(form.bookingId) : null,
    lrNumber: form.lrNumber, purchaseOrderNumber: form.purchaseOrderNumber, paymentTerms: form.paymentTerms,
    discountAmount: Number(form.discountAmount) || 0, currency: form.currency || "INR", remarks: form.remarks,
    submitImmediately: Boolean(form.submitImmediately),
    items: form.items.filter((item) => item.description.trim()).map((item) => ({
      description: item.description, chargeType: item.chargeType || "FREIGHT", shipmentId: item.shipmentId ? Number(item.shipmentId) : null,
      tripId: item.tripId ? Number(item.tripId) : null, quantity: Number(item.quantity) || 1, unit: item.unit || "TRIP",
      rate: Number(item.rate) || 0, taxConfigId: item.taxConfigId ? Number(item.taxConfigId) : null, taxRate: Number(item.taxRate) || 0,
    })),
  };
}
function customerPaymentPayload(form) { return { ...form, customerId: Number(form.customerId), branchId: form.branchId ? Number(form.branchId) : null, paymentDate: toApiDateTime(form.paymentDate), amountReceived: Number(form.amountReceived), allocations: form.allocations.filter((x) => x.invoiceId && x.allocatedAmount).map((x) => ({ invoiceId: Number(x.invoiceId), allocatedAmount: Number(x.allocatedAmount), notes: x.notes || "" })) }; }
function transporterBillPayload(form) { return Object.fromEntries(Object.entries(form).map(([key, value]) => [key, ["transporterId", "vehicleId", "driverId", "tripId", "shipmentId", "branchId"].includes(key) ? (value ? Number(value) : null) : ["billDate", "dueDate"].includes(key) ? toApiDateTime(value) : ["freightAmount", "additionalCharges", "deductions", "taxRate", "taxAmount"].includes(key) ? Number(value) || 0 : value])); }
function transporterPaymentPayload(form) { return { ...form, transporterId: Number(form.transporterId), branchId: form.branchId ? Number(form.branchId) : null, paymentDate: toApiDateTime(form.paymentDate), amountPaid: Number(form.amountPaid), allocations: form.allocations.filter((x) => x.transporterBillId && x.allocatedAmount).map((x) => ({ transporterBillId: Number(x.transporterBillId), allocatedAmount: Number(x.allocatedAmount), notes: x.notes || "" })) }; }
function notePayload(form) { return { invoiceId: Number(form.invoiceId), noteDate: toApiDateTime(form.noteDate), subTotal: Number(form.subTotal), taxRate: Number(form.taxRate) || 0, reason: form.reason, submitImmediately: Boolean(form.submitImmediately) }; }

export default FreightBillingPage;
