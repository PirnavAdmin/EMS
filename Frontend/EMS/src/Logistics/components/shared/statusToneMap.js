const STATUS_TONE_MAP = {
  AVAILABLE: "ok",
  ACTIVE: "ok",
  CONFIRMED: "ok",
  APPROVED: "ok",
  COMPLETED: "ok",
  PASSED: "ok",
  PASS: "ok",
  VERIFIED: "ok",
  RESOLVED: "ok",
  CLOSED: "ok",
  SYNCED: "ok",
  VALID: "ok",
  DELIVERED: "ok",
  CONSIGNED: "ok",
  GENERATED: "ok",
  READY: "ok",

  PENDING: "warn",
  PENDING_APPROVAL: "warn",
  PARTIALLY_ALLOCATED: "warn",
  PARTIAL_DELIVERY: "warn",
  IN_PROGRESS: "warn",
  UNDER_REVIEW: "warn",
  SUBMITTED: "warn",
  EXPIRING_SOON: "warn",
  WARNING: "warn",
  STALE_GPS: "warn",
  RETRYING: "warn",

  BLOCKED: "bad",
  FAILED: "bad",
  FAIL: "bad",
  REJECTED: "bad",
  EXPIRED: "bad",
  SUSPENDED: "bad",
  CRITICAL: "bad",
  CANCELLED: "bad",
  ERROR: "bad",

  ON_DUTY: "accent",
  ON_TRIP: "accent",
  OPEN: "accent",
  DISPATCHED: "accent",
  IN_TRANSIT: "accent",
  ASSIGNED: "accent",
  EXPRESS: "accent",
  COLD_CHAIN: "accent",
  URGENT: "warn",

  DRAFT: "muted",
  INACTIVE: "muted",
  OFF_DUTY: "muted",
  RELEASED: "muted",
  UNASSIGNED: "muted",
  STANDARD: "muted",
};

export function resolveStatusTone(status, explicitTone) {
  if (explicitTone) return explicitTone;
  const key = String(status || "")
    .trim()
    .toUpperCase()
    .replace(/[\s-]+/g, "_");
  return STATUS_TONE_MAP[key] || "muted";
}

export function formatStatusLabel(status, label) {
  if (label) return label;
  const raw = String(status || "").trim();
  if (!raw) return "—";
  return raw
    .replace(/_/g, " ")
    .toLowerCase()
    .replace(/\b\w/g, (ch) => ch.toUpperCase());
}
