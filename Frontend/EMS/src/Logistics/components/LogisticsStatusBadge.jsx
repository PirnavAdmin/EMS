import React from "react";
import "./logistics.css";

const STATUS_MAP = {
  AVAILABLE: "success",
  ACTIVE: "success",
  PASSED: "success",
  PASS: "success",
  VERIFIED: "success",
  APPROVED: "success",
  COMPLETED: "success",
  SETTLED: "success",
  RESOLVED: "success",
  CLOSED: "success",
  CLEAR: "success",

  PENDING: "warning",
  IN_PROGRESS: "warning",
  UNDER_REVIEW: "warning",
  SUBMITTED: "warning",
  UNDER_MAINTENANCE: "warning",
  EXPIRING_SOON: "warning",
  ON_DUTY: "info",
  ON_TRIP: "info",
  OPEN: "info",
  DISPATCHED: "info",
  ACKNOWLEDGED: "info",

  BLOCKED: "danger",
  FAILED: "danger",
  FAIL: "danger",
  REJECTED: "danger",
  EXPIRED: "danger",
  SUSPENDED: "danger",
  CRITICAL: "danger",
  CANCELLED: "danger",
  INACTIVE: "neutral",
  OFF_DUTY: "neutral",
  RELEASED: "neutral",
};

const LogisticsStatusBadge = ({ status, label }) => {
  const normalized = String(status || "")
    .trim()
    .toUpperCase()
    .replace(/\s+/g, "_");
  const tone = STATUS_MAP[normalized] || "neutral";
  return (
    <span className={`logistics-badge logistics-badge-${tone}`}>
      {label || status || "—"}
    </span>
  );
};

export default LogisticsStatusBadge;
