import React, { createElement, useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  FaBan,
  FaCheckCircle,
  FaDesktop,
  FaExclamationTriangle,
  FaHeartbeat,
  FaLock,
  FaMoon,
  FaRedo,
  FaTimes,
} from "react-icons/fa";

import "../SuperAdmin/SuperAdmin.css";
import "../Employees/EmployeeList.css";
import "./DeviceManagement.css";
import AppPagination from "../components/AppPagination";
import { TableSkeleton } from "../components/Skeletons";
import { toastError, toastSuccess } from "../components/common/Toast/toastService";
import { getApiErrorMessage } from "../services/superAdminService";
import adminDeviceService from "../services/adminDeviceService";
import { isSuperAdmin } from "../utils/authorization";
import IdleReport from "./IdleReport";
import ActivityApps from "./ActivityApps";
import ActivityReport from "./ActivityReport";

// ========================================
// CONFIGURATION
// ========================================

const IST_TIME_ZONE = "Asia/Kolkata";
const ROWS_PER_PAGE = 10;

// The backend only knows Active (IsActive = true) and Revoked (IsActive = false).
// "Inactive" and "recent heartbeat" are derived here from lastHeartbeat for display:
const RECENT_HEARTBEAT_MS = 5 * 60 * 1000; // heartbeat in the last 5 minutes
const INACTIVE_AFTER_MS = 24 * 60 * 60 * 1000; // no heartbeat for 24 hours

const STATUS_OPTIONS = [
  ["all", "All Statuses"],
  ["active", "Active"],
  ["inactive", "Inactive"],
  ["revoked", "Revoked"],
];

const STATUS_LABELS = {
  active: "Active",
  inactive: "Inactive",
  revoked: "Revoked",
};

const NO_ORGANIZATION = "__none__";

// ========================================
// HELPERS
// ========================================

// The database stores UTC, so a timestamp without an offset is read as UTC.
const parseTimestamp = (value) => {
  if (!value) {
    return null;
  }

  const text = String(value).trim();
  const hasOffset = /(Z|[+-]\d{2}:?\d{2})$/i.test(text);
  const date = new Date(hasOffset ? text : `${text}Z`);

  return Number.isNaN(date.getTime()) ? null : date;
};

const formatDateTime = (date) =>
  date
    ? date.toLocaleString("en-IN", {
      timeZone: IST_TIME_ZONE,
      day: "2-digit",
      month: "short",
      year: "numeric",
      hour: "2-digit",
      minute: "2-digit",
    })
    : "—";

const formatRelative = (date, now) => {
  if (!date) {
    return "";
  }

  const seconds = Math.round((now - date.getTime()) / 1000);

  if (seconds < 45) {
    return "just now";
  }

  const minutes = Math.round(seconds / 60);

  if (minutes < 60) {
    return `${minutes} min ago`;
  }

  const hours = Math.round(minutes / 60);

  if (hours < 24) {
    return `${hours} hr${hours === 1 ? "" : "s"} ago`;
  }

  const days = Math.round(hours / 24);

  return `${days} day${days === 1 ? "" : "s"} ago`;
};

// Maps one AdminDeviceController device object. Only fields the backend returns are read.
const normalizeDevice = (raw) => ({
  deviceId: raw?.deviceId,
  employeeId: String(raw?.employeeId ?? ""),
  employeeName: String(raw?.employeeName ?? ""),
  deviceName: String(raw?.deviceName ?? ""),
  registeredDate: parseTimestamp(raw?.registeredDate),
  lastHeartbeat: parseTimestamp(raw?.lastHeartbeat),
  isActive: raw?.isActive === true,
  backendStatus: String(raw?.status ?? ""),
  revokedDate: parseTimestamp(raw?.revokedDate),
  organizationId: raw?.organizationId ?? null,
  organizationName: raw?.organizationName ? String(raw.organizationName) : "",
});

const getDisplayStatus = (device, now) => {
  if (!device.isActive) {
    return "revoked";
  }

  if (
    device.lastHeartbeat &&
    now - device.lastHeartbeat.getTime() <= INACTIVE_AFTER_MS
  ) {
    return "active";
  }

  return "inactive";
};

const hasRecentHeartbeat = (device, now) =>
  device.isActive &&
  Boolean(device.lastHeartbeat) &&
  now - device.lastHeartbeat.getTime() <= RECENT_HEARTBEAT_MS;

const getOrganizationKey = (device) =>
  device.organizationId !== null && device.organizationId !== undefined
    ? String(device.organizationId)
    : device.organizationName || NO_ORGANIZATION;

const getOrganizationLabel = (device) =>
  device.organizationName ||
  (device.organizationId ? `Organization #${device.organizationId}` : "Not assigned");

// GET /admin/devices returns `scope`, resolved by the backend from the JWT:
//   { allOrganizations, organizationId, organizationName }
// It only ever describes the caller's own scope.
const normalizeScope = (raw) =>
  raw && typeof raw === "object"
    ? {
      allOrganizations: raw.allOrganizations === true,
      organizationId: raw.organizationId ?? null,
      organizationName: raw.organizationName ? String(raw.organizationName) : "",
    }
    : null;

const getScopeLabel = (scope) =>
  scope?.organizationName ||
  (scope?.organizationId ? `Organization #${scope.organizationId}` : "Your organization");

// The Axios interceptor cancels requests when it logs an expired session out.
const isCanceled = (error) => error?.code === "ERR_CANCELED";

// ========================================
// MAIN COMPONENT
// ========================================

function DeviceManagement() {
  const [activeTab, setActiveTab] = useState("devices"); // devices | idle | apps
  const [devices, setDevices] = useState([]);
  const [scope, setScope] = useState(null);
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [loadError, setLoadError] = useState("");
  const [accessDenied, setAccessDenied] = useState("");

  const [search, setSearch] = useState("");
  const [organizationFilter, setOrganizationFilter] = useState("all");
  const [statusFilter, setStatusFilter] = useState("all");
  const [page, setPage] = useState(1);

  const [detail, setDetail] = useState(null); // { loading, device, error }
  const [revokeTarget, setRevokeTarget] = useState(null);
  const [revoking, setRevoking] = useState(false);

  const [now, setNow] = useState(() => Date.now());
  const mountedRef = useRef(true);

  useEffect(() => {
    mountedRef.current = true;

    return () => {
      mountedRef.current = false;
    };
  }, []);

  // Keep "x min ago", Active/Inactive and recent-heartbeat counts current.
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 60 * 1000);

    return () => clearInterval(timer);
  }, []);

  // ----------------------------------------
  // LOAD DEVICES
  // ----------------------------------------

  const loadDevices = useCallback(async ({ manual = false } = {}) => {
    if (manual) {
      setRefreshing(true);
    }

    try {
      const payload = await adminDeviceService.getDevices();

      if (!mountedRef.current) {
        return;
      }

      const rows = Array.isArray(payload?.devices) ? payload.devices : [];

      setDevices(rows.map(normalizeDevice));
      setScope(normalizeScope(payload?.scope));
      setLoadError("");
      setAccessDenied("");
      setNow(Date.now());

      if (manual) {
        toastSuccess("Device list refreshed.");
      }
    } catch (error) {
      if (isCanceled(error) || !mountedRef.current) {
        return;
      }

      const status = error?.response?.status;

      if (status === 403) {
        setAccessDenied(
          getApiErrorMessage(error, "You do not have permission to manage employee devices.")
        );
        setDevices([]);
        return;
      }

      const message = !error?.response
        ? "Unable to reach the server. Check your connection and try again."
        : getApiErrorMessage(error, "Unable to load registered devices.");

      setLoadError(message);

      if (manual) {
        toastError(message);
      }
    } finally {
      if (mountedRef.current) {
        setLoading(false);
        setRefreshing(false);
      }
    }
  }, []);

  useEffect(() => {
    loadDevices();
  }, [loadDevices]);

  // ----------------------------------------
  // DERIVED DATA
  // ----------------------------------------

  const summary = useMemo(() => {
    const counts = {
      total: devices.length,
      active: 0,
      inactive: 0,
      revoked: 0,
      recent: 0,
    };

    devices.forEach((device) => {
      counts[getDisplayStatus(device, now)] += 1;

      if (hasRecentHeartbeat(device, now)) {
        counts.recent += 1;
      }
    });

    return counts;
  }, [devices, now]);

  // Only a platform SuperAdmin may pick an organization. The backend's scope decides;
  // the frontend role is used only if the backend did not send a scope.
  const canFilterOrganizations = scope ? scope.allOrganizations : isSuperAdmin();

  const organizationOptions = useMemo(() => {
    const options = new Map();

    devices.forEach((device) => {
      const key = getOrganizationKey(device);

      if (!options.has(key)) {
        options.set(key, getOrganizationLabel(device));
      }
    });

    return [...options.entries()].sort((a, b) => a[1].localeCompare(b[1]));
  }, [devices]);

  const filteredDevices = useMemo(() => {
    const term = search.trim().toLowerCase();

    return devices.filter((device) => {
      if (
        term &&
        ![device.employeeId, device.employeeName, device.deviceName].some((value) =>
          value.toLowerCase().includes(term)
        )
      ) {
        return false;
      }

      if (
        canFilterOrganizations &&
        organizationFilter !== "all" &&
        getOrganizationKey(device) !== organizationFilter
      ) {
        return false;
      }

      if (statusFilter !== "all" && getDisplayStatus(device, now) !== statusFilter) {
        return false;
      }

      return true;
    });
  }, [devices, search, organizationFilter, canFilterOrganizations, statusFilter, now]);

  const totalPages = Math.max(1, Math.ceil(filteredDevices.length / ROWS_PER_PAGE));
  const currentPage = Math.min(page, totalPages);
  const pagedDevices = filteredDevices.slice(
    (currentPage - 1) * ROWS_PER_PAGE,
    currentPage * ROWS_PER_PAGE
  );

  const hasFilters =
    Boolean(search.trim()) ||
    (canFilterOrganizations && organizationFilter !== "all") ||
    statusFilter !== "all";

  // ----------------------------------------
  // DETAILS
  // ----------------------------------------

  const openDetails = async (device) => {
    setDetail({ loading: true, device, error: "" });

    try {
      const payload = await adminDeviceService.getDeviceById(device.deviceId);

      if (!mountedRef.current) {
        return;
      }

      setDetail({
        loading: false,
        device: payload?.device ? normalizeDevice(payload.device) : device,
        error: "",
      });
    } catch (error) {
      if (isCanceled(error) || !mountedRef.current) {
        return;
      }

      const status = error?.response?.status;
      const message =
        status === 404
          ? "This device no longer exists or is outside your organization."
          : status === 403
            ? getApiErrorMessage(error, "You do not have permission to view this device.")
            : getApiErrorMessage(error, "Unable to load device details.");

      setDetail({ loading: false, device: null, error: message });
    }
  };

  // ----------------------------------------
  // REVOKE
  // ----------------------------------------

  const requestRevoke = (device) => {
    if (!device?.isActive) {
      return;
    }

    setRevokeTarget(device);
  };

  const confirmRevoke = async () => {
    if (!revokeTarget || revoking) {
      return;
    }

    const target = revokeTarget;

    setRevoking(true);

    try {
      const payload = await adminDeviceService.revokeDevice(target.deviceId);

      if (!mountedRef.current) {
        return;
      }

      const revokedDate = parseTimestamp(payload?.revokedDate) || new Date();
      const markRevoked = (device) =>
        device.deviceId === target.deviceId
          ? { ...device, isActive: false, backendStatus: "Revoked", revokedDate }
          : device;

      // Update immediately, then confirm against the backend.
      setDevices((current) => current.map(markRevoked));
      setDetail((current) =>
        current?.device ? { ...current, device: markRevoked(current.device) } : current
      );
      setRevokeTarget(null);

      toastSuccess(
        payload?.message || "Device revoked successfully. Employee can now register a new device."
      );

      loadDevices();
    } catch (error) {
      if (isCanceled(error) || !mountedRef.current) {
        return;
      }

      const status = error?.response?.status;

      toastError(
        status === 403
          ? getApiErrorMessage(error, "You do not have permission to revoke this device.")
          : status === 404
            ? "This device no longer exists or is outside your organization."
            : getApiErrorMessage(error, "Unable to revoke the device.")
      );

      setRevokeTarget(null);

      // 400 = already revoked, 404 = gone: refresh to show the real state.
      if (status === 400 || status === 404) {
        loadDevices();
      }
    } finally {
      if (mountedRef.current) {
        setRevoking(false);
      }
    }
  };

  // ----------------------------------------
  // RENDER
  // ----------------------------------------

  const summaryCards = [
    ["Total Registered Devices", summary.total, FaDesktop, "blue", "All devices returned for your scope"],
    ["Active Devices", summary.active, FaCheckCircle, "green", "Heartbeat within the last 24 hours"],
    ["Inactive Devices", summary.inactive, FaMoon, "orange", "Registered, no heartbeat for 24 hours"],
    ["Revoked Devices", summary.revoked, FaBan, "red", "Revoked by an administrator"],
    ["Recent Heartbeats", summary.recent, FaHeartbeat, "teal", "Heartbeat within the last 5 minutes"],
  ];

  if (accessDenied) {
    return (
      <div className="emp-page-unique super-admin-page dm-page">
        <div className="dm-access-denied" role="alert">
          <FaLock aria-hidden="true" />
          <h2>Access Denied</h2>
          <p>{accessDenied}</p>
        </div>
      </div>
    );
  }

  const detailDevice = detail?.device;
  const detailStatus = detailDevice ? getDisplayStatus(detailDevice, now) : "";

  return (
    <div className="emp-page-unique super-admin-page dm-page">
      <div className="emp-header-unique">
        <div>
          <h2>Device Management</h2>
          <p>Registered Windows Activity Agent devices for your organization scope</p>
        </div>
        {activeTab === "devices" && (
          <div className="emp-header-actions">
            <button
              className="emp-download-btn"
              type="button"
              onClick={() => loadDevices({ manual: true })}
              disabled={loading || refreshing}
            >
              <FaRedo className={refreshing ? "dm-spin" : undefined} />
              {refreshing ? " Refreshing..." : " Refresh"}
            </button>
          </div>
        )}
      </div>

      <div className="dm-tabs" role="tablist" aria-label="Device Management sections">
        {[["devices", "Devices"], ["activity", "Activity Report"], ["idle", "Idle Time Report"], ["apps", "Applications"]].map(([key, label]) => (
          <button
            key={key}
            type="button"
            role="tab"
            aria-selected={activeTab === key}
            className={`dm-tab ${activeTab === key ? "active" : ""}`.trim()}
            onClick={() => setActiveTab(key)}
          >
            {label}
          </button>
        ))}
      </div>

      {activeTab === "idle" ? <IdleReport /> : activeTab === "apps" ? <ActivityApps /> : activeTab === "activity" ? <ActivityReport /> : <>
      <div className="dm-cards" aria-busy={loading}>
        {summaryCards.map(([label, value, Icon, tone, hint]) => (
          <article className="dm-card" key={label} title={hint}>
            <span className="dm-card-label">{label}</span>
            <div className="dm-card-row">
              <span className={`dm-card-icon ${tone}`}>{createElement(Icon)}</span>
              <strong className="dm-card-value">{loading ? "—" : value}</strong>
            </div>
            <span className="dm-card-hint">{hint}</span>
          </article>
        ))}
      </div>

      {loadError && (
        <div className="dm-alert" role="alert">
          <FaExclamationTriangle aria-hidden="true" />
          <span>{loadError}</span>
          <button
            type="button"
            className="emp-download-btn"
            onClick={() => loadDevices({ manual: true })}
            disabled={refreshing}
          >
            Retry
          </button>
        </div>
      )}

      <div className="emp-toolbar dm-toolbar">
        <input
          className="emp-search-box"
          placeholder="Search by employee ID, employee name or device name"
          aria-label="Search devices"
          value={search}
          onChange={(event) => {
            setSearch(event.target.value);
            setPage(1);
          }}
        />

        {canFilterOrganizations ? (
          <select
            className="emp-filter-select"
            aria-label="Filter by organization"
            value={organizationFilter}
            onChange={(event) => {
              setOrganizationFilter(event.target.value);
              setPage(1);
            }}
          >
            <option value="all">All Organizations</option>
            {organizationOptions.map(([key, label]) => (
              <option key={key} value={key}>
                {label}
              </option>
            ))}
          </select>
        ) : (
          // Admin / HR / HR Admin: fixed to the organization the backend scoped them to.
          <select
            className="emp-filter-select"
            aria-label="Organization"
            title="You can only view devices in your own organization"
            value="own"
            disabled
          >
            <option value="own">{loading ? "Loading..." : getScopeLabel(scope)}</option>
          </select>
        )}

        <select
          className="emp-filter-select"
          aria-label="Filter by status"
          value={statusFilter}
          onChange={(event) => {
            setStatusFilter(event.target.value);
            setPage(1);
          }}
        >
          {STATUS_OPTIONS.map(([value, label]) => (
            <option key={value} value={value}>
              {label}
            </option>
          ))}
        </select>
      </div>

      {loading ? (
        <TableSkeleton rows={8} columns={8} />
      ) : filteredDevices.length === 0 ? (
        <div className="dm-empty">
          <FaDesktop aria-hidden="true" />
          <p className="dm-empty-title">
            {hasFilters ? "No devices match your filters" : "No registered devices yet"}
          </p>
          <p className="dm-empty-text">
            {hasFilters
              ? "Change the search text or filters to see more devices."
              : "Devices appear here after employees connect the Windows Activity Agent from My Profile."}
          </p>
        </div>
      ) : (
        <div className="emp-table-container dm-table-container">
          <table className="emp-table super-admin-table--compact dm-table">
            <thead>
              <tr>
                <th>Employee ID</th>
                <th>Employee Name</th>
                <th>Organization</th>
                <th>Device Name</th>
                <th>Registered Date</th>
                <th>Last Heartbeat</th>
                <th>Status</th>
                <th className="emp-action-col">Actions</th>
              </tr>
            </thead>
            <tbody>
              {pagedDevices.map((device) => {
                const status = getDisplayStatus(device, now);

                return (
                  <tr key={device.deviceId}>
                    <td>{device.employeeId || "—"}</td>
                    <td>{device.employeeName || "—"}</td>
                    <td>{getOrganizationLabel(device)}</td>
                    <td>{device.deviceName || "—"}</td>
                    <td>{formatDateTime(device.registeredDate)}</td>
                    <td>
                      {device.lastHeartbeat ? (
                        <>
                          {formatDateTime(device.lastHeartbeat)}
                          <span className="dm-sub">{formatRelative(device.lastHeartbeat, now)}</span>
                        </>
                      ) : (
                        <span className="dm-muted">Never</span>
                      )}
                    </td>
                    <td>
                      <span className={`super-admin-badge dm-badge ${status}`}>
                        {STATUS_LABELS[status]}
                      </span>
                    </td>
                    <td className="emp-action-col">
                      <div className="action-cell">
                        <button
                          className="emp-action-btn emp-action-btn--edit"
                          type="button"
                          onClick={() => openDetails(device)}
                        >
                          View Details
                        </button>
                        <button
                          className="emp-action-btn emp-action-btn--delete"
                          type="button"
                          onClick={() => requestRevoke(device)}
                          disabled={!device.isActive}
                          title={device.isActive ? "Revoke this device" : "Already revoked"}
                        >
                          {device.isActive ? "Revoke" : "Revoked"}
                        </button>
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      {!loading && filteredDevices.length > 0 && (
        <AppPagination
          totalItems={filteredDevices.length}
          currentPage={currentPage}
          pageSize={ROWS_PER_PAGE}
          onPageChange={setPage}
          itemLabel="devices"
        />
      )}

      {/* DEVICE DETAILS */}
      {detail && (
        <div className="emp-modal-overlay" role="presentation" onClick={() => setDetail(null)}>
          <div
            className="emp-modal-box dm-modal"
            role="dialog"
            aria-modal="true"
            aria-labelledby="dm-detail-title"
            onClick={(event) => event.stopPropagation()}
          >
            <div className="super-admin-modal-title">
              <h3 id="dm-detail-title">Device Details</h3>
              <button className="dm-close" type="button" aria-label="Close" onClick={() => setDetail(null)}>
                <FaTimes />
              </button>
            </div>

            {detail.loading && <p className="dm-muted">Loading the latest device details...</p>}

            {detail.error && (
              <div className="dm-alert" role="alert">
                <FaExclamationTriangle aria-hidden="true" />
                <span>{detail.error}</span>
              </div>
            )}

            {detailDevice && !detail.error && (
              <>
                <h4 className="dm-section-title">Employee</h4>
                <div className="super-admin-detail-grid">
                  <div className="super-admin-readonly-field"><span>Employee ID</span><strong>{detailDevice.employeeId || "—"}</strong></div>
                  <div className="super-admin-readonly-field"><span>Employee Name</span><strong>{detailDevice.employeeName || "—"}</strong></div>
                </div>

                <h4 className="dm-section-title">Organization</h4>
                <div className="super-admin-detail-grid">
                  <div className="super-admin-readonly-field"><span>Organization</span><strong>{getOrganizationLabel(detailDevice)}</strong></div>
                  <div className="super-admin-readonly-field"><span>Organization ID</span><strong>{detailDevice.organizationId ?? "—"}</strong></div>
                </div>

                <h4 className="dm-section-title">Device</h4>
                <div className="super-admin-detail-grid">
                  <div className="super-admin-readonly-field"><span>Device ID</span><strong>{detailDevice.deviceId ?? "—"}</strong></div>
                  <div className="super-admin-readonly-field"><span>Device Name</span><strong>{detailDevice.deviceName || "—"}</strong></div>
                  <div className="super-admin-readonly-field"><span>Registration Date</span><strong>{formatDateTime(detailDevice.registeredDate)}</strong></div>
                  <div className="super-admin-readonly-field">
                    <span>Last Heartbeat</span>
                    <strong>
                      {detailDevice.lastHeartbeat
                        ? `${formatDateTime(detailDevice.lastHeartbeat)} (${formatRelative(detailDevice.lastHeartbeat, now)})`
                        : "Never"}
                    </strong>
                  </div>
                  <div className="super-admin-readonly-field">
                    <span>Device Status</span>
                    <strong>
                      <span className={`super-admin-badge dm-badge ${detailStatus}`}>
                        {STATUS_LABELS[detailStatus]}
                      </span>
                    </strong>
                  </div>
                  {detailDevice.revokedDate && (
                    <div className="super-admin-readonly-field"><span>Revocation Date</span><strong>{formatDateTime(detailDevice.revokedDate)}</strong></div>
                  )}
                </div>
              </>
            )}

            <div className="emp-modal-btns">
              <button className="emp-close-btn" type="button" onClick={() => setDetail(null)}>
                Close
              </button>
              {detailDevice?.isActive && !detail.loading && !detail.error && (
                <button
                  className="emp-delete-btn"
                  type="button"
                  onClick={() => requestRevoke(detailDevice)}
                >
                  <FaBan /> Revoke Device
                </button>
              )}
            </div>
          </div>
        </div>
      )}

      {/* REVOKE CONFIRMATION */}
      {revokeTarget && (
        <div className="emp-delete-overlay dm-confirm-overlay" role="presentation">
          <div
            className="emp-delete-modal"
            role="alertdialog"
            aria-modal="true"
            aria-labelledby="dm-revoke-title"
            aria-describedby="dm-revoke-text"
          >
            <h3 id="dm-revoke-title">Revoke Device?</h3>

            <p id="dm-revoke-text" className="dm-confirm-text">
              Revoke <strong>{revokeTarget.deviceName || "this device"}</strong> registered to{" "}
              <strong>{revokeTarget.employeeName || revokeTarget.employeeId}</strong>?
              The Activity Agent on that computer will stop reporting activity, and the
              employee will be able to register a replacement device. This cannot be undone.
            </p>

            <div className="emp-delete-actions">
              <button
                className="emp-delete-cancel-btn"
                type="button"
                onClick={() => setRevokeTarget(null)}
                disabled={revoking}
              >
                Cancel
              </button>
              <button
                className="emp-delete-btn"
                type="button"
                onClick={confirmRevoke}
                disabled={revoking}
              >
                {revoking ? "Revoking..." : "Yes, Revoke"}
              </button>
            </div>
          </div>
        </div>
      )}
      </>}
    </div>
  );
}

export default DeviceManagement;
