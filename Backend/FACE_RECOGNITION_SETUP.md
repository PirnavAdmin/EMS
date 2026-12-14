# EMS Face Recognition, Eye-Blink & AWS Face Liveness Setup Guide

## 1. Architecture Overview
- **Stage 1 (UX Anti-Spoofing Pre-Check)**: MediaPipe `FaceLandmarker` (`@mediapipe/tasks-vision`) computes real-time Eye Aspect Ratio (EAR) for both eyes and enforces a natural double-blink challenge (filtering single-frame jitter, head/camera movement, and continuously closed eyes).
- **Stage 2 (Authoritative Anti-Spoofing)**: AWS Rekognition Face Liveness (`@aws-amplify/ui-react-liveness` `FaceLivenessDetectorCore`) streams encrypted video via short-lived STS credentials (`AssumeRole` / `GetFederationToken` scoped strictly to `rekognition:StartFaceLivenessSession`) without replacing EMS JWT auth or using Cognito.
- **Stage 3 (One-to-One Identity Verification)**: Backend retrieves the trusted liveness reference image via `GetFaceLivenessSessionResults`, stores it encrypted (`AES256`) in private S3, and runs `CompareFaces` against only the authenticated employee's registered `EmployeeFaceProfile.FaceReferenceKey`.
- **Stage 4 (Single-Use Attendance Ticket)**: Backend issues a short-lived `VerificationId` (`FaceVerificationSessions` row) bound to `(EmployeeId, OrganizationId, AttendanceType)` and consumes it atomically inside a DB transaction during `POST /api/Attendance/checkin` or `POST /api/Attendance/checkout`.

---

## 2. AWS Configuration & IAM Permissions

### Backend IAM Policy (Attach to EMS API EC2/ECS Role or IAM User)
```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Sid": "EMSRekognitionFaceVerification",
      "Effect": "Allow",
      "Action": [
        "rekognition:CreateFaceLivenessSession",
        "rekognition:GetFaceLivenessSessionResults",
        "rekognition:CompareFaces",
        "rekognition:DetectFaces"
      ],
      "Resource": "*"
    },
    {
      "Sid": "EMSPrivateSelfieAndFaceProfilesS3",
      "Effect": "Allow",
      "Action": [
        "s3:PutObject",
        "s3:GetObject",
        "s3:DeleteObject"
      ],
      "Resource": "arn:aws:s3:::facecapturebucket/*"
    },
    {
      "Sid": "EMSAssumeLivenessRole",
      "Effect": "Allow",
      "Action": [
        "sts:AssumeRole",
        "sts:GetFederationToken"
      ],
      "Resource": "*"
    }
  ]
}
```

### Dedicated Liveness Role (`AWS:Rekognition:LivenessRoleArn`)
Create an IAM Role (trusting the EMS backend IAM identity) with ONLY:
```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Effect": "Allow",
      "Action": [
        "rekognition:StartFaceLivenessSession"
      ],
      "Resource": "*"
    }
  ]
}
```
> **Note**: Never expose permanent AWS access keys (`AWS_ACCESS_KEY_ID` / `AWS_SECRET_ACCESS_KEY`) in React `VITE_*` variables. Set `AWS:Rekognition:LivenessRoleArn` in backend configuration (`appsettings.json` or environment variable `AWS__Rekognition__LivenessRoleArn`), especially when running on EC2/ECS IAM instance roles.

---

## 3. Similarity & Liveness Threshold Calibration
Do not treat default thresholds as permanent without evaluating your organization's camera/lighting environment:
- **`FaceVerification:MatchThreshold`** (default: `90`, valid range `50`–`99.9`):
  1. Collect a representative validation set of employee pairs (genuine same-person pairs across office/WFH lighting & glasses/no-glasses, plus impostor look-alike pairs).
  2. Sweep candidate thresholds (e.g., `85`, `88`, `90`, `92`, `95`) using `FaceVerificationLogs.MatchScore`.
  3. Measure **False Acceptance Rate (FAR)** and **False Rejection Rate (FRR)**; select the lowest FAR acceptable within your target FRR.
  4. Adjust `FaceVerification:MatchThreshold` in `appsettings.json` or environment variable `FaceVerification__MatchThreshold` without recompiling.
- **`FaceVerification:LivenessConfidenceThreshold`** (default: `85`):
  - AWS Face Liveness returns a confidence score `0–100`. Tune based on false rejections under low-light conditions vs spoof test results.

---

## 4. Database Migrations & Multi-Tenant Rollout
- EF Core migration: `20261207000000_AddFaceRecognitionAndLiveness`
- Commands (run inside `Backend/`):
  ```bash
  dotnet ef database update
  ```
- Multi-tenant databases:
  - `FaceVerificationSchemaInitializer` automatically creates `employeefaceprofiles`, `faceverificationsessions`, `faceverificationlogs`, and adds `CheckInVerificationId` / `CheckOutVerificationId` on `attendance` non-destructively across all active organization databases listed in `MasterDbContext.Organizations` on startup and on-demand per tenant request.

---

## 5. Privacy, Consent & Data Protection (DPDP Act Readiness)
- Employees must explicitly accept biometric consent (`ConsentAcceptedAt`, `ConsentVersion`) prior to face registration.
- Raw camera video is never persisted on disk or S3.
- Face profile reference images and liveness reference snapshots are stored in private S3 with `AES256` server-side encryption and accessed only via server-side IAM credentials.
- HR/Admin revocation (`POST /api/FaceRecognition/revoke`) immediately disables biometric attendance and deletes the S3 biometric reference object.
- HR/Admin can enable `AllowAlternativeAttendance` (`POST /api/FaceRecognition/admin/alternative-attendance`) for employees who cannot use biometric face verification.
- Review legal retention policies (`FaceVerification:BiometricRetentionDays`), employee privacy notices, and DPDP Act compliance with legal counsel prior to production rollout.
