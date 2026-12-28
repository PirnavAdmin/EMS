import test from "node:test";
import assert from "node:assert/strict";
import {
  acquireFreshAttendanceLocation,
  getGeolocationErrorMessage,
  validateWebLocationReading,
} from "./gpsLocation.js";
import {
  ATTENDANCE_SECURITY_MODES,
  ATTENDANCE_SECURITY_PLATFORM,
  buildAttendanceSecurityChallengePayload,
  buildAttendanceSecurityVerifyPayload,
  createAttendanceSecurityIdempotencyKey,
  isRestartableSecurityErrorCode,
  mapAttendanceSecurityError,
  validateChallengeResponse,
  validateVerificationResponse,
} from "../services/attendanceSecurityContract.js";
import {
  buildAttendanceMultipartFormData,
  ensureSecurityContinuityBeforeSubmit,
  hasAuthSessionChanged,
  isContinuationExpired,
  prepareContinuationCheckoutState,
  reconcileUncertainAttendanceSubmission,
  runAttendanceSecurityPrecheck,
} from "./attendanceSecurityFlow.js";

const mockGeolocation = (geoImpl, isSecureContext = true) => {
  const prevNavigator = globalThis.navigator;
  const prevWindow = globalThis.window;

  Object.defineProperty(globalThis, "navigator", {
    configurable: true,
    value: { geolocation: geoImpl },
  });
  Object.defineProperty(globalThis, "window", {
    configurable: true,
    value: {
      isSecureContext,
      location: {
        protocol: isSecureContext ? "https:" : "http:",
        hostname: isSecureContext ? "app.peoplehrsync.com" : "insecure.example.com",
      },
    },
  });

  return () => {
    Object.defineProperty(globalThis, "navigator", {
      configurable: true,
      value: prevNavigator,
    });
    Object.defineProperty(globalThis, "window", {
      configurable: true,
      value: prevWindow,
    });
  };
};

const makeChallengeResponse = (overrides = {}) => ({
  attemptId: "att-1111-2222-3333-4444",
  challengeNonce: "nonce-secret-xyz",
  attendanceType: "CheckIn",
  platform: "Web",
  effectiveMode: "AUDIT_ONLY",
  attendanceMode: "Office",
  requireIntegrityToken: false,
  requireGeofence: true,
  maxGpsAccuracyMeters: 200,
  issuedAtUtc: new Date().toISOString(),
  expiresAtUtc: new Date(Date.now() + 180000).toISOString(),
  approvedGeofences: [{ id: 1, name: "HQ", radiusMeters: 150 }],
  ...overrides,
});

const makeVerifyResponse = (overrides = {}) => ({
  attemptId: "att-1111-2222-3333-4444",
  authorized: true,
  securityAuthorizationToken: "sec-token-abc",
  authorizationExpiresAtUtc: new Date(Date.now() + 300000).toISOString(),
  effectiveMode: "AUDIT_ONLY",
  attendanceMode: "Office",
  integrityStatus: "WebPolicyChecked",
  locationStatus: "Valid",
  distanceMeters: 25,
  geofenceRadiusMeters: 150,
  errorCode: null,
  message: "Attendance security verification passed.",
  ...overrides,
});

const makeValidLocation = (overrides = {}) => ({
  latitude: 17.440081,
  longitude: 78.382105,
  accuracy: 18.5,
  timestamp: Date.now() - 2000,
  ...overrides,
});

// 1, 2, 3. Challenge creation CheckIn, CheckOut, and platform "Web"
test("1-3: challenge payload uses CheckIn/CheckOut, platform Web, empty deviceIdHash, optional appVersion", () => {
  const checkInPayload = buildAttendanceSecurityChallengePayload({
    attendanceType: "CheckIn",
    appVersion: "1.2.3",
  });
  assert.deepEqual(checkInPayload, {
    attendanceType: "CheckIn",
    platform: "Web",
    deviceIdHash: "",
    appVersion: "1.2.3",
  });

  const checkOutPayload = buildAttendanceSecurityChallengePayload({
    attendanceType: "CheckOut",
    appVersion: "",
  });
  assert.deepEqual(checkOutPayload, {
    attendanceType: "CheckOut",
    platform: ATTENDANCE_SECURITY_PLATFORM,
    deviceIdHash: "",
  });

  assert.throws(
    () => buildAttendanceSecurityChallengePayload({ attendanceType: "Break" }),
    (err) => err.code === "INVALID_REQUEST"
  );
});

// 4. Invalid challenge response
test("4: validateChallengeResponse rejects missing fields, action mismatch, and non-Web platform", () => {
  assert.throws(
    () => validateChallengeResponse(null, "CheckIn"),
    (err) => err.code === "INVALID_CHALLENGE_RESPONSE"
  );

  assert.throws(
    () =>
      validateChallengeResponse(
        makeChallengeResponse({ challengeNonce: "" }),
        "CheckIn"
      ),
    (err) => err.code === "INVALID_CHALLENGE_RESPONSE"
  );

  assert.throws(
    () =>
      validateChallengeResponse(
        makeChallengeResponse({ attendanceType: "CheckOut" }),
        "CheckIn"
      ),
    (err) => err.code === "INVALID_CHALLENGE_RESPONSE"
  );

  assert.throws(
    () =>
      validateChallengeResponse(
        makeChallengeResponse({ platform: "Android" }),
        "CheckIn"
      ),
    (err) => err.code === "PLATFORM_MISMATCH"
  );
});

// 5. Challenge expiry
test("5: validateChallengeResponse rejects expired challenge", () => {
  assert.throws(
    () =>
      validateChallengeResponse(
        makeChallengeResponse({
          expiresAtUtc: new Date(Date.now() - 1000).toISOString(),
        }),
        "CheckIn"
      ),
    (err) => err.code === "CHALLENGE_EXPIRED"
  );
});

// 6. Browser GPS permission denied
test("6: acquireFreshAttendanceLocation handles permission denied with user guidance", async () => {
  const restore = mockGeolocation({
    getCurrentPosition(_success, error) {
      error({ code: 1, message: "Permission denied" });
    },
  });

  try {
    await assert.rejects(
      () => acquireFreshAttendanceLocation(),
      (err) =>
        err.code === 1 &&
        /browser site settings/i.test(getGeolocationErrorMessage(err))
    );
  } finally {
    restore();
  }
});

// 7. Browser GPS unavailable
test("7: acquireFreshAttendanceLocation handles position unavailable", async () => {
  const restore = mockGeolocation({
    getCurrentPosition(_success, error) {
      error({ code: 2, message: "Position unavailable" });
    },
  });

  try {
    await assert.rejects(
      () => acquireFreshAttendanceLocation(),
      (err) => err.code === 2
    );
  } finally {
    restore();
  }
});

// 8. Browser location timeout & maximumAge: 0
test("8: acquireFreshAttendanceLocation passes maximumAge: 0, timeout: 20000 and handles timeout", async () => {
  let receivedOptions = null;
  const restore = mockGeolocation({
    getCurrentPosition(_success, error, options) {
      receivedOptions = options;
      error({ code: 3, message: "Timeout" });
    },
  });

  try {
    await assert.rejects(
      () => acquireFreshAttendanceLocation(),
      (err) => err.code === 3
    );
    assert.equal(receivedOptions.enableHighAccuracy, true);
    assert.equal(receivedOptions.maximumAge, 0);
    assert.equal(receivedOptions.timeout, 20000);
  } finally {
    restore();
  }
});

// 9. Insecure context
test("9: acquireFreshAttendanceLocation blocks insecure HTTP context", async () => {
  const restore = mockGeolocation(
    {
      getCurrentPosition() {
        throw new Error("Should not call geolocation on insecure origin");
      },
    },
    false
  );

  try {
    await assert.rejects(
      () => acquireFreshAttendanceLocation(),
      (err) => err.code === "INSECURE_CONTEXT"
    );
  } finally {
    restore();
  }
});

// 10, 11, 12. Invalid coordinate ranges, poor GPS accuracy, stale timestamp + preserves position.timestamp
test("10-12: location validation rejects invalid ranges, poor accuracy (>200m), stale timestamps, and preserves browser timestamp", async () => {
  assert.throws(
    () =>
      validateWebLocationReading({
        latitude: 91,
        longitude: 78,
        accuracy: 15,
        timestamp: Date.now(),
      }),
    (err) => err.code === "INVALID_LOCATION"
  );

  assert.throws(
    () =>
      validateWebLocationReading({
        latitude: 17.4,
        longitude: 181,
        accuracy: 15,
        timestamp: Date.now(),
      }),
    (err) => err.code === "INVALID_LOCATION"
  );

  assert.throws(
    () =>
      validateWebLocationReading({
        latitude: 0,
        longitude: 0,
        accuracy: 15,
        timestamp: Date.now(),
      }),
    (err) => err.code === "INVALID_LOCATION"
  );

  assert.throws(
    () =>
      validateWebLocationReading(
        {
          latitude: 17.44,
          longitude: 78.38,
          accuracy: 245,
          timestamp: Date.now(),
        },
        { maxAccuracyMeters: 200 }
      ),
    (err) => err.code === "GPS_ACCURACY_EXCEEDED"
  );

  assert.throws(
    () =>
      validateWebLocationReading(
        {
          latitude: 17.44,
          longitude: 78.38,
          accuracy: 15,
          timestamp: Date.now() - 45000,
        },
        { maxAgeMs: 30000 }
      ),
    (err) => err.code === "STALE_LOCATION_FIX"
  );

  const exactFixTimestamp = Date.now() - 4321;
  const restore = mockGeolocation({
    getCurrentPosition(success) {
      success({
        coords: { latitude: 17.440081, longitude: 78.382105, accuracy: 18.25 },
        timestamp: exactFixTimestamp,
      });
    },
  });

  try {
    const loc = await acquireFreshAttendanceLocation({ maxAccuracyMeters: 200 });
    assert.equal(loc.timestamp, exactFixTimestamp);
    assert.equal(loc.accuracy, 18.25);
  } finally {
    restore();
  }
});

// 13, 19, 20. Successful verification, no integrityToken, no fabricated mock signal
test("13, 19, 20: verify payload sends numeric coords/timestamp, omits integrityToken/requestHash and omits isMockLocationReported", () => {
  const loc = makeValidLocation();
  const payload = buildAttendanceSecurityVerifyPayload({
    attemptId: "att-1",
    location: loc,
  });

  assert.equal(payload.platform, "Web");
  assert.equal(typeof payload.latitude, "number");
  assert.equal(typeof payload.longitude, "number");
  assert.equal(typeof payload.accuracyMeters, "number");
  assert.equal(typeof payload.locationTimestampMs, "number");
  assert.equal(payload.locationTimestampMs, loc.timestamp);
  assert.equal("integrityToken" in payload, false);
  assert.equal("requestHash" in payload, false);
  assert.equal("isMockLocationReported" in payload, false);

  const verified = validateVerificationResponse(
    makeVerifyResponse({ attemptId: "att-1" }),
    "att-1"
  );
  assert.equal(verified.authorized, true);
  assert.equal(verified.securityAuthorizationToken, "sec-token-abc");
});

// 14, 15, 16, 17, 18. Unauthorized, Geofence rejected, Missing token, Expired token, Attempt mismatch
test("14-18: verification response validation enforces authorized flag, geofence code, token presence, expiry, and attemptId match", () => {
  assert.throws(
    () =>
      validateVerificationResponse(
        makeVerifyResponse({
          authorized: false,
          securityAuthorizationToken: null,
          errorCode: "OUT_OF_GEOFENCE",
          message: "Raw distance diagnostic 512m",
        }),
        "att-1111-2222-3333-4444"
      ),
    (err) => err.code === "OUT_OF_GEOFENCE"
  );

  assert.throws(
    () =>
      validateVerificationResponse(
        makeVerifyResponse({ securityAuthorizationToken: "" }),
        "att-1111-2222-3333-4444"
      ),
    (err) => err.code === "SECURITY_AUTHORIZATION_INCOMPLETE"
  );

  assert.throws(
    () =>
      validateVerificationResponse(
        makeVerifyResponse({
          authorizationExpiresAtUtc: new Date(Date.now() - 5000).toISOString(),
        }),
        "att-1111-2222-3333-4444"
      ),
    (err) => err.code === "SECURITY_AUTHORIZATION_EXPIRED"
  );

  assert.throws(
    () =>
      validateVerificationResponse(
        makeVerifyResponse({ attemptId: "different-attempt" }),
        "att-1111-2222-3333-4444"
      ),
    (err) => err.code === "CHALLENGE_OWNERSHIP_MISMATCH"
  );
});

// 21, 22, 23, 24. Check-In & Check-Out multipart fields preserve Face Verification & IdempotencyKey
test("21-24: multipart FormData preserves Face Verification fields and adds SecurityAttemptId, SecurityAuthorizationToken, IdempotencyKey", () => {
  const selfie = new Blob(["fake-jpg"], { type: "image/jpeg" });
  const idemKey = createAttendanceSecurityIdempotencyKey();

  const checkInForm = buildAttendanceMultipartFormData({
    payload: { latitude: 17.440081, longitude: 78.382105, address: "Office HQ" },
    selfie,
    verificationId: "face-verif-123",
    securityAttemptId: "sec-attempt-999",
    securityAuthorizationToken: "sec-token-abc",
    idempotencyKey: idemKey,
  });

  assert.equal(checkInForm.get("Latitude"), "17.440081");
  assert.equal(checkInForm.get("Longitude"), "78.382105");
  assert.equal(checkInForm.get("Address"), "Office HQ");
  assert.equal(checkInForm.get("VerificationId"), "face-verif-123");
  assert.equal(checkInForm.get("LivenessVerificationToken"), "face-verif-123");
  assert.equal(checkInForm.get("SecurityAttemptId"), "sec-attempt-999");
  assert.equal(checkInForm.get("SecurityAuthorizationToken"), "sec-token-abc");
  assert.equal(checkInForm.get("IdempotencyKey"), idemKey);
  assert.ok(checkInForm.get("Selfie"));

  const checkOutForm = buildAttendanceMultipartFormData({
    payload: { latitude: 17.450081, longitude: 78.392105 },
    selfie,
    locationChangeReason: "Client site meeting across town",
    verificationId: "face-verif-456",
    securityAttemptId: "sec-attempt-888",
    securityAuthorizationToken: "sec-token-xyz",
    idempotencyKey: idemKey,
  });

  assert.equal(
    checkOutForm.get("LocationChangeReason"),
    "Client site meeting across town"
  );
  assert.equal(checkOutForm.get("VerificationId"), "face-verif-456");
  assert.equal(checkOutForm.get("SecurityAttemptId"), "sec-attempt-888");
  assert.equal(checkOutForm.get("SecurityAuthorizationToken"), "sec-token-xyz");
  assert.equal(checkOutForm.get("IdempotencyKey"), idemKey);
});

// 25, 26, 27. Checkout 500m reason continuation & expiration
test("25-27: checkout reason continuation preserves selfie, face ticket, security tokens, idempotencyKey, 500m threshold, and checks expiry", () => {
  const selfie = new Blob(["selfie"], { type: "image/jpeg" });
  const now = Date.now();
  const securityContext = {
    attemptId: "sec-attempt-co",
    securityAuthorizationToken: "sec-tok-co",
    idempotencyKey: "idem-co-1",
    authorizationExpiresAtMs: now + 60000,
    sessionSnapshot: { token: "jwt-1", employeeId: "E1", organizationId: "4" },
  };

  const serverDeadline = new Date(now + 180000).toISOString();
  const continuationWithServerExpiry = prepareContinuationCheckoutState({
    securityContext,
    payload: makeValidLocation(),
    selfie,
    verificationId: "face-co-1",
    responseData: {
      requiresReason: true,
      verificationId: "face-co-1",
      securityAttemptId: "sec-attempt-co",
      authorizationExpiresAtUtc: serverDeadline,
      distanceMeters: 742.5,
      thresholdMeters: 500,
    },
    nowFn: () => now,
  });

  assert.equal(continuationWithServerExpiry.authorizationExpiresAtUtc, serverDeadline);
  assert.equal(continuationWithServerExpiry.authorizationExpiresAtMs, Date.parse(serverDeadline));
  assert.equal(isContinuationExpired(continuationWithServerExpiry, () => now + 179000), false);
  assert.equal(isContinuationExpired(continuationWithServerExpiry, () => now + 181000), true);

  const continuation = prepareContinuationCheckoutState({
    securityContext,
    payload: makeValidLocation(),
    selfie,
    verificationId: "face-co-1",
    responseData: {
      requiresReason: true,
      verificationId: "face-co-1",
      securityAttemptId: "sec-attempt-co",
      distanceMeters: 742.5,
      thresholdMeters: 500,
    },
    nowFn: () => now,
  });

  assert.equal(continuation.thresholdMeters, 500);
  assert.equal(continuation.verificationId, "face-co-1");
  assert.equal(continuation.securityAttemptId, "sec-attempt-co");
  assert.equal(continuation.securityAuthorizationToken, "sec-tok-co");
  assert.equal(continuation.idempotencyKey, "idem-co-1");
  assert.equal(continuation.selfie, selfie);
  assert.equal(isContinuationExpired(continuation, () => now + 60000), false);
  assert.equal(isContinuationExpired(continuation, () => now + 300001), true);
});

// 28. Double-click / overlapping flow prevention & coordinate drift re-verification
test("28: continuity guard prevents missing authorization and re-verifies when location drifts >80m after long face check", async () => {
  await assert.rejects(
    () => ensureSecurityContinuityBeforeSubmit({ securityContext: null }),
    (err) => err.code === "SECURITY_AUTHORIZATION_REQUIRED"
  );

  let challengeCalls = 0;
  let verifyCalls = 0;
  const now = Date.now();
  const staleCtx = {
    attendanceType: "CheckIn",
    attemptId: "old-attempt",
    securityAuthorizationToken: "old-tok",
    authorizationExpiresAtMs: now + 240000,
    idempotencyKey: "idem-preserve-1",
    maxGpsAccuracyMeters: 200,
    location: {
      latitude: 17.440081,
      longitude: 78.382105,
      accuracy: 20,
      timestamp: now - 40000, // older than 30s freshness window
    },
    sessionSnapshot: { token: "t1", employeeId: "E1", organizationId: "4" },
  };

  // Drifted ~350m north
  const driftedLoc = {
    latitude: 17.443281,
    longitude: 78.382105,
    accuracy: 15,
    timestamp: now,
  };

  const updatedCtx = await ensureSecurityContinuityBeforeSubmit({
    securityContext: staleCtx,
    createChallenge: async () => {
      challengeCalls += 1;
      return validateChallengeResponse(
        makeChallengeResponse({ attemptId: "new-attempt" }),
        "CheckIn"
      );
    },
    verifySecurity: async ({ attemptId }) => {
      verifyCalls += 1;
      return validateVerificationResponse(
        makeVerifyResponse({ attemptId }),
        attemptId
      );
    },
    acquireLocation: async () => driftedLoc,
    getSessionSnapshot: () => ({ token: "t1", employeeId: "E1", organizationId: "4" }),
    nowFn: () => now,
  });

  assert.equal(challengeCalls, 1);
  assert.equal(verifyCalls, 1);
  assert.equal(updatedCtx.attemptId, "new-attempt");
  assert.equal(updatedCtx.idempotencyKey, "idem-preserve-1");
});

// 29. Logout / account replacement isolation
test("29: runAttendanceSecurityPrecheck aborts and rejects when auth session or account changes mid-flow", async () => {
  let activeSnapshot = { token: "jwt-a", employeeId: "EMP1", organizationId: "4" };

  assert.equal(
    hasAuthSessionChanged(activeSnapshot, {
      token: "jwt-b",
      employeeId: "EMP2",
      organizationId: "4",
    }),
    true
  );

  await assert.rejects(
    () =>
      runAttendanceSecurityPrecheck({
        attendanceType: "CheckIn",
        createChallenge: async () =>
          validateChallengeResponse(makeChallengeResponse(), "CheckIn"),
        acquireLocation: async () => {
          // Simulate account switch during GPS wait
          activeSnapshot = { token: "jwt-b", employeeId: "EMP2", organizationId: "4" };
          return makeValidLocation();
        },
        verifySecurity: async () => {
          throw new Error("Should not call verify after session change");
        },
        getSessionSnapshot: () => activeSnapshot,
      }),
    (err) => err.code === "SESSION_CHANGED"
  );
});

// 30. Network timeout reconciliation
test("30: reconcileUncertainAttendanceSubmission confirms server-committed CheckIn/CheckOut without duplicate POST", async () => {
  const todayStr = "2026-12-24";
  const formatDateKeyFn = (d) => String(d).slice(0, 10);

  const recIn = await reconcileUncertainAttendanceSubmission({
    attendanceType: "CheckIn",
    getWeeklyAttendanceFn: async () => ({
      data: [{ date: "2026-12-24T00:00:00", checkIn: "09:15:00", checkOut: null }],
    }),
    todayStr,
    formatDateKeyFn,
  });
  assert.equal(recIn.reconciled, true);

  const recOutMissing = await reconcileUncertainAttendanceSubmission({
    attendanceType: "CheckOut",
    getWeeklyAttendanceFn: async () => ({
      data: [{ date: "2026-12-24T00:00:00", checkIn: "09:15:00", checkOut: "--" }],
    }),
    todayStr,
    formatDateKeyFn,
  });
  assert.equal(recOutMissing.reconciled, false);
});

// 31 & 32. AUDIT_ONLY vs ENFORCED mode behavior + backend error code mapping
test("31-32: AUDIT_ONLY and ENFORCED modes map responses and reject bypasses properly", async () => {
  const auditCtx = await runAttendanceSecurityPrecheck({
    attendanceType: "CheckIn",
    createChallenge: async () =>
      validateChallengeResponse(
        makeChallengeResponse({ effectiveMode: ATTENDANCE_SECURITY_MODES.AUDIT_ONLY }),
        "CheckIn"
      ),
    acquireLocation: async () => makeValidLocation(),
    verifySecurity: async ({ attemptId }) =>
      validateVerificationResponse(
        makeVerifyResponse({
          attemptId,
          effectiveMode: ATTENDANCE_SECURITY_MODES.AUDIT_ONLY,
          authorized: true,
        }),
        attemptId
      ),
  });
  assert.equal(auditCtx.effectiveMode, "AUDIT_ONLY");
  assert.ok(auditCtx.securityAuthorizationToken);

  await assert.rejects(
    () =>
      runAttendanceSecurityPrecheck({
        attendanceType: "CheckIn",
        createChallenge: async () =>
          validateChallengeResponse(
            makeChallengeResponse({ effectiveMode: ATTENDANCE_SECURITY_MODES.ENFORCED }),
            "CheckIn"
          ),
        acquireLocation: async () => makeValidLocation(),
        verifySecurity: async () => {
          throw {
            response: {
              status: 403,
              data: {
                errorCode: "OUT_OF_GEOFENCE",
                message: "Distance 950m > 150m",
              },
            },
          };
        },
      }),
    (err) =>
      /outside the approved attendance area/i.test(mapAttendanceSecurityError(err))
  );

  // Verify error mapping covers documented backend codes safely
  for (const code of [
    "TENANT_SPOOFING_DETECTED",
    "CHALLENGE_EXPIRED",
    "SECURITY_AUTHORIZATION_EXPIRED",
    "SECURITY_AUTHORIZATION_REUSED",
    "RATE_LIMIT_EXCEEDED",
    "INTEGRITY_UNAVAILABLE",
  ]) {
    const msg = mapAttendanceSecurityError({ response: { status: 403, data: { errorCode: code } } });
    assert.ok(msg && msg.length > 10);
  }
  assert.equal(isRestartableSecurityErrorCode("CHALLENGE_EXPIRED"), true);
  assert.equal(isRestartableSecurityErrorCode("OUT_OF_GEOFENCE"), false);
});
