/**
 * Lightweight attendance performance & correlation telemetry helper.
 * Tracks stage durations without storing PII, tokens, or raw biometric images.
 */

const PERF_STORAGE_KEY = "__emsAttendancePerfHistory";
const MAX_HISTORY_ENTRIES = 100;

export const createCorrelationId = (prefix = "att") => {
  if (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function") {
    return `${prefix}-${crypto.randomUUID()}`;
  }
  return `${prefix}-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
};

const computePercentile = (sortedValues, percentile) => {
  if (!sortedValues.length) return null;
  const idx = Math.min(
    sortedValues.length - 1,
    Math.max(0, Math.ceil((percentile / 100) * sortedValues.length) - 1)
  );
  return Math.round(sortedValues[idx]);
};

const getHistoryStore = () => {
  if (typeof window === "undefined") {
    return [];
  }
  if (!Array.isArray(window[PERF_STORAGE_KEY])) {
    window[PERF_STORAGE_KEY] = [];
  }
  return window[PERF_STORAGE_KEY];
};

export const getAttendancePerfSummary = () => {
  const history = getHistoryStore();
  if (!history.length) {
    return { count: 0, operations: {} };
  }

  const byAction = {};
  for (const entry of history) {
    const key = entry.action || "unknown";
    if (!byAction[key]) {
      byAction[key] = [];
    }
    if (typeof entry.totalMs === "number" && Number.isFinite(entry.totalMs)) {
      byAction[key].push(entry.totalMs);
    }
  }

  const operations = {};
  for (const [action, values] of Object.entries(byAction)) {
    const sorted = [...values].sort((a, b) => a - b);
    operations[action] = {
      count: sorted.length,
      p50Ms: computePercentile(sorted, 50),
      p95Ms: computePercentile(sorted, 95),
      p99Ms: computePercentile(sorted, 99),
      latestMs: sorted.length ? Math.round(values[values.length - 1]) : null,
    };
  }

  return {
    count: history.length,
    operations,
  };
};

export const createAttendancePerfSession = (action = "checkIn") => {
  const correlationId = createCorrelationId(action);
  const startedAt = typeof performance !== "undefined" ? performance.now() : Date.now();
  const marks = {};

  const now = () => (typeof performance !== "undefined" ? performance.now() : Date.now());

  const recordDuration = (metricName, durationMs) => {
    if (typeof durationMs === "number" && Number.isFinite(durationMs) && durationMs >= 0) {
      marks[metricName] = Math.round(durationMs);
    }
  };

  const timeAsync = async (metricName, fn) => {
    const t0 = now();
    try {
      return await fn();
    } finally {
      recordDuration(metricName, now() - t0);
    }
  };

  const finalize = (status = "completed") => {
    const totalMs = Math.round(now() - startedAt);
    const totalKey =
      action === "checkOut"
        ? "TotalCheckOutMs"
        : action === "registration"
          ? "TotalRegistrationMs"
          : "TotalCheckInMs";

    const payload = {
      correlationId,
      action,
      status,
      recordedAt: new Date().toISOString(),
      [totalKey]: totalMs,
      totalMs,
      metrics: {
        CameraInitializationMs: marks.CameraInitializationMs ?? 0,
        FaceModelLoadMs: marks.FaceModelLoadMs ?? 0,
        FaceDetectionMs: marks.FaceDetectionMs ?? 0,
        BlinkDetectionMs: marks.BlinkDetectionMs ?? 0,
        GpsAcquisitionMs: marks.GpsAcquisitionMs ?? 0,
        FaceLivenessMs: marks.FaceLivenessMs ?? 0,
        FaceMatchingMs: marks.FaceMatchingMs ?? 0,
        SelfieUploadMs: marks.SelfieUploadMs ?? 0,
        AttendanceApiMs: marks.AttendanceApiMs ?? 0,
        [totalKey]: totalMs,
      },
    };

    const store = getHistoryStore();
    store.push(payload);
    if (store.length > MAX_HISTORY_ENTRIES) {
      store.splice(0, store.length - MAX_HISTORY_ENTRIES);
    }

    if (typeof window !== "undefined") {
      window.__emsLatestAttendancePerf = payload;
      window.getEmsAttendancePerfSummary = getAttendancePerfSummary;
    }

    if (import.meta.env?.DEV) {
      console.info("[EMS Attendance Perf]", payload);
    }

    return payload;
  };

  return {
    correlationId,
    recordDuration,
    timeAsync,
    finalize,
  };
};
