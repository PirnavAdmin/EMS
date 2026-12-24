import React, { useCallback, useEffect, useRef, useState } from "react";
import "./UserAttendance.css";
import { toastSuccess, toastError, toastWarning } from "@/components/common/Toast/toastService";
import {
  formatDate,
  getDayName,
  getInputDateValue } from
"../utils/date";
import {
  acquireFreshAttendanceLocation } from
"./gpsLocation";
import { preloadFaceLandmarker } from "./BlinkDetectionService";
import { createAttendancePerfSession } from "./attendancePerformance";
import {
  createAttendanceSecurityChallenge,
  extractAttendanceErrorCode,
  isRestartableSecurityErrorCode,
  mapAttendanceSecurityError,
  verifyAttendanceSecurity } from
"../services/attendanceSecurityApi";
import {
  buildAttendanceMultipartFormData,
  ensureSecurityContinuityBeforeSubmit,
  hasAuthSessionChanged,
  isContinuationExpired,
  prepareContinuationCheckoutState,
  reconcileUncertainAttendanceSubmission,
  runAttendanceSecurityPrecheck } from
"./attendanceSecurityFlow";
import {
  getStoredEmployeeId,
  getStoredOrganizationId,
  getStoredToken } from
"../utils/authStorage";
import SelfieCaptureModal from "./SelfieCaptureModal";
import FaceRegistration from "./FaceRegistration";
import FaceVerification from "./FaceVerification";
import {
  getFaceRecognitionErrorMessage,
  getFaceStatus,
} from "../services/faceRecognitionService";
import {
  checkInAttendance,
  checkOutAttendance,
  getCurrentMonthAttendance,
  getPreviousMonthAttendance,
  getPreviousWeekAttendance,
  getWeeklyAttendance } from
"../services/attendanceService";
import {
  FaSignInAlt,
  FaSignOutAlt,
  FaClock,
  FaRegCalendarAlt,
  FaArrowRight,
  FaArrowLeft,
  FaTimes,
  FaSpinner,
  FaUserShield,
  FaCheckCircle,
  FaExclamationTriangle } from
"react-icons/fa";

/* eslint-disable react-hooks/exhaustive-deps */

const isWeeklyOffStatus = (status) =>
  ["weeklyoff", "weeklyoffday"].includes(
    String(status ?? "").trim().toLowerCase().replace(/[\s_-]/g, "")
  );

function UserAttendance() {
  const today = new Date();
  // --- NEW STATES FOR LOCATION REASON POPUP ---
  const [showReasonPopup, setShowReasonPopup] = useState(false);
  const [reason, setReason] = useState("");
  const [pendingCheckoutData, setPendingCheckoutData] = useState(null);
  const [reasonSubmitting, setReasonSubmitting] = useState(false);
  // --------------------------------------------
  const [selfieAction, setSelfieAction] = useState(null);
  const [faceVerifyAction, setFaceVerifyAction] = useState(null);
  const [showFaceRegistration, setShowFaceRegistration] = useState(false);
  const [faceStatus, setFaceStatus] = useState(null);
  const [faceStatusLoading, setFaceStatusLoading] = useState(true);

  const [checkedIn, setCheckedIn] = useState(false);
  const [checkedOut, setCheckedOut] = useState(false);
  const [weeklyOffToday, setWeeklyOffToday] = useState(false);
  const [checkInLoading, setCheckInLoading] = useState(false);
  const [checkOutLoading, setCheckOutLoading] = useState(false);
  const [securityPrecheckLoading, setSecurityPrecheckLoading] = useState(false);
  const [securityAction, setSecurityAction] = useState(null);
  const [securityBanner, setSecurityBanner] = useState(null);
  const [historyLoading, setHistoryLoading] = useState(false);
  const [initialLoading, setInitialLoading] = useState(true);
  const [viewType, setViewType] = useState("week");
  const [attendanceData, setAttendanceData] = useState([]);
  const attendanceRequestRef = useRef(0);
  const attendanceSubmitRef = useRef(false);
  const securityFlowLockRef = useRef(false);
  const securityContextRef = useRef(null);
  const perfSessionRef = useRef(null);
  const submitAbortRef = useRef(null);

  const [stats, setStats] = useState({
    checkIn: "--",
    breakStart: "--",
    breakEnd: "--",
    checkOut: "--",
    workedHours: "--"
  });

  const formattedDate = formatDate(today);
  const ATTENDANCE_HISTORY_CACHE_TTL = 30000;

  const formatTime = (value) => {
    if (!value) return "--";

    try {
      const stringValue = String(value).trim();

      // Already formatted AM/PM
      if (
      stringValue.toUpperCase().includes("AM") ||
      stringValue.toUpperCase().includes("PM"))
      {
        return stringValue;
      }

      // Handle 24-hour time from backend
      const parts = stringValue.split(":");

      const hours = Number(parts[0] || 0);
      const minutes = Number(parts[1] || 0);

      const period = hours >= 12 ? "PM" : "AM";

      const formattedHour =
      hours % 12 === 0 ? 12 : hours % 12;

      return `${String(formattedHour).padStart(
        2,
        "0"
      )}:${String(minutes).padStart(2, "0")} ${period}`;
    } catch {
      return value;
    }
  };

  const formatHoursFromMinutes = (minutes) => {
    if (minutes === null || minutes === undefined) return "-";

    const hrs = Math.floor(minutes / 60);
    const mins = minutes % 60;

    if (mins === 0) return `${hrs}h`;
    return `${hrs}h ${mins}m`;
  };

  const formatDateLabel = (item) => {
    const date = item.date ?? item.Date;
    if (date) {
      return formatDate(date);
    }

    if (item.day ?? item.Day) {
      return `Day ${item.day ?? item.Day}`;
    }

    return "";
  };

  const formatDayName = (item) => {
    const date = item.date ?? item.Date;
    if (date) {
      return getDayName(date, "-").slice(0, 3);
    }

    if (item.dayName ?? item.DayName) return item.dayName ?? item.DayName;
    return "-";
  };

  const mapApiData = (data) => {
    const records = Array.isArray(data)
      ? data
      : Array.isArray(data?.$values)
        ? data.$values
        : Array.isArray(data?.data)
          ? data.data
          : [];

    return records.map((item, index) => ({
      id: item.id || item.Id || `${item.date || item.Date || item.day || item.Day || index}-${index}`,
      rawDate: item.date || item.Date || "",
      day: formatDayName(item),
      dateLabel: formatDateLabel(item),
      checkIn: formatTime(item.checkIn ?? item.CheckIn),
      checkOut: formatTime(
        item.checkOut ||
        item.CheckOut ||
        item.checkOutTime ||
        item.checkoutTime ||
        item.checkout ||
        item.outTime
      ),
      hours: item.workingHours ?? item.WorkingHours ?? item.hours ??
        formatHoursFromMinutes(item.workingMinutes ?? item.WorkingMinutes),
      status: item.status ?? item.Status ?? "-"
    }));
  };

  const updateTopStats = (rows) => {
    if (!rows.length) {
      setStats({
        checkIn: "--",
        breakStart: "--",
        breakEnd: "--",
        checkOut: "--",
        workedHours: "--"
      });
      return;
    }

    const todayStr = getInputDateValue(new Date());

    const todayRow = rows.find((row) => {
      if (!row.rawDate) return false;
      return getInputDateValue(row.rawDate) === todayStr;
    });

    if (todayRow) {
      setStats((prev) => ({
        ...prev,
        checkIn: todayRow.checkIn || "--",
        checkOut: todayRow.checkOut || "--",
        workedHours: todayRow.hours || "--"
      }));
    } else {
      setStats((prev) => ({
        ...prev,
        checkIn: "--",
        checkOut: "--",
        workedHours: "--"
      }));
    }
  };

  const updateTodayAttendanceState = (rows) => {

    const todayStr =
    getInputDateValue(new Date());

    const todayRow =
    rows.find((row) => {

      if (!row.rawDate) {
        return false;
      }

      return (
        getInputDateValue(row.rawDate) ===
        todayStr);

    });

    if (todayRow) {

      const hasCheckIn =
      todayRow.checkIn &&
      todayRow.checkIn !== "--";

      const hasCheckOut =
      todayRow.checkOut &&
      todayRow.checkOut !== "--";

      setWeeklyOffToday(isWeeklyOffStatus(todayRow.status));
      setCheckedIn(!!hasCheckIn);
      setCheckedOut(!!hasCheckOut);

      // LIVE HOURS BEFORE CHECKOUT
      if (
      hasCheckIn &&
      !hasCheckOut)
      {

        const checkInTime =
        todayRow.checkIn;

        setStats((prev) => ({
          ...prev,
          checkIn: checkInTime,
          checkOut: "--"
        }));
      }

    } else {

      setWeeklyOffToday(false);
      setCheckedIn(false);
      setCheckedOut(false);

    }
  };

  const fetchAttendanceHistory = async (type, forceRefresh = false) => {
    const requestId = ++attendanceRequestRef.current;

    try {
      setHistoryLoading(true);
      const config = {
        dedupe: !forceRefresh,
        cacheTTL: forceRefresh ? 0 : ATTENDANCE_HISTORY_CACHE_TTL
      };

      const request =
      type === "lastWeek" ?
      getPreviousWeekAttendance(config) :
      type === "month" ?
      getCurrentMonthAttendance(config) :
      type === "lastMonth" ?
      getPreviousMonthAttendance(config) :
      getWeeklyAttendance(config);

      const res = await request;

      if (requestId !== attendanceRequestRef.current) {
        return;
      }

      const data = res.data;
      const mapped = mapApiData(data);
      setAttendanceData(mapped);

      if (type === "week") {
        updateTopStats(mapped);
        updateTodayAttendanceState(mapped);
      }
    } catch (error) {
      if (requestId !== attendanceRequestRef.current) {
        return;
      }

      setAttendanceData([]);
      toastError(
        error?.response?.data?.message ||
        error?.response?.data?.title ||
        error?.message ||
        "Unable to load attendance history."
      );
    } finally {
      if (requestId === attendanceRequestRef.current) {
        setHistoryLoading(false);
        setInitialLoading(false);
      }
    }
  };

 const loadFaceStatus = async (force = false) => {
  try {
    setFaceStatusLoading(true);

    const res = await getFaceStatus({ force });
    const data = res?.data || null;

    setFaceStatus(data);

    if (
      data?.isFaceVerificationRequired === true &&
      !data.isRevoked
    ) {
      preloadFaceLandmarker();
    }
  } catch (error) {
    setFaceStatus(null);

    if (error?.response?.status && error.response.status !== 403) {
      toastWarning(
        getFaceRecognitionErrorMessage(
          error,
          "Unable to load face registration status."
        )
      );
    }
  } finally {
    setFaceStatusLoading(false);
  }
};

  const getSessionSnapshot = useCallback(() => ({
    token: getStoredToken(),
    employeeId: getStoredEmployeeId(),
    organizationId: getStoredOrganizationId(),
  }), []);

  const clearTemporarySecurityState = useCallback((clearBanner = false) => {
    submitAbortRef.current?.abort();
    securityContextRef.current = null;
    securityFlowLockRef.current = false;
    setSecurityPrecheckLoading(false);
    setSecurityAction(null);
    if (clearBanner) {
      setSecurityBanner(null);
    }
  }, []);

  useEffect(() => {
    loadFaceStatus(true);

    const handleAuthCleared = () => {
      clearTemporarySecurityState(true);
      setFaceVerifyAction(null);
      setSelfieAction(null);
      setShowReasonPopup(false);
      setPendingCheckoutData(null);
      setReason("");
    };

    window.addEventListener("ems-auth-cleared", handleAuthCleared);
    return () => {
      window.removeEventListener("ems-auth-cleared", handleAuthCleared);
      clearTemporarySecurityState(false);
    };
  }, [clearTemporarySecurityState]);

  useEffect(() => {
    fetchAttendanceHistory(viewType);
  }, [viewType]);

  const submitAttendance = useCallback(async (actionName, selfie = null, verificationId = null) => {
    const isCheckOut = actionName === "checkOut";
    const attendanceType = isCheckOut ? "CheckOut" : "CheckIn";

    if (attendanceSubmitRef.current) {
      return false;
    }

    attendanceSubmitRef.current = true;
    if (isCheckOut) {
      setCheckOutLoading(true);
    } else {
      setCheckInLoading(true);
    }

    const activePerf = perfSessionRef.current || createAttendancePerfSession(actionName);
    submitAbortRef.current?.abort();
    const controller = new AbortController();
    submitAbortRef.current = controller;

    let validatedSecurity = null;

    try {
      validatedSecurity = await activePerf.timeAsync("GpsAcquisitionMs", () =>
        ensureSecurityContinuityBeforeSubmit({
          securityContext: securityContextRef.current,
          createChallenge: createAttendanceSecurityChallenge,
          verifySecurity: verifyAttendanceSecurity,
          acquireLocation: acquireFreshAttendanceLocation,
          getSessionSnapshot,
          onStatusChange: (text) => setSecurityBanner({ type: "info", text }),
          signal: controller.signal,
        })
      );
      securityContextRef.current = validatedSecurity;
    } catch (securityErr) {
      if (controller.signal.aborted) {
        if (isCheckOut) {
          setCheckOutLoading(false);
        } else {
          setCheckInLoading(false);
        }
        attendanceSubmitRef.current = false;
        return false;
      }

      const code = extractAttendanceErrorCode(securityErr);
      if (isRestartableSecurityErrorCode(code)) {
        securityContextRef.current = null;
      }

      const msg = mapAttendanceSecurityError(
        securityErr,
        "Your location could not be verified. Please try again."
      );
      setSecurityBanner({ type: "error", text: msg });
      toastError(msg);
      activePerf.finalize("security_error");
      if (isCheckOut) {
        setCheckOutLoading(false);
      } else {
        setCheckInLoading(false);
      }
      attendanceSubmitRef.current = false;
      return false;
    }

    try {
      const formData = buildAttendanceMultipartFormData({
        payload: validatedSecurity.location,
        selfie,
        locationChangeReason: null,
        verificationId,
        securityAttemptId: validatedSecurity.attemptId,
        securityAuthorizationToken: validatedSecurity.securityAuthorizationToken,
        idempotencyKey: validatedSecurity.idempotencyKey,
      });

      const apiCall = isCheckOut ? checkOutAttendance : checkInAttendance;
      await activePerf.timeAsync("AttendanceApiMs", () =>
        apiCall(formData, {
          signal: controller.signal,
          headers: { "X-Correlation-Id": activePerf.correlationId },
        })
      );

      toastSuccess(isCheckOut ? "Checked out successfully" : "Checked in successfully");

      if (isCheckOut) {
        setCheckedOut(true);
      } else {
        setCheckedIn(true);
        setCheckedOut(false);
      }

      securityContextRef.current = null;
      setSecurityBanner(null);
      setSelfieAction(null);
      setFaceVerifyAction(null);
      activePerf.finalize("success");

      await Promise.all([
        fetchAttendanceHistory(viewType, true),
        loadFaceStatus(true),
      ]);
      return true;
    } catch (err) {
      if (controller.signal.aborted) {
        return false;
      }

      const responseData =
        err?.response?.data?.data ||
        err?.response?.data ||
        {};

      if (isCheckOut && responseData?.requiresReason === true) {
        const continuationState = prepareContinuationCheckoutState({
          securityContext: validatedSecurity,
          payload: validatedSecurity.location,
          selfie,
          verificationId,
          responseData,
        });
        setPendingCheckoutData(continuationState);
        setSelfieAction(null);
        setFaceVerifyAction(null);
        setSecurityBanner(null);
        setShowReasonPopup(true);
        activePerf.finalize("location_reason_required");
        return true;
      }

      // If network/timeout leaves outcome uncertain, check authoritative backend state first.
      if (!err?.response || err?.code === "ECONNABORTED") {
        const reconciled = await reconcileUncertainAttendanceSubmission({
          attendanceType,
          getWeeklyAttendanceFn: getWeeklyAttendance,
          todayStr: getInputDateValue(new Date()),
          formatDateKeyFn: getInputDateValue,
        });

        if (reconciled.reconciled) {
          if (isCheckOut) {
            setCheckedOut(true);
          } else {
            setCheckedIn(true);
            setCheckedOut(false);
          }
          securityContextRef.current = null;
          setSecurityBanner(null);
          setSelfieAction(null);
          setFaceVerifyAction(null);
          toastSuccess(isCheckOut ? "Checked out successfully" : "Checked in successfully");
          activePerf.finalize("reconciled_after_timeout");
          await Promise.all([
            fetchAttendanceHistory(viewType, true),
            loadFaceStatus(true),
          ]);
          return true;
        }
      }

      const errorCode = extractAttendanceErrorCode(err);
      if (isRestartableSecurityErrorCode(errorCode)) {
        securityContextRef.current = null;
      }

      activePerf.finalize("error");
      const errorMsg = mapAttendanceSecurityError(
        err,
        isCheckOut ? "Server error during check-out" : "Check-in failed"
      );
      setSecurityBanner({ type: "error", text: errorMsg });
      toastError(errorMsg);
      return false;
    } finally {
      if (isCheckOut) {
        setCheckOutLoading(false);
      } else {
        setCheckInLoading(false);
      }
      attendanceSubmitRef.current = false;
    }
  }, [getSessionSnapshot, viewType]);

  const startAttendanceFlow = useCallback(async (actionName) => {
    if (
      selfieAction ||
      faceVerifyAction ||
      showFaceRegistration ||
      checkInLoading ||
      checkOutLoading ||
      faceStatusLoading ||
      securityPrecheckLoading ||
      securityFlowLockRef.current ||
      attendanceSubmitRef.current ||
      showReasonPopup
    ) {
      return;
    }

    if (weeklyOffToday) {
      toastWarning("Today is your Weekly Off Day. Attendance actions are unavailable.");
      return;
    }

    if (actionName === "checkIn" && checkedIn) {
      toastWarning("Already checked in");
      return;
    }

    if (actionName === "checkOut" && (!checkedIn || checkedOut)) {
      return;
    }

    if (typeof faceStatus?.isFaceVerificationRequired !== "boolean") {
      toastError("Unable to determine your organization's attendance verification settings. Please try again.");
      return;
    }

    const faceRequired = faceStatus.isFaceVerificationRequired;

    if (faceRequired) {
      if (faceStatus.isRevoked) {
        toastError("Your face profile has been revoked. Please contact HR/Admin.");
        return;
      }

      if (!faceStatus.isRegistered || faceStatus.requiresReRegistration) {
        toastWarning(
          actionName === "checkOut"
            ? "Please complete face registration before checking out."
            : "Please complete face registration before checking in."
        );
        setShowFaceRegistration(true);
        return;
      }
    }

    securityFlowLockRef.current = true;
    securityContextRef.current = null;
    setSecurityPrecheckLoading(true);
    setSecurityAction(actionName);
    setSecurityBanner({ type: "info", text: "Verifying attendance security..." });

    const attendanceType = actionName === "checkOut" ? "CheckOut" : "CheckIn";
    const activePerf = createAttendancePerfSession(actionName);
    perfSessionRef.current = activePerf;

    submitAbortRef.current?.abort();
    const controller = new AbortController();
    submitAbortRef.current = controller;

    try {
      const securityContext = await runAttendanceSecurityPrecheck({
        attendanceType,
        createChallenge: createAttendanceSecurityChallenge,
        verifySecurity: verifyAttendanceSecurity,
        acquireLocation: acquireFreshAttendanceLocation,
        getSessionSnapshot,
        onStatusChange: (text) => {
          setSecurityBanner({
            type: text.includes("Location verified") ? "success" : "info",
            text,
          });
        },
        signal: controller.signal,
      });

      securityContextRef.current = securityContext;
      setSecurityPrecheckLoading(false);
      setSecurityAction(null);
      securityFlowLockRef.current = false;

      if (!faceRequired) {
        await submitAttendance(actionName, null, null);
        return;
      }

      setFaceVerifyAction(actionName);
    } catch (error) {
      securityContextRef.current = null;
      setSecurityPrecheckLoading(false);
      setSecurityAction(null);
      securityFlowLockRef.current = false;

      if (controller.signal.aborted) {
        return;
      }

      const errorMsg = mapAttendanceSecurityError(
        error,
        "Your location could not be verified. Please try again."
      );
      setSecurityBanner({ type: "error", text: errorMsg });
      toastError(errorMsg);
      activePerf.finalize("security_precheck_error");
    }
  }, [
    selfieAction,
    faceVerifyAction,
    showFaceRegistration,
    checkInLoading,
    checkOutLoading,
    faceStatusLoading,
    securityPrecheckLoading,
    showReasonPopup,
    weeklyOffToday,
    checkedIn,
    checkedOut,
    faceStatus,
    getSessionSnapshot,
    submitAttendance,
  ]);

  const handleCheckIn = useCallback(() => {
    void startAttendanceFlow("checkIn");
  }, [startAttendanceFlow]);

  const handleCheckOut = useCallback(() => {
    void startAttendanceFlow("checkOut");
  }, [startAttendanceFlow]);

  const submitCheckIn = useCallback(
    (selfie, verificationId = null) => submitAttendance("checkIn", selfie, verificationId),
    [submitAttendance]
  );

  const submitCheckOut = useCallback(
    (selfie, verificationId = null) => submitAttendance("checkOut", selfie, verificationId),
    [submitAttendance]
  );

  // --- SUBMIT REASON AND COMPLETE CHECKOUT WITH PRESERVED CONTINUATION TOKENS ---
  const submitCheckoutReason = async () => {
    if (weeklyOffToday) {
      toastWarning("Today is your Weekly Off Day. Attendance actions are unavailable.");
      return;
    }

    if (reasonSubmitting || attendanceSubmitRef.current) {
      return;
    }

    if (!pendingCheckoutData) {
      setShowReasonPopup(false);
      return;
    }

    if (
      pendingCheckoutData.sessionSnapshot &&
      hasAuthSessionChanged(pendingCheckoutData.sessionSnapshot, getSessionSnapshot())
    ) {
      setShowReasonPopup(false);
      setPendingCheckoutData(null);
      setReason("");
      clearTemporarySecurityState(false);
      const sessionMsg = mapAttendanceSecurityError({ code: "SESSION_CHANGED" });
      setSecurityBanner({ type: "error", text: sessionMsg });
      toastError(sessionMsg);
      return;
    }

    if (isContinuationExpired(pendingCheckoutData)) {
      setShowReasonPopup(false);
      setPendingCheckoutData(null);
      setReason("");
      clearTemporarySecurityState(false);
      const expiredMsg = "Your verification expired. Please start again.";
      setSecurityBanner({ type: "error", text: expiredMsg });
      toastError(expiredMsg);
      return;
    }

    const trimmedReason = reason.trim();

    if (trimmedReason.length < 10) {
      toastError("Reason must be at least 10 characters.");
      return;
    }

    if (trimmedReason.length > 500) {
      toastError("Reason must be 500 characters or less.");
      return;
    }

    setReasonSubmitting(true);
    attendanceSubmitRef.current = true;

    try {
      const formData = buildAttendanceMultipartFormData({
        payload: pendingCheckoutData.payload,
        selfie: pendingCheckoutData.selfie,
        locationChangeReason: trimmedReason,
        verificationId: pendingCheckoutData.verificationId,
        securityAttemptId: pendingCheckoutData.securityAttemptId,
        securityAuthorizationToken: pendingCheckoutData.securityAuthorizationToken,
        idempotencyKey: pendingCheckoutData.idempotencyKey,
      });
      await checkOutAttendance(formData);

      toastSuccess("Checked out successfully");
      setCheckedOut(true);
      setShowReasonPopup(false);
      setReason("");
      setPendingCheckoutData(null);
      securityContextRef.current = null;
      setSecurityBanner(null);

      await Promise.all([
        fetchAttendanceHistory(viewType, true),
        loadFaceStatus(true),
      ]);
    } catch (err) {
      if (!err?.response || err?.code === "ECONNABORTED") {
        const reconciled = await reconcileUncertainAttendanceSubmission({
          attendanceType: "CheckOut",
          getWeeklyAttendanceFn: getWeeklyAttendance,
          todayStr: getInputDateValue(new Date()),
          formatDateKeyFn: getInputDateValue,
        });

        if (reconciled.reconciled) {
          setCheckedOut(true);
          setShowReasonPopup(false);
          setReason("");
          setPendingCheckoutData(null);
          securityContextRef.current = null;
          setSecurityBanner(null);
          toastSuccess("Checked out successfully");
          await Promise.all([
            fetchAttendanceHistory(viewType, true),
            loadFaceStatus(true),
          ]);
          return;
        }
      }

      const errorCode = extractAttendanceErrorCode(err);
      const errorMsg = mapAttendanceSecurityError(
        err,
        "Failed to submit checkout reason"
      );

      if (
        isRestartableSecurityErrorCode(errorCode) ||
        errorCode === "SESSION_EXPIRED" ||
        errorCode === "TICKET_REUSED"
      ) {
        setShowReasonPopup(false);
        setPendingCheckoutData(null);
        setReason("");
        securityContextRef.current = null;
        setSecurityBanner({ type: "error", text: errorMsg });
      }

      toastError(errorMsg);
    } finally {
      setReasonSubmitting(false);
      attendanceSubmitRef.current = false;
    }
  };
  // ---------------------------------------------------------

  const getStatusClass = (status) => {
    const value = String(status ?? "").trim().toLowerCase().replace(/\s+/g, "");

    if (["present", "p"].includes(value)) return "present";
    if (["absent", "a"].includes(value)) return "absent";
    if (["late", "l"].includes(value)) return "late";
    if (["halfday", "hd"].includes(value)) return "halfday";
    if (["onleave", "ol", "leave"].includes(value)) return "leave";
    if (["weekend", "w"].includes(value)) return "weekend";
    if (["weeklyoff", "weeklyoffday"].includes(value.replace(/[\s_-]/g, ""))) return "weekly-off";
    if (["lossofpay", "lop"].includes(value)) return "lop";
    if (["missedcheckout", "mc"].includes(value)) return "missed-checkout";
    if (["late&missedcheckout", "lmc"].includes(value)) return "late-missed";
    if (["holiday", "h"].includes(value)) return "holiday";
    if (["upcoming", "up"].includes(value)) return "upcoming";

    return "default";
  };

  return (
    <>

      <div className="attendance-page">

        {selfieAction && (
          <SelfieCaptureModal
            action={selfieAction}
            onCancel={() => setSelfieAction(null)}
            onConfirm={selfieAction === "checkIn" ? submitCheckIn : submitCheckOut}
          />
        )}

        {showFaceRegistration && (
          <FaceRegistration
            isReRegistration={Boolean(faceStatus?.requiresReRegistration)}
            onCancel={() => setShowFaceRegistration(false)}
            onSuccess={async () => {
              setShowFaceRegistration(false);
              toastSuccess("Face registration completed successfully.");
              await loadFaceStatus(true);
            }}
          />
        )}

        {faceVerifyAction && (
          <FaceVerification
            action={faceVerifyAction}
            perfSession={perfSessionRef.current}
            onCancel={() => {
              perfSessionRef.current?.finalize("cancelled");
              securityContextRef.current = null;
              setSecurityBanner(null);
              setFaceVerifyAction(null);
            }}
            onVerified={async ({ verificationId, selfieBlob }) => {
              const ok =
                faceVerifyAction === "checkIn"
                  ? await submitCheckIn(selfieBlob, verificationId)
                  : await submitCheckOut(selfieBlob, verificationId);
              if (!ok) {
                setFaceVerifyAction(null);
              }
            }}
          />
        )}

        {/* --- REASON POPUP OVERLAY --- */}

        {showReasonPopup &&
        <div className="reason-popup-overlay">

            <div className="reason-popup">

              <div className="reason-popup-header">

                <h3>Location Change Detected</h3>

                <button
                className="close-popup-btn"
                onClick={() => {
                  if (reasonSubmitting) {
                    return;
                  }
                  setShowReasonPopup(false);
                  setReason("");
                  setPendingCheckoutData(null);
                  clearTemporarySecurityState(true);
                }}
                disabled={reasonSubmitting}>
                

                  <FaTimes />

                </button>

              </div>



              <p className="reason-popup-message">

                Your checkout location is more than {pendingCheckoutData?.thresholdMeters || 500} meters away from your check-in location.

                Please provide a reason for this change.

              </p>



              <textarea
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              rows={4}
              minLength={10}
              maxLength={500}
              placeholder="Enter reason for location change..."
              autoFocus />
            



              <div className="reason-popup-actions">

                <button
                className="btn-cancel"
                onClick={() => {
                  if (reasonSubmitting) {
                    return;
                  }
                  setShowReasonPopup(false);
                  setReason("");
                  setPendingCheckoutData(null);
                  clearTemporarySecurityState(true);
                }}
                disabled={reasonSubmitting}>
                

                  Cancel

                </button>

                <button
                className="btn-submit"
                onClick={submitCheckoutReason}
                disabled={reasonSubmitting || reason.trim().length < 10}>
                

                  {reasonSubmitting ?
                <>

                      <FaSpinner className="attendance-button-spinner" aria-hidden="true" />

                      Submitting...

                    </> :

                "Submit Reason"
                }

                </button>

              </div>

            </div>

          </div>
        }

        {/* ----------------------------- */}



        <h1 className="attendance-page-title">My Attendance</h1>



        <div className="attendance-card">

          {(initialLoading || historyLoading) &&
          <div className="card-loader">

              <div className="loader-spinner"></div>

            </div>
          }

          <h3>Mark Attendance</h3>

          <h1>{formattedDate}</h1>

    {!faceStatusLoading &&
  faceStatus?.isFaceVerificationRequired === true && (
    <div
      className={`face-attendance-banner ${
        faceStatus.isRevoked
          ? "revoked"
          : faceStatus.isRegistered &&
            !faceStatus.requiresReRegistration
            ? "registered"
            : "warning"
      }`}
    >
      <div className="face-banner-copy">
        <strong>
          <FaUserShield
            style={{ marginRight: 6 }}
            aria-hidden="true"
          />

          {faceStatus.isRevoked
            ? "Face Profile Revoked"
            : faceStatus.requiresReRegistration
              ? "Face Re-Registration Required"
              : faceStatus.isRegistered
                ? "Face Verification Active"
                : "Face Registration Required"}
        </strong>

        <span>
          {faceStatus.isRevoked
            ? "Contact HR or Admin to restore your biometric profile."
            : faceStatus.requiresReRegistration
              ? "Please complete face re-registration before marking attendance."
              : faceStatus.isRegistered
                ? "Double-blink and face matching are mandatory for attendance."
                : "Register your face before checking in or checking out."}
        </span>
      </div>

      {!faceStatus.isRevoked &&
        (!faceStatus.isRegistered ||
          faceStatus.requiresReRegistration) && (
          <button
            type="button"
            className="face-btn-primary"
            onClick={() => setShowFaceRegistration(true)}
          >
            {faceStatus.requiresReRegistration
              ? "Re-Register Face"
              : "Register Face"}
          </button>
        )}
    </div>
  )}



          <div className="attendance-actions-custom">

            <button
              className="checkin-btn"
              onClick={handleCheckIn}
              style={{
                transform: "none",
                border: "none",
                outline: "none",
                textDecoration: "none"
              }}
              disabled={
  faceStatusLoading ||
  typeof faceStatus?.isFaceVerificationRequired !== "boolean" ||
  checkedIn ||
  weeklyOffToday ||
  !!selfieAction ||
  !!faceVerifyAction ||
  showFaceRegistration ||
  (
    faceStatus?.isFaceVerificationRequired === true &&
    faceStatus?.isRevoked
  ) ||
  securityPrecheckLoading ||
  checkInLoading ||
  checkOutLoading ||
  reasonSubmitting
}>
              

              {(securityPrecheckLoading && securityAction === "checkIn") || checkInLoading ?
                <FaSpinner className="attendance-button-spinner" aria-hidden="true" /> :
                <FaSignInAlt />
              }



              {securityPrecheckLoading && securityAction === "checkIn"
                ? "Verifying..."
                : checkInLoading
                  ? "Processing..."
                  : "CHECK IN"}

            </button>



            <button
              className="checkout-btn"
              onClick={handleCheckOut}
              style={{
                transform: "none",
                border: "none",
                outline: "none",
                textDecoration: "none"
              }}
              disabled={
  faceStatusLoading ||
  typeof faceStatus?.isFaceVerificationRequired !== "boolean" ||
  !checkedIn ||
  weeklyOffToday ||
  checkedOut ||
  !!selfieAction ||
  !!faceVerifyAction ||
  showFaceRegistration ||
  (
    faceStatus?.isFaceVerificationRequired === true &&
    faceStatus?.isRevoked
  ) ||
  securityPrecheckLoading ||
  checkInLoading ||
  checkOutLoading ||
  reasonSubmitting
}
              title="">
              

              {(securityPrecheckLoading && securityAction === "checkOut") || checkOutLoading ?
                <FaSpinner className="attendance-button-spinner" aria-hidden="true" /> :
                <FaSignOutAlt />
              }



              {securityPrecheckLoading && securityAction === "checkOut"
                ? "Verifying..."
                : checkOutLoading
                  ? "Processing..."
                  : "CHECK OUT"}

            </button>



          </div>

          {securityBanner && (
            <div
              className={`attendance-security-status ${securityBanner.type}`}
              role={securityBanner.type === "error" ? "alert" : "status"}
              aria-live="polite"
            >
              {securityBanner.type === "info" && (
                <FaSpinner className="attendance-button-spinner" aria-hidden="true" />
              )}
              {securityBanner.type === "success" && (
                <FaCheckCircle aria-hidden="true" />
              )}
              {securityBanner.type === "error" && (
                <FaExclamationTriangle aria-hidden="true" />
              )}
              <span>{securityBanner.text}</span>
            </div>
          )}

          {weeklyOffToday &&
          <p className="attendance-weekly-off-message" role="status">
            Today is your Weekly Off Day. Attendance actions are unavailable.
          </p>
          }



          <div className="attendance-stats-row">

            <div className="attendance-stat-box">

              <div className="stat-icon checkin-icon">

                <FaArrowRight />

              </div>

              <div className="stat-label">Check In</div>

              <div className="stat-value">{stats.checkIn}</div>

            </div>



            <div className="attendance-stat-box">

              <div className="stat-icon checkout-icon">

                <FaArrowLeft />

              </div>

              <div className="stat-label">Check Out</div>

              <div className="stat-value">{stats.checkOut}</div>

            </div>



            <div className="attendance-stat-box">

              <div className="stat-icon hours-icon">

                <FaClock />

              </div>

              <div className="stat-label">Hours</div>

              <div className="stat-value">{stats.workedHours}</div>

            </div>

          </div>

        </div>



        <div className="week-card">

          <div className="week-header">

            <h3>

              <FaRegCalendarAlt className="week-title-icon" />

              {viewType === "week" ?
              "This Week" :
              viewType === "lastWeek" ?
              "Last Week" :
              viewType === "month" ?
              "This Month" :
              "Last Month"}

            </h3>



            <div className="week-toggle">

              <button
                className={viewType === "week" ? "active" : ""}
                onClick={() => setViewType("week")}>
                

                Week

              </button>



              <button
                className={viewType === "lastWeek" ? "active" : ""}
                onClick={() => setViewType("lastWeek")}>
                

                Last Week

              </button>



              <button
                className={viewType === "month" ? "active" : ""}
                onClick={() => setViewType("month")}>
                

                Month

              </button>



              <button
                className={viewType === "lastMonth" ? "active" : ""}
                onClick={() => setViewType("lastMonth")}>
                

                Last Month

              </button>

            </div>

          </div>



          <div
            className="week-table-header">
            <span>DAY</span>
            <span>CHECK IN</span>
            <span>CHECK OUT</span>
            <span>HOURS</span>
            <span>STATUS</span>
          </div>



          {historyLoading ?
          <div className="attendance-empty">
              Loading attendance...

            </div> :
          !attendanceData || attendanceData.length === 0 ?
          <div className="attendance-empty">

              No attendance records found.

            </div> :

          attendanceData.map((item) =>
          <div
            key={item.id}
            className="week-row">
            

                <div className="week-day-cell">
                  <div>{item.day}</div>
                  <small>{item.dateLabel || "-"}</small>
                </div>
                <span>{item.checkIn}</span>
                <span>{item.checkOut}</span>
                <span>{item.hours}</span>
                <span className={`status ${getStatusClass(item.status)}`}>
                  {item.status}
                </span>
              </div>
          )
          }

        </div>

      </div>

    </>);

}

export default UserAttendance;
