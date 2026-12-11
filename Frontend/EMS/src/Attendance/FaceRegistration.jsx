import React, { memo, useEffect, useRef, useState } from "react";
import {
  FaCheckCircle,
  FaEye,
  FaRedo,
  FaSpinner,
  FaTimes,
} from "react-icons/fa";
import {
  acquireFaceLandmarker,
  captureVideoFrameBlob,
  createBlinkDetectionSession,
  preloadFaceLandmarker,
} from "./BlinkDetectionService";
import { createAttendancePerfSession } from "./attendancePerformance";
import { BLINK_INSTRUCTIONS } from "./BlinkDetector";
import {
  getFaceRecognitionErrorMessage,
  reRegisterEmployeeFace,
  registerEmployeeFace,
  registerFace,
} from "../services/faceRecognitionService";
import "./FaceRecognition.css";

const stopStream = (stream) => {
  stream?.getTracks().forEach((track) => track.stop());
};

const getCameraErrorMessage = (error) => {
  if (!window.isSecureContext) {
    return "Camera access requires HTTPS or localhost. Open EMS in a secure context.";
  }
  if (error?.name === "NotAllowedError" || error?.name === "PermissionDeniedError") {
    return "Camera permission was denied. Please allow camera access in browser settings and retry.";
  }
  if (error?.name === "NotFoundError" || error?.name === "DevicesNotFoundError") {
    return "No camera was found on this device.";
  }
  if (error?.name === "NotReadableError" || error?.name === "TrackStartError") {
    return "Camera is in use by another application. Close it and retry.";
  }
  if (error?.name === "OverconstrainedError") {
    return "Front-facing camera is unavailable on this device.";
  }
  return "Unable to access camera. Please check camera permissions and retry.";
};

function FaceRegistration({
  isReRegistration = false,
  targetEmployee = null,
  reason = "",
  onSuccess,
  onCancel,
}) {
  const targetEmployeeId = String(targetEmployee?.employeeId || "").trim();
  const targetEmployeeName = String(targetEmployee?.employeeName || "").trim();
  const isAdminTarget = Boolean(targetEmployeeId);

  const videoRef = useRef(null);
  const streamRef = useRef(null);
  const blinkSessionRef = useRef(null);
  const approvedBlobRef = useRef(null);
  const submittingRef = useRef(false);
  const abortControllerRef = useRef(null);
  const perfSessionRef = useRef(null);
  const registeredProfileRef = useRef(null);

  const [stage, setStage] = useState(isAdminTarget ? "blink" : "consent"); // consent | blink | submitting | success | error
  const [consentAccepted, setConsentAccepted] = useState(false);
  const [cameraAttempt, setCameraAttempt] = useState(0);
  const [requestingCamera, setRequestingCamera] = useState(false);
  const [cameraError, setCameraError] = useState("");
  const [detectorReady, setDetectorReady] = useState(false);
  const [blinkState, setBlinkState] = useState({
    blinkCount: 0,
    requiredBlinks: 2,
    completed: false,
    faceReady: false,
    qualityMessage: "",
    instruction: BLINK_INSTRUCTIONS.POSITION_FACE,
  });
  const [errorMessage, setErrorMessage] = useState("");
  const [statusMessage, setStatusMessage] = useState("");

  useEffect(() => {
    preloadFaceLandmarker();
    return () => {
      abortControllerRef.current?.abort();
    };
  }, []);

  useEffect(() => {
    if (stage !== "blink") {
      return undefined;
    }

    let cancelled = false;
    let animationFrameId = 0;
    let releaseLandmarker = null;
    let lastTimestamp = -1;
    let lastProcessMs = 0;
    let blinkStageStartedAt = 0;

    const perfSession = createAttendancePerfSession("registration");
    perfSessionRef.current = perfSession;

    const startCameraAndDetector = async () => {
      setCameraError("");
      setDetectorReady(false);
      setRequestingCamera(true);
      approvedBlobRef.current = null;
      submittingRef.current = false;

      if (!window.isSecureContext) {
        setCameraError(
          "Camera access requires HTTPS or localhost. Open this page in a secure context."
        );
        setRequestingCamera(false);
        return;
      }

      if (!navigator.mediaDevices?.getUserMedia) {
        setCameraError("This browser does not support live camera access.");
        setRequestingCamera(false);
        return;
      }

      try {
        // Initialize camera stream and face landmark model in parallel.
        const [stream, acquired] = await Promise.all([
          perfSession.timeAsync("CameraInitializationMs", () =>
            navigator.mediaDevices.getUserMedia({
              video: {
                facingMode: { ideal: "user" },
                width: { ideal: 640 },
                height: { ideal: 480 },
                frameRate: { ideal: 30, max: 30 },
              },
              audio: false,
            })
          ),
          perfSession.timeAsync("FaceModelLoadMs", () => acquireFaceLandmarker()),
        ]);

        if (cancelled) {
          stopStream(stream);
          acquired.release();
          return;
        }

        streamRef.current = stream;
        if (videoRef.current) {
          videoRef.current.srcObject = stream;
          await videoRef.current.play();
        }
        setRequestingCamera(false);

        releaseLandmarker = acquired.release;
        const session = createBlinkDetectionSession({
          requiredBlinks: 2,
          onUpdate: (nextState) => {
            if (!cancelled) {
              setBlinkState(nextState);
            }
          },
        });
        blinkSessionRef.current = session;
        blinkStageStartedAt = performance.now();
        setDetectorReady(true);

        const processLoop = (nowMs) => {
          if (cancelled) return;
          animationFrameId = window.requestAnimationFrame(processLoop);

          const video = videoRef.current;
          if (
            !video ||
            video.readyState < HTMLMediaElement.HAVE_CURRENT_DATA ||
            video.currentTime === lastTimestamp ||
            nowMs - lastProcessMs < 60
          ) {
            return;
          }

          lastTimestamp = video.currentTime;
          lastProcessMs = nowMs;

          const evaluation = session.evaluateVideoFrame(
            acquired.landmarker,
            video,
            performance.now()
          );

          if (typeof evaluation.faceDetectionMs === "number") {
            perfSession.recordDuration("FaceDetectionMs", evaluation.faceDetectionMs);
          }

          if (evaluation.completed) {
            cancelled = true;
            window.cancelAnimationFrame(animationFrameId);
            perfSession.recordDuration(
              "BlinkDetectionMs",
              performance.now() - blinkStageStartedAt
            );
            handleBlinkCompleted(evaluation.blinkCount);
          }
        };

        animationFrameId = window.requestAnimationFrame(processLoop);
      } catch (error) {
        if (!cancelled) {
          setCameraError(getCameraErrorMessage(error));
          setRequestingCamera(false);
          perfSession.finalize("camera_error");
        }
      }
    };

    const handleBlinkCompleted = async (count) => {
      if (submittingRef.current) {
        return;
      }
      submittingRef.current = true;

      let capturedBlob = null;
      try {
        if (videoRef.current) {
          capturedBlob = await captureVideoFrameBlob(videoRef.current);
          approvedBlobRef.current = capturedBlob;
        }
      } catch {
        capturedBlob = null;
        approvedBlobRef.current = null;
      }

      stopStream(streamRef.current);
      streamRef.current = null;
      releaseLandmarker?.();
      releaseLandmarker = null;

      if (!capturedBlob) {
        submittingRef.current = false;
        setErrorMessage("Could not capture a clear face image. Please retry.");
        setStage("error");
        perfSession.finalize("capture_error");
        return;
      }

      setStage("submitting");
      setStatusMessage("Saving your face profile securely...");

      abortControllerRef.current?.abort();
      const controller = new AbortController();
      abortControllerRef.current = controller;

      try {
        const adminSubmitFn = isReRegistration
          ? reRegisterEmployeeFace
          : registerEmployeeFace;

        const response = await perfSession.timeAsync("SelfieUploadMs", () =>
          isAdminTarget
            ? adminSubmitFn(targetEmployeeId, {
                consentAccepted: true,
                consentVersion: "v1.0",
                blinkVerified: true,
                blinkCount: Math.max(2, count),
                approvedImage: capturedBlob,
                reason,
                correlationId: perfSession.correlationId,
                signal: controller.signal,
              })
            : registerFace({
                consentAccepted: true,
                consentVersion: "1.0",
                blinkVerified: true,
                blinkCount: Math.max(2, count),
                approvedImage: capturedBlob,
                correlationId: perfSession.correlationId,
                signal: controller.signal,
              })
        );

        registeredProfileRef.current = response?.data || null;
        setStatusMessage(
          response?.data?.message ||
            (isAdminTarget
              ? `Face profile updated for ${targetEmployeeName || targetEmployeeId}.`
              : "Face registration completed successfully.")
        );
        setStage("success");
        perfSession.finalize("success");
      } catch (error) {
        if (controller.signal.aborted) {
          return;
        }
        setErrorMessage(
          getFaceRecognitionErrorMessage(
            error,
            "Face registration failed. Please try again."
          )
        );
        setStage("error");
        perfSession.finalize("error");
      } finally {
        submittingRef.current = false;
      }
    };

    startCameraAndDetector();

    return () => {
      cancelled = true;
      window.cancelAnimationFrame(animationFrameId);
      stopStream(streamRef.current);
      streamRef.current = null;
      releaseLandmarker?.();
    };
  }, [stage, cameraAttempt, isAdminTarget, isReRegistration, targetEmployeeId, targetEmployeeName, reason]);

  const resetToBlinkStage = () => {
    setErrorMessage("");
    setStatusMessage("");
    setBlinkState({
      blinkCount: 0,
      requiredBlinks: 2,
      completed: false,
      faceReady: false,
      qualityMessage: "",
      instruction: BLINK_INSTRUCTIONS.POSITION_FACE,
    });
    setStage("blink");
    setCameraAttempt((prev) => prev + 1);
  };

  const busy = stage === "submitting";

  return (
    <div className="face-modal-overlay">
      <section
        className="face-modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="face-registration-title"
      >
        <header className="face-modal-header">
          <div>
            <h2 id="face-registration-title">
              {isReRegistration
                ? "Face Re-Registration"
                : isAdminTarget
                  ? "Register Employee Face"
                  : "Employee Face Registration"}
            </h2>
            <p>
              {isAdminTarget
                ? isReRegistration
                  ? `Re-register live face identity for ${
                      targetEmployeeName
                        ? `${targetEmployeeName} (${targetEmployeeId})`
                        : targetEmployeeId
                    }. The previous face stays active until this step completes.`
                  : `Register live face identity for ${
                      targetEmployeeName
                        ? `${targetEmployeeName} (${targetEmployeeId})`
                        : targetEmployeeId
                    } for attendance verification.`
                : "Register your live face reference once for fast, secure attendance check-in and check-out."}
            </p>
          </div>
          <button
            type="button"
            className="face-close-btn"
            onClick={onCancel}
            disabled={busy}
            aria-label="Close registration modal"
          >
            <FaTimes aria-hidden="true" />
          </button>
        </header>

        <div className="face-stepper" aria-label="Registration steps">
          <div
            className={`face-step-pill ${
              stage === "blink" ? "active" : stage !== "consent" ? "done" : ""
            }`}
          >
            <FaEye aria-hidden="true" />
            <span>1. Double Blink</span>
          </div>
          <div
            className={`face-step-pill ${
              stage === "submitting"
                ? "active"
                : stage === "success"
                  ? "done"
                  : ""
            }`}
          >
            <FaCheckCircle aria-hidden="true" />
            <span>2. Save Profile</span>
          </div>
        </div>

        {stage === "consent" && (
          <div className="face-consent-box">
            <h3>Biometric Privacy Notice &amp; Consent</h3>
            <ul>
              <li>
                Your live face image is captured only for one-to-one employee attendance
                verification inside your organization.
              </li>
              <li>
                No raw camera video is stored; only an encrypted reference image is saved
                securely in private cloud storage.
              </li>
              <li>
                You or HR/Admin may revoke your biometric profile or request an
                alternative attendance procedure at any time.
              </li>
            </ul>
            <label className="face-consent-checkbox">
              <input
                type="checkbox"
                checked={consentAccepted}
                onChange={(e) => setConsentAccepted(e.target.checked)}
              />
              <span>
                I consent to biometric face registration and liveness verification for EMS
                attendance.
              </span>
            </label>
            <div className="face-modal-actions">
              <button type="button" className="face-btn-secondary" onClick={onCancel}>
                Cancel
              </button>
              <button
                type="button"
                className="face-btn-primary"
                disabled={!consentAccepted}
                onClick={() => setStage("blink")}
              >
                Start Camera Verification
              </button>
            </div>
          </div>
        )}

        {stage === "blink" && (
          <>
            <div className="face-camera-stage">
              <video ref={videoRef} autoPlay muted playsInline />
              {!cameraError && (
                <div className="face-oval-guide">
                  <div
                    className={`face-oval-ring ${
                      blinkState.faceReady ? "ready" : "warning"
                    }`}
                  />
                </div>
              )}
              {requestingCamera && (
                <div className="face-camera-overlay-msg" role="status">
                  <FaSpinner className="face-spin" aria-hidden="true" />
                  <span>Requesting front camera permission...</span>
                </div>
              )}
              {!requestingCamera && !detectorReady && !cameraError && (
                <div className="face-camera-overlay-msg" role="status">
                  <FaSpinner className="face-spin" aria-hidden="true" />
                  <span>Initializing facial landmark detector...</span>
                </div>
              )}
              {cameraError && (
                <div className="face-camera-overlay-msg" role="alert">
                  <span>{cameraError}</span>
                </div>
              )}
            </div>

            {!cameraError && (
              <>
                <div
                  className={`face-instruction-banner ${
                    blinkState.completed ? "success" : ""
                  }`}
                  role="status"
                  aria-live="polite"
                >
                  {blinkState.qualityMessage || blinkState.instruction}
                </div>

                <div className="face-blink-dots">
                  <span
                    className={`face-blink-dot ${
                      blinkState.blinkCount >= 1 ? "done" : ""
                    }`}
                  >
                    Blink 1 {blinkState.blinkCount >= 1 ? "✓" : ""}
                  </span>
                  <span
                    className={`face-blink-dot ${
                      blinkState.blinkCount >= 2 ? "done" : ""
                    }`}
                  >
                    Blink 2 {blinkState.blinkCount >= 2 ? "✓" : ""}
                  </span>
                </div>

                <div className="face-status-grid">
                  <div className="face-status-card">
                    <span>Face &amp; Lighting</span>
                    <strong>
                      {blinkState.faceReady ? "Ready" : "Adjust Position / Light"}
                    </strong>
                  </div>
                  <div className="face-status-card">
                    <span>Blink Progress</span>
                    <strong>
                      {blinkState.blinkCount} / {blinkState.requiredBlinks}
                    </strong>
                  </div>
                </div>
              </>
            )}

            <div className="face-modal-actions">
              <button type="button" className="face-btn-secondary" onClick={onCancel}>
                Cancel
              </button>
              {cameraError && (
                <button
                  type="button"
                  className="face-btn-primary"
                  onClick={() => setCameraAttempt((attempt) => attempt + 1)}
                >
                  <FaRedo aria-hidden="true" />
                  Retry Camera
                </button>
              )}
            </div>
          </>
        )}

        {stage === "submitting" && (
          <div className="face-result-panel" role="status">
            <FaSpinner className="face-spin" size={28} aria-hidden="true" />
            <strong>{statusMessage || "Completing face registration..."}</strong>
          </div>
        )}

        {stage === "success" && (
          <div className="face-result-panel" role="status">
            <FaCheckCircle size={36} color="#16a34a" aria-hidden="true" />
            <strong>{statusMessage}</strong>
            <p>
              {isAdminTarget
                ? "The employee's registered face identity and AWS S3 reference have been updated."
                : "You can now use Face Verification to check in and check out for attendance."}
            </p>
            <div className="face-modal-actions">
              <button
                type="button"
                className="face-btn-primary"
                onClick={() => onSuccess?.(registeredProfileRef.current)}
              >
                {isAdminTarget ? "Done" : "Continue to Attendance"}
              </button>
            </div>
          </div>
        )}

        {stage === "error" && (
          <div className="face-result-panel" role="alert">
            <div className="face-instruction-banner error">{errorMessage}</div>
            <div className="face-modal-actions">
              <button type="button" className="face-btn-secondary" onClick={onCancel}>
                Cancel
              </button>
              <button
                type="button"
                className="face-btn-primary"
                onClick={resetToBlinkStage}
              >
                <FaRedo aria-hidden="true" />
                Retry Registration
              </button>
            </div>
          </div>
        )}
      </section>
    </div>
  );
}

export default memo(FaceRegistration);
