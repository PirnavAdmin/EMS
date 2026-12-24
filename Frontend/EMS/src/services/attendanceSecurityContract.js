export const ATTENDANCE_SECURITY_PLATFORM = "Web";
export const ATTENDANCE_SECURITY_MODES = Object.freeze({
  DISABLED: "DISABLED",
  AUDIT_ONLY: "AUDIT_ONLY",
  ENFORCED: "ENFORCED",
});

export const VALID_ATTENDANCE_TYPES = new Set(["CheckIn", "CheckOut"]);

export const SECURITY_ERROR_MESSAGES = Object.freeze({
  INVALID_REQUEST: "Unable to verify attendance details. Please try again.",
  INVALID_LOCATION: "Your location could not be verified. Please try again.",
  GPS_ACCURACY_EXCEEDED:
    "Your GPS accuracy is too low right now. Please move to a clearer area and try again.",
  STALE_LOCATION_FIX:
    "Your location reading is outdated. Please refresh location and try again.",
  INTEGRITY_TOKEN_MISSING:
    "Security verification could not be completed. Please try again.",
  MISSING_OFFICE_GEOFENCE:
    "No office attendance zone is configured for your organization. Please contact HR.",
  PLATFORM_MISMATCH:
    "Attendance security session mismatch. Please start again.",
  UNAUTHORIZED: "Your session has expired. Please sign in again.",
  EMPLOYEE_NOT_FOUND:
    "Your employee profile could not be verified. Please contact HR.",
  TENANT_SPOOFING_DETECTED:
    "Organization session mismatch detected. Please sign out and sign in again.",
  CROSS_TENANT_CHALLENGE:
    "Attendance security challenge is invalid for your organization. Please start again.",
  CHALLENGE_OWNERSHIP_MISMATCH:
    "Attendance security challenge does not match your account. Please sign in again.",
  OUT_OF_GEOFENCE:
    "Your location is outside the approved attendance area.",
  MOCK_LOCATION_DETECTED:
    "Location verification failed security policy. Please disable any location-spoofing tools and try again.",
  INTEGRITY_PACKAGE_MISMATCH:
    "Security verification failed policy checks. Please try again.",
  INTEGRITY_REQUEST_HASH_MISMATCH:
    "Security verification mismatch. Please start again.",
  INTEGRITY_APP_UNRECOGNIZED:
    "Security verification failed policy checks. Please contact HR.",
  INTEGRITY_DEVICE_UNTRUSTED:
    "Device integrity check failed policy requirements. Please contact HR.",
  CHALLENGE_NOT_FOUND:
    "Verification session was not found or expired. Please start again.",
  CHALLENGE_REPLAYED:
    "This verification attempt has already been used. Please start again.",
  SECURITY_AUTHORIZATION_REUSED:
    "Your verification has already been used. Please start again.",
  CHALLENGE_EXPIRED: "Your verification expired. Please start again.",
  SECURITY_AUTHORIZATION_EXPIRED:
    "Your verification expired. Please start again.",
  RATE_LIMIT_EXCEEDED:
    "Too many attendance verification attempts. Please wait a minute and try again.",
  INTEGRITY_UNAVAILABLE:
    "Attendance security verification is temporarily unavailable. Please try again shortly.",
  WEB_ATTENDANCE_DISABLED:
    "Web browser attendance is disabled by your organization policy.",
  SECURITY_AUTHORIZATION_REQUIRED:
    "Attendance security verification is required before marking attendance.",
  SECURITY_AUTHORIZATION_INCOMPLETE:
    "Attendance security verification was incomplete. Please try again.",
  SECURITY_AUTHORIZATION_NOT_VERIFIED:
    "Attendance security verification did not pass. Please try again.",
  SECURITY_TOKEN_MISMATCH:
    "Your verification token is invalid. Please start again.",
  LOCATION_BINDING_MISMATCH:
    "Your location changed significantly after verification. Please verify your location again.",
  SESSION_CHANGED:
    "Your session or account changed during verification. Please sign in and start again.",
  INSECURE_CONTEXT:
    "Location capture requires a secure HTTPS connection.",
  UNSUPPORTED: "Geolocation is not supported by your browser.",
});

const RESTARTABLE_SECURITY_CODES = new Set([
  "CHALLENGE_NOT_FOUND",
  "CHALLENGE_EXPIRED",
  "CHALLENGE_REPLAYED",
  "SECURITY_AUTHORIZATION_EXPIRED",
  "SECURITY_AUTHORIZATION_REUSED",
  "SECURITY_AUTHORIZATION_NOT_VERIFIED",
  "SECURITY_TOKEN_MISMATCH",
  "LOCATION_BINDING_MISMATCH",
  "PLATFORM_MISMATCH",
  "CROSS_TENANT_CHALLENGE",
  "CHALLENGE_OWNERSHIP_MISMATCH",
  "SESSION_CHANGED",
]);

export const isRestartableSecurityErrorCode = (code) =>
  Boolean(code && RESTARTABLE_SECURITY_CODES.has(String(code).trim()));

export const resolveWebAppVersion = () => {
  try {
    const envVersion = import.meta?.env?.VITE_APP_VERSION;
    if (typeof envVersion === "string" && envVersion.trim()) {
      return envVersion.trim();
    }
  } catch {
    // Ignore outside Vite bundler environments.
  }

  return "";
};

export const createAttendanceSecurityIdempotencyKey = () => {
  if (typeof globalThis?.crypto?.randomUUID === "function") {
    return globalThis.crypto.randomUUID();
  }

  const ts = Date.now().toString(16);
  const randA = Math.floor(Math.random() * 0xffffffff)
    .toString(16)
    .padStart(8, "0");
  const randB = Math.floor(Math.random() * 0xffffffff)
    .toString(16)
    .padStart(8, "0");
  return `web-${ts}-${randA}-${randB}`;
};

export const createAttendanceSecurityError = (code, message, extra = {}) => {
  const error = new Error(message || code);
  error.code = code;
  Object.assign(error, extra);
  return error;
};

export const normalizeAttendanceType = (attendanceType) => {
  const normalized = String(attendanceType || "").trim();
  if (!VALID_ATTENDANCE_TYPES.has(normalized)) {
    throw createAttendanceSecurityError(
      "INVALID_REQUEST",
      "AttendanceType must be CheckIn or CheckOut."
    );
  }
  return normalized;
};

export const buildAttendanceSecurityChallengePayload = ({
  attendanceType,
  appVersion,
} = {}) => {
  const normalizedType = normalizeAttendanceType(attendanceType);
  const resolvedVersion =
    typeof appVersion === "string"
      ? appVersion.trim()
      : resolveWebAppVersion();

  const payload = {
    attendanceType: normalizedType,
    platform: ATTENDANCE_SECURITY_PLATFORM,
    deviceIdHash: "",
  };

  if (resolvedVersion) {
    payload.appVersion = resolvedVersion;
  }

  return payload;
};

export const validateChallengeResponse = (
  data,
  expectedAttendanceType,
  nowMs = Date.now()
) => {
  if (!data || typeof data !== "object") {
    throw createAttendanceSecurityError(
      "INVALID_CHALLENGE_RESPONSE",
      "Attendance security service returned an invalid challenge."
    );
  }

  const attemptId = String(data.attemptId ?? data.AttemptId ?? "").trim();
  const challengeNonce = String(
    data.challengeNonce ?? data.ChallengeNonce ?? ""
  ).trim();
  const attendanceType = String(
    data.attendanceType ?? data.AttendanceType ?? ""
  ).trim();
  const platform = String(data.platform ?? data.Platform ?? "").trim();
  const expiresAtUtc = String(
    data.expiresAtUtc ?? data.ExpiresAtUtc ?? ""
  ).trim();

  if (!attemptId || !challengeNonce) {
    throw createAttendanceSecurityError(
      "INVALID_CHALLENGE_RESPONSE",
      "Attendance security challenge was incomplete. Please try again."
    );
  }

  if (
    expectedAttendanceType &&
    attendanceType &&
    attendanceType !== expectedAttendanceType
  ) {
    throw createAttendanceSecurityError(
      "INVALID_CHALLENGE_RESPONSE",
      "Attendance security challenge action did not match request."
    );
  }

  if (platform && platform !== ATTENDANCE_SECURITY_PLATFORM) {
    throw createAttendanceSecurityError(
      "PLATFORM_MISMATCH",
      "Attendance security challenge platform mismatch."
    );
  }

  const expiresAtMs = Date.parse(expiresAtUtc);
  if (!Number.isFinite(expiresAtMs) || expiresAtMs <= nowMs) {
    throw createAttendanceSecurityError(
      "CHALLENGE_EXPIRED",
      SECURITY_ERROR_MESSAGES.CHALLENGE_EXPIRED
    );
  }

  const effectiveMode = String(
    data.effectiveMode ?? data.EffectiveMode ?? ATTENDANCE_SECURITY_MODES.AUDIT_ONLY
  )
    .trim()
    .toUpperCase();

  const rawMaxAcc = Number(
    data.maxGpsAccuracyMeters ?? data.MaxGpsAccuracyMeters ?? 200
  );
  const maxGpsAccuracyMeters =
    Number.isFinite(rawMaxAcc) && rawMaxAcc > 0 ? rawMaxAcc : 200;

  return {
    attemptId,
    challengeNonce,
    attendanceType: attendanceType || expectedAttendanceType,
    platform: platform || ATTENDANCE_SECURITY_PLATFORM,
    effectiveMode,
    attendanceMode: String(data.attendanceMode ?? data.AttendanceMode ?? "Office").trim(),
    requireIntegrityToken: Boolean(
      data.requireIntegrityToken ?? data.RequireIntegrityToken ?? false
    ),
    requireGeofence: Boolean(
      data.requireGeofence ?? data.RequireGeofence ?? false
    ),
    maxGpsAccuracyMeters,
    issuedAtUtc: data.issuedAtUtc ?? data.IssuedAtUtc ?? null,
    expiresAtUtc,
    expiresAtMs,
    approvedGeofences: Array.isArray(data.approvedGeofences ?? data.ApprovedGeofences)
      ? data.approvedGeofences ?? data.ApprovedGeofences
      : [],
  };
};

export const buildAttendanceSecurityVerifyPayload = ({
  attemptId,
  location,
  appVersion,
  faceVerificationSessionId = null,
} = {}) => {
  const normalizedAttemptId = String(attemptId || "").trim();
  if (!normalizedAttemptId) {
    throw createAttendanceSecurityError(
      "INVALID_REQUEST",
      "Security challenge attempt ID is required."
    );
  }

  const latitude = Number(location?.latitude);
  const longitude = Number(location?.longitude);
  const accuracyMeters = Number(location?.accuracy ?? location?.accuracyMeters);
  const locationTimestampMs = Number(
    location?.timestamp ?? location?.locationTimestampMs
  );

  if (
    !Number.isFinite(latitude) ||
    !Number.isFinite(longitude) ||
    !Number.isFinite(accuracyMeters) ||
    !Number.isFinite(locationTimestampMs) ||
    locationTimestampMs <= 0
  ) {
    throw createAttendanceSecurityError(
      "INVALID_LOCATION",
      SECURITY_ERROR_MESSAGES.INVALID_LOCATION
    );
  }

  const resolvedVersion =
    typeof appVersion === "string"
      ? appVersion.trim()
      : resolveWebAppVersion();

  // Web must never fabricate integrityToken, requestHash, or isMockLocationReported.
  const payload = {
    attemptId: normalizedAttemptId,
    platform: ATTENDANCE_SECURITY_PLATFORM,
    latitude,
    longitude,
    accuracyMeters,
    locationTimestampMs,
    deviceIdHash: "",
  };

  if (resolvedVersion) {
    payload.appVersion = resolvedVersion;
  }

  if (faceVerificationSessionId) {
    payload.faceVerificationSessionId = faceVerificationSessionId;
  }

  return payload;
};

export const extractAttendanceErrorCode = (error) => {
  const responseData = error?.response?.data?.data || error?.response?.data || {};
  return (
    responseData?.errorCode ||
    responseData?.ErrorCode ||
    error?.code ||
    null
  );
};

export const mapAttendanceSecurityError = (
  error,
  fallback = "Unable to complete attendance security verification. Please try again."
) => {
  const status = error?.response?.status;
  const responseData = error?.response?.data?.data || error?.response?.data || {};
  const errorCode = extractAttendanceErrorCode(error);

  if (errorCode && SECURITY_ERROR_MESSAGES[errorCode]) {
    return SECURITY_ERROR_MESSAGES[errorCode];
  }

  if (error?.code === 1) {
    return "Location permission is required to record attendance. Enable Location access in your browser settings and try again.";
  }

  if (error?.code === 2) {
    return "Unable to retrieve your location. Ensure device location services are enabled and retry.";
  }

  if (error?.code === 3 || error?.code === "ECONNABORTED") {
    return "The verification request timed out. Please try again.";
  }

  if (status === 401) {
    return SECURITY_ERROR_MESSAGES.UNAUTHORIZED;
  }

  if (status === 429) {
    return SECURITY_ERROR_MESSAGES.RATE_LIMIT_EXCEEDED;
  }

  if (status === 503) {
    return SECURITY_ERROR_MESSAGES.INTEGRITY_UNAVAILABLE;
  }

  if (status === 404) {
    return "Attendance security service is unavailable right now. Please try again later.";
  }

  const backendMessage =
    typeof responseData === "string"
      ? responseData.trim()
      : String(responseData?.message ?? responseData?.Message ?? "").trim();

  if (status && status >= 400 && status < 500 && backendMessage) {
    return backendMessage;
  }

  if (!error?.response && error?.message && error?.code) {
    return error.message;
  }

  return fallback;
};

export const validateVerificationResponse = (
  data,
  expectedAttemptId,
  nowMs = Date.now()
) => {
  if (!data || typeof data !== "object") {
    throw createAttendanceSecurityError(
      "SECURITY_VERIFICATION_FAILED",
      "Attendance security verification returned an invalid response."
    );
  }

  const attemptId = String(data.attemptId ?? data.AttemptId ?? "").trim();
  const authorized = Boolean(data.authorized ?? data.Authorized);
  const securityAuthorizationToken = String(
    data.securityAuthorizationToken ?? data.SecurityAuthorizationToken ?? ""
  ).trim();
  const authorizationExpiresAtUtc = String(
    data.authorizationExpiresAtUtc ?? data.AuthorizationExpiresAtUtc ?? ""
  ).trim();
  const errorCode = data.errorCode ?? data.ErrorCode ?? null;
  const effectiveMode = String(
    data.effectiveMode ?? data.EffectiveMode ?? ATTENDANCE_SECURITY_MODES.AUDIT_ONLY
  )
    .trim()
    .toUpperCase();

  if (!authorized) {
    const resolvedCode = errorCode || "SECURITY_AUTHORIZATION_NOT_VERIFIED";
    throw createAttendanceSecurityError(
      resolvedCode,
      mapAttendanceSecurityError(
        { code: resolvedCode, message: data.message ?? data.Message },
        "Your location could not be verified. Please try again."
      )
    );
  }

  if (!attemptId || attemptId !== String(expectedAttemptId || "").trim()) {
    throw createAttendanceSecurityError(
      "CHALLENGE_OWNERSHIP_MISMATCH",
      SECURITY_ERROR_MESSAGES.CHALLENGE_OWNERSHIP_MISMATCH
    );
  }

  if (!securityAuthorizationToken) {
    throw createAttendanceSecurityError(
      "SECURITY_AUTHORIZATION_INCOMPLETE",
      SECURITY_ERROR_MESSAGES.SECURITY_AUTHORIZATION_INCOMPLETE
    );
  }

  const authorizationExpiresAtMs = Date.parse(authorizationExpiresAtUtc);
  if (
    !Number.isFinite(authorizationExpiresAtMs) ||
    authorizationExpiresAtMs <= nowMs
  ) {
    throw createAttendanceSecurityError(
      "SECURITY_AUTHORIZATION_EXPIRED",
      SECURITY_ERROR_MESSAGES.SECURITY_AUTHORIZATION_EXPIRED
    );
  }

  return {
    attemptId,
    authorized: true,
    securityAuthorizationToken,
    authorizationExpiresAtUtc,
    authorizationExpiresAtMs,
    effectiveMode,
    attendanceMode: String(data.attendanceMode ?? data.AttendanceMode ?? "Office").trim(),
    integrityStatus: String(data.integrityStatus ?? data.IntegrityStatus ?? "").trim(),
    locationStatus: String(data.locationStatus ?? data.LocationStatus ?? "").trim(),
    distanceMeters: data.distanceMeters ?? data.DistanceMeters ?? null,
    geofenceRadiusMeters:
      data.geofenceRadiusMeters ?? data.GeofenceRadiusMeters ?? null,
    errorCode,
    message: String(data.message ?? data.Message ?? "").trim(),
  };
};
