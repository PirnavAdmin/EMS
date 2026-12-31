import React, { useCallback, useEffect, useRef, useState } from "react";
import "./UserAttendance.css";
import { toastSuccess, toastError, toastWarning } from "@/components/common/Toast/toastService";
import {
  formatDate,
  getDayName,
  getInputDateValue } from
"../utils/date";
import {
  acquireReliableLocation,
  getGeolocationErrorMessage,
  prefetchReliableLocation } from
"./gpsLocation";
import { preloadFaceLandmarker } from "./BlinkDetectionService";
import { createAttendancePerfSession } from "./attendancePerformance";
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
import { getMyLeaveBalance } from "../services/leaveService";
import {
  formatLeaveDays,
  isHalfDayLeaveStatus,
  normalizePooledLeaveBalance,
  summarizeCheckoutResult,
} from "./attendanceStatusUtils";
import {
  FaSignInAlt,
  FaSignOutAlt,
  FaClock,
  FaRegCalendarAlt,
  FaArrowRight,
  FaArrowLeft,
  FaTimes,
  FaSpinner,
  FaUserShield } from
"react-icons/fa";

/* eslint-disable react-hooks/exhaustive-deps */

const createAttendanceFormData = (
  payload,
  selfie,
  locationChangeReason,
  verificationId
) => {
  const formData = new FormData();

  if (selfie) {
    formData.append("Selfie", selfie, "attendance-selfie.jpg");
  }
  formData.append("Latitude", String(payload.latitude));
  formData.append("Longitude", String(payload.longitude));

  if (payload.address) {
    formData.append("Address", payload.address);
  }

  if (locationChangeReason) {
    formData.append("LocationChangeReason", locationChangeReason);
  }

  if (verificationId) {
    formData.append("VerificationId", verificationId);
    formData.append("LivenessVerificationToken", verificationId);
  }

  return formData;
};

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
  const [historyLoading, setHistoryLoading] = useState(false);
  const [initialLoading, setInitialLoading] = useState(true);
  const [viewType, setViewType] = useState("week");
  const [attendanceData, setAttendanceData] = useState([]);
  const attendanceRequestRef = useRef(0);
  const attendanceSubmitRef = useRef(false);
  const perfSessionRef = useRef(null);
  const submitAbortRef = useRef(null);

  const [stats, setStats] = useState({
    checkIn: "--",
    breakStart: "--",
    breakEnd: "--",
    checkOut: "--",
    workedHours: "--"
  });
  const [checkoutOutcome, setCheckoutOutcome] = useState(null);
  const [leaveBalanceSummary, setLeaveBalanceSummary] = useState(null);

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
      status: item.status ?? item.Status ?? "-",
      autoDeductionDays: Number(item.autoDeductionDays ?? item.AutoDeductionDays ?? 0),
      autoDeductionStatus: item.autoDeductionStatus ?? item.AutoDeductionStatus ?? null,
      leaveDeductionMessage: item.leaveDeductionMessage ?? item.LeaveDeductionMessage ?? ""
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

  const loadLeaveBalance = async () => {
    try {
      const res = await getMyLeaveBalance({ dedupe: false, cacheTTL: 0 });
      setLeaveBalanceSummary(normalizePooledLeaveBalance(res?.data));
    } catch {
      // Keep UI functional even if leave balance cannot be fetched right now.
    }
  };

  useEffect(() => {
    loadFaceStatus(true);
    loadLeaveBalance();
    return () => {
      submitAbortRef.current?.abort();
    };
  }, []);

  useEffect(() => {
    fetchAttendanceHistory(viewType);
  }, [viewType]);

  // --- SHARED: Resolve a reliable GPS location, or show the appropriate ---
  // error/warning toast and return null when the location cannot be used.
  // Returns the { latitude, longitude, accuracy } payload on success -
  // this shape is intentionally identical to the original API contract.
  const resolveAccurateLocation = async () => {
    if (!navigator.geolocation) {
      toastError("Geolocation is not supported by your browser.");
      return null;
    }

    try {
      const result = await acquireReliableLocation();

      // > 200m accuracy -> reject submission entirely
      if (!result.allowed) {
        toastError(result.warning);
        return null;
      }

      // 100m < accuracy <= 200m -> accept, but warn the user
      if (result.warning) {
        toastWarning(result.warning);
      }

      const { latitude, longitude, accuracy } = result;

      if (
      latitude === null ||
      latitude === undefined ||
      longitude === null ||
      longitude === undefined ||
      Number.isNaN(latitude) ||
      Number.isNaN(longitude))
      {
        toastError("Latitude and Longitude are required for this action.");
        return null;
      }

      // Payload kept identical to the existing API contract.
      return { latitude, longitude, accuracy };
    } catch (error) {

      toastError(getGeolocationErrorMessage(error));
      return null;
    }
  };
  // -------------------------------------------------------------------------


const handleCheckIn = useCallback(() => {
  if (
    selfieAction ||
    faceVerifyAction ||
    showFaceRegistration ||
    checkInLoading ||
    checkOutLoading ||
    faceStatusLoading
  ) {
    return;
  }

  if (weeklyOffToday) {
    toastWarning("Today is your Weekly Off Day. Attendance actions are unavailable.");
    return;
  }

  if (checkedIn) {
    toastWarning("Already checked in");
    return;
  }

  // Do not guess the organization's face-verification setting.
  if (typeof faceStatus?.isFaceVerificationRequired !== "boolean") {
    toastError("Unable to determine your organization's attendance verification settings. Please try again.");
    return;
  }

  const faceRequired = faceStatus.isFaceVerificationRequired;

  // Module 81 disabled: use normal selfie + GPS attendance.
 // Module 81 disabled: use normal selfie + GPS attendance.
if (!faceRequired) {
  perfSessionRef.current = createAttendancePerfSession("checkIn");
  prefetchReliableLocation();
  void submitCheckIn(null, null);
  return;
}

  // Module 81 enabled: enforce face verification.
  if (faceStatus.isRevoked) {
    toastError("Your face profile has been revoked. Please contact HR/Admin.");
    return;
  }

  if (!faceStatus.isRegistered || faceStatus.requiresReRegistration) {
    toastWarning("Please complete face registration before checking in.");
    setShowFaceRegistration(true);
    return;
  }

  perfSessionRef.current = createAttendancePerfSession("checkIn");
  prefetchReliableLocation();
  setFaceVerifyAction("checkIn");
}, [
  selfieAction,
  faceVerifyAction,
  showFaceRegistration,
  checkInLoading,
  checkOutLoading,
  faceStatusLoading,
  weeklyOffToday,
  checkedIn,
  faceStatus,
]);


  const submitCheckIn = useCallback(async (selfie, verificationId = null) => {
    if (attendanceSubmitRef.current) {
      return false;
    }

    attendanceSubmitRef.current = true;
    setCheckInLoading(true);
    const activePerf = perfSessionRef.current || createAttendancePerfSession("checkIn");
    submitAbortRef.current?.abort();
    const controller = new AbortController();
    submitAbortRef.current = controller;

    try {
      const payload = await activePerf.timeAsync("GpsAcquisitionMs", () =>
        resolveAccurateLocation()
      );

      if (!payload) {
        activePerf.finalize("gps_error");
        return false;
      }

      await activePerf.timeAsync("AttendanceApiMs", () =>
        checkInAttendance(
          createAttendanceFormData(payload, selfie, null, verificationId),
          {
            signal: controller.signal,
            headers: { "X-Correlation-Id": activePerf.correlationId },
          }
        )
      );

      toastSuccess("Checked in successfully");

      setCheckedIn(true);
      setCheckedOut(false);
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
      activePerf.finalize("error");
      toastError(
        err?.response?.data?.message ||
        err?.response?.data ||
        "Check-in failed"
      );
      return false;
    } finally {
      setCheckInLoading(false);
      attendanceSubmitRef.current = false;
    }
  }, [viewType]);

  // --- HANDLE CHECKOUT WITH RELIABLE GEOLOCATION ---
 
const handleCheckOut = useCallback(() => {
  if (
    selfieAction ||
    faceVerifyAction ||
    showFaceRegistration ||
    checkInLoading ||
    checkOutLoading ||
    faceStatusLoading
  ) {
    return;
  }

  if (weeklyOffToday) {
    toastWarning("Today is your Weekly Off Day. Attendance actions are unavailable.");
    return;
  }

  if (!checkedIn || checkedOut) {
    return;
  }

  if (typeof faceStatus?.isFaceVerificationRequired !== "boolean") {
    toastError("Unable to determine your organization's attendance verification settings. Please try again.");
    return;
  }

  const faceRequired = faceStatus.isFaceVerificationRequired;

  // Module 81 disabled: normal selfie + GPS checkout.
  // Module 81 disabled: direct GPS-only check-out.
if (!faceRequired) {
  perfSessionRef.current = createAttendancePerfSession("checkOut");
  prefetchReliableLocation();
  void submitCheckOut(null, null);
  return;
}

  // Module 81 enabled: enforce face verification.
  if (faceStatus.isRevoked) {
    toastError("Your face profile has been revoked. Please contact HR/Admin.");
    return;
  }

  if (!faceStatus.isRegistered || faceStatus.requiresReRegistration) {
    toastWarning("Please complete face registration before checking out.");
    setShowFaceRegistration(true);
    return;
  }

  perfSessionRef.current = createAttendancePerfSession("checkOut");
  prefetchReliableLocation();
  setFaceVerifyAction("checkOut");
}, [
  selfieAction,
  faceVerifyAction,
  showFaceRegistration,
  checkInLoading,
  checkOutLoading,
  faceStatusLoading,
  weeklyOffToday,
  checkedIn,
  checkedOut,
  faceStatus,
]);

  const submitCheckOut = useCallback(async (selfie, verificationId = null) => {
    if (attendanceSubmitRef.current) {
      return false;
    }

    attendanceSubmitRef.current = true;
    setCheckOutLoading(true);
    const activePerf = perfSessionRef.current || createAttendancePerfSession("checkOut");
    submitAbortRef.current?.abort();
    const controller = new AbortController();
    submitAbortRef.current = controller;
    let payload;

    try {
      payload = await activePerf.timeAsync("GpsAcquisitionMs", () =>
        resolveAccurateLocation()
      );

      if (!payload) {
        activePerf.finalize("gps_error");
        return false;
      }

      const checkoutRes = await activePerf.timeAsync("AttendanceApiMs", () =>
        checkOutAttendance(
          createAttendanceFormData(payload, selfie, null, verificationId),
          {
            signal: controller.signal,
            headers: { "X-Correlation-Id": activePerf.correlationId },
          }
        )
      );

      const summary = summarizeCheckoutResult(checkoutRes?.data);
      setCheckoutOutcome(summary);
      if (summary.detail) {
        if (summary.tone === "warning") {
          toastWarning(`${summary.headline}. ${summary.detail}`);
        } else {
          toastSuccess(`${summary.headline}. ${summary.detail}`);
        }
      } else {
        toastSuccess(summary.headline || "Checked out successfully");
      }

      setCheckedOut(true);
      setSelfieAction(null);
      setFaceVerifyAction(null);
      activePerf.finalize("success");

      await Promise.all([
        fetchAttendanceHistory(viewType, true),
        loadFaceStatus(true),
        loadLeaveBalance(),
      ]);
      return true;
    }
    catch (err) {
      if (controller.signal.aborted) {
        return false;
      }
      const responseData =
      err?.response?.data?.data ||
      err?.response?.data ||
      {};

      const needsReason =
      responseData?.requiresReason === true;

      if (needsReason) {
        setPendingCheckoutData({
          payload,
          selfie,
          verificationId: responseData?.verificationId || verificationId,
        });
        setSelfieAction(null);
        setFaceVerifyAction(null);
        setShowReasonPopup(true);
        activePerf.finalize("location_reason_required");
        return true;
      }

      activePerf.finalize("error");
      const errorMsg = responseData?.errors ?
      Object.values(responseData.errors).flat().join(", ") :
      responseData?.message || "Server error during check-out";

      toastError(errorMsg);
      return false;
    } finally {
      setCheckOutLoading(false);
      attendanceSubmitRef.current = false;
    }
  }, [viewType]);
  // ------------------------------------------------

  // --- NEW FUNCTION TO SUBMIT REASON AND COMPLETE CHECKOUT ---
  const submitCheckoutReason = async () => {
    if (weeklyOffToday) {
      toastWarning("Today is your Weekly Off Day. Attendance actions are unavailable.");
      return;
    }

    if (reasonSubmitting || attendanceSubmitRef.current) {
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
      const formData = createAttendanceFormData(
        pendingCheckoutData.payload,
        pendingCheckoutData.selfie,
        trimmedReason,
        pendingCheckoutData.verificationId
      );
      const checkoutRes = await checkOutAttendance(formData);
      const summary = summarizeCheckoutResult(checkoutRes?.data);
      setCheckoutOutcome(summary);

      if (summary.detail && summary.tone === "warning") {
        toastWarning(`${summary.headline}. ${summary.detail}`);
      } else if (summary.detail) {
        toastSuccess(`${summary.headline}. ${summary.detail}`);
      } else {
        toastSuccess(summary.headline || "Checked out successfully");
      }
      setCheckedOut(true);
      setShowReasonPopup(false);
      setReason("");
      setPendingCheckoutData(null);

      await Promise.all([
        fetchAttendanceHistory(viewType, true),
        loadFaceStatus(true),
        loadLeaveBalance(),
      ]);
    }
    catch (err) {
      const responseData =
      err?.response?.data?.data ||
      err?.response?.data ||
      {};

      const errorMsg = responseData?.errors ?
      Object.values(responseData.errors).flat().join(", ") :
      responseData?.message || "Failed to submit checkout reason";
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
    if (isHalfDayLeaveStatus(status)) return "halfday";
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
                }}
                disabled={reasonSubmitting}>
                

                  <FaTimes />

                </button>

              </div>



              <p className="reason-popup-message">

                Your checkout location is more than 500 meters away from your check-in location.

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
  checkInLoading ||
  checkOutLoading ||
  reasonSubmitting
}>
              

              <FaSignInAlt />



              {checkInLoading ?
              "Processing..." :
              "CHECK IN"}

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
  checkInLoading ||
  checkOutLoading ||
  reasonSubmitting
}
              title="">
              

              <FaSignOutAlt />



              {checkOutLoading ?
              "Processing..." :
              "CHECK OUT"}

            </button>



          </div>

          {weeklyOffToday &&
          <p className="attendance-weekly-off-message" role="status">
            Today is your Weekly Off Day. Attendance actions are unavailable.
          </p>
          }

          {checkoutOutcome && (
            <div
              className={`attendance-checkout-outcome attendance-checkout-outcome--${checkoutOutcome.tone}`}
              role="status"
              aria-live="polite"
            >
              <div className="attendance-checkout-outcome-head">
                <strong>{checkoutOutcome.headline}</strong>
                {checkoutOutcome.status && (
                  <span className={`status ${getStatusClass(checkoutOutcome.status)}`}>
                    {checkoutOutcome.status}
                  </span>
                )}
              </div>
              {checkoutOutcome.detail && (
                <p className="attendance-checkout-outcome-detail">{checkoutOutcome.detail}</p>
              )}
              {leaveBalanceSummary && (
                <small className="attendance-checkout-outcome-balance">
                  Available Leave Balance: {formatLeaveDays(leaveBalanceSummary.remainingLeaves)} day(s)
                  {leaveBalanceSummary.autoHalfDayDeductions > 0
                    ? ` · Auto Half-Day Deductions (this year): ${formatLeaveDays(leaveBalanceSummary.autoHalfDayDeductions)} day(s)`
                    : ""}
                </small>
              )}
            </div>
          )}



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
                <span className={`status ${getStatusClass(item.status)}`} title={item.leaveDeductionMessage || item.status}>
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
