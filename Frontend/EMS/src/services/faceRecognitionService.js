import api from "../api/axiosInstance";
import { API_ENDPOINTS } from "../api/endpoints";

const ERROR_CODE_MESSAGES = {
  UNAUTHORIZED: "Your session has expired. Please sign in again.",
  EMPLOYEE_IDENTITY_REQUIRED: "Only employee accounts can perform face verification.",
  EMPLOYEE_INACTIVE: "Your employee account is inactive. Please contact HR.",
  ORGANIZATION_MISMATCH: "Organization validation failed for this request.",
  CONSENT_REQUIRED: "Please accept the biometric privacy consent notice before registering.",
  BLINK_CHALLENGE_REQUIRED: "Please complete the double-blink verification first.",
  ALREADY_REGISTERED: "Your face is already registered.",
  DUPLICATE_REGISTRATION: "Your face profile is already active. Contact HR/Admin for re-registration.",
  FACE_NOT_REGISTERED: "Please register your face before marking attendance.",
  FACE_PROFILE_REVOKED: "Your face profile has been revoked. Please contact HR/Admin.",
  REREGISTRATION_REQUIRED: "HR/Admin has requested face re-registration before your next attendance.",
  FACE_PROFILE_INACTIVE: "Your face profile is inactive. Please complete registration or contact HR.",
  SESSION_NOT_FOUND: "Verification session was not found. Please try again.",
  SESSION_EXPIRED: "Your verification session expired. Please retry.",
  SESSION_REUSED: "This verification session has already been used. Please start a new check.",
  TICKET_REUSED: "This verification ticket has already been used. Please verify again.",
  ATTENDANCE_ACTION_MISMATCH: "This verification ticket cannot be used for a different attendance action.",
  LIVENESS_FAILED: "Liveness check failed. Ensure good lighting and look directly into the camera.",
  FACE_MISMATCH: "Face did not match your registered profile. Please try again in clear lighting.",
  NO_FACE_DETECTED: "No face detected. Position your face clearly in the camera frame.",
  MULTIPLE_FACES_DETECTED: "Multiple faces detected. Only one person may be visible.",
  POOR_LIGHTING: "Lighting is too low. Move to a brighter area and retry.",
  LOW_IMAGE_QUALITY: "Image is unclear or blurry. Hold the camera steady and try again.",
  RATE_LIMITED: "Too many verification attempts. Please wait a minute and try again.",
  AWS_SERVICE_UNAVAILABLE: "Face verification service is temporarily unavailable. Please try again shortly.",
  NETWORK_TIMEOUT: "Verification request timed out. Please check your connection and retry.",
};

export const getFaceRecognitionErrorMessage = (
  error,
  fallback = "Face verification could not be completed. Please try again."
) => {
  const data = error?.response?.data;
  const errorCode = data?.errorCode || data?.ErrorCode;

  if (errorCode && ERROR_CODE_MESSAGES[errorCode]) {
    return ERROR_CODE_MESSAGES[errorCode];
  }

  if (error?.code === "ECONNABORTED" || /timeout/i.test(error?.message || "")) {
    return ERROR_CODE_MESSAGES.NETWORK_TIMEOUT;
  }

  const backendMessage = data?.message || data?.Message;
  if (typeof backendMessage === "string" && backendMessage.trim()) {
    return backendMessage.trim();
  }

  return fallback;
};

export const getFaceStatus = ({ force = false } = {}) =>
  api.get(API_ENDPOINTS.faceRecognition.status, {
    dedupe: !force,
    cacheTTL: force ? 0 : 15000,
  });

export const createFaceSession = ({ attendanceType, blinkVerified, blinkCount }) =>
  api.post(API_ENDPOINTS.faceRecognition.createSession, {
    attendanceType,
    blinkVerified: Boolean(blinkVerified),
    blinkCount: Number(blinkCount || 0),
  });

export const completeFaceLiveness = ({ sessionId, blinkVerified, blinkCount }) =>
  api.post(API_ENDPOINTS.faceRecognition.completeLiveness, {
    sessionId,
    blinkVerified: Boolean(blinkVerified),
    blinkCount: Number(blinkCount || 0),
  });

export const registerFace = ({
  sessionId,
  consentAccepted,
  consentVersion = "1.0",
  blinkVerified,
  blinkCount,
  approvedImage,
  correlationId,
  signal,
}) => {
  const formData = new FormData();
  if (sessionId) {
    formData.append("SessionId", sessionId);
  }
  formData.append("ConsentAccepted", String(Boolean(consentAccepted)));
  formData.append("ConsentVersion", consentVersion);
  formData.append("BlinkVerified", String(Boolean(blinkVerified)));
  formData.append("BlinkCount", String(Number(blinkCount || 0)));

  if (approvedImage) {
    formData.append("ApprovedImage", approvedImage, "face-registration-approved.jpg");
  }

  return api.post(API_ENDPOINTS.faceRecognition.register, formData, {
    ...(signal ? { signal } : {}),
    ...(correlationId ? { headers: { "X-Correlation-Id": correlationId } } : {}),
  });
};

export const verifyFace = ({
  sessionId,
  attendanceType,
  blinkVerified = true,
  blinkCount = 2,
  capturedImage,
  correlationId,
  signal,
}) => {
  const formData = new FormData();
  if (sessionId) {
    formData.append("SessionId", sessionId);
  }
  if (attendanceType) {
    formData.append("AttendanceType", attendanceType);
  }
  formData.append("BlinkVerified", String(Boolean(blinkVerified)));
  formData.append("BlinkCount", String(Number(blinkCount || 0)));

  if (capturedImage) {
    formData.append("CapturedImage", capturedImage, "face-verification-capture.jpg");
  }

  return api.post(API_ENDPOINTS.faceRecognition.verify, formData, {
    ...(signal ? { signal } : {}),
    ...(correlationId ? { headers: { "X-Correlation-Id": correlationId } } : {}),
  });
};

export const getFaceVerificationHistory = (limit = 30) =>
  api.get(API_ENDPOINTS.faceRecognition.history, {
    params: { limit },
    dedupe: false,
    cacheTTL: 0,
  });

export const reRegisterFace = ({ employeeId, reason } = {}) =>
  api.post(API_ENDPOINTS.faceRecognition.reRegister, {
    employeeId: employeeId || null,
    reason: reason || null,
  });

export const revokeFaceProfile = ({ employeeId, reason }) =>
  api.post(API_ENDPOINTS.faceRecognition.revoke, {
    employeeId,
    reason: reason || null,
  });

export const getAdminFaceProfiles = ({ search = "", status = "All" } = {}) =>
  api.get(API_ENDPOINTS.faceRecognition.adminProfiles, {
    params: {
      ...(search ? { search } : {}),
      ...(status ? { status } : {}),
    },
    dedupe: false,
    cacheTTL: 0,
  });

export const getAttendanceFaceOverview = ({
  date = "",
  search = "",
  pageNumber = 1,
  pageSize = 10,
} = {}) =>
  api.get(API_ENDPOINTS.faceRecognition.adminAttendanceOverview, {
    params: {
      ...(date ? { date } : {}),
      ...(search ? { search } : {}),
      pageNumber,
      pageSize,
    },
    dedupe: false,
    cacheTTL: 0,
  });

export const getAdminFaceLogs = ({ employeeId = "", limit = 100 } = {}) =>
  api.get(API_ENDPOINTS.faceRecognition.adminLogs, {
    params: {
      ...(employeeId ? { employeeId } : {}),
      limit,
    },
    dedupe: false,
    cacheTTL: 0,
  });

export const setAlternativeAttendance = ({
  employeeId,
  allowAlternativeAttendance,
  reason,
}) =>
  api.post(API_ENDPOINTS.faceRecognition.adminAlternativeAttendance, {
    employeeId,
    allowAlternativeAttendance: Boolean(allowAlternativeAttendance),
    reason: reason || null,
  });

export const getFaceIdentitySummary = () =>
  api.get(API_ENDPOINTS.faceRecognition.faceIdentitySummary, {
    dedupe: false,
    cacheTTL: 0,
  });

export const getFaceIdentityRegistrations = ({
  search = "",
  employeeId = "",
  employeeName = "",
  department = "",
  status = "All",
  pageNumber = 1,
  pageSize = 10,
} = {}) =>
  api.get(API_ENDPOINTS.faceRecognition.faceIdentityRegistrations, {
    params: {
      ...(search ? { search } : {}),
      ...(employeeId ? { employeeId } : {}),
      ...(employeeName ? { employeeName } : {}),
      ...(department ? { department } : {}),
      ...(status ? { status } : {}),
      pageNumber,
      pageSize,
    },
    dedupe: false,
    cacheTTL: 0,
  });

export const getFaceIdentityDetail = (employeeId) =>
  api.get(API_ENDPOINTS.faceRecognition.faceIdentityDetail(employeeId), {
    dedupe: false,
    cacheTTL: 0,
  });

export const getRegisteredFaceImage = (employeeId, { signal } = {}) =>
  api.get(API_ENDPOINTS.faceRecognition.faceIdentityImage(employeeId), {
    dedupe: true,
    cacheTTL: 30000,
    ...(signal ? { signal } : {}),
  });

const submitAdminEmployeeFace = (
  endpointUrl,
  {
    approvedImage,
    blinkVerified,
    blinkCount,
    consentAccepted = true,
    consentVersion = "v1.0",
    reason = "",
    sessionId = "",
    correlationId = "",
    signal,
  } = {}
) => {
  const formData = new FormData();
  formData.append("BlinkVerified", String(Boolean(blinkVerified)));
  formData.append("BlinkCount", String(Number(blinkCount || 0)));
  formData.append("ConsentAccepted", String(Boolean(consentAccepted)));
  formData.append("ConsentVersion", consentVersion || "v1.0");
  if (reason) {
    formData.append("Reason", reason);
  }
  if (sessionId) {
    formData.append("SessionId", sessionId);
  }
  if (approvedImage) {
    formData.append("ApprovedImage", approvedImage, "face-registration.jpg");
  }

  return api.post(endpointUrl, formData, {
    ...(signal ? { signal } : {}),
    ...(correlationId ? { headers: { "X-Correlation-Id": correlationId } } : {}),
  });
};

export const registerEmployeeFace = (employeeId, options = {}) =>
  submitAdminEmployeeFace(
    API_ENDPOINTS.faceRecognition.faceIdentityRegister(employeeId),
    options
  );

export const reRegisterEmployeeFace = (employeeId, options = {}) =>
  submitAdminEmployeeFace(
    API_ENDPOINTS.faceRecognition.faceIdentityReRegister(employeeId),
    options
  );

export const getEmployeeFaceHistory = (employeeId, limit = 50) =>
  api.get(API_ENDPOINTS.faceRecognition.faceIdentityHistory(employeeId), {
    params: { limit },
    dedupe: false,
    cacheTTL: 0,
  });
