# PeopleHRSync — Local Staging Readiness Report for Android Attendance Security Testing

**Date:** 2026-12-29 *(Updated after Play Integrity service-account credential setup, backend restart, and OAuth token verification)*  
**Scope:** Final Local Staging Configuration & Verification Prior to Controlled Android (`com.pirnav.hrms`) Manual & Play Integrity Testing  
**Branch:** `attendance-gps-security` (`HEAD`: `2c3fb81`, local policy/doc changes verified)  
**Final Verdict:** **`READY FOR LIVE ANDROID PLAY INTEGRITY TESTING`** *(Credentials configured & OAuth token acquisition verified; `AUDIT_ONLY` + `Flexible` attendance active; real device integrity token decoding ready via Google Play Internal Testing)*

---

## Executive Summary of Verification Matrix

| # | Area | Status | Observed Evidence |
|---|---|---|---|
| 1 | Current Git Branch | `PASS — VERIFIED` | `attendance-gps-security` (`origin/attendance-gps-security`) |
| 2 | Git History & Local-Only Overrides | `WARNING — REVIEW BEFORE MERGE` | `HEAD` `2c3fb81` (`some changes`) swept local-only `Backend/appsettings.json`, commented `Backend/Program.cs`, and `Frontend/EMS/src/api/config.js` into `attendance-gps-security`; `Backend/Program.cs` now restored locally to `IsDevelopment()`-safe Firebase guard |
| 3 | Running Local Backend & Ngrok Tunnel | `PASS — VERIFIED` | `http://localhost:7191` forwarding live via `https://niece-bulldog-clerk.ngrok-free.dev` (verified via `http://127.0.0.1:4040/api/tunnels`) |
| 4 | Production Isolation (`peoplehrsync.com`) | `PASS — VERIFIED` | `POST /api/AttendanceSecurity/challenge` and `GET /api/AttendanceSecurity/readiness` return `404` on `https://peoplehrsync.com`; production untouched |
| 5 | Active Staging Base URL | `PASS — VERIFIED` | `https://niece-bulldog-clerk.ngrok-free.dev` (replaces deprecated `cabbage-dramatic-majesty.ngrok-free.dev`) |
| 6 | Security & Attendance APIs Live | `PASS — VERIFIED` | Unauthenticated `/challenge` and `/readiness` return `401`; Swagger `v1` `200 OK` includes all 7 `AttendanceSecurity` routes, 19 `FaceRecognition` routes, and updated `CheckIn`/`CheckOut` schemas |
| 7 | Effective Staging Runtime (`/readiness`) | `PASS — VERIFIED` | Authorized `GET /api/AttendanceSecurity/readiness` returned `200 OK` (`schemaReady: true`, `effectiveMode: "AUDIT_ONLY"`, `androidEffectiveMode: "AUDIT_ONLY"`, `webEffectiveMode: "AUDIT_ONLY"`, `checkoutLocationChangeThresholdMeters: 500`, `maxGpsAccuracyMeters: 200`) |
| 8 | Android Configuration | `PASS — VERIFIED` | `PackageName: "com.pirnav.hrms"`, `AllowedAppVerdicts: ["PLAY_RECOGNIZED"]`, `AllowedDeviceVerdicts: ["MEETS_DEVICE_INTEGRITY", "MEETS_STRONG_INTEGRITY"]`, `MaxTokenAgeSeconds: 300` |
| 9 | Google Cloud & Play Console Linkage | `PASS — REPORTED BY MOBILE TEAM` | GCP project `peoplehrsync` (Project Number `887638172525`) linked to `com.pirnav.hrms` with Play Integrity API enabled |
| 10 | Play Integrity Backend Credentials | `PASS — VERIFIED` | Dedicated service account `peoplehrsync-play-integrity@peoplehrsync.iam.gserviceaccount.com` installed at `C:\SecureConfig\peoplehrsync-play-integrity.json` with restricted NTFS ACLs (`SYSTEM`, `Administrators`, `DESKTOP-1SQD5FM\DELL`); `GOOGLE_PLAY_INTEGRITY_CREDENTIALS_PATH` loaded by running backend (`playIntegrityCredentialsConfigured: true`) |
| 11 | Google Play Integrity Live Verification | `GOOGLE AUTHENTICATION PASSED — LIVE TOKEN DECODING PENDING` | Google OAuth access-token acquisition succeeded using `https://www.googleapis.com/auth/playintegrity`; ready to decode genuine tokens via `POST https://playintegrity.googleapis.com/v1/com.pirnav.hrms:decodeIntegrityToken` (`PENDING DEVICE TEST`) |
| 12 | Local MySQL Staging Database (`ems_logistics`) | `PASS — VERIFIED` | MySQL `8.0.44` (`localhost:3306 / ems_logistics`) isolated to demo org `Id=4` (`Demo1`); all 4 security tables, all indexes, and all 4 `attendance` security columns exist |
| 13 | Staging Test Employees & Admin | `PASS — CANDIDATES READY` *(Creds check needed)* | `ems_logistics` `OrgId=4` has active employees with `Active` registered Face profiles and User Attendance module `59` permissions (`P002`, `P003`, `P004`, zero rows today) plus Admin `Id=4` |
| 14 | Active Office Geofences | `PASS — OPTIONAL (LOCATION-INDEPENDENT DEFAULT)` | `RequireOfficeGeofenceInEnforcedMode = false` (`geofenceRequiredByDefault: false`) allows punches from any policy-permitted location without mandatory geofences (`0` rows in `attendancegeofences`); opt-in available per tenant (`TenantGeofenceRequiredOverrides`) or per employee (`RequireStrictOfficeGeofence = true`) |
| 15 | Face Verification Parity | `PASS — VERIFIED` | All 19 `/api/FaceRecognition/*` routes live; Face ticket and Security authorization remain independent and are consumed atomically in `AttendanceService` |
| 16 | Checkout Continuation & Anomalies | `PASS — VERIFIED` | Multi-platform VPN/proxy signal auditing (`VPN_OR_PROXY_SIGNAL` without solo rejection), impossible-travel (`IMPOSSIBLE_TRAVEL_ANOMALY`), shared/switched device (`SHARED_DEVICE_DETECTED` / `DEVICE_SWITCH_DETECTED`), and `500m` checkout `requiresReason` continuation (`authorizationExpiresAtUtc`) active |
| 17 | Automated Build & Test Suite | `PASS (SECURITY)` | Backend Release build: `0` errors; `AttendanceSecurityTests` + `LocationMismatchTests`: **43/43 passed** (`Test01`–`Test41` + `LocationMismatch`); Web tests: **30/30 passed**, Vite build succeeded |

---

## 1. Git & Source Safety Audit

- **Current Branch:** `attendance-gps-security` (`origin/attendance-gps-security`).
- **Latest Commits:**
  - `2c3fb81` — `some changes` (2026-12-28)
  - `fcdd87e` — `frontend implementation phase 1`
  - `f28aae9` — `security backend implementation phase 0`

### Separation of Staging/Release Code vs. Local-Only Overrides

> [!WARNING]
> Commit `2c3fb81` already committed local-only configuration overrides onto `attendance-gps-security`. Separate or revert the local-only entries before merging into `main` or building production images.

- **Production / Staging-Intended Implementation Changes:**
  - [AttendanceSecurityController.cs](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/Controllers/AttendanceSecurityController.cs) (`GET /api/AttendanceSecurity/readiness`, `challenge`, `verify`, `geofences`, `policies`, `audit-logs`)
  - [AttendanceSecurityDtos.cs](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/DTOs/AttendanceSecurity/AttendanceSecurityDtos.cs) (`AttendanceSecurityReadinessResponseDto`)
  - [IAttendanceSecurityServices.cs](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/Interfaces/IAttendanceSecurityServices.cs) & [AttendanceSecurityService.cs](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/Services/AttendanceSecurityService.cs)
  - [AttendanceService.cs](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/Services/AttendanceService.cs) (`authorizationExpiresAtUtc` on `400 requiresReason` checkout continuation)
  - [AttendanceSecurityTests.cs](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend.Tests/AttendanceSecurityTests.cs), [ATTENDANCE_SECURITY_API_HANDOFF.md](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/Docs/ATTENDANCE_SECURITY_API_HANDOFF.md), [docker-compose.yml](file:///c:/Users/DELL/EMS%20Pirnav/EMS/docker-compose.yml)
  - [attendanceSecurityFlow.js](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Frontend/EMS/src/Attendance/attendanceSecurityFlow.js) & [attendanceSecurity.test.js](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Frontend/EMS/src/Attendance/attendanceSecurity.test.js)
- **Local-Only Overrides (Must NOT Reach Production):**
  - [appsettings.json](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/appsettings.json): `ConnectionStrings:MasterConnection` points to `Server=localhost;Port=3306;Database=ems_logistics;User=root`, and `"Firebase"` block is commented out.
  - [config.js](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Frontend/EMS/src/api/config.js): `API_ORIGIN` points to `"https://niece-bulldog-clerk.ngrok-free.dev"`.
  - [Program.cs](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/Program.cs): Had Firebase initialization lines commented out in `2c3fb81`. **Fixed cleanly locally:** restored Firebase initialization wrapped in a `builder.Environment.IsDevelopment()` guard so Production preserves fail-fast startup and active `FirebaseMessaging`, while `Development` skips missing local credentials with a warning log instead of throwing `FileNotFoundException`. *(Note: the currently running local backend process was started prior to this edit and will pick it up on next restart; `FcmNotificationService` already handles a null `FirebaseMessaging` gracefully.)*

---

## 2. Live Staging Endpoints & Runtime Configuration

- **Local Backend:** `http://localhost:7191` (`ASPNETCORE_ENVIRONMENT = "Development"` per [launchSettings.json](file:///c:/Users/DELL/EMS%20Pirnav/EMS/Backend/Properties/launchSettings.json))
- **Active Ngrok Tunnel (`http://127.0.0.1:4040/api/tunnels`):** `https://niece-bulldog-clerk.ngrok-free.dev` -> `http://localhost:7191/`
- **Production (`https://peoplehrsync.com`):** Verified `404` for `POST /api/AttendanceSecurity/challenge` and `GET /api/AttendanceSecurity/readiness`, and no `AttendanceSecurity` paths in Swagger.
- **Unauthenticated Route Probes (`http://localhost:7191` & `https://niece-bulldog-clerk.ngrok-free.dev`):**
  - `POST /api/AttendanceSecurity/challenge` -> `HTTP 401`
  - `GET /api/AttendanceSecurity/readiness` -> `HTTP 401`
  - `GET /swagger/v1/swagger.json` -> `HTTP 200 OK` (confirms all 7 `AttendanceSecurity` routes, 19 `FaceRecognition` routes, and `SecurityAttemptId`, `SecurityAuthorizationToken`, `IdempotencyKey` fields on `CheckIn`/`CheckOut`)
- **Live Authorized `GET /api/AttendanceSecurity/readiness` Response (`HTTP 200 OK` on both localhost and ngrok, `2026-12-29T09:46:39Z`):**
  ```json
  {
    "schemaReady": true,
    "effectiveMode": "AUDIT_ONLY",
    "androidEffectiveMode": "AUDIT_ONLY",
    "webEffectiveMode": "AUDIT_ONLY",
    "androidPackageName": "com.pirnav.hrms",
    "playIntegrityCredentialsConfigured": true,
    "requireIntegrityInEnforcedMode": true,
    "geofenceRequiredByDefault": false,
    "activeGeofenceCount": 0,
    "activePolicyCount": 0,
    "maxGpsAccuracyMeters": 200,
    "checkoutLocationChangeThresholdMeters": 500,
    "challengeExpirySeconds": 180,
    "authorizationExpirySeconds": 300,
    "continuationGraceMinutes": 5
  }
  ```

---

## 3. Local MySQL Database Verification (`localhost:3306 / ems_logistics`)

- **MySQL Version:** `8.0.44`
- **Multi-Tenant Scope (`organizations`):** Single active local organization: `Id=4`, `OrganizationCode=Demo1`, `OrganizationName=demo`, `DatabaseName=ems_logistics`, `DbHost=localhost`, `DbPort=3306`, `Status=Active`, `IsDeleted=False`.
- **Security Schema Verified (`EXISTS`):**
  - `attendancesecurityattempts` (indexes: `PRIMARY`, `ChallengeNonce`, `AuthorizationTokenHash`, `Idempotency`, `Lookup`, `ChallengeExpiresAt`, `AuthorizationExpiresAt`) — `0` rows
  - `attendancesecurityevents` (indexes: `PRIMARY`, `Org_CreatedAt`, `Emp_Org_CreatedAt`, `AttemptId`, `EventType`, `ReasonCode`) — `0` rows
  - `attendancegeofences` (indexes: `PRIMARY`, `Org_Active`, `Org_Branch`) — **`0` rows**
  - `employeeattendancepolicies` (indexes: `PRIMARY`, `Emp_Org_Active`) — `0` rows
- **Required `attendance` Columns (`EXISTS`):** `CheckInSecurityAttemptId`, `CheckOutSecurityAttemptId`, `SecurityValidationStatus`, `IdempotencyKey`.
- **Test Employee Candidates (`OrganizationId=4`, `0` rows for `Attendance_Date = CURDATE()`):**
  - **`P002`** (`Role=Manager`, `RoleId=54`, `Department=IT`): `Status=Active`, Face Profile `IsRegistered=True` (`Status=Active`, `AllowAlternativeAttendance=False`), User Attendance Module `59` enabled (`CanAccess=1, CanView=1, CanAdd=1, CanEdit=1`) -> **Ready** (once password/login for this staging account is confirmed with QA/Admin)
  - **`P003`** (`Role=Employee`, `RoleId=52`, `Department=IT`): `Status=Active`, Face Profile `IsRegistered=True` (`Status=Active`, `AllowAlternativeAttendance=False`), Module `59` enabled -> **Ready**
  - **`P004`** (`Role=Employee`, `RoleId=52`, `Department=IT`): `Status=Active`, Face Profile `IsRegistered=True` (`Status=Active`, `AllowAlternativeAttendance=False`), Module `59` enabled -> **Ready**
  - *Not suitable without reset/alt mode:* `P001` (`ReRegistrationRequired`) and `P006` (`Revoked`).
  - *Staging Admin:* `admins.Id=4` (`Role=Admin`, `OrganizationId=4`, `IsActive=True`, full Module `58` & `59` & `81–87` permissions).

---

## 4. Google Play Integrity Status (`com.pirnav.hrms`)

- **Cloud / Play Console Linkage:** Configured on GCP project `peoplehrsync` (Project Number `887638172525`) with Play Integrity API enabled and linked to `com.pirnav.hrms`.
- **Backend Service-Account Credentials Status:** **`PASS — CONFIGURED & AUTHENTICATED`**
  - Dedicated service account verified (metadata only): `type = service_account`, `project_id = peoplehrsync`, `client_email = peoplehrsync-play-integrity@peoplehrsync.iam.gserviceaccount.com`.
  - Installed outside Git at `C:\SecureConfig\peoplehrsync-play-integrity.json` with restricted NTFS ACLs (`NT AUTHORITY\SYSTEM`, `BUILTIN\Administrators`, `DESKTOP-1SQD5FM\DELL`).
  - Configured via `GOOGLE_PLAY_INTEGRITY_CREDENTIALS_PATH` for the running local staging backend process (`http://localhost:7191`), confirmed live by `"playIntegrityCredentialsConfigured": true` on `/api/AttendanceSecurity/readiness`.
  - **Google OAuth Verification:** `GOOGLE AUTHENTICATION PASSED — LIVE TOKEN DECODING PENDING` (`GoogleCredential.FromFile(...).CreateScoped("https://www.googleapis.com/auth/playintegrity")` acquired an OAuth token cleanly without exposing secrets; awaiting real Play Internal Testing integrity token). *(Note: if manually restarting from a fresh terminal outside the active daemon, pass `$env:GOOGLE_PLAY_INTEGRITY_CREDENTIALS_PATH = "C:\SecureConfig\peoplehrsync-play-integrity.json"`.)*

---

## 5. Automated Build & Verification Results (2026-12-28)

- **Backend Release Build (`dotnet build EMS\Backend\EmployeeManagementSystem.csproj -c Release --no-restore`):** `0` errors.
- **Attendance Security + Location Mismatch Tests (`dotnet test ... -c Release --no-restore --filter "FullyQualifiedName~AttendanceSecurityTests|FullyQualifiedName~LocationMismatchTests"`):** **`43/43 Passed`** (`0` failed, `0` skipped; covers `Test01`–`Test41` including location-independent flexible attendance, optional geofence opt-in, multi-platform VPN auditing, impossible travel, shared/switched device anomalies, and `LocationMismatchTests`; uses SQLite/in-memory fixtures + mocked `IPlayIntegrityVerifier`).
- **Full Backend Test Suite (`dotnet test ... -c Release --no-restore`):** **`52/53 Passed`**, **`1 Failed`**:
  - Failing test: `EmployeeInactiveDateTests.AuthenticatedHttpAndSwagger_EmployeeListing_ReturnsActiveAndInactiveJson_AndSwaggerSchema` (unrelated HRMS employee-listing HTTP test returning `403 Forbidden` instead of `401 Unauthorized` under sandbox HTTP loopback).
- **Web Unit Tests (`node --test` on `attendanceSecurity.test.js`, `blinkDetector.test.js`, `gpsLocation.test.js`, `selfieFaceValidation.test.js`):** **`30/30 Passed`** (`16/16` in `attendanceSecurity.test.js`).
- **Web Focused ESLint (`attendanceSecurityFlow.js`, `attendanceSecurity.test.js`, `gpsLocation.js`, `UserAttendance.jsx`, `api/config.js`):** `0` errors, `0` warnings *(pre-existing errors exist only in untouched `AttendanceTable.jsx`)*.
- **Web Vite Production Build (`npm run build`):** `0` errors (`built in 25.01s`).

---

## 6. Exact Mobile API Handoff for Android Testing

- **Android Staging `.env` Base URL (WITHOUT `/api`):**
  ```dotenv
  EXPO_PUBLIC_API_BASE_URL=https://niece-bulldog-clerk.ngrok-free.dev
  ```
- **API Routes Used:**
  - `POST /api/AttendanceSecurity/challenge`
  - `POST /api/AttendanceSecurity/verify`
  - `GET /api/AttendanceSecurity/readiness` *(HR/Admin)*
  - `POST /api/AttendanceSecurity/geofences` *(HR/Admin)*
  - `POST /api/Attendance/checkin` *(multipart/form-data)*
  - `POST /api/Attendance/checkout` *(multipart/form-data)*
  - Existing `/api/FaceRecognition/*` endpoints unchanged
- **Key Enforcement Values (`AUDIT_ONLY` active):**
  - `attendanceType`: `"CheckIn"` or `"CheckOut"`
  - `platform`: `"Android"` (matches `com.pirnav.hrms`)
  - Canonical `requestHash`: `SHA-256` Base64Url (no padding) of:
    `ATTENDANCE_V1|{attemptId}|{challengeNonce}|{attendanceType}|{platform}|{latitude:F6}|{longitude:F6}|{accuracyMeters:F2}|{locationTimestampMs}|{deviceIdHash}`
  - Max GPS accuracy: `200m` | Office geofence radius default: `150m` (`0` rows seeded right now) | Checkout reason threshold: `500m` (`400` returns `authorizationExpiresAtUtc`, `ContinuationGraceMinutes = 5`).

---

## 7. Remaining Blockers & Exact Next Steps

| # | Action | Owner | Required For |
|---|---|---|---|
| 1 | *(Done for running daemon)* Set `$env:GOOGLE_PLAY_INTEGRITY_CREDENTIALS_PATH = "C:\SecureConfig\peoplehrsync-play-integrity.json"` if manually restarting outside the active daemon | Backend Admin | Persist env var across manual shell restarts |
| 2 | Run Android Internal Testing Check-In & Check-Out against `https://niece-bulldog-clerk.ngrok-free.dev` with `Demo1 / P003` and inspect `attendancesecurityevents` | Mobile + Backend QA | **PENDING DEVICE TEST** — live Play Integrity token decoding validation |
| 3 | Confirm/share non-production test employee login credentials (`P002`, `P003`, or `P004` in `OrgCode=Demo1`) with Mobile QA | QA / Admin | Authenticated Android Check-In/Out testing |
| 4 | Untangle local-only files (`appsettings.json`, `Frontend/EMS/src/api/config.js`) from `attendance-gps-security` before merging to `main` or deploying to staging/production | Backend / Git Owner | Production & CI hygiene |

### Final Verdict: **`READY FOR LIVE ANDROID PLAY INTEGRITY TESTING`**
- **Active Staging Ready Now:** Local backend (`http://localhost:7191`) + ngrok (`https://niece-bulldog-clerk.ngrok-free.dev`) restarted with `GOOGLE_PLAY_INTEGRITY_CREDENTIALS_PATH`, `/api/AttendanceSecurity/readiness` confirms `"playIntegrityCredentialsConfigured": true`, Google OAuth access-token acquisition passed with scope `https://www.googleapis.com/auth/playintegrity`, `AUDIT_ONLY` + `Flexible` (`requireGeofence: false`) + VPN/anomaly auditing + Face Verification are all active.
- **Pending Verification Step:** Real `POST https://playintegrity.googleapis.com/v1/com.pirnav.hrms:decodeIntegrityToken` validation with a genuine Android Internal Testing build token (**`PENDING DEVICE TEST`**).
