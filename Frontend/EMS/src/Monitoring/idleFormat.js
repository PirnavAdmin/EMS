// Shared formatting for idle-time screens. Backend dates are UTC days (yyyy-MM-dd).

export const formatDuration = (seconds) => {
  const total = Math.max(0, Math.round(Number(seconds) || 0));
  const hours = Math.floor(total / 3600);
  const minutes = Math.floor((total % 3600) / 60);

  if (hours === 0 && minutes === 0) {
    return total > 0 ? "< 1m" : "0m";
  }

  return hours > 0 ? `${hours}h ${minutes}m` : `${minutes}m`;
};

export const formatPercent = (value) => `${(Number(value) || 0).toFixed(1)}%`;

export const toIsoDate = (date) => {
  const d = new Date(date);
  const month = String(d.getUTCMonth() + 1).padStart(2, "0");
  const day = String(d.getUTCDate()).padStart(2, "0");

  return `${d.getUTCFullYear()}-${month}-${day}`;
};

export const daysAgoIso = (days) => toIsoDate(Date.now() - days * 24 * 60 * 60 * 1000);

export const formatDay = (isoDate) => {
  if (!isoDate) {
    return "—";
  }

  const date = new Date(`${isoDate}T00:00:00Z`);

  return Number.isNaN(date.getTime())
    ? isoDate
    : date.toLocaleDateString("en-IN", {
      timeZone: "UTC",
      day: "2-digit",
      month: "short",
      year: "numeric",
    });
};

// The database stores UTC; timestamps without an offset are read as UTC.
export const formatTimestamp = (value) => {
  if (!value) {
    return "—";
  }

  const text = String(value).trim();
  const date = new Date(/(Z|[+-]\d{2}:?\d{2})$/i.test(text) ? text : `${text}Z`);

  return Number.isNaN(date.getTime())
    ? "—"
    : date.toLocaleString("en-IN", {
      timeZone: "Asia/Kolkata",
      day: "2-digit",
      month: "short",
      hour: "2-digit",
      minute: "2-digit",
    });
};

export const getRequestErrorMessage = (error, fallback) => {
  if (!error?.response) {
    return "Unable to reach the server. Check your connection and try again.";
  }

  const data = error.response.data;
  const message = data?.message || data?.Message || data?.title;

  if (error.response.status === 403) {
    return message || "You do not have permission to view this information.";
  }

  return message || fallback;
};
