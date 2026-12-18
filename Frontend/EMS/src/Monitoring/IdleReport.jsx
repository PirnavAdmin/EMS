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
  formatPercent,
  formatTimestamp,
  getRequestErrorMessage,
  toIsoDate,
} from "./idleFormat";

const PAGE_SIZE = 20;

// Idle Time Report tab of Device Management. The backend applies the same
// "Device Management" permission and organization scope as the device list;
// this screen only shows what the API returns.
function IdleReport() {
  const [fromDate, setFromDate] = useState(() => daysAgoIso(6));
  const [toDate, setToDate] = useState(() => toIsoDate(Date.now()));
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [accessDenied, setAccessDenied] = useState("");
  const [report, setReport] = useState(null);
  const requestRef = useRef(0);

  // Debounce the search box.
  useEffect(() => {
    const timer = setTimeout(() => {
      setSearch(searchInput.trim());
      setPage(1);
    }, 350);

    return () => clearTimeout(timer);
  }, [searchInput]);

  const load = useCallback(async ({ manual = false } = {}) => {
    const requestId = ++requestRef.current;

    // From after To: nothing to ask the server (the form shows the problem).
    if (fromDate && toDate && fromDate > toDate) {
      setReport(null);
      setError("");
      setLoading(false);
      return;
    }

    setLoading(true);
    setError("");

    try {
      const data = await adminDeviceService.getIdleReport({
        fromDate,
        toDate,
        search,
        page,
        pageSize: PAGE_SIZE,
      });

      if (requestId !== requestRef.current) {
        return;
      }

      setReport(data);
      setAccessDenied("");
    } catch (requestError) {
      if (requestError?.code === "ERR_CANCELED" || requestId !== requestRef.current) {
        return;
      }

      const message = getRequestErrorMessage(requestError, "Unable to load the idle time report.");

      if (requestError?.response?.status === 403) {
        setAccessDenied(message);
      } else {
        // Never leave figures of a previous selection on screen under an error.
        setReport(null);
        setError(message);

        if (manual) {
          toastError(message);
        }
      }
    } finally {
      if (requestId === requestRef.current) {
        setLoading(false);
      }
    }
  }, [fromDate, toDate, search, page]);

  useEffect(() => {
    load();
  }, [load]);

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
  const totalCount = Number(report?.totalCount) || 0;
  const invalidRange = fromDate && toDate && fromDate > toDate;

  return (
    <>
      <div className="dm-cards dm-cards--4" aria-busy={loading}>
        {[
          ["Employees", summary?.employees ?? 0],
          ["Total Active Time", formatDuration(summary?.activeSeconds)],
          ["Total Idle Time", formatDuration(summary?.idleSeconds)],
          ["Idle Percentage", formatPercent(summary?.idlePercentage)],
        ].map(([label, value]) => (
          <article className="dm-card" key={label}>
            <span className="dm-card-label">{label}</span>
            <strong className="dm-card-value">{loading && !report ? "—" : value}</strong>
          </article>
        ))}
      </div>

      <div className="emp-toolbar dm-toolbar dm-toolbar--report">
        <input
          className="emp-search-box"
          placeholder="Search by employee ID or name"
          aria-label="Search employees"
          value={searchInput}
          onChange={(event) => setSearchInput(event.target.value)}
        />
        <label className="dm-date">
          <span>From</span>
          <input
            type="date"
            className="emp-filter-select"
            value={fromDate}
            max={toDate || undefined}
            onChange={(event) => {
              setFromDate(event.target.value);
              setPage(1);
            }}
          />
        </label>
        <label className="dm-date">
          <span>To</span>
          <input
            type="date"
            className="emp-filter-select"
            value={toDate}
            min={fromDate || undefined}
            onChange={(event) => {
              setToDate(event.target.value);
              setPage(1);
            }}
          />
        </label>
        <button
          className="emp-download-btn"
          type="button"
          onClick={() => load({ manual: true })}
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

      {invalidRange || (error && !report) ? null : loading && !report ? (
        <TableSkeleton rows={8} columns={9} />
      ) : items.length === 0 ? (
        <div className="dm-empty">
          <p className="dm-empty-title">No activity for this period</p>
          <p className="dm-empty-text">
            Active and idle time appears once employees' Activity Agents send heartbeats.
            Try a wider date range or a different search.
          </p>
        </div>
      ) : (
        <div className="emp-table-container dm-table-container" aria-busy={loading}>
          <table className="emp-table super-admin-table--compact dm-table">
            <thead>
              <tr>
                <th>Employee ID</th>
                <th>Employee Name</th>
                <th>Date (UTC)</th>
                <th>Active Time</th>
                <th>Idle Time</th>
                <th>Idle %</th>
                <th>Device</th>
                <th>Last Heartbeat</th>
                <th>Device Status</th>
              </tr>
            </thead>
            <tbody>
              {items.map((row) => {
                const status = String(row.deviceStatus || "").toLowerCase();

                return (
                  <tr key={`${row.employeeId}-${row.date}`}>
                    <td>{row.employeeId}</td>
                    <td>{row.employeeName || "—"}</td>
                    <td>{formatDay(row.date)}</td>
                    <td>{formatDuration(row.activeSeconds)}</td>
                    <td>
                      {formatDuration(row.idleSeconds)}
                      <span className="dm-sub">{row.idlePeriods ?? 0} idle period(s)</span>
                    </td>
                    <td>{formatPercent(row.idlePercentage)}</td>
                    <td>{row.deviceName || "—"}</td>
                    <td>{formatTimestamp(row.lastHeartbeat)}</td>
                    <td>
                      <span className={`super-admin-badge dm-badge ${status === "active" ? "active" : status === "revoked" ? "revoked" : "inactive"}`}>
                        {row.deviceStatus || "—"}
                      </span>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      {items.length > 0 && (
        <AppPagination
          totalItems={totalCount}
          currentPage={page}
          pageSize={PAGE_SIZE}
          onPageChange={setPage}
          itemLabel="rows"
        />
      )}
    </>
  );
}

export default IdleReport;
