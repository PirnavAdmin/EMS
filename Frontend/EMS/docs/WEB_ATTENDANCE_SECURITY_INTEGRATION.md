# PeopleHRSync Web — P1 Attendance Security Integration

## 1. Scope & Architecture
Web Attendance (`src/Attendance/UserAttendance.jsx`) integrates the backend P0 Attendance Security challenge and verification workflow before completing Face Verification and attendance mutation:

1. **Challenge:** `POST /api/AttendanceSecurity/challenge` (`platform: "Web"`, `attendanceType: "CheckIn" | "CheckOut"`, `deviceIdHash: ""`)
2. **Fresh Browser Location:** `acquireFreshAttendanceLocation` via `navigator.geolocation.getCurrentPosition({ enableHighAccuracy: true, maximumAge: 0, timeout: 20000 })` requiring a secure context (`HTTPS` / `localhost`), finite coordinates `!== (0,0)`, accuracy `<= challenge.maxGpsAccuracyMeters` (`200m` default), exact browser `position.timestamp` preservation (`<= 30s` freshness), and zero cached fallback on failure.
3. **Verification:** `POST /api/AttendanceSecurity/verify` sending numeric `latitude`, `longitude`, `accuracyMeters`, `locationTimestampMs`. Never sends `integrityToken`, `requestHash`, or fabricated `isMockLocationReported: false`.
4. **Face Verification & Multipart Submit:** Existing `<FaceVerification />` (`VerificationId`, `LivenessVerificationToken`, `Selfie`) executes after security precheck. Check-In / Check-Out append `SecurityAttemptId`, `SecurityAuthorizationToken`, and a per-operation UUID `IdempotencyKey`.
5. **500m Checkout Continuation & Timeout Recovery:** `requiresReason: true` preserves original selfie, location, Face `VerificationId`, `SecurityAttemptId`, `SecurityAuthorizationToken`, and `IdempotencyKey` through `LocationChangeReason` submission. Uncertain network timeouts reconcile against `/Attendance/weekly` before surfacing errors.

## 2. Web Security Limitations
- Standard web browsers **cannot** provide native app/device attestation (Google Play Integrity / Apple App Attest) or a trustworthy equivalent to Android `Location.isMock()`.
- Modified browsers, remote desktop sessions, or browser extensions can still supply spoofed `navigator.geolocation` coordinates.
- Browser integration improves replay resistance, geofence enforcement, coordinate binding, accuracy/freshness hygiene, and server-side IP/network risk auditing, **but must not be treated as proof of physical presence** where strong anti-spoofing is required.
- For high-assurance office presence on web kiosks/browsers, pair this workflow with approved server-side controls (such as a rotating on-premises challenge or managed-device/network policy) rather than trusting client-side signals alone.

## 3. Session & Storage Guarantees
- Challenge nonces and `securityAuthorizationToken` are kept **exclusively in temporary in-memory React refs/state**. Never stored in `localStorage`, `sessionStorage`, or cookies.
- Temporary security state is cleared on completion, cancellation, expiry, `ems-auth-cleared` logout events, session/account change, or unmount.
