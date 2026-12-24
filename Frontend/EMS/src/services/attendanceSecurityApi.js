import api from "../api/axiosInstance";
import { API_ENDPOINTS } from "../api/endpoints";
import {
  buildAttendanceSecurityChallengePayload,
  buildAttendanceSecurityVerifyPayload,
  validateChallengeResponse,
  validateVerificationResponse,
} from "./attendanceSecurityContract";

export {
  ATTENDANCE_SECURITY_MODES,
  ATTENDANCE_SECURITY_PLATFORM,
  SECURITY_ERROR_MESSAGES,
  VALID_ATTENDANCE_TYPES,
  buildAttendanceSecurityChallengePayload,
  buildAttendanceSecurityVerifyPayload,
  createAttendanceSecurityError,
  createAttendanceSecurityIdempotencyKey,
  extractAttendanceErrorCode,
  isRestartableSecurityErrorCode,
  mapAttendanceSecurityError,
  normalizeAttendanceType,
  resolveWebAppVersion,
  validateChallengeResponse,
  validateVerificationResponse,
} from "./attendanceSecurityContract";

export const createAttendanceSecurityChallenge = async (
  { attendanceType, appVersion } = {},
  { apiClient = api, signal } = {}
) => {
  const payload = buildAttendanceSecurityChallengePayload({
    attendanceType,
    appVersion,
  });

  const response = await apiClient.post(
    API_ENDPOINTS.attendanceSecurity.challenge,
    payload,
    {
      ...(signal ? { signal } : {}),
    }
  );

  return validateChallengeResponse(response?.data, payload.attendanceType);
};

export const verifyAttendanceSecurity = async (
  { attemptId, location, appVersion, faceVerificationSessionId = null } = {},
  { apiClient = api, signal } = {}
) => {
  const payload = buildAttendanceSecurityVerifyPayload({
    attemptId,
    location,
    appVersion,
    faceVerificationSessionId,
  });

  const response = await apiClient.post(
    API_ENDPOINTS.attendanceSecurity.verify,
    payload,
    {
      ...(signal ? { signal } : {}),
    }
  );

  return validateVerificationResponse(response?.data, payload.attemptId);
};
