import React, { useEffect, useState } from "react";
import { ImageOff, Loader2, UserRound, X } from "lucide-react";
import {
  getEmployeeFaceHistory,
  getFaceIdentityDetail,
  getFaceRecognitionErrorMessage,
  getRegisteredFaceImage,
} from "../services/faceRecognitionService";

const formatDateTime = (value) => {
  if (!value) return "—";
  const parsed = new Date(value);
  if (Number.isNaN(parsed.getTime())) return "—";
  return parsed.toLocaleString();
};

function FaceIdentityDetails({
  employee,
  initialImageUrl = "",
  capabilities = {},
  onClose,
}) {
  const { canViewFaces = false, canViewHistory = false } = capabilities;
  const employeeId = employee?.employeeId || "";
  const hasRegisteredFace = Boolean(employee?.hasRegisteredFace);
  const seededUrl = initialImageUrl || employee?.registeredFaceImageUrl || "";

  const [detailState, setDetailState] = useState({
    loadedId: "",
    detail: null,
    history: [],
    error: "",
  });
  const [imageState, setImageState] = useState({
    loadedId: seededUrl ? employeeId : "",
    url: seededUrl,
  });

  useEffect(() => {
    if (!employeeId) return undefined;

    let active = true;
    const requests = [getFaceIdentityDetail(employeeId)];
    if (canViewHistory) {
      requests.push(getEmployeeFaceHistory(employeeId, 30));
    }

    Promise.allSettled(requests).then((results) => {
      if (!active) return;

      const detailResult = results[0];
      const nextDetail =
        detailResult.status === "fulfilled" && detailResult.value?.data
          ? detailResult.value.data
          : null;
      const nextError =
        detailResult.status === "rejected"
          ? getFaceRecognitionErrorMessage(
              detailResult.reason,
              "Unable to load employee face profile details."
            )
          : "";

      if (nextDetail?.registeredFaceImageUrl && !seededUrl) {
        setImageState({
          loadedId: employeeId,
          url: nextDetail.registeredFaceImageUrl,
        });
      }

      let nextHistory = [];
      if (canViewHistory && results[1]?.status === "fulfilled") {
        const payload = results[1].value?.data;
        nextHistory = Array.isArray(payload) ? payload : payload?.items || [];
      }

      setDetailState({
        loadedId: employeeId,
        detail: nextDetail,
        history: nextHistory,
        error: nextError,
      });
    });

    if (canViewFaces && hasRegisteredFace && !seededUrl) {
      getRegisteredFaceImage(employeeId)
        .then((res) => {
          if (!active) return;
          const url =
            res?.data?.hasRegisteredFace && res?.data?.imageUrl
              ? res.data.imageUrl
              : "";
          setImageState({ loadedId: employeeId, url });
        })
        .catch(() => {
          if (active) {
            setImageState({ loadedId: employeeId, url: "" });
          }
        });
    }

    return () => {
      active = false;
    };
  }, [employeeId, hasRegisteredFace, seededUrl, canViewFaces, canViewHistory]);

  if (!employee) {
    return null;
  }

  const loading = Boolean(employeeId) && detailState.loadedId !== employeeId;
  const detail =
    detailState.loadedId === employeeId && detailState.detail
      ? detailState.detail
      : employee;
  const history = detailState.loadedId === employeeId ? detailState.history : [];
  const error = detailState.loadedId === employeeId ? detailState.error : "";

  const shouldLoadImage = canViewFaces && hasRegisteredFace && !seededUrl;
  const imageLoading = shouldLoadImage && imageState.loadedId !== employeeId;
  const imageUrl =
    seededUrl || (imageState.loadedId === employeeId ? imageState.url : "");

  return (
    <div className="fi-modal-overlay" role="presentation" onClick={onClose}>
      <div
        className="fi-modal wide"
        role="dialog"
        aria-modal="true"
        aria-labelledby="fi-details-title"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="fi-modal-header">
          <div>
            <h3 id="fi-details-title">
              {detail?.employeeName || employee.employeeName} ({employeeId})
            </h3>
          </div>
          <button
            type="button"
            className="fi-modal-close"
            onClick={onClose}
            aria-label="Close face identity details"
          >
            <X size={18} />
          </button>
        </div>

        {error && <div className="fi-error-banner">{error}</div>}

        <div className="fi-detail-top">
          <div className="fi-detail-avatar fi-detail-avatar-large">
            {!imageUrl && !canViewFaces ? (
              <UserRound size={36} className="fi-thumb-placeholder" aria-hidden="true" />
            ) : imageLoading ? (
              <Loader2 size={26} className="fi-thumb-spin" aria-hidden="true" />
            ) : imageUrl ? (
              <img
                src={imageUrl}
                alt={`${detail?.employeeName || employeeId} registered face`}
                onError={() => setImageState({ loadedId: employeeId, url: "" })}
              />
            ) : detail?.hasRegisteredFace ? (
              <ImageOff size={32} className="fi-thumb-placeholder" aria-hidden="true" />
            ) : (
              <UserRound size={36} className="fi-thumb-placeholder" aria-hidden="true" />
            )}
          </div>

          <div className="fi-detail-meta">
            <div className="fi-detail-item">
              <span>Status</span>
              <strong>
                {detail?.status ||
                  detail?.registrationStatus ||
                  employee.status ||
                  employee.registrationStatus ||
                  "Not Registered"}
              </strong>
            </div>
            <div className="fi-detail-item">
              <span>Department</span>
              <strong>{detail?.department || employee.department || "—"}</strong>
            </div>
            <div className="fi-detail-item">
              <span>Registration Date</span>
              <strong>
                {formatDateTime(detail?.registeredAt || detail?.registrationDate)}
              </strong>
            </div>
            <div className="fi-detail-item">
              <span>Consent Version</span>
              <strong>{detail?.consentVersion || "—"}</strong>
            </div>
          </div>
        </div>

        {canViewHistory && (
          <div>
            <h4 style={{ margin: "4px 0 8px", fontSize: "0.95rem" }}>
              Recent Face Verification History
            </h4>
            {loading ? (
              <p className="fi-modal-message">Loading verification history...</p>
            ) : history.length === 0 ? (
              <p className="fi-modal-message">No face verification logs found for this employee.</p>
            ) : (
              <div className="fi-history-list">
                <table className="fi-history-table">
                  <thead>
                    <tr>
                      <th>Time</th>
                      <th>Type</th>
                      <th>Result</th>
                      <th>Similarity</th>
                    </tr>
                  </thead>
                  <tbody>
                    {history.map((log) => (
                      <tr key={log.verificationId || log.id || log.createdAt}>
                        <td>{formatDateTime(log.createdAt)}</td>
                        <td>{log.attendanceType || "—"}</td>
                        <td>{log.verified ? "Verified" : log.matchStatus || "Failed"}</td>
                        <td>
                          {typeof log.matchScore === "number"
                            ? `${log.matchScore.toFixed(1)}%`
                            : "—"}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        )}

        <div className="fi-modal-footer">
          <button type="button" className="fi-btn" onClick={onClose}>
            Close
          </button>
        </div>
      </div>
    </div>
  );
}

export default FaceIdentityDetails;
