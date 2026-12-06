import { useEffect, useRef, useState } from "react";
import { FaCamera, FaRedo, FaSpinner, FaTimes } from "react-icons/fa";
import {
  DETECTION_INTERVAL_MS,
  getFaceBounds,
  getFaceCountMessage,
  getFacePositionMessage,
  getImageQualityMessage,
  hasStablePosition,
  MIN_FACE_CONFIDENCE,
  REQUIRED_STABLE_FRAMES
} from "./selfieFaceValidation";
import { acquireBlazeFaceModel } from "../utils/blazeFaceModel";
import "./SelfieCaptureModal.css";

const stopTracks = (stream) => {
  stream?.getTracks().forEach((track) => track.stop());
};

const getFrameQualityMessage = (video, bounds) => {
  const canvas = document.createElement("canvas");
  canvas.width = 64;
  canvas.height = 64;
  const context = canvas.getContext("2d", { willReadFrequently: true });

  if (!context) {
    return "";
  }

  const x = Math.max(0, Math.floor(bounds.left * video.videoWidth));
  const y = Math.max(0, Math.floor(bounds.top * video.videoHeight));
  const width = Math.min(video.videoWidth - x, Math.ceil((bounds.right - bounds.left) * video.videoWidth));
  const height = Math.min(video.videoHeight - y, Math.ceil((bounds.bottom - bounds.top) * video.videoHeight));

  if (width <= 0 || height <= 0) {
    return "We couldn't assess the image. Please adjust your position.";
  }

  context.drawImage(video, x, y, width, height, 0, 0, canvas.width, canvas.height);
  const { data } = context.getImageData(0, 0, canvas.width, canvas.height);
  return getImageQualityMessage(data);
};

const getCameraErrorMessage = (error) => {
  if (!window.isSecureContext) {
    return "Camera access requires HTTPS or localhost. Open this page in a secure context.";
  }

  if (error?.name === "NotAllowedError" || error?.name === "PermissionDeniedError") {
    return "Camera permission was denied. Allow camera access in your browser and try again.";
  }

  if (error?.name === "NotFoundError" || error?.name === "DevicesNotFoundError") {
    return "No camera was found on this device.";
  }

  if (error?.name === "NotReadableError" || error?.name === "TrackStartError") {
    return "The camera is unavailable or is being used by another app.";
  }

  if (error?.name === "OverconstrainedError") {
    return "The front-facing camera is unavailable.";
  }

  return "Unable to access the camera. Check your camera connection and permissions.";
};

function SelfieCaptureModal({
  action,
  onCancel,
  onConfirm
}) {
  const videoRef = useRef(null);
  const previewUrlRef = useRef(null);
  const submittingRef = useRef(false);
  const stableFramesRef = useRef(0);
  const previousFaceRef = useRef(null);
  const isFaceStableRef = useRef(false);
  const [cameraError, setCameraError] = useState("");
  const [cameraReady, setCameraReady] = useState(false);
  const [detectorReady, setDetectorReady] = useState(false);
  const [guidance, setGuidance] = useState("Preparing face detection...");
  const [requestingCamera, setRequestingCamera] = useState(true);
  const [cameraAttempt, setCameraAttempt] = useState(0);
  const [capturedSelfie, setCapturedSelfie] = useState(null);
  const [isSubmitting, setIsSubmitting] = useState(false);

  useEffect(() => {
    if (capturedSelfie) {
      return undefined;
    }

    let cancelled = false;
    let activeStream = null;

    const clearVideoStream = () => {
      if (videoRef.current?.srcObject === activeStream) {
        videoRef.current.srcObject = null;
      }

    };

    const requestCamera = async () => {
      setCameraError("");
      setCameraReady(false);
      setDetectorReady(false);
      setGuidance("Preparing face detection...");
      setRequestingCamera(true);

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
        activeStream = await navigator.mediaDevices.getUserMedia({
          video: {
            facingMode: { ideal: "user" },
            width: { ideal: 640 },
            height: { ideal: 480 }
          },
          audio: false
        });

        if (cancelled) {
          stopTracks(activeStream);
          return;
        }

        videoRef.current.srcObject = activeStream;
        await videoRef.current.play();

        if (!cancelled) {
          setCameraReady(true);
        }
      } catch (error) {
        stopTracks(activeStream);
        clearVideoStream();

        if (!cancelled) {
          setCameraError(getCameraErrorMessage(error));
        }
      } finally {
        if (!cancelled) {
          setRequestingCamera(false);
        }
      }
    };

    requestCamera();

    return () => {
      cancelled = true;
      stopTracks(activeStream);
      clearVideoStream();
    };
  }, [capturedSelfie, cameraAttempt]);

  useEffect(() => {
    if (!cameraReady || capturedSelfie || cameraError) {
      return undefined;
    }

    let cancelled = false;
    let animationFrame = 0;
    let lastDetectionTime = 0;
    let lastVideoTime = -1;
    let detectionInProgress = false;
    let releaseModel;

    const resetStability = (message) => {
      stableFramesRef.current = 0;
      previousFaceRef.current = null;
      isFaceStableRef.current = false;
      setGuidance(message);
    };

    const initializeDetector = async () => {
      try {
        const { model, release } = await acquireBlazeFaceModel();
        releaseModel = release;

        if (cancelled) {
          releaseModel();
          return;
        }

        setDetectorReady(true);

        const detectFrame = (timestamp) => {
          if (cancelled) {
            return;
          }

          animationFrame = window.requestAnimationFrame(detectFrame);
          const video = videoRef.current;
          if (
            !video ||
            video.readyState < HTMLMediaElement.HAVE_CURRENT_DATA ||
            video.currentTime === lastVideoTime ||
            timestamp - lastDetectionTime < DETECTION_INTERVAL_MS ||
            detectionInProgress
          ) {
            return;
          }

          lastVideoTime = video.currentTime;
          lastDetectionTime = timestamp;
          detectionInProgress = true;
          Promise.resolve()
            .then(() => model.estimateFaces(video, false))
            .then((predictions) => {
              if (cancelled) {
                return;
              }
              const faces = (predictions || []).filter((face) => {
                const confidence = Array.isArray(face.probability)
                  ? face.probability[0]
                  : face.probability;
                return Number.isFinite(confidence) && confidence >= MIN_FACE_CONFIDENCE;
              });
              const faceCountMessage = getFaceCountMessage(faces.length);
              if (faceCountMessage) {
                resetStability(faceCountMessage);
                return;
              }

              const bounds = getFaceBounds(faces[0], video.videoWidth, video.videoHeight);
              if (!bounds) {
                resetStability("We couldn't reliably detect your face. Adjust your position and lighting.");
                return;
              }

              const positionMessage = getFacePositionMessage(bounds);
              if (positionMessage) {
                resetStability(positionMessage);
                return;
              }

              const qualityMessage = getFrameQualityMessage(video, bounds);
              if (qualityMessage) {
                resetStability(qualityMessage);
                return;
              }

              if (!hasStablePosition(bounds, previousFaceRef.current)) {
                stableFramesRef.current = 1;
                isFaceStableRef.current = false;
                setGuidance("Hold still.");
              } else {
                stableFramesRef.current += 1;
                isFaceStableRef.current = stableFramesRef.current >= REQUIRED_STABLE_FRAMES;
                setGuidance(isFaceStableRef.current ? "Face detected. You can capture your selfie." : "Hold still.");
              }
              previousFaceRef.current = bounds;
            })
            .catch(() => {
              if (!cancelled) {
                cancelled = true;
                setDetectorReady(false);
                setCameraError("Face detection stopped unexpectedly. Please retry camera setup.");
              }
            })
            .finally(() => {
              detectionInProgress = false;
            });
        };

        animationFrame = window.requestAnimationFrame(detectFrame);
      } catch {
        if (!cancelled) {
          setDetectorReady(false);
          setCameraError("Face detection could not be initialized. Retry or use a supported browser.");
        }
      }
    };

    initializeDetector();

    return () => {
      cancelled = true;
      window.cancelAnimationFrame(animationFrame);
      releaseModel?.();
      stableFramesRef.current = 0;
      previousFaceRef.current = null;
      isFaceStableRef.current = false;
    };
  }, [cameraReady, cameraError, cameraAttempt, capturedSelfie]);

  useEffect(() => () => {
    if (previewUrlRef.current) {
      URL.revokeObjectURL(previewUrlRef.current);
    }
  }, []);

  const captureSelfie = () => {
    const video = videoRef.current;

    if (!detectorReady || !isFaceStableRef.current) {
      return;
    }

    if (!video?.videoWidth || !video?.videoHeight) {
      setCameraError("The camera frame is not ready. Please try again.");
      return;
    }

    try {
      const canvas = document.createElement("canvas");
      canvas.width = video.videoWidth;
      canvas.height = video.videoHeight;
      const context = canvas.getContext("2d");
      if (!context) {
        setCameraError("Selfie capture is unavailable in this browser.");
        return;
      }
      context.drawImage(video, 0, 0, canvas.width, canvas.height);

      canvas.toBlob((blob) => {
        if (!blob) {
          setCameraError("Selfie capture failed. Please try again.");
          return;
        }

        const previewUrl = URL.createObjectURL(blob);
        previewUrlRef.current = previewUrl;
        setCameraError("");
        setCapturedSelfie({ blob, previewUrl });
      }, "image/jpeg", 0.9);
    } catch {
      setCameraError("Selfie capture failed. Please try again.");
    }
  };

  const retakeSelfie = () => {
    if (previewUrlRef.current) {
      URL.revokeObjectURL(previewUrlRef.current);
      previewUrlRef.current = null;
    }

    setCapturedSelfie(null);
    setCameraError("");
    stableFramesRef.current = 0;
    previousFaceRef.current = null;
    isFaceStableRef.current = false;
  };

  const confirmAttendance = async () => {
    if (!capturedSelfie || submittingRef.current) {
      return;
    }

    submittingRef.current = true;
    setIsSubmitting(true);

    try {
      await onConfirm(capturedSelfie.blob);
    } finally {
      submittingRef.current = false;
      setIsSubmitting(false);
    }
  };

  const actionLabel = action === "checkIn" ? "Check In" : "Check Out";

  return (
    <div className="selfie-modal-overlay">
      <section
        className="selfie-modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="selfie-modal-title"
      >
        <header className="selfie-modal-header">
          <div>
            <h2 id="selfie-modal-title">{actionLabel} selfie</h2>
            <p>Capture a selfie before submitting your attendance.</p>
          </div>
          <button
            className="selfie-close-button"
            type="button"
            onClick={onCancel}
            disabled={isSubmitting}
            aria-label="Cancel attendance"
          >
            <FaTimes aria-hidden="true" />
          </button>
        </header>

        <div className="selfie-preview">
          {capturedSelfie ? (
            <img src={capturedSelfie.previewUrl} alt="Captured selfie preview" />
          ) : (
            <>
              <video
                ref={videoRef}
                autoPlay
                muted
                playsInline
                aria-label="Live front-facing camera preview"
              />
              {requestingCamera && (
                <div className="selfie-preview-message" role="status">
                  <FaSpinner className="selfie-spinner" aria-hidden="true" />
                  Requesting camera permission...
                </div>
              )}
              {cameraError && (
                <div className="selfie-preview-message selfie-camera-error" role="alert">
                  {cameraError}
                </div>
              )}
            </>
          )}
        </div>

        {!capturedSelfie && !cameraError && (
          <div className="selfie-guidance" role="status" aria-live="polite">
            {guidance}
          </div>
        )}

        <div className="selfie-modal-actions">
          <button
            className="selfie-secondary-button"
            type="button"
            onClick={onCancel}
            disabled={isSubmitting}
          >
            Cancel
          </button>

          {capturedSelfie ? (
            <>
              <button
                className="selfie-secondary-button"
                type="button"
                onClick={retakeSelfie}
                disabled={isSubmitting}
              >
                <FaRedo aria-hidden="true" />
                Retake
              </button>
              <button
                className="selfie-confirm-button"
                type="button"
                onClick={confirmAttendance}
                disabled={isSubmitting}
              >
                {isSubmitting && (
                  <FaSpinner className="selfie-spinner" aria-hidden="true" />
                )}
                {isSubmitting ? "Submitting..." : `Confirm ${actionLabel}`}
              </button>
            </>
          ) : cameraError ? (
            <button
              className="selfie-confirm-button"
              type="button"
              onClick={() => setCameraAttempt((attempt) => attempt + 1)}
              disabled={requestingCamera}
            >
              <FaRedo aria-hidden="true" />
              Try camera again
            </button>
          ) : (
            <button
              className="selfie-confirm-button"
              type="button"
              onClick={captureSelfie}
              disabled={!cameraReady || !detectorReady || !isFaceStableRef.current || requestingCamera}
            >
              <FaCamera aria-hidden="true" />
              Capture Selfie
            </button>
          )}
        </div>
      </section>
    </div>
  );
}

export default SelfieCaptureModal;
