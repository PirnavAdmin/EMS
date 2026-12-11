import React, { memo, useEffect, useRef, useState } from "react";
import {
  FaCheckCircle,
  FaEye,
  FaRedo,
  FaSpinner,
  FaTimes,
  FaUserCheck,
} from "react-icons/fa";
import {
  acquireFaceLandmarker,
  captureVideoFrameBlob,
  createBlinkDetectionSession,
} from "./BlinkDetectionService";
import { createAttendancePerfSession } from "./attendancePerformance";
import { BLINK_INSTRUCTIONS } from "./BlinkDetector";
import {
  getFaceRecognitionErrorMessage,
  verifyFace,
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
    return "Camera permission was denied. Allow camera access in your browser settings and retry.";
  }
  if (error?.name === "NotFoundError" || error?.name === "DevicesNotFoundError") {
    return "No camera was found on this device.";
  }
  if (error?.name === "NotReadableError" || error?.name === "TrackStartError") {
    return "Camera is currently being used by another application.";
  }
  if (error?.name === "OverconstrainedError") {
    return "Front-facing camera is unavailable.";
  }
  return "Unable to access camera. Check camera permissions and retry.";
};

function FaceVerification({ action = "checkIn", perfSession = null, onVerified, onCancel }) {
  const attendanceType = action === "checkOut" ? "CheckOut" : "CheckIn";
  const actionLabel = action === "checkOut" ? "Check Out" : "Check In";

  const videoRef = useRef(null);
  const streamRef = useRef(null);
  const capturedBlobRef = useRef(null);
  const onVerifiedRef = useRef(onVerified);
  const submittingRef = useRef(false);
  const abortControllerRef = useRef(null);

  useEffect(() => {
    onVerifiedRef.current = onVerified;
  }, [onVerified]);

  useEffect(() => {
    return () => {
      abortControllerRef.current?.abort();
    };
  }, []);

  const [stage, setStage] = useState("blink"); // blink | matching | error | completed
  const [cameraAttempt, setCameraAttempt] = useState(0);
  const [requestingCamera, setRequestingCamera] = useState(true);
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
  const [matchResult, setMatchResult] = useState(null);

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
    const activePerf = perfSession || createAttendancePerfSession(action);

    const startCameraAndBlink = async () => {
      setCameraError("");
      setDetectorReady(false);
      setRequestingCamera(true);
      capturedBlobRef.current = null;
      submittingRef.current = false;

      if (!window.isSecureContext) {
        setCameraError(
          "Camera access requires HTTPS or localhost. Open this page in a secure context."
        );
        setRequestingCamera(false);
        return;
      }

      if (!navigator.mediaDevices?.getUserMedia) {
        setCameraError("This browser does not support camera access.");
        setRequestingCamera(false);
        return;
      }

      try {
        // Initialize camera stream and face landmark model in parallel.
        const [stream, acquired] = await Promise.all([
          activePerf.timeAsync("CameraInitializationMs", () =>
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
          activePerf.timeAsync("FaceModelLoadMs", () => acquireFaceLandmarker()),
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
        blinkStageStartedAt = performance.now();
        setDetectorReady(true);

        const loop = (nowMs) => {
          if (cancelled) return;
          animationFrameId = window.requestAnimationFrame(loop);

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
            activePerf.recordDuration("FaceDetectionMs", evaluation.faceDetectionMs);
          }

          if (evaluation.completed) {
            cancelled = true;
            window.cancelAnimationFrame(animationFrameId);
            activePerf.recordDuration(
              "BlinkDetectionMs",
              performance.now() - blinkStageStartedAt
            );
            proceedToVerification(evaluation.blinkCount);
          }
        };

        animationFrameId = window.requestAnimationFrame(loop);
      } catch (error) {
        if (!cancelled) {
          setCameraError(getCameraErrorMessage(error));
          setRequestingCamera(false);
          if (!perfSession) {
            activePerf.finalize("camera_error");
          }
        }
      }
    };

    const proceedToVerification = async (count) => {
      if (submittingRef.current) {
        return;
      }
      submittingRef.current = true;

      let capturedBlob = null;
      try {
        if (videoRef.current) {
          capturedBlob = await captureVideoFrameBlob(videoRef.current);
          capturedBlobRef.current = capturedBlob;
        }
      } catch {
        capturedBlob = null;
        capturedBlobRef.current = null;
      }

      stopStream(streamRef.current);
      streamRef.current = null;
      releaseLandmarker?.();
      releaseLandmarker = null;

      if (!capturedBlob) {
        submittingRef.current = false;
        setErrorMessage("Could not capture a clear face image. Please retry.");
        setStage("error");
        if (!perfSession) {
          activePerf.finalize("capture_error");
        }
        return;
      }

      setStage("matching");
      abortControllerRef.current?.abort();
      const controller = new AbortController();
      abortControllerRef.current = controller;

      try {
        const response = await activePerf.timeAsync("FaceMatchingMs", () =>
          verifyFace({
            attendanceType,
            blinkVerified: true,
            blinkCount: Math.max(2, count),
            capturedImage: capturedBlob,
            correlationId: activePerf.correlationId,
            signal: controller.signal,
          })
        );

        const data = response?.data || {};
        if (!data.verified || !data.verificationId) {
          setErrorMessage(
            data.message ||
            "Face did not match your registered profile. Please try again."
          );
          setStage("error");
          if (!perfSession) {
            activePerf.finalize("mismatch");
          }
          return;
        }

        setMatchResult(data);
        setStage("completed");

        await onVerifiedRef.current?.({
          verificationId: data.verificationId,
          selfieBlob: capturedBlob,
          matchScore: data.matchScore,
          attendanceType,
        });
      } catch (error) {
        if (controller.signal.aborted) {
          return;
        }
        setErrorMessage(
          getFaceRecognitionErrorMessage(
            error,
            "Face identity verification failed. Please try again."
          )
        );
        setStage("error");
        if (!perfSession) {
          activePerf.finalize("error");
        }
      } finally {
        submittingRef.current = false;
      }
    };

    startCameraAndBlink();

    return () => {
      cancelled = true;
      window.cancelAnimationFrame(animationFrameId);
      stopStream(streamRef.current);
      streamRef.current = null;
      releaseLandmarker?.();
    };
  }, [stage, cameraAttempt, attendanceType, action, perfSession]);

  const retryVerification = () => {
    setErrorMessage("");
    setMatchResult(null);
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

  const busy = stage === "matching" || stage === "completed";

  return (
    <div className="face-modal-overlay">
      <section
        className="face-modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="face-verification-title"
      >
        <header className="face-modal-header">
          <div>
            <h2 id="face-verification-title">{actionLabel} Face Verification</h2>
            <p>
              Complete double-blink detection and identity matching before marking{" "}
              {actionLabel.toLowerCase()}.
            </p>
          </div>
          <button
            type="button"
            className="face-close-btn"
            onClick={onCancel}
            disabled={busy}
            aria-label="Cancel face verification"
          >
            <FaTimes aria-hidden="true" />
          </button>
        </header>

        <div className="face-stepper">
          <div
            className={`face-step-pill ${stage === "blink" ? "active" : "done"
              }`}
          >
            <FaEye aria-hidden="true" />
            <span>1. Double Blink</span>
          </div>
          <div
            className={`face-step-pill ${stage === "matching"
                ? "active"
                : stage === "completed"
                  ? "done"
                  : ""
              }`}
          >
            <FaUserCheck aria-hidden="true" />
            <span>2. Face Match</span>
          </div>
        </div>

        {stage === "blink" && (
          <>
            <div className="face-camera-stage">
              <video ref={videoRef} autoPlay muted playsInline />
              {!cameraError && (
                <div className="face-oval-guide">
                  <div
                    className={`face-oval-ring ${blinkState.faceReady ? "ready" : "warning"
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
                  <span>Loading blink detector...</span>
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
                  className={`face-instruction-banner ${blinkState.completed ? "success" : ""
                    }`}
                  role="status"
                  aria-live="polite"
                >
                  {blinkState.qualityMessage || blinkState.instruction}
                </div>

                <div className="face-blink-dots">
                  <span
                    className={`face-blink-dot ${blinkState.blinkCount >= 1 ? "done" : ""
                      }`}
                  >
                    Blink 1 {blinkState.blinkCount >= 1 ? "✓" : ""}
                  </span>
                  <span
                    className={`face-blink-dot ${blinkState.blinkCount >= 2 ? "done" : ""
                      }`}
                  >
                    Blink 2 {blinkState.blinkCount >= 2 ? "✓" : ""}
                  </span>
                </div>

                <div className="face-status-grid">
                  <div className="face-status-card">
                    <span>Face Quality</span>
                    <strong>
                      {blinkState.faceReady ? "Good" : "Adjust Frame / Light"}
                    </strong>
                  </div>
                  <div className="face-status-card">
                    <span>Blinks Detected</span>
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
                  Try Camera Again
                </button>
              )}
            </div>
          </>
        )}

        {stage === "matching" && (
          <div className="face-result-panel" role="status">
            <FaSpinner className="face-spin" size={28} aria-hidden="true" />
            <strong>Verifying face identity against your registered profile...</strong>
          </div>
        )}

        {stage === "completed" && (
          <div className="face-result-panel" role="status">
            <FaCheckCircle size={34} color="#16a34a" aria-hidden="true" />
            <strong>
              Identity Verified ({matchResult?.matchScore ?? "--"}% match)
            </strong>
            <span>Submitting {actionLabel.toLowerCase()} with GPS verification...</span>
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
                onClick={retryVerification}
              >
                <FaRedo aria-hidden="true" />
                Retry Verification
              </button>
            </div>
          </div>
        )}
      </section>
    </div>
  );
}

export default memo(FaceVerification);
