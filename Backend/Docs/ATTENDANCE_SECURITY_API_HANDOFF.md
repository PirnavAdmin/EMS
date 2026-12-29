# PeopleHRSync — Attendance Security API Handoff (P0)

**Target Clients:** React Native (Android `com.pirnav.hrms` & iOS) and React Web  
**Authentication:** Bearer JWT (`Authorization: Bearer <token>`) required on all endpoints. Tenant identity is derived exclusively from the authenticated user's JWT claims; conflicting `X-Organization-Code` / `X-Tenant-ID` headers are rejected with `403 TENANT_SPOOFING_DETECTED`.

---

## 1. End-to-End Attendance Flow

1. **`POST /api/AttendanceSecurity/challenge`** — Start an attendance security attempt (`CheckIn` or `CheckOut`) and obtain `attemptId`, `challengeNonce`, `effectiveMode`, `attendanceMode` (defaults to `"Flexible"` for location-independent attendance; `"Office"` when geofencing is explicitly required), `requireGeofence`, and `canonicalHashTemplate`.
2. **Client Collection & Attestation**
   - Collect GPS (`latitude`, `longitude`, `accuracyMeters`, `locationTimestampMs`, `isMockLocationReported`) and optional network transport metadata (`isVpnOrProxyDetected`, `networkTransport`).
   - **Android (`com.pirnav.hrms`):** Compute `requestHash` using the exact canonicalization rule below and request a Standard Play Integrity token from Google Play Integrity.
   - **Web:** Collect browser geolocation (`latitude`, `longitude`, `accuracyMeters`, `locationTimestampMs`). No mobile attestation token is required; browser coordinates and server-observed network signals are evaluated under Web policy.
   - **iOS:** Send `platform: "iOS"` with location evidence (native App Attest enforcement is currently deferred; `Ios.Enabled = false`).
3. **`POST /api/AttendanceSecurity/verify`** — Submit challenge + location + platform/network evidence. Evaluates anti-spoofing, GPS accuracy/freshness, Play Integrity, VPN/proxy risk signals (audited across all platforms without rejecting VPN usage alone), impossible-travel/device anomalies, and optional geofence rules. On pass (or under `AUDIT_ONLY`), backend returns `securityAuthorizationToken` (single-use opaque token, valid `300s`).
4. **Existing Face Verification (`/api/FaceRecognition/create-session`, `complete-liveness`, `verify`)** — Unchanged; returns `verificationId`.
5. **`POST /api/Attendance/checkin` or `POST /api/Attendance/checkout` (`multipart/form-data`)** — Submit existing payload + `SecurityAttemptId` + `SecurityAuthorizationToken` + optional `IdempotencyKey`.

> **Rollout Behavior:** Current default mode in `appsettings.json` is **`AUDIT_ONLY`**. Legacy clients omitting `SecurityAttemptId` / `SecurityAuthorizationToken` continue operating while all checks are audited. In **`ENFORCED`** mode, missing or invalid security authorizations are rejected (`403`).

---

## 2. Canonical `requestHash` Specification (Android Play Integrity Standard)

Android clients MUST compute `requestHash` before calling `StandardIntegrityTokenProvider.request(...)`:

Canonical UTF-8 string (pipe-delimited, invariant culture formatting):

```
ATTENDANCE_V1|{attemptId}|{challengeNonce}|{attendanceType}|{platform}|{latitude:F6}|{longitude:F6}|{accuracyMeters:F2}|{locationTimestampMs}|{deviceIdHash}
```

Field formatting rules:
- `attemptId`: lowercase hyphenated UUID (`Guid.ToString("D")`) from `/challenge`.
- `challengeNonce`: exact `challengeNonce` string returned by `/challenge`.
- `attendanceType`: `"CheckIn"` or `"CheckOut"`.
- `platform`: `"Android"`.
- `latitude`, `longitude`: decimal formatted to **6 decimal places** with `.` separator (`F6`, e.g. `17.440081`).
- `accuracyMeters`: decimal formatted to **2 decimal places** (`F2`, e.g. `18.50`).
- `locationTimestampMs`: integer Unix epoch milliseconds (e.g. `1766480000000`).
- `deviceIdHash`: lowercase SHA-256 hex of installation/device identifier, or `""` if not sent. Never include plaintext email, name, or employee ID.

Hash & encode:
- Compute **SHA-256** of the UTF-8 canonical string bytes.
- Encode as **base64url without trailing `=` padding** (replace `+` with `-`, `/` with `_`, trim `=`).

The backend recomputes this exact digest server-side and compares it in constant time against Google's `tokenPayloadExternal.requestDetails.requestHash`.

---

## 3. Verified Endpoint Contracts

### A. `POST /api/AttendanceSecurity/challenge`
- **Auth:** `[Authorize]` (Authenticated Employee)
- **Request JSON:**
```json
{
  "attendanceType": "CheckIn",
  "platform": "Android",
  "deviceIdHash": "a3f0...91b2",
  "appVersion": "2.4.1"
}
```
- **Response `200 OK`:**
```json
{
  "attemptId": "9f6b1b8d-8e57-4c14-a9b0-2c4610cf4a11",
  "challengeNonce": "4s9mX1...",
  "attendanceType": "CheckIn",
  "platform": "Android",
  "effectiveMode": "AUDIT_ONLY",
  "attendanceMode": "Office",
  "requireIntegrityToken": false,
  "requireGeofence": true,
  "maxGpsAccuracyMeters": 200,
  "issuedAtUtc": "2026-12-23T10:30:00Z",
  "expiresAtUtc": "2026-12-23T10:33:00Z",
  "canonicalHashTemplate": "ATTENDANCE_V1|{attemptId}|{challengeNonce}|{attendanceType}|{platform}|{latitude:F6}|{longitude:F6}|{accuracyMeters:F2}|{locationTimestampMs}|{deviceIdHash}",
  "approvedGeofences": [
    {
      "id": 1,
      "name": "HQ Hyderabad",
      "radiusMeters": 150
    }
  ]
}
```

### B. `POST /api/AttendanceSecurity/verify`
- **Auth:** `[Authorize]` (Authenticated Employee)
- **Request JSON (Android):**
```json
{
  "attemptId": "9f6b1b8d-8e57-4c14-a9b0-2c4610cf4a11",
  "platform": "Android",
  "latitude": 17.440081,
  "longitude": 78.382105,
  "accuracyMeters": 18.5,
  "locationTimestampMs": 1766485815000,
  "isMockLocationReported": false,
  "isVpnOrProxyDetected": false,
  "networkTransport": "wifi",
  "integrityToken": "<GOOGLE_PLAY_INTEGRITY_TOKEN>",
  "deviceIdHash": "a3f0...91b2",
  "appVersion": "2.4.1",
  "faceVerificationSessionId": null
}
```
*(Web omits `integrityToken` and sends `"platform": "Web"`.)*
- **Response `200 OK` (Authorized):**
```json
{
  "attemptId": "9f6b1b8d-8e57-4c14-a9b0-2c4610cf4a11",
  "authorized": true,
  "securityAuthorizationToken": "<SINGLE_USE_OPAQUE_TOKEN>",
  "authorizationExpiresAtUtc": "2026-12-23T10:38:00Z",
  "effectiveMode": "ENFORCED",
  "attendanceMode": "Office",
  "integrityStatus": "Passed",
  "locationStatus": "Valid",
  "distanceMeters": 24.35,
  "geofenceRadiusMeters": 150,
  "matchedGeofenceId": 1,
  "matchedGeofenceName": "HQ Hyderabad",
  "riskLevel": "Low",
  "riskSignals": [],
  "errorCode": null,
  "message": "Attendance security verification passed."
}
```
- **Error Status Codes & `errorCode` Values:**
  - `400`: `INVALID_REQUEST`, `INVALID_LOCATION`, `GPS_ACCURACY_EXCEEDED`, `STALE_LOCATION_FIX`, `INTEGRITY_TOKEN_MISSING`, `MISSING_OFFICE_GEOFENCE`, `PLATFORM_MISMATCH`
  - `401`: `UNAUTHORIZED`, `EMPLOYEE_NOT_FOUND`
  - `403`: `TENANT_SPOOFING_DETECTED`, `CROSS_TENANT_CHALLENGE`, `CHALLENGE_OWNERSHIP_MISMATCH`, `OUT_OF_GEOFENCE`, `MOCK_LOCATION_DETECTED`, `INTEGRITY_PACKAGE_MISMATCH`, `INTEGRITY_REQUEST_HASH_MISMATCH`, `INTEGRITY_APP_UNRECOGNIZED`, `INTEGRITY_DEVICE_UNTRUSTED`
  - `404`: `CHALLENGE_NOT_FOUND`
  - `409`: `CHALLENGE_REPLAYED`, `SECURITY_AUTHORIZATION_REUSED`
  - `410`: `CHALLENGE_EXPIRED`, `SECURITY_AUTHORIZATION_EXPIRED`
  - `429`: `RATE_LIMIT_EXCEEDED`
  - `503`: `INTEGRITY_UNAVAILABLE`

### C. Existing `POST /api/Attendance/checkin` & `POST /api/Attendance/checkout`
- **Content-Type:** `multipart/form-data` (all existing fields preserved unchanged)
- **Additional Optional/Enforced Form Fields:**
  - `SecurityAttemptId` (`Guid?`)
  - `SecurityAuthorizationToken` (`string?`)
  - `IdempotencyKey` (`string?` — pass the same client UUID on network-timeout retries to receive `IdempotentReplay: true` without duplicate check-in/out)
- **Checkout Distance Threshold & Continuation (`requiresReason`):**
  - Default threshold: **`500 meters`** (`AttendanceSecurity:CheckoutLocationChangeThresholdMeters = 500`).
  - If checkout is `> 500 meters` from check-in without `LocationChangeReason`, `/checkout` returns `400` `{ "requiresReason": true, "verificationId": "...", "securityAttemptId": "...", "authorizationExpiresAtUtc": "2026-12-23T10:43:00Z", "distanceMeters": ..., "thresholdMeters": 500, "message": "Reason is required when checkout location is more than 500 meters away." }`.
  - **Neither** the face verification ticket **nor** the security authorization token is consumed on this response; both are extended by `ContinuationGraceMinutes` (5 min) so the retry carrying `LocationChangeReason` succeeds and consumes both atomically.

### D. HR/Admin Geofence, Policy, Readiness & Security Audit Endpoints (`[Authorize]` + HR/Admin or Attendance Permission)
- `GET /api/AttendanceSecurity/readiness` — Sanitized runtime readiness check (`schemaReady`, `effectiveMode`, `androidEffectiveMode`, `webEffectiveMode`, `androidPackageName`, `playIntegrityCredentialsConfigured`, `activeGeofenceCount`, `activePolicyCount`, `checkoutLocationChangeThresholdMeters`, `maxGpsAccuracyMeters`, timestamps — exposes no secrets or file paths)
- `GET /api/AttendanceSecurity/geofences`
- `POST /api/AttendanceSecurity/geofences` — `{ name, branchId?, latitude, longitude, radiusMeters, isActive }`
- `DELETE /api/AttendanceSecurity/geofences/{id}`
- `GET /api/AttendanceSecurity/policies?employeeId=...`
- `POST /api/AttendanceSecurity/policies` — `{ employeeId, attendanceMode: "Office"|"WFH"|"Field"|"Exempt", approvedGeofenceId?, requireStrictOfficeGeofence?, reason?, effectiveFrom?, effectiveTo?, isActive }`
- `GET /api/AttendanceSecurity/audit-logs?employeeId=&eventType=&fromUtc=&toUtc=&limit=100`
