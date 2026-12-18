import React, { useCallback, useEffect, useRef, useState } from "react";

import {
  Check,
  CircleAlert,
  CircleCheck,
  Clock3,
  Copy,
  Download,
  ExternalLink,
  Info,
  KeyRound,
  Laptop,
  LoaderCircle,
  RefreshCw,
  ShieldCheck,
  Wifi,
  WifiOff,
  X,
} from "lucide-react";

import activityAgentService from "../services/activityAgentService";
import {
  toastError,
  toastInfo,
  toastSuccess,
} from "@/components/common/Toast/toastService";
import { SERVER_URL } from "../api/config";
import MyIdleActivity from "./MyIdleActivity";
import "./ActivityAgent.css";

// ========================================
// CONFIGURATION
// ========================================

const IST_TIME_ZONE = "Asia/Kolkata";

// The backend issues enrollment tokens that expire after 10 minutes.
const ENROLLMENT_TTL_MS = 10 * 60 * 1000;

// A device is shown as "Online" when its last heartbeat is newer than this.
// Keep it comfortably above the agent's heartbeat interval.
const HEARTBEAT_ONLINE_WINDOW_MS = 5 * 60 * 1000;

// Status polling while this section is open.
const POLL_IDLE_MS = 30 * 1000;
// Faster polling while an enrollment token is waiting for the agent to register.
const POLL_ENROLLING_MS = 10 * 1000;

// Windows Activity Agent installer. Served by this app from public/downloads;
// override in .env with VITE_ACTIVITY_AGENT_DOWNLOAD_URL (e.g. a CDN URL).
// VITE_ACTIVITY_AGENT_PROTOCOL=peoplehrsync-agent is optional and off by default.
const AGENT_DOWNLOAD_URL = String(
  import.meta.env.VITE_ACTIVITY_AGENT_DOWNLOAD_URL ||
    "/downloads/PeopleHRSyncAgentSetup.exe"
).trim();

// The agent needs the API address and the one-time token. Both travel in one
// connection code, so no server address is hardcoded in the installer:
//   PHS1.<base64url(API origin)>.<enrollment token>
const toBase64Url = (text) =>
  window
    .btoa(unescape(encodeURIComponent(text)))
    .replace(/\+/g, "-")
    .replace(/\//g, "_")
    .replace(/=+$/, "");

const buildConnectionCode = (token) =>
  token ? `PHS1.${toBase64Url(SERVER_URL)}.${token}` : "";

const AGENT_PROTOCOL = (() => {
  const value = String(import.meta.env.VITE_ACTIVITY_AGENT_PROTOCOL || "")
    .trim()
    .replace(/:\/*$/, "");

  return /^[a-z][a-z0-9+.-]*$/i.test(value) ? value : "";
})();

// ========================================
// RESPONSE HELPERS
// The backend DTOs were not available, so PascalCase and camelCase names
// are both accepted. Nothing is shown unless the backend actually sent it.
// ========================================

const pick = (source, keys) => {
  if (!source || typeof source !== "object") {
    return undefined;
  }

  for (const key of keys) {
    const value = source[key];

    if (value !== undefined && value !== null && value !== "") {
      return value;
    }
  }

  return undefined;
};

// Accepts { data: {...} } / { Data: {...} } wrappers as well as the plain object.
const unwrapPayload = (payload) => {
  if (!payload || typeof payload !== "object" || Array.isArray(payload)) {
    return payload;
  }

  const inner = pick(payload, ["data", "Data", "result", "Result"]);

  return inner !== undefined ? inner : payload;
};

const toBool = (value) => {
  if (typeof value === "boolean") {
    return value;
  }

  const text = String(value ?? "").trim().toLowerCase();

  if (["true", "1", "yes"].includes(text)) {
    return true;
  }

  if (["false", "0", "no"].includes(text)) {
    return false;
  }

  return undefined;
};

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

const DEVICE_KEYS = {
  id: ["deviceId", "DeviceId", "id", "Id"],
  name: [
    "deviceName",
    "DeviceName",
    "machineName",
    "MachineName",
    "hostName",
    "HostName",
    "computerName",
    "ComputerName",
  ],
  // EmployeeActivityDevice.RegisteredDate, returned by DeviceEnrollmentController.GetMyDevice
  registeredAt: ["registeredDate", "RegisteredDate"],
  lastHeartbeat: [
    "lastHeartbeat",
    "LastHeartbeat",
    "lastHeartbeatAt",
    "LastHeartbeatAt",
    "lastHeartbeatUtc",
    "LastHeartbeatUtc",
    "lastHeartbeatAtUtc",
    "LastHeartbeatAtUtc",
    "lastHeartbeatTime",
    "LastHeartbeatTime",
    "lastSeenAt",
    "LastSeenAt",
  ],
  status: ["status", "Status", "deviceStatus", "DeviceStatus"],
  isRevoked: ["isRevoked", "IsRevoked"],
  // EmployeeActivityDevice.IsActive / RevokedDate (IsActive = false means revoked)
  isActive: ["isActive", "IsActive"],
  revokedAt: ["revokedDate", "RevokedDate"],
  isOnline: ["isOnline", "IsOnline", "isConnected", "IsConnected"],
  registered: [
    "isRegistered",
    "IsRegistered",
    "registered",
    "Registered",
    "hasDevice",
    "HasDevice",
  ],
};

// Returns null when the backend did not confirm a registered device.
const parseDevice = (payload) => {
  let source = unwrapPayload(payload);

  if (Array.isArray(source)) {
    source = source[0];
  }

  if (!source || typeof source !== "object") {
    return null;
  }

  if (toBool(pick(source, DEVICE_KEYS.registered)) === false) {
    return null;
  }

  // A nested device object, e.g. { isRegistered: true, device: {...} }
  const nested = pick(source, ["device", "Device"]);

  if (nested && typeof nested === "object") {
    source = nested;
  }

  const id = pick(source, DEVICE_KEYS.id);
  const name = pick(source, DEVICE_KEYS.name);

  if (id === undefined && name === undefined) {
    console.warn(
      "[ActivityAgent] my-device response did not contain a recognised device id or name.",
      Object.keys(source)
    );
    return null;
  }

  const status = String(pick(source, DEVICE_KEYS.status) ?? "").trim();
  const normalizedStatus = status.toLowerCase();

  const isRevoked =
    toBool(pick(source, DEVICE_KEYS.isRevoked)) === true ||
    toBool(pick(source, DEVICE_KEYS.isActive)) === false ||
    Boolean(pick(source, DEVICE_KEYS.revokedAt)) ||
    ["revoked", "disabled"].includes(normalizedStatus);

  return {
    id: id !== undefined ? String(id) : "",
    name: name !== undefined ? String(name) : "",
    status,
    isRevoked,
    isOnline: toBool(pick(source, DEVICE_KEYS.isOnline)),
    registeredAt: parseTimestamp(pick(source, DEVICE_KEYS.registeredAt)),
    lastHeartbeat: parseTimestamp(pick(source, DEVICE_KEYS.lastHeartbeat)),
    revokedAt: parseTimestamp(pick(source, DEVICE_KEYS.revokedAt)),
  };
};

const parseEnrollment = (payload, requestedAt) => {
  const source = unwrapPayload(payload);

  const token =
    typeof source === "string"
      ? source.trim()
      : String(
          pick(source, [
            "enrollmentToken",
            "EnrollmentToken",
            "token",
            "Token",
          ]) ?? ""
        ).trim();

  if (!token) {
    return null;
  }

  const fallbackExpiry = requestedAt + ENROLLMENT_TTL_MS;
  let expiresAt = null;

  const explicitExpiry = parseTimestamp(
    pick(source, [
      "expiresAt",
      "ExpiresAt",
      "expiresAtUtc",
      "ExpiresAtUtc",
      "expiresOn",
      "ExpiresOn",
      "expiryTime",
      "ExpiryTime",
    ])
  );

  if (explicitExpiry) {
    expiresAt = explicitExpiry.getTime();
  } else {
    const seconds = Number(
      pick(source, [
        "expiresInSeconds",
        "ExpiresInSeconds",
        "expiresIn",
        "ExpiresIn",
      ])
    );

    if (Number.isFinite(seconds) && seconds > 0) {
      expiresAt = requestedAt + seconds * 1000;
    }
  }

  // Ignore an expiry that cannot be right (already past, or far beyond 10 minutes),
  // which usually means a time zone mismatch, and fall back to the documented TTL.
  const isPlausible =
    expiresAt !== null &&
    expiresAt > requestedAt &&
    expiresAt <= requestedAt + ENROLLMENT_TTL_MS + 60 * 1000;

  return {
    token,
    expiresAt: isPlausible ? expiresAt : fallbackExpiry,
    isEstimatedExpiry: !isPlausible,
  };
};

// ========================================
// ERROR HELPERS
// ========================================

// The Axios interceptor cancels requests when it logs an expired session out.
const isCanceled = (error) => error?.code === "ERR_CANCELED";

const getBackendMessage = (error) => {
  const data = error?.response?.data;

  if (typeof data === "string" && data.trim() && data.length < 300) {
    return data.trim();
  }

  const message = pick(data, [
    "message",
    "Message",
    "detail",
    "Detail",
    "title",
    "Title",
    "error",
    "Error",
  ]);

  return typeof message === "string" ? message : "";
};

const getErrorMessage = (error, fallback) => {
  const status = error?.response?.status;

  if (!error?.response) {
    return "Unable to reach the server. Check your connection and try again.";
  }

  if (status === 401) {
    return "Your session has expired. Please sign in again.";
  }

  if (status === 403) {
    return (
      getBackendMessage(error) ||
      "You do not have permission to manage the Activity Agent. Please contact HR or your administrator."
    );
  }

  if (status === 429) {
    return "Too many requests. Please wait a moment and try again.";
  }

  return getBackendMessage(error) || fallback;
};

// ========================================
// FORMATTERS
// ========================================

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
    : "";

const formatTime = (date, withSeconds = false) =>
  date
    ? date.toLocaleTimeString("en-IN", {
        timeZone: IST_TIME_ZONE,
        hour: "2-digit",
        minute: "2-digit",
        ...(withSeconds && { second: "2-digit" }),
      })
    : "";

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

const formatCountdown = (ms) => {
  const totalSeconds = Math.max(0, Math.ceil(ms / 1000));
  const minutes = Math.floor(totalSeconds / 60);
  const seconds = totalSeconds % 60;

  return `${String(minutes).padStart(2, "0")}:${String(seconds).padStart(2, "0")}`;
};

// ========================================
// CONNECTION STATE
// ========================================

// "online" / "offline" are only derived from backend data, never assumed.
const getConnectionState = (device, now) => {
  if (!device) {
    return "none";
  }

  if (device.isRevoked) {
    return "revoked";
  }

  if (device.isOnline !== undefined) {
    return device.isOnline ? "online" : "offline";
  }

  if (!device.lastHeartbeat) {
    return "awaiting";
  }

  return now - device.lastHeartbeat.getTime() <= HEARTBEAT_ONLINE_WINDOW_MS
    ? "online"
    : "offline";
};

const CONNECTION_META = {
  checking: {
    label: "Checking…",
    tone: "neutral",
    Icon: LoaderCircle,
  },
  unknown: {
    label: "Status unavailable",
    tone: "neutral",
    Icon: CircleAlert,
  },
  none: {
    label: "Not registered",
    tone: "neutral",
    Icon: Laptop,
  },
  awaiting: {
    label: "Registered · awaiting first heartbeat",
    tone: "warning",
    Icon: Clock3,
  },
  online: {
    label: "Online",
    tone: "success",
    Icon: Wifi,
  },
  offline: {
    label: "Offline",
    tone: "muted",
    Icon: WifiOff,
  },
  revoked: {
    label: "Revoked",
    tone: "danger",
    Icon: CircleAlert,
  },
};

// ========================================
// CLIPBOARD
// ========================================

const copyText = async (text) => {
  if (navigator?.clipboard?.writeText && window.isSecureContext) {
    await navigator.clipboard.writeText(text);
    return;
  }

  // Fallback for non-secure contexts (e.g. plain http on a LAN address).
  const textarea = document.createElement("textarea");

  textarea.value = text;
  textarea.setAttribute("readonly", "");
  textarea.style.position = "fixed";
  textarea.style.opacity = "0";
  document.body.appendChild(textarea);
  textarea.select();

  try {
    if (!document.execCommand("copy")) {
      throw new Error("Copy command was rejected");
    }
  } finally {
    document.body.removeChild(textarea);
  }
};

// ========================================
// MAIN COMPONENT
// ========================================

function ActivityAgent() {
  const [statusState, setStatusState] = useState("loading"); // loading | ready | error
  const [statusError, setStatusError] = useState("");
  const [device, setDevice] = useState(null);
  const [lastCheckedAt, setLastCheckedAt] = useState(null);
  const [refreshing, setRefreshing] = useState(false);

  // The enrollment token lives only in component memory. It is never written to
  // localStorage/sessionStorage and disappears when this component unmounts.
  const [enrollment, setEnrollment] = useState(null);
  const [enrolling, setEnrolling] = useState(false);
  const [enrollError, setEnrollError] = useState("");
  const [tokenExpired, setTokenExpired] = useState(false);
  const [copied, setCopied] = useState(false);

  const [now, setNow] = useState(() => Date.now());

  const mountedRef = useRef(true);
  const inFlightRef = useRef(false);
  const copiedTimerRef = useRef(null);
  const enrollmentRef = useRef(null);

  useEffect(() => {
    enrollmentRef.current = enrollment;
  }, [enrollment]);

  useEffect(() => {
    mountedRef.current = true;

    return () => {
      mountedRef.current = false;
      enrollmentRef.current = null;
      clearTimeout(copiedTimerRef.current);
    };
  }, []);

  // ----------------------------------------
  // LOAD DEVICE STATUS
  // ----------------------------------------

  const loadDevice = useCallback(async ({ manual = false } = {}) => {
    if (inFlightRef.current) {
      return undefined;
    }

    inFlightRef.current = true;

    if (manual) {
      setRefreshing(true);
    }

    try {
      let payload = null;

      try {
        payload = await activityAgentService.getMyDevice();
      } catch (error) {
        // 404 means the employee has no registered device yet.
        if (error?.response?.status !== 404) {
          throw error;
        }
      }

      const nextDevice = parseDevice(payload);

      if (!mountedRef.current) {
        return nextDevice;
      }

      setDevice(nextDevice);
      setStatusState("ready");
      setStatusError("");
      setLastCheckedAt(new Date());
      setNow(Date.now());

      // The agent used the token: registration is now confirmed by the backend.
      if (nextDevice && !nextDevice.isRevoked && enrollmentRef.current) {
        enrollmentRef.current = null;
        setEnrollment(null);
        setTokenExpired(false);
        toastSuccess(
          `Device ${nextDevice.name ? `"${nextDevice.name}" ` : ""}registered successfully.`
        );
      } else if (manual) {
        toastInfo("Device status refreshed.");
      }

      return nextDevice;
    } catch (error) {
      if (isCanceled(error) || !mountedRef.current) {
        return undefined;
      }

      const message = getErrorMessage(error, "Unable to load device status.");

      setStatusState("error");
      setStatusError(message);
      setLastCheckedAt(new Date());

      if (manual) {
        toastError(message);
      }

      return undefined;
    } finally {
      inFlightRef.current = false;

      if (mountedRef.current && manual) {
        setRefreshing(false);
      }
    }
  }, []);

  // Initial load
  useEffect(() => {
    loadDevice();
  }, [loadDevice]);

  // Poll while the section is open and the browser tab is visible.
  const pollMs = enrollment ? POLL_ENROLLING_MS : POLL_IDLE_MS;

  useEffect(() => {
    const timer = setInterval(() => {
      if (document.visibilityState === "visible") {
        loadDevice();
      }
    }, pollMs);

    const handleVisibility = () => {
      if (document.visibilityState === "visible") {
        loadDevice();
      }
    };

    document.addEventListener("visibilitychange", handleVisibility);

    return () => {
      clearInterval(timer);
      document.removeEventListener("visibilitychange", handleVisibility);
    };
  }, [loadDevice, pollMs]);

  // Clock for the countdown (every second while a token exists) and relative times.
  useEffect(() => {
    const timer = setInterval(
      () => setNow(Date.now()),
      enrollment ? 1000 : 30 * 1000
    );

    return () => clearInterval(timer);
  }, [enrollment]);

  // Clear the token once it expires.
  useEffect(() => {
    if (!enrollment) {
      return undefined;
    }

    const remaining = enrollment.expiresAt - Date.now();

    const clearExpired = () => {
      enrollmentRef.current = null;
      setEnrollment(null);
      setCopied(false);
      setTokenExpired(true);
    };

    if (remaining <= 0) {
      const immediate = setTimeout(clearExpired, 0);
      return () => clearTimeout(immediate);
    }

    const timer = setTimeout(clearExpired, remaining);

    return () => clearTimeout(timer);
  }, [enrollment]);

  // ----------------------------------------
  // ACTIONS
  // ----------------------------------------

  const connectionState =
    statusState === "loading"
      ? "checking"
      : statusState === "error" && !device
        ? "unknown"
        : getConnectionState(device, now);

  const hasActiveDevice = Boolean(device && !device.isRevoked);
  const canEnroll =
    statusState === "ready" && !hasActiveDevice && !enrolling && !enrollment;

  const handleConnect = async () => {
    if (!canEnroll) {
      return;
    }

    setEnrolling(true);
    setEnrollError("");
    setTokenExpired(false);

    try {
      // Re-check first so a device registered elsewhere is not enrolled twice.
      const latestDevice = await loadDevice();

      if (!mountedRef.current) {
        return;
      }

      if (latestDevice === undefined) {
        setEnrollError(
          "Unable to confirm your current device status. Please refresh and try again."
        );
        return;
      }

      if (latestDevice && !latestDevice.isRevoked) {
        toastInfo("A device is already registered to your account.");
        return;
      }

      const requestedAt = Date.now();
      const payload = await activityAgentService.generateEnrollment();

      if (!mountedRef.current) {
        return;
      }

      const nextEnrollment = parseEnrollment(payload, requestedAt);

      if (!nextEnrollment) {
        console.warn(
          "[ActivityAgent] enroll response did not contain a recognised token field.",
          payload && typeof payload === "object" ? Object.keys(payload) : typeof payload
        );
        setEnrollError(
          "The server did not return an enrollment token. Please try again or contact support."
        );
        return;
      }

      enrollmentRef.current = nextEnrollment;
      setEnrollment(nextEnrollment);
      setCopied(false);
      setNow(Date.now());
      toastSuccess("Enrollment token generated. It is valid for 10 minutes.");
    } catch (error) {
      if (isCanceled(error) || !mountedRef.current) {
        return;
      }

      const message = getErrorMessage(
        error,
        error?.response?.status === 409
          ? "A device is already registered to your account."
          : "Unable to generate an enrollment token."
      );

      setEnrollError(message);
      toastError(message);

      // A conflict usually means the device list changed, so refresh it.
      if (error?.response?.status === 409) {
        loadDevice();
      }
    } finally {
      if (mountedRef.current) {
        setEnrolling(false);
      }
    }
  };

  const handleCopy = async () => {
    if (!enrollment?.token) {
      return;
    }

    try {
      await copyText(buildConnectionCode(enrollment.token));

      if (!mountedRef.current) {
        return;
      }

      setCopied(true);
      toastSuccess("Connection code copied. Paste it into the Activity Agent.");
      clearTimeout(copiedTimerRef.current);
      copiedTimerRef.current = setTimeout(() => {
        if (mountedRef.current) {
          setCopied(false);
        }
      }, 2500);
    } catch {
      toastError("Could not copy automatically. Select the token and copy it manually.");
    }
  };

  const handleDiscardToken = () => {
    enrollmentRef.current = null;
    setEnrollment(null);
    setCopied(false);
    setTokenExpired(false);
  };

  const selectTokenText = (event) => {
    const selection = window.getSelection?.();
    const range = document.createRange();

    range.selectNodeContents(event.currentTarget);
    selection?.removeAllRanges();
    selection?.addRange(range);
  };

  // ----------------------------------------
  // RENDER
  // ----------------------------------------

  const meta = CONNECTION_META[connectionState] || CONNECTION_META.unknown;
  const StatusIcon = meta.Icon;
  const remainingMs = enrollment ? Math.max(0, enrollment.expiresAt - now) : 0;
  const remainingPercent = enrollment
    ? Math.min(100, (remainingMs / ENROLLMENT_TTL_MS) * 100)
    : 0;

  const protocolHref =
    AGENT_PROTOCOL && enrollment
      ? `${AGENT_PROTOCOL}://enroll?token=${encodeURIComponent(enrollment.token)}`
      : "";

  return (
    <section className="aa-page" aria-labelledby="aa-title">
      {/* HEADER */}
      <header className="aa-header">
        <div className="aa-header-copy">
          <span className="aa-header-icon" aria-hidden="true">
            <ShieldCheck size={22} />
          </span>

          <div>
            <h3 id="aa-title" className="aa-title">Activity Agent</h3>
            <p className="aa-subtitle">
              Connect your Windows work computer to PeopleHRSync activity tracking.
            </p>
          </div>
        </div>

        <div className="aa-header-actions">
          {lastCheckedAt && (
            <span className="aa-last-checked">
              Last checked {formatTime(lastCheckedAt, true)}
            </span>
          )}

          <button
            type="button"
            className="aa-action aa-action--secondary"
            onClick={() => loadDevice({ manual: true })}
            disabled={refreshing || statusState === "loading"}
          >
            <RefreshCw
              size={16}
              className={refreshing ? "aa-spin" : undefined}
              aria-hidden="true"
            />
            {refreshing ? "Refreshing…" : "Refresh Status"}
          </button>
        </div>
      </header>

      {statusState === "error" && (
        <div className="aa-alert aa-alert--error" role="alert">
          <CircleAlert size={18} aria-hidden="true" />
          <div>
            <strong>Unable to load device status.</strong>
            <span>{statusError}</span>
          </div>
        </div>
      )}

      <div className="aa-grid">
        {/* A. DEVICE CONNECTION STATUS */}
        <article className="aa-card" aria-busy={statusState === "loading"}>
          <div className="aa-card-head">
            <h4 className="aa-card-title">
              <Laptop size={18} aria-hidden="true" />
              Device Connection Status
            </h4>

            <span className={`aa-pill aa-pill--${meta.tone}`} role="status">
              <StatusIcon
                size={14}
                className={connectionState === "checking" ? "aa-spin" : undefined}
                aria-hidden="true"
              />
              {meta.label}
            </span>
          </div>

          {statusState === "loading" && (
            <div className="aa-skeleton-list" aria-label="Loading device status">
              <span className="aa-skeleton" />
              <span className="aa-skeleton" />
              <span className="aa-skeleton" />
            </div>
          )}

          {statusState !== "loading" && !device && (
            <div className="aa-empty">
              <Laptop size={32} aria-hidden="true" />
              <p className="aa-empty-title">
                {statusState === "error"
                  ? "Device status could not be confirmed"
                  : "No device registered yet"}
              </p>
              <p className="aa-empty-text">
                {statusState === "error"
                  ? "Use Refresh Status to try again."
                  : "Generate an enrollment token and register this computer with the Windows Activity Agent."}
              </p>
            </div>
          )}

          {statusState !== "loading" && device && (
            <>
              <dl className="aa-details">
                <div className="aa-detail">
                  <dt>Device name</dt>
                  <dd>{device.name || <span className="aa-muted">Not reported</span>}</dd>
                </div>

                <div className="aa-detail">
                  <dt>Registered on</dt>
                  <dd>
                    {device.registeredAt
                      ? formatDateTime(device.registeredAt)
                      : <span className="aa-muted">Not reported</span>}
                  </dd>
                </div>

                <div className="aa-detail">
                  <dt>Last heartbeat</dt>
                  <dd>
                    {device.lastHeartbeat ? (
                      <>
                        {formatDateTime(device.lastHeartbeat)}
                        <span className="aa-detail-sub">
                          {formatRelative(device.lastHeartbeat, now)}
                        </span>
                      </>
                    ) : (
                      <span className="aa-muted">No heartbeat received yet</span>
                    )}
                  </dd>
                </div>

                {device.status && (
                  <div className="aa-detail">
                    <dt>Registration status</dt>
                    <dd>{device.status}</dd>
                  </div>
                )}

                {device.isRevoked && device.revokedAt && (
                  <div className="aa-detail">
                    <dt>Revoked on</dt>
                    <dd>{formatDateTime(device.revokedAt)}</dd>
                  </div>
                )}
              </dl>

              <p className="aa-hint">
                <Info size={14} aria-hidden="true" />
                {device.isRevoked
                  ? "This device has been revoked and no longer reports activity. You can register a new device."
                  : connectionState === "awaiting"
                    ? "The device is registered. It will show as Online after the agent sends its first heartbeat."
                    : `Online means a heartbeat was received in the last ${Math.round(
                        HEARTBEAT_ONLINE_WINDOW_MS / 60000
                      )} minutes. Make sure the agent is running and the computer is connected.`}
              </p>

              {hasActiveDevice && (
                <div className="aa-alert aa-alert--info">
                  <Info size={18} aria-hidden="true" />
                  <div>
                    <strong>One device per employee</strong>
                    <span>
                      To connect a replacement laptop, ask HR or your administrator
                      to revoke this device first. You can then enroll the new one here.
                    </span>
                  </div>
                </div>
              )}
            </>
          )}
        </article>

        {/* B. CONNECT THIS DEVICE */}
        <article className="aa-card">
          <div className="aa-card-head">
            <h4 className="aa-card-title">
              <KeyRound size={18} aria-hidden="true" />
              Connect This Device
            </h4>
          </div>

          {hasActiveDevice ? (
            <div className="aa-empty">
              <CircleCheck size={32} className="aa-tone-success" aria-hidden="true" />
              <p className="aa-empty-title">This account already has a registered device</p>
              <p className="aa-empty-text">
                A new enrollment token is not needed. Revoke the existing device
                through HR or your administrator before enrolling another computer.
              </p>
            </div>
          ) : enrollment ? (
            <div className="aa-token-panel">
              <p className="aa-text">
                Your one-time connection code. Paste it into the PeopleHRSync Activity
                Agent window on the computer you want to register.
              </p>

              <div className="aa-token-row">
                <code
                  className="aa-token"
                  onClick={selectTokenText}
                  title="Click to select"
                  aria-label="Connection code"
                >
                  {buildConnectionCode(enrollment.token)}
                </code>

                <button
                  type="button"
                  className={`aa-action aa-action--primary ${copied ? "is-copied" : ""}`.trim()}
                  onClick={handleCopy}
                  aria-live="polite"
                >
                  {copied ? <Check size={16} aria-hidden="true" /> : <Copy size={16} aria-hidden="true" />}
                  {copied ? "Copied" : "Copy Code"}
                </button>
              </div>

              <div className="aa-expiry">
                <div className="aa-expiry-row">
                  <span>
                    <Clock3 size={14} aria-hidden="true" />
                    Expires in <strong>{formatCountdown(remainingMs)}</strong>
                  </span>
                  <span className="aa-muted">
                    {enrollment.isEstimatedExpiry ? "approx. " : ""}
                    at {formatTime(new Date(enrollment.expiresAt), true)}
                  </span>
                </div>

                <div
                  className={`aa-progress ${remainingMs < 60 * 1000 ? "is-low" : ""}`.trim()}
                  role="progressbar"
                  aria-label="Time remaining before the token expires"
                  aria-valuemin={0}
                  aria-valuemax={100}
                  aria-valuenow={Math.round(remainingPercent)}
                >
                  <span style={{ width: `${remainingPercent}%` }} />
                </div>

                <p className="aa-small">
                  The token works only once and expires after 10 minutes. A generated
                  token does not mean the device is connected.
                </p>
              </div>

              <div className="aa-waiting" role="status">
                <LoaderCircle size={16} className="aa-spin" aria-hidden="true" />
                Waiting for the agent to register this device. Status refreshes
                automatically every {Math.round(POLL_ENROLLING_MS / 1000)} seconds.
              </div>

              <div className="aa-token-actions">
                {protocolHref && (
                  <a className="aa-action aa-action--secondary" href={protocolHref}>
                    <ExternalLink size={16} aria-hidden="true" />
                    Open Activity Agent
                  </a>
                )}

                <button
                  type="button"
                  className="aa-action aa-action--ghost"
                  onClick={handleDiscardToken}
                >
                  <X size={16} aria-hidden="true" />
                  Discard Token
                </button>
              </div>
            </div>
          ) : (
            <div className="aa-connect">
              <p className="aa-text">
                Generate a one-time enrollment token for this computer. The token is
                valid for 10 minutes and is used by the Windows Activity Agent to
                register the device securely.
              </p>

              {tokenExpired && (
                <div className="aa-alert aa-alert--warning" role="alert">
                  <Clock3 size={18} aria-hidden="true" />
                  <div>
                    <strong>The enrollment token expired.</strong>
                    <span>Generate a new token to register this device.</span>
                  </div>
                </div>
              )}

              {enrollError && (
                <div className="aa-alert aa-alert--error" role="alert">
                  <CircleAlert size={18} aria-hidden="true" />
                  <div>
                    <span>{enrollError}</span>
                  </div>
                </div>
              )}

              <button
                type="button"
                className="aa-action aa-action--primary aa-action--wide"
                onClick={handleConnect}
                disabled={!canEnroll}
              >
                {enrolling ? (
                  <LoaderCircle size={16} className="aa-spin" aria-hidden="true" />
                ) : (
                  <KeyRound size={16} aria-hidden="true" />
                )}
                {enrolling ? "Generating token…" : "Connect This Device"}
              </button>

              {statusState !== "ready" && !enrolling && (
                <p className="aa-small">
                  {statusState === "loading"
                    ? "Checking your current device status…"
                    : "Refresh the device status before generating a token."}
                </p>
              )}
            </div>
          )}
        </article>
      </div>

      {/* C. DEVICE REGISTRATION INSTRUCTIONS */}
      {!hasActiveDevice && (
        <article className="aa-card aa-card--full">
          <div className="aa-card-head">
            <h4 className="aa-card-title">
              <Info size={18} aria-hidden="true" />
              How to register this device
            </h4>

            {AGENT_DOWNLOAD_URL && (
              <a
                className="aa-action aa-action--primary"
                href={AGENT_DOWNLOAD_URL}
                download="PeopleHRSyncAgentSetup.exe"
              >
                <Download size={16} aria-hidden="true" />
                Download Windows Agent
              </a>
            )}
          </div>

          <ol className="aa-steps">
            <li>
              <strong>Download.</strong> Click <em>Download Windows Agent</em> to get
              <em> PeopleHRSyncAgentSetup.exe</em> (Windows 10/11, 64-bit, about 35 MB).
              Nothing else needs to be installed.
            </li>
            <li>
              <strong>Install.</strong> Run the downloaded file. It installs for your
              Windows account only (no administrator rights needed) and starts
              automatically every time you sign in to Windows. If Windows SmartScreen
              appears, choose <em>More info</em> → <em>Run anyway</em>.
            </li>
            <li>
              <strong>Generate a code.</strong> Click <em>Connect This Device</em> above,
              then <em>Copy Code</em>. The code works once and expires after 10 minutes.
            </li>
            <li>
              <strong>Connect.</strong> Paste the code into the agent window that opens
              after installation (right-click pastes) and press Enter. To connect later,
              use Start menu → PeopleHRSync → <em>Connect PeopleHRSync Activity Agent</em>.
            </li>
            <li>
              <strong>Confirm here.</strong> This page updates automatically and shows
              <em> Online</em> after the first heartbeat (within about a minute).
            </li>
          </ol>

          <p className="aa-hint">
            <Info size={14} aria-hidden="true" />
            The agent records only when your keyboard and mouse were last used (idle
            time). It does not record keystrokes, passwords, screenshots or screen
            contents. Uninstall it from Windows Settings → Apps → <em>PeopleHRSync
            Activity Agent</em>.
          </p>
        </article>
      )}

      {/* D. EMPLOYEE'S OWN ACTIVE / IDLE TIME */}
      {device && <MyIdleActivity />}
    </section>
  );
}

export default ActivityAgent;
