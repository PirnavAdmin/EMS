import React, { useCallback, useMemo, useRef, useState } from "react";
import { FaceLivenessDetectorCore } from "@aws-amplify/ui-react-liveness";
import "@aws-amplify/ui-react-liveness/styles.css";
import { FaRedo, FaSpinner, FaShieldAlt } from "react-icons/fa";
import {
  completeFaceLiveness,
  getFaceRecognitionErrorMessage,
} from "../services/faceRecognitionService";

const LIVENESS_ERROR_MESSAGES = {
  CAMERA_ACCESS_ERROR:
    "Camera access was denied or unavailable. Please allow camera permission and retry.",
  DEFAULT_CAMERA_NOT_FOUND_ERROR:
    "No front-facing camera was found on this device.",
  CAMERA_FRAMERATE_ERROR:
    "Your camera frame rate is too low for liveness verification. Close other camera apps and retry.",
  CONNECTION_TIMEOUT:
    "Connection to AWS Face Liveness timed out. Check your internet connection and try again.",
  TIMEOUT:
    "Face liveness timed out. Keep your face centered inside the oval and try again.",
  FRESHNESS_TIMEOUT:
    "Liveness check timed out before completion. Please retry and follow the on-screen oval.",
  MULTIPLE_FACES_ERROR:
    "Multiple faces were detected. Ensure only you are visible in the camera frame.",
  FACE_DISTANCE_ERROR:
    "Adjust your distance so your face fits cleanly inside the oval.",
  MOBILE_LANDSCAPE_ERROR:
    "Please hold your device in portrait orientation during face liveness.",
  SERVER_ERROR:
    "AWS Face Liveness service encountered a temporary error. Please retry.",
  RUNTIME_ERROR:
    "Unable to start face liveness verification. Please retry or check camera permissions.",
};

function FaceLiveness({
  sessionData,
  blinkVerified,
  blinkCount,
  onSuccess,
  onError,
  onRetry,
  onCancel,
}) {
  const [completing, setCompleting] = useState(false);
  const [livenessError, setLivenessError] = useState("");
  const handledRef = useRef(false);

  const credentialProvider = useMemo(() => {
    const creds = sessionData?.credentials;
    if (!creds?.accessKeyId || !creds?.secretAccessKey || !creds?.sessionToken) {
      return undefined;
    }

    return async () => ({
      accessKeyId: creds.accessKeyId,
      secretAccessKey: creds.secretAccessKey,
      sessionToken: creds.sessionToken,
      expiration: creds.expiration ? new Date(creds.expiration) : undefined,
    });
  }, [sessionData]);

  const handleAnalysisComplete = useCallback(async () => {
    if (handledRef.current || !sessionData?.sessionId) {
      return;
    }

    handledRef.current = true;
    setCompleting(true);
    setLivenessError("");

    try {
      const response = await completeFaceLiveness({
        sessionId: sessionData.sessionId,
        blinkVerified,
        blinkCount,
      });

      const data = response?.data || {};
      if (!data.passed) {
        const msg =
          data.message ||
          "Face liveness check did not pass. Please ensure good lighting and retry.";
        setLivenessError(msg);
        onError?.(msg);
        return;
      }

      onSuccess?.(data);
    } catch (error) {
      const msg = getFaceRecognitionErrorMessage(
        error,
        "Unable to verify face liveness with the server. Please retry."
      );
      setLivenessError(msg);
      onError?.(msg);
    } finally {
      setCompleting(false);
    }
  }, [sessionData, blinkVerified, blinkCount, onSuccess, onError]);

  const handleDetectorError = useCallback(
    (err) => {
      if (handledRef.current) {
        return;
      }

      const state = err?.state || "";
      const friendlyMessage =
        LIVENESS_ERROR_MESSAGES[state] ||
        err?.error?.message ||
        "Face liveness verification failed. Please retry.";

      setLivenessError(friendlyMessage);
      onError?.(friendlyMessage);
    },
    [onError]
  );

  if (!sessionData?.awsSessionId || !sessionData?.region || !credentialProvider) {
    return (
      <div className="face-liveness-error-box" role="alert">
        <p>Unable to initialize AWS Face Liveness session credentials.</p>
        <div className="face-modal-actions">
          <button type="button" className="face-btn-secondary" onClick={onCancel}>
            Cancel
          </button>
          <button type="button" className="face-btn-primary" onClick={onRetry}>
            <FaRedo aria-hidden="true" />
            Retry
          </button>
        </div>
      </div>
    );
  }

  return (
    <div className="face-liveness-wrapper">
      <div className="face-liveness-banner">
        <FaShieldAlt aria-hidden="true" />
        <span>
          AWS Face Liveness active — follow the oval guidance and keep your face well-lit.
        </span>
      </div>

      {completing ? (
        <div className="face-liveness-loading" role="status">
          <FaSpinner className="face-spin" aria-hidden="true" />
          <span>Validating liveness result securely with server...</span>
        </div>
      ) : livenessError ? (
        <div className="face-liveness-error-box" role="alert">
          <p>{livenessError}</p>
          <div className="face-modal-actions">
            <button type="button" className="face-btn-secondary" onClick={onCancel}>
              Cancel
            </button>
            <button
              type="button"
              className="face-btn-primary"
              onClick={() => {
                handledRef.current = false;
                setLivenessError("");
                onRetry?.();
              }}
            >
              <FaRedo aria-hidden="true" />
              Retry Liveness
            </button>
          </div>
        </div>
      ) : (
        <div className="face-liveness-detector-host">
          <FaceLivenessDetectorCore
            sessionId={sessionData.awsSessionId}
            region={sessionData.region}
            onAnalysisComplete={handleAnalysisComplete}
            onUserCancel={onCancel}
            onError={handleDetectorError}
            config={{
              credentialProvider,
            }}
          />
        </div>
      )}
    </div>
  );
}

export default FaceLiveness;
