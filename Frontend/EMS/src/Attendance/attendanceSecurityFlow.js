import {
  calculateCoordinatesDistanceMeters,
  WEB_SECURITY_GPS_CONFIG,
} from "./gpsLocation.js";
import {
  createAttendanceSecurityError,
  createAttendanceSecurityIdempotencyKey,
  SECURITY_ERROR_MESSAGES,
} from "../services/attendanceSecurityContract.js";

export const CHECKOUT_REASON_GRACE_MS = 5 * 60 * 1000;
export const COORDINATE_BINDING_MAX_DRIFT_METERS = 80;

export const hasAuthSessionChanged = (initialSnapshot, currentSnapshot) => {
  if (!initialSnapshot || !currentSnapshot) {
    return false;
  }

  return (
    String(initialSnapshot.token || "") !== String(currentSnapshot.token || "") ||
    String(initialSnapshot.employeeId || "") !== String(currentSnapshot.employeeId || "") ||
    String(initialSnapshot.organizationId || "") !== String(currentSnapshot.organizationId || "")
  );
};

const assertSessionActive = (initialSnapshot, getSessionSnapshot, signal) => {
  if (signal?.aborted) {
    throw createAttendanceSecurityError("ABORTED", "Attendance request was cancelled.");
  }

  if (typeof getSessionSnapshot === "function" && initialSnapshot) {
    const currentSnapshot = getSessionSnapshot();
    if (!currentSnapshot?.token || hasAuthSessionChanged(initialSnapshot, currentSnapshot)) {
      throw createAttendanceSecurityError(
        "SESSION_CHANGED",
        SECURITY_ERROR_MESSAGES.SESSION_CHANGED
      );
    }
  }
};

export const buildAttendanceMultipartFormData = ({
  payload,
  selfie = null,
  locationChangeReason = null,
  verificationId = null,
  securityAttemptId = null,
  securityAuthorizationToken = null,
  idempotencyKey = null,
} = {}) => {
  const formData = new FormData();

  if (selfie) {
    formData.append("Selfie", selfie, "attendance-selfie.jpg");
  }

  formData.append("Latitude", String(payload.latitude));
  formData.append("Longitude", String(payload.longitude));

  if (payload?.address) {
    formData.append("Address", payload.address);
  }

  if (locationChangeReason) {
    formData.append("LocationChangeReason", locationChangeReason);
  }

  if (verificationId) {
    formData.append("VerificationId", verificationId);
    formData.append("LivenessVerificationToken", verificationId);
  }

  if (securityAttemptId) {
    formData.append("SecurityAttemptId", String(securityAttemptId));
  }

  if (securityAuthorizationToken) {
    formData.append(
      "SecurityAuthorizationToken",
      String(securityAuthorizationToken)
    );
  }

  if (idempotencyKey) {
    formData.append("IdempotencyKey", String(idempotencyKey));
  }

  return formData;
};

export const runAttendanceSecurityPrecheck = async ({
  attendanceType,
  createChallenge,
  verifySecurity,
  acquireLocation,
  getSessionSnapshot,
  onStatusChange,
  signal,
  appVersion,
  idempotencyKey = createAttendanceSecurityIdempotencyKey(),
  nowFn = Date.now,
} = {}) => {
  const initialSession =
    typeof getSessionSnapshot === "function" ? getSessionSnapshot() : null;

  assertSessionActive(initialSession, getSessionSnapshot, signal);

  onStatusChange?.("Verifying attendance security...");
  const challenge = await createChallenge(
    { attendanceType, appVersion },
    { signal }
  );

  assertSessionActive(initialSession, getSessionSnapshot, signal);

  if (challenge.expiresAtMs <= nowFn()) {
    throw createAttendanceSecurityError(
      "CHALLENGE_EXPIRED",
      SECURITY_ERROR_MESSAGES.CHALLENGE_EXPIRED
    );
  }

  onStatusChange?.("Checking your location...");
  const location = await acquireLocation({
    maxAccuracyMeters:
      challenge.maxGpsAccuracyMeters || WEB_SECURITY_GPS_CONFIG.DEFAULT_MAX_ACCURACY_M,
    maxAgeMs: WEB_SECURITY_GPS_CONFIG.MAX_FRESHNESS_AGE_MS,
  });

  assertSessionActive(initialSession, getSessionSnapshot, signal);

  if (challenge.expiresAtMs <= nowFn()) {
    throw createAttendanceSecurityError(
      "CHALLENGE_EXPIRED",
      SECURITY_ERROR_MESSAGES.CHALLENGE_EXPIRED
    );
  }

  onStatusChange?.("Verifying attendance security...");
  const verification = await verifySecurity(
    {
      attemptId: challenge.attemptId,
      location,
      appVersion,
    },
    { signal }
  );

  assertSessionActive(initialSession, getSessionSnapshot, signal);

  onStatusChange?.("Location verified. Continue with face verification.");

  return {
    attendanceType,
    attemptId: verification.attemptId,
    challengeNonce: challenge.challengeNonce,
    securityAuthorizationToken: verification.securityAuthorizationToken,
    authorizationExpiresAtUtc: verification.authorizationExpiresAtUtc,
    authorizationExpiresAtMs: verification.authorizationExpiresAtMs,
    effectiveMode: verification.effectiveMode || challenge.effectiveMode,
    attendanceMode: verification.attendanceMode || challenge.attendanceMode,
    maxGpsAccuracyMeters: challenge.maxGpsAccuracyMeters,
    location,
    idempotencyKey,
    sessionSnapshot: initialSession,
    verifiedAtMs: nowFn(),
  };
};

export const ensureSecurityContinuityBeforeSubmit = async ({
  securityContext,
  createChallenge,
  verifySecurity,
  acquireLocation,
  getSessionSnapshot,
  onStatusChange,
  signal,
  appVersion,
  nowFn = Date.now,
} = {}) => {
  if (!securityContext || !securityContext.securityAuthorizationToken || !securityContext.attemptId) {
    throw createAttendanceSecurityError(
      "SECURITY_AUTHORIZATION_REQUIRED",
      SECURITY_ERROR_MESSAGES.SECURITY_AUTHORIZATION_REQUIRED
    );
  }

  assertSessionActive(
    securityContext.sessionSnapshot,
    getSessionSnapshot,
    signal
  );

  const nowMs = nowFn();
  const isTokenExpired = nowMs >= securityContext.authorizationExpiresAtMs;
  const locationAgeMs = nowMs - Number(securityContext.location?.timestamp || 0);
  const isLocationStale =
    !Number.isFinite(locationAgeMs) ||
    locationAgeMs > WEB_SECURITY_GPS_CONFIG.MAX_FRESHNESS_AGE_MS;

  if (!isTokenExpired && !isLocationStale) {
    return securityContext;
  }

  // Refresh location; if expired or moved beyond safe drift, acquire a new bound challenge + authorization
  // while keeping the existing verified Face Verification ticket and logical idempotencyKey.
  onStatusChange?.("Checking your location...");
  const freshLocation = await acquireLocation({
    maxAccuracyMeters:
      securityContext.maxGpsAccuracyMeters ||
      WEB_SECURITY_GPS_CONFIG.DEFAULT_MAX_ACCURACY_M,
    maxAgeMs: WEB_SECURITY_GPS_CONFIG.MAX_FRESHNESS_AGE_MS,
  });

  assertSessionActive(
    securityContext.sessionSnapshot,
    getSessionSnapshot,
    signal
  );

  const driftMeters = calculateCoordinatesDistanceMeters(
    securityContext.location,
    freshLocation
  );
  const movedMaterially =
    !Number.isFinite(driftMeters) ||
    driftMeters > COORDINATE_BINDING_MAX_DRIFT_METERS;

  if (!isTokenExpired && !movedMaterially) {
    return {
      ...securityContext,
      location: freshLocation,
    };
  }

  if (isTokenExpired) {
    throw createAttendanceSecurityError(
      "SECURITY_AUTHORIZATION_EXPIRED",
      SECURITY_ERROR_MESSAGES.SECURITY_AUTHORIZATION_EXPIRED
    );
  }

  const reVerified = await runAttendanceSecurityPrecheck({
    attendanceType: securityContext.attendanceType,
    createChallenge,
    verifySecurity,
    acquireLocation: async () => freshLocation,
    getSessionSnapshot,
    onStatusChange,
    signal,
    appVersion,
    idempotencyKey: securityContext.idempotencyKey,
    nowFn,
  });

  return reVerified;
};

export const prepareContinuationCheckoutState = ({
  securityContext,
  payload,
  selfie,
  verificationId,
  responseData,
  nowFn = Date.now,
} = {}) => {
  const existingExpiry = Number(securityContext?.authorizationExpiresAtMs || 0);
  const graceExpiry = nowFn() + CHECKOUT_REASON_GRACE_MS;
  const serverExpiryRaw =
    responseData?.authorizationExpiresAtUtc ?? responseData?.AuthorizationExpiresAtUtc;
  const parsedServerExpiry = serverExpiryRaw ? Date.parse(String(serverExpiryRaw)) : Number.NaN;
  const resolvedExpiry = Number.isFinite(parsedServerExpiry)
    ? parsedServerExpiry
    : Math.max(existingExpiry, graceExpiry);

  return {
    payload,
    selfie,
    verificationId: responseData?.verificationId || verificationId || null,
    securityAttemptId:
      responseData?.securityAttemptId || securityContext?.attemptId || null,
    securityAuthorizationToken:
      securityContext?.securityAuthorizationToken || null,
    idempotencyKey:
      securityContext?.idempotencyKey ||
      createAttendanceSecurityIdempotencyKey(),
    distanceMeters: responseData?.distanceMeters ?? null,
    thresholdMeters: responseData?.thresholdMeters ?? 500,
    authorizationExpiresAtUtc: serverExpiryRaw || null,
    authorizationExpiresAtMs: resolvedExpiry,
    sessionSnapshot: securityContext?.sessionSnapshot || null,
  };
};

export const isContinuationExpired = (pendingCheckoutData, nowFn = Date.now) => {
  if (!pendingCheckoutData) {
    return true;
  }

  const deadline = Number(pendingCheckoutData.authorizationExpiresAtMs || 0);
  return !Number.isFinite(deadline) || nowFn() >= deadline;
};

export const reconcileUncertainAttendanceSubmission = async ({
  attendanceType,
  getWeeklyAttendanceFn,
  todayStr,
  formatDateKeyFn,
} = {}) => {
  try {
    const res = await getWeeklyAttendanceFn({ dedupe: false, cacheTTL: 0 });
    const raw = res?.data;
    const rows = Array.isArray(raw)
      ? raw
      : Array.isArray(raw?.$values)
        ? raw.$values
        : Array.isArray(raw?.data)
          ? raw.data
          : [];

    const todayRow = rows.find((item) => {
      const rawDate = item?.date ?? item?.Date;
      if (!rawDate) return false;
      return formatDateKeyFn(rawDate) === todayStr;
    });

    if (!todayRow) {
      return { reconciled: false, todayRow: null, rows };
    }

    const checkInVal = todayRow.checkIn ?? todayRow.CheckIn;
    const checkOutVal =
      todayRow.checkOut ??
      todayRow.CheckOut ??
      todayRow.checkOutTime ??
      todayRow.checkoutTime;

    const isRecorded =
      attendanceType === "CheckOut"
        ? Boolean(checkOutVal && String(checkOutVal).trim() !== "--")
        : Boolean(checkInVal && String(checkInVal).trim() !== "--");

    return {
      reconciled: isRecorded,
      todayRow,
      rows,
    };
  } catch {
    return { reconciled: false, todayRow: null, rows: [] };
  }
};
