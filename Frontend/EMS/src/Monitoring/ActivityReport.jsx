import React, { useCallback, useEffect, useRef, useState } from "react";
import { FaExclamationTriangle, FaLock, FaRedo } from "react-icons/fa";

import AppPagination from "../components/AppPagination";
import { TableSkeleton } from "../components/Skeletons";
import { toastError } from "../components/common/Toast/toastService";
import adminDeviceService from "../services/adminDeviceService";
import {
  daysAgoIso,
  formatDay,
  formatDuration,
  formatTimestamp,
  getRequestErrorMessage,
  toIsoDate,
} from "./idleFormat";

// Activity Report tab of Device Management: Active / Work / Meeting / Idle / Offline
// per employee, by day, week or month. The backend applies the Device Management
// permission, the organization scope and the attendance clipping.

const PAGE_SIZE = 20;

const CATEGORIES = [
  ["Active", "Active", "activeSeconds"],
  ["WorkActivity", "Work", "workSeconds"],
  ["Meeting", "Meeting", "meetingSeconds"],
  ["Idle", "Idle", "idleSeconds"],
  ["Offline", "Offline", "offlineSeconds"],
];

const PERIODS = [
  ["day", "Daily"],
  ["week", "Weekly"],
  ["month", "Monthly"],
];

function ActivityReport() {
  const [fromDate, setFromDate] = useState(() => daysAgoIso(6));
  const [toDate, setToDate] = useState(() => toIsoDate(Date.now()));
  const [period, setPeriod] = useState("day");
  const [department, setDepartment] = useState("");
  const [category, setCategory] = useState("");
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [departments, setDepartments] = useState([]);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [accessDenied, setAccessDenied] = useState("");
  const [report, setReport] = useState(null);
  const requestRef = useRef(0);

  useEffect(() => {
    const timer = setTimeout(() => {
      setSearch(searchInput.trim());
      setPage(1);
    }, 350);

    return () => clearTimeout(timer);
  }, [searchInput]);

  useEffect(() => {
    let alive = true;

    adminDeviceService.getActivityDepartments()
      .then((data) => {
        if (alive) setDepartments(Array.isArray(data?.departments) ? data.departments : []);
      })
      .catch(() => {
        // The report itself shows access/connection errors.
      });

    return () => {
      alive = false;
    };
  }, []);

  const load = useCallback(async ({ manual = false } = {}) => {
    const requestId = ++requestRef.current;

    // From after To: nothing to ask the server (the form shows the problem).
    if (fromDate && toDate && fromDate > toDate) {
      setReport(null);
      setError("");
      setLoading(false);
      return;
    }

    try {
      const data = await adminDeviceService.getActivityReport({
        fromDate, toDate, period, department, category, search, page, pageSize: PAGE_SIZE,
      });

      if (requestId !== requestRef.current) return;

      setReport(data);
      setError("");
      setAccessDenied("");
    } catch (requestError) {
      if (requestError?.code === "ERR_CANCELED" || requestId !== requestRef.current) return;

      const message = getRequestErrorMessage(requestError, "Unable to load the activity report.");

      if (requestError?.response?.status === 403) {
        setAccessDenied(message);
      } else {
        // Never leave figures of a previous selection on screen under an error.
        setReport(null);
        setError(message);
        if (manual) toastError(message);
      }
    } finally {
      if (requestId === requestRef.current) setLoading(false);
    }
  }, [fromDate, toDate, period, department, category, search, page]);

  useEffect(() => {
    const timer = setTimeout(load, 0);

    return () => clearTimeout(timer);
  }, [load]);

  const change = (setter) => (event) => {
    setter(event.target.value);
    setPage(1);
    setLoading(true);
  };

  if (accessDenied) {
    return (
      <div className="dm-access-denied" role="alert">
        <FaLock aria-hidden="true" />
        <h2>Access Denied</h2>
        <p>{accessDenied}</p>
      </div>
    );
  }

  const items = Array.isArray(report?.items) ? report.items : [];
  const summary = report?.summary;
  const invalidRange = fromDate && toDate && fromDate > toDate;

  const periodLabel = (row) =>
    period === "day"
      ? formatDay(row.periodStart)
      : `${formatDay(row.periodStart)} – ${formatDay(row.periodEnd)}`;

  return (
    <>
      <div className="dm-cards dm-cards--5" aria-busy={loading}>
        {CATEGORIES.map(([key, label, field]) => (
          <article className={`dm-card ${category === key ? "dm-card--selected" : ""}`.trim()} key={key}>
            <span className="dm-card-label">{label}</span>
            <strong className="dm-card-value">{loading && !report ? "—" : formatDuration(summary?.[field])}</strong>
          </article>
        ))}
      </div>

      <div className="emp-toolbar dm-toolbar dm-toolbar--activity">
        <input
          className="emp-search-box"
          placeholder="Search by employee ID or name"
          aria-label="Search employees"
          value={searchInput}
          onChange={(event) => setSearchInput(event.target.value)}
        />
        <label className="dm-date">
          <span>From</span>
          <input type="date" className="emp-filter-select" value={fromDate} max={toDate || undefined} onChange={change(setFromDate)} />
        </label>
        <label className="dm-date">
          <span>To</span>
          <input type="date" className="emp-filter-select" value={toDate} min={fromDate || undefined} onChange={change(setToDate)} />
        </label>
        <label className="dm-date">
          <span>Summary</span>
          <select className="emp-filter-select" value={period} onChange={change(setPeriod)}>
            {PERIODS.map(([value, label]) => <option key={value} value={value}>{label}</option>)}
          </select>
        </label>
        <label className="dm-date">
          <span>Department</span>
          <select className="emp-filter-select" value={department} onChange={change(setDepartment)}>
            <option value="">All departments</option>
            {departments.map((d) => <option key={d} value={d}>{d}</option>)}
          </select>
        </label>
        <label className="dm-date">
          <span>Category</span>
          <select className="emp-filter-select" value={category} onChange={change(setCategory)}>
            <option value="">All categories</option>
            {CATEGORIES.map(([key, label]) => <option key={key} value={key}>{label}</option>)}
          </select>
        </label>
        <button
          className="emp-download-btn"
          type="button"
          onClick={() => {
            setLoading(true);
            load({ manual: true });
          }}
          disabled={loading || invalidRange}
        >
          <FaRedo className={loading ? "dm-spin" : undefined} /> Refresh
        </button>
      </div>

      {invalidRange && (
        <div className="dm-alert" role="alert">
          <FaExclamationTriangle aria-hidden="true" />
          <span>The From date must be on or before the To date.</span>
        </div>
      )}

      {error && (
        <div className="dm-alert" role="alert">
          <FaExclamationTriangle aria-hidden="true" />
          <span>{error}</span>
        </div>
      )}

      <p className="dm-muted">
        Time is counted only inside valid attendance. Categories never overlap. Offline = attendance
        time with no agent connection. Dates are UTC days.
      </p>

      {invalidRange || (error && !report) ? null : loading && !report ? (
        <TableSkeleton rows={8} columns={11} />
      ) : items.length === 0 ? (
        <div className="dm-empty">
          <p className="dm-empty-title">No activity for this selection</p>
          <p className="dm-empty-text">Try a wider date range, another department or category.</p>
        </div>
      ) : (
        <div className="emp-table-container dm-table-container" aria-busy={loading}>
          <table className="emp-table super-admin-table--compact dm-table">
            <thead>
              <tr>
                <th>Employee</th>
                <th>Department</th>
                <th>{period === "day" ? "Date" : "Period"}</th>
                <th>Check-in</th>
                <th>Checkout</th>
                <th>Active</th>
                <th>Work</th>
                <th>Meeting</th>
                <th>Idle</th>
                <th>Offline</th>
                <th>Device</th>
              </tr>
            </thead>
            <tbody>
              {items.map((row) => (
                <tr key={`${row.employeeId}-${row.periodStart}`}>
                  <td>
                    {row.employeeName || row.employeeId}
                    <span className="dm-sub">{row.employeeId}</span>
                  </td>
                  <td>{row.department || "—"}</td>
                  <td>
                    {periodLabel(row)}
                    {period !== "day" && <span className="dm-sub">{row.days} day(s)</span>}
                  </td>
                  <td>{formatTimestamp(row.checkIn)}</td>
                  <td>{row.checkOut ? formatTimestamp(row.checkOut) : "—"}</td>
                  <td>{formatDuration(row.activeSeconds)}</td>
                  <td>{formatDuration(row.workSeconds)}</td>
                  <td>{formatDuration(row.meetingSeconds)}</td>
                  <td>{formatDuration(row.idleSeconds)}</td>
                  <td>{formatDuration(row.offlineSeconds)}</td>
                  <td>
                    {row.deviceName || "—"}
                    <span className="dm-sub">{row.deviceStatus}</span>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {items.length > 0 && (
        <AppPagination
          totalItems={Number(report?.totalCount) || 0}
          currentPage={page}
          pageSize={PAGE_SIZE}
          onPageChange={(next) => {
            setPage(next);
            setLoading(true);
          }}
          itemLabel="rows"
        />
      )}
    </>
  );
}

export default ActivityReport;
