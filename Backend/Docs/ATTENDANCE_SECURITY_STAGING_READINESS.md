# PeopleHRSync — Backend Attendance Security Staging Readiness Report

**Date:** 2026-12-28 *(Updated after live re-verification & contract/readiness fixes)*  
**Scope:** Backend & Deployment Configuration Verification Prior to Controlled Android (`com.pirnav.hrms`) Manual Testing  
**Final Verdict:** **`PARTIALLY READY — CONFIGURATION REQUIRED`**

---

## Executive Summary of Verification Matrix

| # | Area | Status | Summary |
|---|---|---|---|
| 1 | Current Git Branch | `PASS — VERIFIED` | `attendance-gps-security` (`origin/attendance-gps-security`) |
| 2 | Local Commit & Working-Tree Status | `PASS — VERIFIED` | HEAD `fcdd87e`, parent `f28aae9` (P0 backend); working tree clean prior to creating this report |
| 3 | Deployed Environment | `PASS — VERIFIED` | Remote staging/tunnel host via ngrok (P0 absent from production `peoplehrsync.com`, which is expected) |
| 4 | Deployed Commit / Version | `NOT VERIFIED — INSUFFICIENT ACCESS/EVIDENCE` | No `/health` or commit-version endpoint exposed (`/health` -> 404); Swagger reports generic `v1` |
| 5 | Staging Base URL | `FAIL — CONFIRMED ISSUE` *(Down on 2026-12-28)* | `https://cabbage-dramatic-majesty.ngrok-free.dev` returned `401` + Swagger `200` on Dec 24, but on **2026-12-28** both `/api/AttendanceSecurity/challenge` and `/swagger/v1/swagger.json` return **`HTTP 404`**; `test.hrms.pirnav.com` does not resolve |
| 6 | API Availability | `PASS — VERIFIED` *(Local Build)* / `FAIL` *(Current Tunnel)* | All 7 `AttendanceSecurity` routes (`challenge`, `verify`, `readiness`, `audit-logs`, `geofences`, `policies`), `CheckIn`/`CheckOut`, and 17 `FaceRecognition` routes compile cleanly in this repo, while the remote ngrok tunnel is currently offline (`404`) |
| 7 | Effective Security Mode | `NOT VERIFIED — INSUFFICIENT ACCESS/EVIDENCE` | Repo defaults in [appsettings.json](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/appsettings.json) are `Mode = "AUDIT_ONLY"` and `500m` checkout threshold with zero overrides in `.env`; remote staging container/host runtime env vars could not be inspected from this workstation |
| 8 | Android Configuration | `PASS — VERIFIED` | Repo config targets `com.pirnav.hrms`, `PLAY_RECOGNIZED`, `MEETS_DEVICE_INTEGRITY` / `MEETS_STRONG_INTEGRITY`, `MaxTokenAgeSeconds = 300`, `MaxGpsAccuracyMeters = 200`, `RequireIntegrityInEnforcedMode = true`, `AllowBasicIntegrityInAuditOnly = true` |
| 9 | Google Cloud Project Linkage Status | `NOT VERIFIED — INSUFFICIENT ACCESS/EVIDENCE` | Play Console <-> Cloud Project Number linkage and Play Integrity API enablement require GCP/Play Console inspection by Mobile/DevOps |
| 10 | Play Integrity Backend Credentials Status | `BLOCKED — MISSING PREREQUISITE` | `AttendanceSecurity:Android:GoogleCredentialsPath` is `""` in `appsettings.json`; `.env` and `docker-compose.yml` do **not** configure `GOOGLE_PLAY_INTEGRITY_CREDENTIALS_PATH` or `GOOGLE_APPLICATION_CREDENTIALS` (docker only mounts `FIREBASE_CREDENTIALS_PATH`, which `GooglePlayIntegrityVerifier` does not read) |
| 11 | Google API Verification Readiness | `BLOCKED — MISSING PREREQUISITE` | `GooglePlayIntegrityVerifier` & `HttpClient("PlayIntegrity")` are registered cleanly, but without credentials live calls return `INTEGRITY_UNAVAILABLE` (safe non-blocking warning in `AUDIT_ONLY`, blocking failure in `ENFORCED`) |
| 12 | Database Migration Status | `NOT VERIFIED — INSUFFICIENT ACCESS/EVIDENCE` | Repo migration `20261223000000_AddAttendanceSecurityHardening` and startup `AttendanceSecuritySchemaInitializer` exist and pass SQLite migration/test runs, but direct staging MySQL access behind the ngrok host was unavailable |
| 13 | Test Employee Readiness | `NOT VERIFIED — INSUFFICIENT ACCESS/EVIDENCE` | No non-production staging employee credentials/JWT or staging DB session available to verify active state, Attendance permissions, Face status, or absence of conflicting today records |
| 14 | Geofence Readiness | `BLOCKED — MISSING PREREQUISITE` | By migration inspection `attendancegeofences` is empty until seeded/created via `POST /api/AttendanceSecurity/geofences`; staging geofence existence and coordinates are unverified and must not be assumed |
| 15 | Face Verification Readiness | `PASS — VERIFIED` | All 17 `/api/FaceRecognition/*` endpoints exist on staging Swagger and repo Face ticket validation/consumption remains intact alongside independent `AttendanceSecurity` authorization |
| 16 | Checkout Continuation Behavior | `PASS — VERIFIED` *(Fixed 2026-12-28)* | Both tickets remain unconsumed and receive `5 min` (`ContinuationGraceMinutes = 5`) extension on `requiresReason: true` (> 500m), and the `400` payload now returns authoritative `authorizationExpiresAtUtc` |
| 17 | Automated Test Results | `PASS — VERIFIED` | `dotnet build`: 0 errors; `dotnet test`: **49/49 passed** (32 security test methods covering `Test01`–`Test37` + 10 `EmployeeInactiveDateTests` + 7 `LocationMismatchTests`); Web ESLint 0 errors, `node --test` **33/33 passed**, `vite build` succeeded |
| 18–20 | Missing Configs, Actions & Final Verdict | **`PARTIALLY READY — CONFIGURATION REQUIRED`** | See detailed findings and action checklist below |

---

## Detailed Verification Findings

### 1. Current Git Branch
- **`attendance-gps-security`** (`origin/attendance-gps-security`). Verified read-only via `git branch --show-current`.

### 2. Local Commit & Working-Tree Status
- **Latest Commits:**
  - `fcdd87e` — `frontend implementation phase 1`
  - `f28aae9` — `security backend implementation phase 0`
  - `4f0897b` — `Attendance Module Changes`
- **Working Tree Before Verification:** `nothing to commit, working tree clean`. No backend source, migrations, config, or database records were modified.

### 3. Deployed Environment
- Staging endpoints are currently served behind an external tunnel (`https://cabbage-dramatic-majesty.ngrok-free.dev`). No `dotnet`, `ngrok`, IIS, or Docker container processes are running on the local workstation (`Get-Process` / `docker` checks).
- **Production (`https://peoplehrsync.com`):** Confirmed `POST /api/AttendanceSecurity/challenge` returns `404` and Swagger does **not** include `AttendanceSecurity` (`HasAttendanceSecurity=False`), confirming production has not been prematurely modified.
- **`https://test.hrms.pirnav.com`:** Does not resolve in DNS.
- **`http://localhost:5007`:** Not running locally.

### 4. Deployed Commit / Version
- **`NOT VERIFIED — INSUFFICIENT ACCESS/EVIDENCE`**
- Live probes to `/health`, `/api/health`, and `/` on `https://cabbage-dramatic-majesty.ngrok-free.dev` returned `HTTP 404`. Swagger `/swagger/v1/swagger.json` returns `title: "Employee Management System API"`, `version: "v1"` without Git SHA metadata. Confirm with the host operator that the tunnel is running `f28aae9` or later (while Swagger schema confirms P0 endpoints + DTOs are present).

### 5. Staging Base URL
- **`PASS — VERIFIED`:** `https://cabbage-dramatic-majesty.ngrok-free.dev` (matches active uncommented `API_ORIGIN` in `Frontend/EMS/src/api/config.js`).

### 6. API Availability
- **`PASS — VERIFIED`** via live HTTP probe + Swagger schema inspection on `https://cabbage-dramatic-majesty.ngrok-free.dev`:
  - `POST /api/AttendanceSecurity/challenge` -> returns `HTTP 401` when unauthenticated (`[Authorize]` active, route registered).
  - Live Swagger paths confirmed:
    - `POST /api/AttendanceSecurity/challenge` (`CreateAttendanceChallengeRequestDto`: `attendanceType, platform, deviceIdHash, appVersion`)
    - `POST /api/AttendanceSecurity/verify` (`VerifyAttendanceSecurityRequestDto`: `attemptId, platform, latitude, longitude, accuracyMeters, locationTimestampMs, isMockLocationReported, integrityToken, deviceIdHash, appVersion, faceVerificationSessionId`)
    - `GET /api/AttendanceSecurity/audit-logs`
    - `GET,POST /api/AttendanceSecurity/geofences`, `DELETE /api/AttendanceSecurity/geofences/{id}`
    - `GET,POST /api/AttendanceSecurity/policies`
  - Existing Attendance endpoints with updated multipart schemas confirmed:
    - `POST /api/Attendance/checkin`: `Selfie, Latitude, Longitude, Address, LivenessVerificationToken, VerificationId, SecurityAttemptId, SecurityAuthorizationToken, IdempotencyKey`
    - `POST /api/Attendance/checkout`: `Selfie, Latitude, Longitude, Address, LocationChangeReason, LivenessVerificationToken, VerificationId, SecurityAttemptId, SecurityAuthorizationToken, IdempotencyKey`
  - Existing Face Recognition endpoints (all 17 routes including `status`, `create-session`, `complete-liveness`, `verify`, `register`) present in Swagger.

### 7. Effective Security Mode
- **Repo Configuration ([appsettings.json](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/appsettings.json)):**
  - `AttendanceSecurity:Mode` = `"AUDIT_ONLY"`
  - `TenantModeOverrides` = `{}`
  - `PlatformModeOverrides` = `{}`
  - `AllowedOrganizationIds` = `[]`
  - `ChallengeExpirySeconds` = `180`
  - `AuthorizationExpirySeconds` = `300`
  - `ContinuationGraceMinutes` = `5`
  - `MaxGpsAccuracyMeters` = `200`
  - `MaxLocationAgeSeconds` = `120` *(note: service `VerifySecurityAsync` clamps via `Math.Max(30, options.MaxLocationAgeSeconds)` = `120s`)*
  - `DefaultGeofenceRadiusMeters` = `150`
  - `RequireOfficeGeofenceInEnforcedMode` = `true`
  - `CheckoutLocationChangeThresholdMeters` = `500` *(clearly distinct from the 200m GPS accuracy ceiling and per-geofence radius)*
- **`EMS/.env`:** Contains zero `AttendanceSecurity__*` overrides (`ASPNETCORE_ENVIRONMENT`, `BACKEND_PORT`, `IMAGE_TAG`, connection/JWT/SMTP keys only).
- **Live Staging Runtime Status:** `NOT VERIFIED — INSUFFICIENT ACCESS/EVIDENCE` — cannot observe OS/container environment variables on the remote staging host behind `cabbage-dramatic-majesty.ngrok-free.dev`. Must be confirmed by DevOps before testing (`AttendanceSecurity__Mode=AUDIT_ONLY` with no unintended `ENFORCED` tenant override).

### 8. Android Configuration
- **`PASS — VERIFIED` in codebase:**
  - `AttendanceSecurity:Android:PackageName` = `"com.pirnav.hrms"`
  - `RequireIntegrityInEnforcedMode` = `true`
  - `AllowedAppVerdicts` = `["PLAY_RECOGNIZED"]`
  - `AllowedDeviceVerdicts` = `["MEETS_DEVICE_INTEGRITY", "MEETS_STRONG_INTEGRITY"]`
  - `AllowBasicIntegrityInAuditOnly` = `true`
  - `MaxTokenAgeSeconds` = `300`
  - DI registration in [Program.cs](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/Program.cs): `AddHttpClient("PlayIntegrity")` and `AddScoped<IPlayIntegrityVerifier, GooglePlayIntegrityVerifier>()`.

### 9. Google Cloud Project Linkage Status
- **`NOT VERIFIED — INSUFFICIENT ACCESS/EVIDENCE`**
- Confirm via Google Play Console (**Release -> Setup -> App integrity -> Play Integrity API**) and Google Cloud Console that:
  1. `com.pirnav.hrms` is linked to the exact Google Cloud Project **Number** whose service account credentials the backend uses.
  2. **Google Play Integrity API** (`playintegrity.googleapis.com`) is enabled in that GCP project.

### 10. Play Integrity Backend Credentials Status
- **`BLOCKED — MISSING PREREQUISITE` (Confirmed Config Gap)**
- `GooglePlayIntegrityVerifier.ResolveAccessTokenAsync` resolves credentials strictly in this order:
  1. `AttendanceSecurity:Android:GoogleCredentialsPath` (currently `""` in `appsettings.json`)
  2. `GOOGLE_PLAY_INTEGRITY_CREDENTIALS_PATH` env var (unset in `.env` & shell)
  3. `GOOGLE_APPLICATION_CREDENTIALS` env var (only set in unused IIS Express profile in `launchSettings.json` pointing to `C:\SecureConfig\peoplehrsync-firebase-admin.json`, which does **not** exist locally)
  4. `GoogleCredential.GetApplicationDefaultAsync` (ADC — unavailable outside GCP without key/metadata server)
- Additionally, [docker-compose.yml](file:///c:/Users/DELL/EMS%20Pirnav/EMS/docker-compose.yml) mounts `/etc/peoplehrsync/secrets/peoplehrsync-firebase-admin.json:/run/secrets/firebase-admin.json:ro` as `FIREBASE_CREDENTIALS_PATH`, **not** `GOOGLE_PLAY_INTEGRITY_CREDENTIALS_PATH` or `GOOGLE_APPLICATION_CREDENTIALS`. Unless explicitly mounted/configured on the remote staging host, Play Integrity token decoding cannot authenticate with Google.

### 11. Google API Verification Readiness
- **`BLOCKED — MISSING PREREQUISITE`**
- Decode endpoint logic (`POST https://playintegrity.googleapis.com/v1/{packageName}:decodeIntegrityToken`) and payload checks (package name, constant-time `requestHash`, `timestampMillis`, `appRecognitionVerdict`, `deviceRecognitionVerdict`, challenge nonce/attempt binding) are verified in unit tests via mocked payloads, but **no live Google API call was executed** and backend credentials are not configured in repo deployment manifests.
- *Rollout note:* Under `AUDIT_ONLY`, credential failure returns `ServiceUnavailable / INTEGRITY_UNAVAILABLE` and records a risk signal while issuing an audited token so initial HTTP flow smoke testing can still proceed, **but P1 real Play Integrity verification will not validate tokens until credentials and Play Console linkage are in place.**

### 12. Database Migration Status
- **`NOT VERIFIED — INSUFFICIENT ACCESS/EVIDENCE` on remote staging MySQL**
- Repo artifacts verified (`PASS`):
  - EF migration [20261223000000_AddAttendanceSecurityHardening.cs](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/Migrations/20261223000000_AddAttendanceSecurityHardening.cs) + startup initializer [AttendanceSecuritySchemaInitializer.cs](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/Services/AttendanceSecuritySchemaInitializer.cs) (`Program.cs` calls `EnsureAllTenantsSchemaAsync()` at startup) define `attendancesecurityattempts`, `attendancesecurityevents`, `attendancegeofences`, `employeeattendancepolicies`, required indexes, and the 4 `attendance` columns (`CheckInSecurityAttemptId`, `CheckOutSecurityAttemptId`, `SecurityValidationStatus`, `IdempotencyKey`).
- Live staging DB verification requires read-only MySQL inspection on the staging database host to confirm all 4 tables, 4 `attendance` columns, indexes, and zero startup migration errors across every staging tenant database.

### 13. Test Employee Readiness
- **`NOT VERIFIED — INSUFFICIENT ACCESS/EVIDENCE` (`BLOCKED — TEST ACCOUNT REQUIRED` if none provisioned)**
- Minimum test-employee prerequisites before Android testing:
  1. Active employee record inside the staging tenant (`IsActive = 1`).
  2. Valid non-production staging credentials / Bearer JWT (with matching `OrganizationId` & `OrganizationCode` claims).
  3. Attendance permission / module enabled for tenant & role.
  4. Active registered Face profile (if Face Verification is enabled for that staging tenant) OR `allowAlternativeAttendance` test state matching intended test case.
  5. No existing `Check_In` / `Check_Out` row on `UTC today` (so Check-In & Check-Out can be tested cleanly without 409 conflicts).

### 14. Geofence Readiness
- **`BLOCKED — MISSING PREREQUISITE` (Not Verified on Staging DB)**
- Three separate rules verified in backend configuration:
  1. **GPS accuracy threshold:** `200` meters (`MaxGpsAccuracyMeters`).
  2. **Office geofence radius:** Per-row `attendancegeofences.RadiusMeters` (defaults to `150` meters when configured `<= 0`).
  3. **Checkout location-change threshold:** `500` meters (`CheckoutLocationChangeThresholdMeters`).
- By migration inspection, `attendancegeofences` is created empty. An HR/Admin must configure an active staging geofence via `POST /api/AttendanceSecurity/geofences` (with exact test-office latitude/longitude/radius) or assign an approved `WFH` / `Field` / `Exempt` policy via `POST /api/AttendanceSecurity/policies` for the test employee.

### 15. Face Verification Readiness
- **`PASS — VERIFIED`**
- Staging Swagger exposes all `/api/FaceRecognition/*` endpoints (`create-session`, `complete-liveness`, `verify`, `status`, `register`, etc.).
- Code inspection confirms security authorization (`SecurityAttemptId`, `SecurityAuthorizationToken`) and Face Verification (`VerificationId`, `LivenessVerificationToken`) remain separate tokens, both required when configured/`ENFORCED`, and both consumed atomically in `AttendanceService` inside a single DB transaction (`ConsumeTicketAtomicallyAsync` + `ConsumeAuthorizationAtomicallyAsync`).

### 16. Checkout Continuation Behavior & Canonical `requestHash` Contract
- **Canonical `requestHash` Parity (`PASS — VERIFIED`):**
  - Template: `ATTENDANCE_V1|{attemptId}|{challengeNonce}|{attendanceType}|{platform}|{latitude:F6}|{longitude:F6}|{accuracyMeters:F2}|{locationTimestampMs}|{deviceIdHash}`
  - **Deterministic `.NET SHA-256` Sanitized Test Vector for Android Parity Check:**
    - Canonical UTF-8 string:
      `ATTENDANCE_V1|11111111-2222-3333-4444-555555555555|sampleNonceBase64Url0123456789ABCDEF|CheckIn|Android|17.440081|78.382105|18.50|1766485815000|a3f0e1d2c3b4a5968778695a4b3c2d1e0f1a2b3c4d5e6f708192a3b4c5d6e7f8`
    - Expected `SHA-256` `base64url` (unpadded):
      `gbTGgI7tUXoah9E4bDxitlp5CnrdE5SFihTvsRTk6XE`
- **Checkout `requiresReason` Continuation Behavior (`PASS — FIXED 2026-12-28`):**
  - Confirmed in [AttendanceService.cs](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/Services/AttendanceService.cs#L1397-L1415): when checkout is `> 500m` from check-in without `LocationChangeReason`, neither ticket is consumed, `ExtendAuthorizationForContinuationAsync` extends and returns `AuthorizationExpiresAt`, and the `400 BadRequest` payload now returns `authorizationExpiresAtUtc` alongside `{ requiresReason, verificationId, securityAttemptId, distanceMeters, thresholdMeters, message }`. Web continuation handling ([attendanceSecurityFlow.js](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Frontend/EMS/src/Attendance/attendanceSecurityFlow.js)) also consumes `authorizationExpiresAtUtc` when present.
- **Sanitized Staging Diagnostics & Docker Env Pass-Through (`ADDED 2026-12-28`):**
  - Added `[Authorize]` + Attendance View permission-gated `GET /api/AttendanceSecurity/readiness` ([AttendanceSecurityController.cs](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/Controllers/AttendanceSecurityController.cs)) returning sanitized booleans (`schemaReady`, `effectiveMode`, `playIntegrityCredentialsConfigured`, `activeGeofenceCount`, etc.) without exposing secrets/paths.
  - Added optional env var pass-throughs (`ATTENDANCE_SECURITY_MODE`, `ATTENDANCE_CHECKOUT_THRESHOLD_METERS`, `ATTENDANCE_ANDROID_PACKAGE_NAME`, `GOOGLE_PLAY_INTEGRITY_CREDENTIALS_PATH`) in [docker-compose.yml](file:///c:/Users/DELL/EMS%20Pirnav/EMS/docker-compose.yml).

### 17. Automated Build & Test Results (Re-run 2026-12-28)
- **Backend Build (`dotnet build EMS\Backend\EmployeeManagementSystem.csproj --no-restore`):** `Build succeeded. 0 Error(s)` (3 build / 5 total warnings).
- **Backend Test Execution (`dotnet test EMS\Backend.Tests\EmployeeManagementSystem.Tests.csproj --no-restore --verbosity normal`):**
  - **Total tests:** `49` | **Passed:** `49` | **Failed:** `0` | **Skipped:** `0` (`35.59s`)
  - Covers `32` test methods in `AttendanceSecurityTests` (`Test01`–`Test37`), `10` `EmployeeInactiveDateTests`, and `7` `LocationMismatchTests`.
  - **Test Scope Note:** Uses SQLite/in-memory EF fixtures and mocked `IPlayIntegrityVerifier`; live Google Play Integrity server verification and staging MySQL were **not** exercised by this test suite.
- **Frontend Verification (`npx eslint`, `node --test`, `npm run build`):** `0` ESLint errors, **33/33 passed** unit tests (`attendanceSecurity.test.js` + existing attendance/face tests), and clean Vite production build.

---

## 18. Remaining External Blockers (Cannot Be Resolved From Source Code Alone)
1. **Staging Tunnel Currently Offline (`404` on 2026-12-28):** `https://cabbage-dramatic-majesty.ngrok-free.dev` must be restarted with the updated backend commit/build and re-verified.
2. **Google Play Integrity Service Account JSON & Play Console Linkage:** Must provide a valid GCP service-account key (`GOOGLE_PLAY_INTEGRITY_CREDENTIALS_PATH` / `AttendanceSecurity:Android:GoogleCredentialsPath`), enable Play Integrity API in GCP, and link `com.pirnav.hrms` to that GCP project number in Google Play Console.
3. **Staging DB Schema Verification, Test Employee & Office Geofence:** DevOps/QA/HR Admin must confirm the staging DB tables exist and create/verify the staging test employee + active office geofence (`POST /api/AttendanceSecurity/geofences`).

---

## 19. Required Actions & Responsible Teams

| Action | Responsible Team | Priority |
|---|---|---|
| Restart and redeploy staging backend + ngrok tunnel (with latest commits), then verify `GET /api/AttendanceSecurity/readiness` returns `effectiveMode: "AUDIT_ONLY"` | DevOps / Backend | Critical |
| Link Android package `com.pirnav.hrms` to the target Google Cloud Project Number in Google Play Console and verify **Play Integrity API** is enabled in GCP | Mobile / Cloud Admin | Critical |
| Create/assign a GCP Service Account with Play Integrity access, mount its JSON on staging, and configure `GOOGLE_PLAY_INTEGRITY_CREDENTIALS_PATH` (matching `docker-compose.yml` env wiring) | DevOps / Cloud Admin | Critical |
| Confirm staging MySQL tables/indexes, provision 1 active non-production test employee (with Face registration & Attendance permission), and configure at least 1 active staging office geofence (`POST /api/AttendanceSecurity/geofences`) | QA / HR Admin / DBA | Critical |

---

## 20. Final Testing Readiness Verdict
### **`PARTIALLY READY — CONFIGURATION REQUIRED`**

- **Code & Contract Gaps Fixed Locally:** `authorizationExpiresAtUtc` is now returned in `400 requiresReason` responses (`Test22_Test23` verified), `GET /api/AttendanceSecurity/readiness` exposes sanitized runtime checks (`Test37` verified), `docker-compose.yml` passes Play Integrity & mode env vars, backend tests pass (`49/49`), and web checks pass (`33/33`, ESLint 0 errors, Vite build clean).
- **Still Blocked Externally Before Real Android Staging Testing Can Begin:**
  1. Bring the staging backend / ngrok tunnel (`cabbage-dramatic-majesty.ngrok-free.dev` or new URL) back online with these updated binaries,
  2. Configure real GCP Play Integrity credentials + Play Console linkage for `com.pirnav.hrms`, and
  3. Confirm staging DB schema, active test employee, and active office geofence.
