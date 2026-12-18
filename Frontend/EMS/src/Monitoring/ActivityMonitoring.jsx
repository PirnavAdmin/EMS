
import React, {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from "react";

import {
  Activity,
  CalendarDays,
  CircleAlert,
  Clock3,
  Inbox,
  LoaderCircle,
  Monitor,
  RefreshCw,
  Search,
  Users,
  WifiOff,
} from "lucide-react";

import monitoringService from "../services/monitoringService";
import "./ActivityMonitoring.css";

const IST_TIME_ZONE = "Asia/Kolkata";

const AUTO_REFRESH_MS = 60000;

const LIVE_PAGE_SIZES = [10, 25, 50, 100];

const QUICK_FILTERS = [
  ["today", "Today"],
  ["yesterday", "Yesterday"],
  ["week", "This Week"],
  ["month", "This Month"],
];

const STATUS_LABELS = {
  active: "Active",
  idle: "Idle",
  offline: "Offline",
};

// ========================================
// DATE HELPERS (INDIA STANDARD TIME)
// ========================================

// Today's calendar date in IST, whatever time zone the browser is set to.
const getIstToday = () => {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: IST_TIME_ZONE,
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).formatToParts(new Date());

  const part = (type) =>
    parts.find((item) => item.type === type).value;

  return `${part("year")}-${part("month")}-${part("day")}`;
};

// Calendar arithmetic runs in UTC so the browser's offset cannot shift the day.
const shiftDate = (isoDate, days) => {
  const date = new Date(`${isoDate}T00:00:00Z`);

  date.setUTCDate(date.getUTCDate() + days);

  return date.toISOString().slice(0, 10);
};

const getDateRange = (filter) => {
  const today = getIstToday();

  if (filter === "yesterday") {
    const yesterday = shiftDate(today, -1);

    return {
      fromDate: yesterday,
      toDate: yesterday,
    };
  }

  if (filter === "week") {
    const day = new Date(`${today}T00:00:00Z`).getUTCDay();
    const difference = day === 0 ? 6 : day - 1;

    return {
      fromDate: shiftDate(today, -difference),
      toDate: today,
    };
  }

  if (filter === "month") {
    return {
      fromDate: `${today.slice(0, 8)}01`,
      toDate: today,
    };
  }

  return {
    fromDate: today,
    toDate: today,
  };
};

// ========================================
// DURATION FORMATTER
// ========================================

const formatDuration = (seconds) => {
  const totalSeconds = Math.max(
    0,
    Number(seconds) || 0
  );

  const hours = Math.floor(totalSeconds / 3600);

  const minutes = Math.floor(
    (totalSeconds % 3600) / 60
  );

  if (hours > 0) {
    return `${hours}h ${minutes}m`;
  }

  if (minutes === 0 && totalSeconds > 0) {
    return `${Math.floor(totalSeconds)}s`;
  }

  return `${minutes}m`;
};

// ========================================
// DATE FORMATTER
// ========================================

// A value with an explicit offset is a real instant, so it is converted to IST.
// activityDate has no offset: it is a calendar day, shown exactly as the API sent it.
const formatActivityDate = (value) => {
  const text = String(value ?? "");
  const hasOffset = /(Z|[+-]\d{2}:?\d{2})$/i.test(text);
  const calendarDay = text.match(/^\d{4}-\d{2}-\d{2}/)?.[0];

  const date = new Date(
    hasOffset ? text : `${calendarDay}T00:00:00Z`
  );

  if (Number.isNaN(date.getTime())) {
    return "—";
  }

  return date.toLocaleDateString("en-IN", {
    timeZone: hasOffset ? IST_TIME_ZONE : "UTC",
    day: "2-digit",
    month: "short",
    year: "numeric",
  });
};

const formatIstTime = (date) =>
  date.toLocaleTimeString("en-IN", {
    timeZone: IST_TIME_ZONE,
    hour: "2-digit",
    minute: "2-digit",
  });

// The database stores UTC, so a timestamp without an offset is read as UTC and shown in IST.
const formatTimestamp = (value) => {
  if (!value) {
    return "Never";
  }

  const text = String(value);
  const hasOffset = /(Z|[+-]\d{2}:?\d{2})$/i.test(text);
  const date = new Date(hasOffset ? text : `${text}Z`);

  if (Number.isNaN(date.getTime())) {
    return "—";
  }

  return date.toLocaleString("en-IN", {
    timeZone: IST_TIME_ZONE,
    day: "2-digit",
    month: "short",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  });
};

// ========================================
// EMPLOYEE HELPERS
// ========================================

const getEmployeeId = (employee) => {
  return String(
    employee?.employeeId ??
    employee?.employee_Id ??
    employee?.employeeID ??
    ""
  );
};

const getEmployeeName = (employee) => {
  return (
    employee?.employeeName ??
    employee?.name ??
    employee?.fullName ??
    getEmployeeId(employee)
  );
};

const getEmployeeStatus = (employee) => {
  const status = String(employee?.status ?? "")
    .trim()
    .toLowerCase();

  return status === "active" || status === "idle"
    ? status
    : "offline";
};

// ========================================
// API HELPERS
// ========================================

const unwrapRows = (response) => {
  const rows = response?.data ?? response ?? [];

  return Array.isArray(rows) ? rows : [];
};

// The Axios interceptor cancels requests when it logs an expired session out.
const isCanceled = (error) =>
  error?.code === "ERR_CANCELED";

const getErrorMessage = (error, fallback) =>
  error?.response?.data?.message || fallback;

// ========================================
// MAIN COMPONENT
// ========================================

export default function ActivityMonitoring() {
  const [initialRange] = useState(() =>
    getDateRange("today")
  );

  // Dashboard and employee data stay null until the API has answered
  const [dashboard, setDashboard] = useState(null);

  const [employees, setEmployees] = useState(null);

  // Activity history
  const [history, setHistory] = useState([]);

  // Date filters: the range is what the API uses, the drafts are the unapplied inputs
  const [dateFilter, setDateFilter] = useState("today");

  const [range, setRange] = useState(initialRange);

  const [draftFrom, setDraftFrom] = useState(
    initialRange.fromDate
  );

  const [draftTo, setDraftTo] = useState(
    initialRange.toDate
  );

  // Employee and status filters
  const [employeeId, setEmployeeId] = useState("");

  const [statusFilter, setStatusFilter] = useState("all");

  // Live monitoring filters, independent of the activity history filters
  const [liveSearch, setLiveSearch] = useState("");

  const [liveStatus, setLiveStatus] = useState("all");

  const [livePage, setLivePage] = useState(1);

  const [livePageSize, setLivePageSize] = useState(
    LIVE_PAGE_SIZES[0]
  );

  // Loading states
  const [liveLoading, setLiveLoading] = useState(true);

  const [historyLoading, setHistoryLoading] = useState(true);

  const [refreshing, setRefreshing] = useState(false);

  const [lastUpdated, setLastUpdated] = useState(null);

  // Errors
  const [liveError, setLiveError] = useState("");

  const [historyError, setHistoryError] = useState("");

  const [dateError, setDateError] = useState("");

  // Lets a slow response be ignored once a newer request has started
  const latestHistoryRequest = useRef(0);

  // ========================================
  // LOAD DASHBOARD AND EMPLOYEES
  // ========================================

  const loadLiveData = useCallback(async () => {
    const [
      dashboardResult,
      employeeResult,
    ] = await Promise.allSettled([
      monitoringService.getDashboard(),
      monitoringService.getEmployees(),
    ]);

    if (dashboardResult.status === "fulfilled") {
      setDashboard(
        dashboardResult.value?.data ??
        dashboardResult.value ??
        {}
      );
    }

    if (employeeResult.status === "fulfilled") {
      setEmployees(unwrapRows(employeeResult.value));
    }

    const failure = [
      dashboardResult,
      employeeResult,
    ].find((result) => result.status === "rejected");

    if (failure && !isCanceled(failure.reason)) {
      console.error(
        "Activity Monitoring Error:",
        failure.reason
      );

      setLiveError(
        getErrorMessage(
          failure.reason,
          "Unable to load live employee status."
        )
      );
    } else {
      setLiveError("");
    }

    setLiveLoading(false);
  }, []);

  // ========================================
  // LOAD ACTIVITY HISTORY
  // ========================================

  const loadHistory = useCallback(async (
    { fromDate, toDate },
    selectedEmployeeId,
    silent = false
  ) => {
    latestHistoryRequest.current += 1;

    const requestId = latestHistoryRequest.current;

    if (!silent) {
      setHistoryLoading(true);
    }

    try {
      const response =
        await monitoringService.getHistory({
          fromDate,
          toDate,
          employeeId: selectedEmployeeId || undefined,
        });

      if (requestId !== latestHistoryRequest.current) {
        return;
      }

      setHistory(unwrapRows(response));
      setHistoryError("");
      setLastUpdated(new Date());
    } catch (err) {
      if (
        requestId !== latestHistoryRequest.current ||
        isCanceled(err)
      ) {
        return;
      }

      console.error(
        "Activity Monitoring Error:",
        err
      );

      setHistoryError(
        getErrorMessage(
          err,
          "Unable to load activity records."
        )
      );

      // A failed background refresh keeps the rows on screen. A failed filter
      // change clears them, so old rows are never shown under the new filters.
      if (!silent) {
        setHistory([]);
      }
    } finally {
      if (requestId === latestHistoryRequest.current) {
        setHistoryLoading(false);
      }
    }
  }, []);

  // ========================================
  // INITIAL LOAD AND FILTER CHANGES
  // ========================================

  useEffect(() => {
    loadLiveData();
  }, [loadLiveData]);

  useEffect(() => {
    loadHistory(range, employeeId);
  }, [
    range,
    employeeId,
    loadHistory,
  ]);

  // ========================================
  // REFRESH EVERYTHING
  // ========================================

  const refreshAll = useCallback(async () => {
    setRefreshing(true);

    // A quick filter left open past midnight IST moves on to the new day
    const currentRange =
      dateFilter === "custom"
        ? range
        : getDateRange(dateFilter);

    const rangeChanged =
      currentRange.fromDate !== range.fromDate ||
      currentRange.toDate !== range.toDate;

    if (rangeChanged) {
      setRange(currentRange);
      setDraftFrom(currentRange.fromDate);
      setDraftTo(currentRange.toDate);
    }

    await Promise.all([
      loadLiveData(),
      rangeChanged
        ? null
        : loadHistory(range, employeeId, true),
    ]);

    setRefreshing(false);
  }, [
    dateFilter,
    range,
    employeeId,
    loadLiveData,
    loadHistory,
  ]);

  // ========================================
  // AUTO REFRESH EVERY 60 SECONDS
  // ========================================

  useEffect(() => {
    const interval = window.setInterval(
      refreshAll,
      AUTO_REFRESH_MS
    );

    return () => {
      window.clearInterval(interval);
    };
  }, [refreshAll]);

  // ========================================
  // QUICK DATE FILTER
  // ========================================

  const applyQuickFilter = (filter) => {
    const nextRange = getDateRange(filter);

    setDateFilter(filter);
    setRange(nextRange);
    setDraftFrom(nextRange.fromDate);
    setDraftTo(nextRange.toDate);
    setDateError("");
  };

  // ========================================
  // APPLY CUSTOM DATE FILTER
  // ========================================

  const applyCustomDates = (event) => {
    event.preventDefault();

    if (!draftFrom || !draftTo) {
      setDateError("Please select both start and end dates.");
      return;
    }

    if (draftFrom > draftTo) {
      setDateError("Start date cannot be after end date.");
      return;
    }

    setDateError("");
    setDateFilter("custom");
    setRange({
      fromDate: draftFrom,
      toDate: draftTo,
    });
  };

  // ========================================
  // LIVE EMPLOYEE LOOKUP
  // ========================================

  const employeeLookup = useMemo(() => {
    return new Map(
      (employees ?? []).map((employee) => [
        getEmployeeId(employee),
        {
          name: getEmployeeName(employee),
          status: getEmployeeStatus(employee),
        },
      ])
    );
  }, [employees]);

  // ========================================
  // EMPLOYEE LIVE MONITORING
  // ========================================

  // Sorted by name so rows do not jump between pages when heartbeats update
  const liveEmployees = useMemo(() => {
    return (employees ?? [])
      .map((employee) => ({
        id: getEmployeeId(employee),
        name: String(getEmployeeName(employee)),
        status: getEmployeeStatus(employee),
        idleMinutes: Number(employee?.idleMinutes ?? 0),
        lastActivity:
          employee?.lastActivity ??
          employee?.lastActiveTime ??
          employee?.lastActivityTime ??
          null,
        lastHeartbeat:
          employee?.lastHeartbeat ??
          employee?.lastHeartbeatTime ??
          null,
      }))
      .sort(
        (left, right) =>
          left.name.localeCompare(right.name) ||
          left.id.localeCompare(right.id)
      );
  }, [employees]);

  // Counts always describe the complete list, not the search results
  const liveCounts = useMemo(() => {
    return liveEmployees.reduce(
      (result, { status }) => {
        result[status] += 1;

        return result;
      },
      {
        active: 0,
        idle: 0,
        offline: 0,
      }
    );
  }, [liveEmployees]);

  const filteredLiveEmployees = useMemo(() => {
    const search = liveSearch.trim().toLowerCase();

    return liveEmployees.filter(({ id, name, status }) => {
      const matchesSearch =
        name.toLowerCase().includes(search) ||
        id.toLowerCase().includes(search);

      const matchesStatus =
        liveStatus === "all" || status === liveStatus;

      return matchesSearch && matchesStatus;
    });
  }, [
    liveEmployees,
    liveSearch,
    liveStatus,
  ]);

  const liveTotalPages = Math.max(
    1,
    Math.ceil(
      filteredLiveEmployees.length / livePageSize
    )
  );

  // A refresh can shorten the list, so the page is kept within range here
  const liveCurrentPage = Math.min(
    livePage,
    liveTotalPages
  );

  const liveFirstIndex =
    (liveCurrentPage - 1) * livePageSize;

  const livePageRows = filteredLiveEmployees.slice(
    liveFirstIndex,
    liveFirstIndex + livePageSize
  );

  const liveCountCards = [
    ["Total", liveEmployees.length, "total"],
    ["Active", liveCounts.active, "active"],
    ["Idle", liveCounts.idle, "idle"],
    ["Offline", liveCounts.offline, "offline"],
  ];

  // ========================================
  // FILTER HISTORY BY LIVE EMPLOYEE STATUS
  // ========================================

  const filteredHistory = useMemo(() => {
    if (statusFilter === "all") {
      return history;
    }

    return history.filter((row) =>
      employeeLookup.get(String(row.employeeId))?.status ===
      statusFilter
    );
  }, [
    history,
    employeeLookup,
    statusFilter,
  ]);

  // ========================================
  // CALCULATE ACTIVE AND IDLE TOTALS
  // ========================================

  const totals = useMemo(() => {
    return filteredHistory.reduce(
      (result, row) => {
        result.active += Number(
          row.activeDurationSeconds || 0
        );

        result.idle += Number(
          row.idleDurationSeconds || 0
        );

        return result;
      },
      {
        active: 0,
        idle: 0,
      }
    );
  }, [filteredHistory]);

  // ========================================
  // SUMMARY CARDS
  // ========================================

  const historyFailed =
    Boolean(historyError) && history.length === 0;

  const totalsReady =
    !historyLoading && !historyFailed;

  const offlineFromEmployees = employees
    ? [...employeeLookup.values()].filter(
        ({ status }) => status === "offline"
      ).length
    : null;

  const summaryCards = [
    {
      label: "Monitored Employees",
      value:
        dashboard?.totalMonitored ??
        employees?.length,
      ready: !liveLoading,
      icon: Users,
      color: "teal",
    },
    {
      label: "Total Idle Time",
      value: formatDuration(totals.idle),
      ready: totalsReady,
      icon: Clock3,
      color: "orange",
    },
    {
      label: "Active Time",
      value: formatDuration(totals.active),
      ready: totalsReady,
      icon: Activity,
      color: "green",
    },
    {
      label: "Offline",
      value:
        dashboard?.offlineEmployees ??
        dashboard?.inactiveEmployees ??
        offlineFromEmployees,
      ready: !liveLoading,
      icon: WifiOff,
      color: "gray",
    },
  ];

  const error = historyError || liveError;

  // ========================================
  // RENDER PAGE
  // ========================================

  return (
    <div className="am-page">

      {/* HEADER */}

      <header className="am-header">

        <div>
          <div className="am-eyebrow">
            <Monitor size={14} />
            WORKFORCE MONITORING
          </div>

          <h1 className="am-title">
            Activity Monitoring History
          </h1>

          <p className="am-subtitle">
            Employee activity history for your
            PeopleHRSync dashboard.
          </p>
        </div>

        <button
          type="button"
          className="am-refresh"
          onClick={refreshAll}
          disabled={refreshing}
        >
          <RefreshCw
            size={15}
            className={
              refreshing ? "am-spin" : ""
            }
          />

          Refresh
        </button>

      </header>

      {/* ERROR MESSAGE */}

      {error && (
        <div className="am-error" role="alert">
          <span className="am-error-text">
            <CircleAlert size={16} />
            {error}
          </span>

          <button
            type="button"
            onClick={refreshAll}
            disabled={refreshing}
          >
            Retry
          </button>
        </div>
      )}

      {/* SUMMARY CARDS */}

      <section
        className="am-summary"
        aria-label="Monitoring summary"
      >

        {summaryCards.map((card) => (

          <article
            className="am-card"
            key={card.label}
          >

            <div
              className={`am-card-icon am-tone-${card.color}`}
            >
              <card.icon size={20} />
            </div>

            <div className="am-card-body">
              <span className="am-card-label">
                {card.label}
              </span>

              <strong className="am-card-value">
                {card.ready ? card.value ?? "—" : "—"}
              </strong>
            </div>

          </article>

        ))}

      </section>

      {/* FILTER PANEL */}

      <section className="am-panel am-filters">

        <div className="am-panel-heading">
          <h2>Filter Activity Records</h2>

          <p>
            All dates are in India Standard Time (IST).
          </p>
        </div>

        <div className="am-filter-row">

          {/* QUICK FILTERS */}

          <div
            className="am-field"
            role="group"
            aria-labelledby="am-quick-filters"
          >
            <span
              className="am-field-label"
              id="am-quick-filters"
            >
              Quick Filters
            </span>

            <div className="am-chips">

              {QUICK_FILTERS.map(([value, label]) => (

                <button
                  type="button"
                  key={value}
                  className={
                    dateFilter === value
                      ? "am-chip am-chip-selected"
                      : "am-chip"
                  }
                  aria-pressed={dateFilter === value}
                  onClick={() => applyQuickFilter(value)}
                >
                  {label}
                </button>

              ))}

            </div>
          </div>

          {/* EMPLOYEE AND STATUS FILTERS */}

          <label className="am-field am-field-employee">
            <span className="am-field-label">
              Employee
            </span>

            <select
              value={employeeId}
              onChange={(event) =>
                setEmployeeId(event.target.value)
              }
            >

              <option value="">
                All Employees
              </option>

              {(employees ?? []).map((employee) => {
                const id = getEmployeeId(employee);

                if (!id) {
                  return null;
                }

                const name = getEmployeeName(employee);

                return (
                  <option
                    key={id}
                    value={id}
                  >
                    {name === id ? id : `${name} (${id})`}
                  </option>
                );
              })}

            </select>
          </label>

          <label className="am-field am-field-status">
            <span className="am-field-label">
              Current Status
            </span>

            <select
              value={statusFilter}
              onChange={(event) =>
                setStatusFilter(event.target.value)
              }
            >

              <option value="all">
                All Statuses
              </option>

              <option value="active">
                Active
              </option>

              <option value="idle">
                Idle
              </option>

              <option value="offline">
                Offline
              </option>

            </select>
          </label>

        </div>

        {/* CUSTOM DATE RANGE */}

        <form
          className="am-custom-dates"
          onSubmit={applyCustomDates}
          noValidate
        >

          <div className="am-custom-title">
            <CalendarDays size={15} />
            Custom Date Range
          </div>

          <div className="am-custom-fields">

            <label className="am-field">
              <span className="am-field-label">
                Start Date
              </span>

              <input
                type="date"
                value={draftFrom}
                max={draftTo || undefined}
                onChange={(event) =>
                  setDraftFrom(event.target.value)
                }
              />
            </label>

            <label className="am-field">
              <span className="am-field-label">
                End Date
              </span>

              <input
                type="date"
                value={draftTo}
                min={draftFrom || undefined}
                onChange={(event) =>
                  setDraftTo(event.target.value)
                }
              />
            </label>

            <button
              type="submit"
              className="am-apply"
              disabled={historyLoading}
            >
              Apply
            </button>

          </div>

          {dateError && (
            <p className="am-date-error" role="alert">
              {dateError}
            </p>
          )}

        </form>

      </section>

      {/* EMPLOYEE LIVE MONITORING */}

      <section className="am-panel am-live">

        <div className="am-live-heading">

          <div className="am-panel-heading">
            <h2>Employee Live Monitoring</h2>

            <p>
              Current status of every employee.
            </p>
          </div>

          <div className="am-live-tools">

            <div className="am-search">
              <Search size={16} />

              <input
                type="search"
                value={liveSearch}
                placeholder="Search employee by name or ID..."
                aria-label="Search employee by name or ID"
                onChange={(event) => {
                  setLiveSearch(event.target.value);
                  setLivePage(1);
                }}
              />
            </div>

            <select
              className="am-live-status"
              value={liveStatus}
              aria-label="Filter employees by status"
              onChange={(event) => {
                setLiveStatus(event.target.value);
                setLivePage(1);
              }}
            >

              <option value="all">
                All Employees
              </option>

              <option value="active">
                Active
              </option>

              <option value="idle">
                Idle
              </option>

              <option value="offline">
                Offline
              </option>

            </select>

          </div>

        </div>

        <div className="am-live-counts">

          {liveCountCards.map(([label, count, tone]) => (

            <span
              className={`am-live-count am-count-${tone}`}
              key={tone}
            >
              {label}

              <strong>
                {employees ? count : "—"}
              </strong>
            </span>

          ))}

        </div>

        <div className="am-table-scroll">

          <table className="am-table am-live-table">

            <thead>
              <tr>
                <th>Employee Name</th>
                <th>Employee ID</th>
                <th>Current Status</th>
                <th>Idle Duration</th>
                <th>Last Activity</th>
                <th>Last Heartbeat</th>
              </tr>
            </thead>

            <tbody>

              {!employees ? (

                <tr>
                  <td colSpan="6">
                    <div className="am-table-state">
                      {liveLoading ? (
                        <LoaderCircle
                          size={24}
                          className="am-spin"
                        />
                      ) : (
                        <CircleAlert size={24} />
                      )}

                      {liveLoading
                        ? "Loading employees…"
                        : "Employees could not be loaded."}
                    </div>
                  </td>
                </tr>

              ) : livePageRows.length === 0 ? (

                <tr>
                  <td colSpan="6">
                    <div className="am-table-state">
                      <Inbox size={24} />

                      {liveEmployees.length === 0
                        ? "No employees were returned."
                        : "No employees match your search and status filter."}
                    </div>
                  </td>
                </tr>

              ) : (

                livePageRows.map((employee, index) => (

                  <tr key={employee.id || index}>

                    <td className="am-live-name">
                      {employee.name === employee.id
                        ? "—"
                        : employee.name}
                    </td>

                    <td>{employee.id || "—"}</td>

                    <td>
                      <span
                        className={`am-status am-status-${employee.status}`}
                      >
                        {STATUS_LABELS[employee.status]}
                      </span>
                    </td>

                    <td>
                      {employee.status === "offline"
                        ? "—"
                        : formatDuration(
                            employee.idleMinutes * 60
                          )}
                    </td>

                    <td>
                      {formatTimestamp(employee.lastActivity)}
                    </td>

                    <td>
                      {formatTimestamp(employee.lastHeartbeat)}
                    </td>

                  </tr>

                ))

              )}

            </tbody>

          </table>

        </div>

        {/* PAGINATION */}

        {livePageRows.length > 0 && (
          <div className="am-pager">

            <div className="am-pager-summary">

              <label className="am-entries">
                <span className="am-pager-info">Show</span>

                <select
                  value={livePageSize}
                  onChange={(event) => {
                    setLivePageSize(Number(event.target.value));
                    setLivePage(1);
                  }}
                >

                  {LIVE_PAGE_SIZES.map((size) => (
                    <option
                      key={size}
                      value={size}
                    >
                      {size}
                    </option>
                  ))}

                </select>

                <span className="am-pager-info">entries</span>
              </label>

              <span className="am-pager-info">
                Showing {liveFirstIndex + 1}–
                {liveFirstIndex + livePageRows.length} of{" "}
                {filteredLiveEmployees.length}{" "}
                {filteredLiveEmployees.length === 1
                  ? "employee"
                  : "employees"}
              </span>

            </div>

            <div className="am-pager-controls">

              <button
                type="button"
                className="am-pager-nav"
                disabled={liveCurrentPage === 1}
                onClick={() =>
                  setLivePage(liveCurrentPage - 1)
                }
              >
                Previous
              </button>

              <span className="am-pager-info">
                Page {liveCurrentPage} of {liveTotalPages}
              </span>

              <button
                type="button"
                className="am-pager-nav"
                disabled={liveCurrentPage === liveTotalPages}
                onClick={() =>
                  setLivePage(liveCurrentPage + 1)
                }
              >
                Next
              </button>

            </div>

          </div>
        )}

      </section>

      {/* ACTIVITY HISTORY TABLE */}

      <section className="am-panel am-table-panel">

        <div className="am-table-heading">

          <div className="am-panel-heading">
            <h2>Activity History</h2>

            <p>
              {historyLoading
                ? "Loading activity records…"
                : historyFailed
                  ? "Activity records unavailable"
                  : `${filteredHistory.length} activity record(s) found`}
            </p>
          </div>

          {lastUpdated && !historyError && (
            <span className="am-updated">
              Updated {formatIstTime(lastUpdated)} IST ·
              refreshes every 60 seconds
            </span>
          )}

        </div>

        <div className="am-table-scroll">

          <table
            className="am-table"
            aria-busy={historyLoading}
          >

            <thead>
              <tr>
                <th>Employee</th>
                <th>Date</th>
                <th>Active</th>
                <th>Idle</th>
              </tr>
            </thead>

            <tbody>

              {historyLoading ? (

                <tr>
                  <td colSpan="4">
                    <div className="am-table-state">
                      <LoaderCircle
                        size={24}
                        className="am-spin"
                      />
                      Loading activity records…
                    </div>
                  </td>
                </tr>

              ) : historyFailed ? (

                <tr>
                  <td colSpan="4">
                    <div className="am-table-state">
                      <CircleAlert size={24} />
                      Activity records could not be loaded.
                    </div>
                  </td>
                </tr>

              ) : filteredHistory.length === 0 ? (

                <tr>
                  <td colSpan="4">
                    <div className="am-table-state">
                      <Inbox size={24} />
                      No activity records found for these filters.
                    </div>
                  </td>
                </tr>

              ) : (

                filteredHistory.map((row, index) => {
                  const id = String(row.employeeId ?? "");
                  const employee = employeeLookup.get(id);
                  const name =
                    row.employeeName ?? employee?.name;

                  return (
                    <tr
                      key={
                        row.activitySessionId ??
                        `${id}-${row.activityDate}-${index}`
                      }
                    >

                      <td>
                        <div className="am-employee">
                          <div>
                            <strong>{name || id}</strong>

                            {name && name !== id && (
                              <small>{id}</small>
                            )}
                          </div>

                          {employee && (
                            <span
                              className={`am-status am-status-${employee.status}`}
                            >
                              {STATUS_LABELS[employee.status]}
                            </span>
                          )}
                        </div>
                      </td>

                      <td>
                        {formatActivityDate(row.activityDate)}
                      </td>

                      <td className="am-value-active">
                        {formatDuration(
                          row.activeDurationSeconds
                        )}
                      </td>

                      <td className="am-value-idle">
                        {formatDuration(
                          row.idleDurationSeconds
                        )}
                      </td>

                    </tr>
                  );
                })

              )}

            </tbody>

          </table>

        </div>

        {/* TOTALS */}

        <div className="am-totals">

          <div className="am-total">
            <span>Total Active Time</span>

            <strong className="am-value-active">
              {totalsReady
                ? formatDuration(totals.active)
                : "—"}
            </strong>
          </div>

          <div className="am-total">
            <span>Total Idle Time</span>

            <strong className="am-value-idle">
              {totalsReady
                ? formatDuration(totals.idle)
                : "—"}
            </strong>
          </div>

        </div>

      </section>

      {/* FOOTER NOTE */}

      <p className="am-note">
        Activity duration is estimated from employee
        computer heartbeat information. It does not
        directly measure productivity. The status filter
        uses each employee&apos;s current live status, not
        their status on the selected dates.
      </p>

    </div>
  );
}
