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

const buildEmployeeFaceRegistrationFormData = ({
  sessionId,
  consentAccepted = true,
  consentVersion = "1.0",
  blinkVerified,
  blinkCount,
  reason,
  approvedImage,
}) => {
  const formData = new FormData();
  if (sessionId) {
    formData.append("SessionId", sessionId);
  }
  formData.append("ConsentAccepted", String(Boolean(consentAccepted)));
  formData.append("ConsentVersion", consentVersion);
  formData.append("BlinkVerified", String(Boolean(blinkVerified)));
  formData.append("BlinkCount", String(Number(blinkCount || 0)));
  if (reason) {
    formData.append("Reason", reason);
  }
  if (approvedImage) {
    formData.append("ApprovedImage", approvedImage, "face-registration-approved.jpg");
  }
  return formData;
};

const S3_FACE_BASE_URL = "https://facecapturebucket.s3.ap-south-2.amazonaws.com";

export const resolveFaceImagePath = (rawValue) => {
  const value = String(rawValue || "").trim();
  if (!value) {
    return null;
  }
  if (/^(https?:|blob:|data:)/i.test(value) || value.startsWith("/")) {
    return value;
  }
  return `${S3_FACE_BASE_URL}/${value.replace(/^\/+/, "")}`;
};

const normalizeFaceIdentityDisplayStatus = (profile) => {
  const rawStatus = String(profile?.status || "Pending").trim().toLowerCase();
  if (rawStatus === "reregistrationrequired") {
    return "Needs Re-registration";
  }
  if (Boolean(profile?.isRegistered) || rawStatus === "active") {
    return "Registered";
  }
  return "Not Registered";
};

const mapProfileToFaceIdentityItem = (profile, serialNumber = 1) => {
  const displayStatus = normalizeFaceIdentityDisplayStatus(profile);
  const imageUrl = resolveFaceImagePath(
    profile?.registeredFaceImageUrl || profile?.faceReferenceKey || null
  );
  return {
    serialNumber,
    employeeId: profile?.employeeId || "",
    employeeName: profile?.employeeName || profile?.employeeId || "",
    department: profile?.department || "",
    roleName: profile?.roleName || "",
    status: displayStatus,
    registrationStatus: displayStatus,
    rawStatus: profile?.status || "Pending",
    isRegistered: displayStatus === "Registered",
    hasRegisteredFace: Boolean(imageUrl) || displayStatus === "Registered",
    registeredFaceImageUrl: imageUrl,
    registeredAt: profile?.registeredAt || null,
    registrationDate: profile?.registeredAt || null,
    lastVerifiedAt: profile?.lastVerifiedAt || null,
    revokedAt: profile?.revokedAt || null,
    failureCount: profile?.failureCount ?? 0,
    allowAlternativeAttendance: Boolean(profile?.allowAlternativeAttendance),
    consentAcceptedAt: profile?.consentAcceptedAt || null,
    consentVersion: profile?.consentVersion || null,
  };
};

const isMissingEndpointError = (error) => {
  const status = error?.response?.status;
  return status === 404 || status === 405;
};

export const getFaceIdentitySummary = async ({ signal } = {}) => {
  try {
    return await api.get(API_ENDPOINTS.faceRecognition.faceIdentitySummary, {
      ...(signal ? { signal } : {}),
      dedupe: false,
      cacheTTL: 0,
    });
  } catch (error) {
    if (!isMissingEndpointError(error)) {
      throw error;
    }

    const profilesRes = await getAdminFaceProfiles({ search: "", status: "All" });
    const rawProfiles = Array.isArray(profilesRes?.data)
      ? profilesRes.data
      : Array.isArray(profilesRes?.data?.data)
        ? profilesRes.data.data
        : [];

    let registeredFaces = 0;
    let notRegisteredFaces = 0;
    let needsReRegistration = 0;

    for (const profile of rawProfiles) {
      const displayStatus = normalizeFaceIdentityDisplayStatus(profile);
      if (displayStatus === "Needs Re-registration") {
        needsReRegistration += 1;
      } else if (displayStatus === "Registered") {
        registeredFaces += 1;
      } else {
        notRegisteredFaces += 1;
      }
    }

    return {
      data: {
        totalEmployees: rawProfiles.length,
        registeredFaces,
        notRegisteredFaces,
        needsReRegistration,
      },
    };
  }
};

export const getFaceIdentityRegistrations = async ({
  search = "",
  employeeId = "",
  employeeName = "",
  department = "",
  status = "All",
  pageNumber = 1,
  pageSize = 10,
  signal,
} = {}) => {
  try {
    return await api.get(API_ENDPOINTS.faceRecognition.faceIdentityRegistrations, {
      params: {
        ...(search ? { search } : {}),
        ...(employeeId ? { employeeId } : {}),
        ...(employeeName ? { employeeName } : {}),
        ...(department ? { department } : {}),
        ...(status ? { status } : {}),
        pageNumber,
        pageSize,
      },
      ...(signal ? { signal } : {}),
      dedupe: false,
      cacheTTL: 0,
    });
  } catch (error) {
    if (!isMissingEndpointError(error)) {
      throw error;
    }

    const profilesRes = await getAdminFaceProfiles({ search: "", status: "All" });
    const rawProfiles = Array.isArray(profilesRes?.data)
      ? profilesRes.data
      : Array.isArray(profilesRes?.data?.data)
        ? profilesRes.data.data
        : [];

    const mapped = rawProfiles.map((profile, idx) =>
      mapProfileToFaceIdentityItem(profile, idx + 1)
    );
    const departments = Array.from(
      new Set(mapped.map((item) => String(item.department || "").trim()).filter(Boolean))
    ).sort((a, b) => a.localeCompare(b));

    const searchTerm = String(search || "").trim().toLowerCase();
    const empIdTerm = String(employeeId || "").trim().toLowerCase();
    const empNameTerm = String(employeeName || "").trim().toLowerCase();
    const deptTerm = String(department || "").trim().toLowerCase();
    const statusTerm = String(status || "All").trim().toLowerCase();

    const filtered = mapped.filter((item) => {
      if (searchTerm) {
        const matches =
          item.employeeId.toLowerCase().includes(searchTerm) ||
          item.employeeName.toLowerCase().includes(searchTerm) ||
          item.department.toLowerCase().includes(searchTerm);
        if (!matches) return false;
      }
      if (empIdTerm && !item.employeeId.toLowerCase().includes(empIdTerm)) {
        return false;
      }
      if (empNameTerm && !item.employeeName.toLowerCase().includes(empNameTerm)) {
        return false;
      }
      if (deptTerm && item.department.trim().toLowerCase() !== deptTerm) {
        return false;
      }
      if (statusTerm && statusTerm !== "all" && item.status.toLowerCase() !== statusTerm) {
        return false;
      }
      return true;
    });

    const safeSize = Math.max(1, Number(pageSize || 10));
    const totalCount = filtered.length;
    const totalPages = Math.max(1, Math.ceil(totalCount / safeSize));
    const safePage = Math.min(Math.max(1, Number(pageNumber || 1)), totalPages);
    const items = filtered
      .slice((safePage - 1) * safeSize, safePage * safeSize)
      .map((item, idx) => ({
        ...item,
        serialNumber: (safePage - 1) * safeSize + idx + 1,
      }));

    return {
      data: {
        items,
        totalCount,
        pageNumber: safePage,
        pageSize: safeSize,
        totalPages,
        departments,
      },
    };
  }
};

export const getFaceIdentityDetail = async (employeeId, { signal } = {}) => {
  try {
    return await api.get(API_ENDPOINTS.faceRecognition.faceIdentityDetail(employeeId), {
      ...(signal ? { signal } : {}),
      dedupe: false,
      cacheTTL: 0,
    });
  } catch (error) {
    if (!isMissingEndpointError(error)) {
      throw error;
    }

    const profilesRes = await getAdminFaceProfiles({ search: employeeId, status: "All" });
    const rawProfiles = Array.isArray(profilesRes?.data)
      ? profilesRes.data
      : Array.isArray(profilesRes?.data?.data)
        ? profilesRes.data.data
        : [];
    const target = rawProfiles.find(
      (p) => String(p?.employeeId || "").trim().toLowerCase() === String(employeeId || "").trim().toLowerCase()
    );
    if (!target) {
      throw error;
    }
    return {
      data: mapProfileToFaceIdentityItem(target, 1),
    };
  }
};

export const getRegisteredFaceImage = (employeeId, { signal } = {}) =>
  api.get(API_ENDPOINTS.faceRecognition.faceIdentityImage(employeeId), {
    ...(signal ? { signal } : {}),
    dedupe: true,
    cacheTTL: 0,
  });

export const getEmployeeFaceHistory = async (employeeId, limit = 30, { signal } = {}) => {
  try {
    return await api.get(API_ENDPOINTS.faceRecognition.faceIdentityHistory(employeeId), {
      params: { limit },
      ...(signal ? { signal } : {}),
      dedupe: false,
      cacheTTL: 0,
    });
  } catch (error) {
    if (!isMissingEndpointError(error)) {
      throw error;
    }
    return getAdminFaceLogs({ employeeId, limit });
  }
};

export const registerEmployeeFace = (employeeId, payload = {}) => {
  const { correlationId, signal, ...fields } = payload;
  const formData = buildEmployeeFaceRegistrationFormData(fields);
  return api.post(
    API_ENDPOINTS.faceRecognition.faceIdentityRegister(employeeId),
    formData,
    {
      ...(signal ? { signal } : {}),
      ...(correlationId ? { headers: { "X-Correlation-Id": correlationId } } : {}),
    }
  );
};

export const reRegisterEmployeeFace = (employeeId, payload = {}) => {
  const { correlationId, signal, ...fields } = payload;
  const formData = buildEmployeeFaceRegistrationFormData(fields);
  return api.post(
    API_ENDPOINTS.faceRecognition.faceIdentityReRegister(employeeId),
    formData,
    {
      ...(signal ? { signal } : {}),
      ...(correlationId ? { headers: { "X-Correlation-Id": correlationId } } : {}),
    }
  );
};

export const getAdminAttendanceFaceOverview = ({
  date,
  search = "",
  department = "",
  status = "All",
  pageNumber = 1,
  pageSize = 20,
  signal,
} = {}) =>
  api.get(API_ENDPOINTS.faceRecognition.adminAttendanceOverview, {
    params: {
      ...(date ? { date } : {}),
      ...(search ? { search } : {}),
      ...(department ? { department } : {}),
      ...(status ? { status } : {}),
      pageNumber,
      pageSize,
    },
    ...(signal ? { signal } : {}),
    dedupe: false,
    cacheTTL: 0,
  });
