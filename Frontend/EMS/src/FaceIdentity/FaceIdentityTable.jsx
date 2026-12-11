import React, { useEffect, useState } from "react";
import {
  History,
  Loader2,
  RefreshCw,
  UserCheck,
  UserX,
} from "lucide-react";
import { getRegisteredFaceImage } from "../services/faceRecognitionService";

const STATUS_CLASS_MAP = {
  Registered: "registered",
  "Not Registered": "not-registered",
  "Needs Re-registration": "needs-re-registration",
  Revoked: "revoked",
};

const formatRegistrationDate = (value) => {
  if (!value) {
    return "—";
  }

  const parsed = new Date(value);
  if (Number.isNaN(parsed.getTime())) {
    return "—";
  }

  return parsed.toLocaleString(undefined, {
    year: "numeric",
    month: "short",
    day: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  });
};

function RegisteredFaceThumb({
  employeeId,
  employeeName,
  hasRegisteredFace,
  directImageUrl,
  canViewFaces,
  refreshVersion,
  onPreview,
}) {
  const shouldFetchFallback = Boolean(
    canViewFaces && hasRegisteredFace && !directImageUrl && employeeId
  );
  const fetchKey = shouldFetchFallback ? `${employeeId}:${refreshVersion}` : "";
  const [fetchState, setFetchState] = useState({
    key: "",
    url: "",
    failed: false,
  });
  const [failedDirectUrl, setFailedDirectUrl] = useState("");

  useEffect(() => {
    if (!shouldFetchFallback || !fetchKey) {
      return undefined;
    }

    const controller = new AbortController();
    let active = true;

    getRegisteredFaceImage(employeeId, { signal: controller.signal })
      .then((response) => {
        if (!active) return;
        const imageUrl = response?.data?.imageUrl || "";
        if (response?.data?.hasRegisteredFace && imageUrl) {
          setFetchState({ key: fetchKey, url: imageUrl, failed: false });
        } else {
          setFetchState({ key: fetchKey, url: "", failed: false });
        }
      })
      .catch((error) => {
        if (!active || error?.name === "CanceledError" || error?.code === "ERR_CANCELED") {
          return;
        }
        setFetchState({ key: fetchKey, url: "", failed: true });
      });

    return () => {
      active = false;
      controller.abort();
    };
  }, [shouldFetchFallback, fetchKey, employeeId]);

  if (!directImageUrl && !canViewFaces) {
    return <span className="fi-muted-dash">—</span>;
  }

  if (!hasRegisteredFace && !directImageUrl) {
    return <span className="fi-muted-dash">—</span>;
  }

  if (directImageUrl && failedDirectUrl !== directImageUrl) {
    return (
      <button
        type="button"
        className="fi-thumb-box clickable"
        onClick={() => onPreview?.(directImageUrl)}
        title={`View face profile for ${employeeName || employeeId}`}
        aria-label={`View face profile for ${employeeName || employeeId}`}
      >
        <img
          src={directImageUrl}
          alt={`${employeeName || employeeId} registered face`}
          className="fi-thumb-img"
          loading="lazy"
          onError={() => setFailedDirectUrl(directImageUrl)}
        />
      </button>
    );
  }

  const isLoading = shouldFetchFallback && fetchState.key !== fetchKey;
  const resolvedUrl = fetchState.key === fetchKey ? fetchState.url : "";
  const isFailed =
    (directImageUrl && failedDirectUrl === directImageUrl) ||
    (fetchState.key === fetchKey && fetchState.failed);

  if (isLoading) {
    return (
      <span className="fi-thumb-box" aria-label="Loading registered face">
        <Loader2 size={18} className="fi-thumb-spin" aria-hidden="true" />
      </span>
    );
  }

  if (isFailed || !resolvedUrl) {
    return <span className="fi-muted-dash">—</span>;
  }

  return (
    <button
      type="button"
      className="fi-thumb-box clickable"
      onClick={() => onPreview?.(resolvedUrl)}
      title={`View face profile for ${employeeName || employeeId}`}
      aria-label={`View face profile for ${employeeName || employeeId}`}
    >
      <img
        src={resolvedUrl}
        alt={`${employeeName || employeeId} registered face`}
        className="fi-thumb-img"
        loading="lazy"
        onError={() => setFetchState({ key: fetchKey, url: "", failed: true })}
      />
    </button>
  );
}

function FaceIdentityTable({
  items = [],
  loading = false,
  pageNumber = 1,
  pageSize = 10,
  totalCount = 0,
  totalPages = 1,
  capabilities = {},
  refreshVersion = 0,
  onPageChange,
  onReRegisterClick,
  onRevokeClick,
  onToggleAlternativeClick,
  onAuditHistoryClick,
  onViewDetailsClick,
}) {
  const {
    canViewModule = false,
    canViewFaces = false,
    canRegisterFace = false,
    canReRegister = false,
    canViewHistory = false,
  } = capabilities;
  const canManageActions = canReRegister || canRegisterFace || canViewModule;

  const serialOffset = Math.max(0, (pageNumber - 1) * pageSize);

  return (
    <section className="fi-table-card" aria-label="Employee face identities table">
      <div className="fi-table-scroll">
        <table className="fi-table">
          <thead>
            <tr>
              <th>S.No.</th>
              <th>Employee ID</th>
              <th>Employee Name</th>
              <th>Department</th>
              <th>Registered Face</th>
              <th>Registration Date</th>
              <th>Status</th>
              <th>Actions</th>
            </tr>
          </thead>
          <tbody>
            {loading && items.length === 0 ? (
              <tr>
                <td colSpan={8} className="fi-empty-state">
                  <Loader2 size={22} className="fi-thumb-spin" aria-hidden="true" />
                  <div style={{ marginTop: 8 }}>Loading employee face identities...</div>
                </td>
              </tr>
            ) : items.length === 0 ? (
              <tr>
                <td colSpan={8} className="fi-empty-state">
                  <strong>No face identity records matched</strong>
                  <span>Adjust your search criteria or filters to view matching employees.</span>
                </td>
              </tr>
            ) : (
              items.map((row, index) => {
                const resolvedStatus =
                  String(row.rawStatus || "").trim().toLowerCase() === "revoked"
                    ? "Revoked"
                    : row.status ||
                      row.registrationStatus ||
                      (row.isRegistered ? "Registered" : "Not Registered");
                const statusBadgeClass =
                  STATUS_CLASS_MAP[resolvedStatus] || "not-registered";
                const resolvedRegistrationDate =
                  row.registeredAt || row.registrationDate || null;
                const canOpenDetails =
                  canViewHistory || canViewFaces || Boolean(row.registeredFaceImageUrl);

                return (
                  <tr key={row.employeeId || index}>
                    <td>{serialOffset + index + 1}</td>
                    <td>
                      <strong>{row.employeeId}</strong>
                    </td>
                    <td>
                      {canOpenDetails ? (
                        <button
                          type="button"
                          className="fi-emp-link-btn"
                          onClick={() =>
                            onViewDetailsClick?.(row, row.registeredFaceImageUrl || "")
                          }
                          title="View face identity profile & verification history"
                        >
                          {row.employeeName}
                        </button>
                      ) : (
                        <span className="fi-emp-name">{row.employeeName}</span>
                      )}
                    </td>
                    <td>{row.department || "—"}</td>
                    <td>
                      <RegisteredFaceThumb
                        employeeId={row.employeeId}
                        employeeName={row.employeeName}
                        hasRegisteredFace={Boolean(row.hasRegisteredFace)}
                        directImageUrl={row.registeredFaceImageUrl || ""}
                        canViewFaces={canViewFaces}
                        refreshVersion={refreshVersion}
                        onPreview={(imageUrl) => onViewDetailsClick?.(row, imageUrl)}
                      />
                    </td>
                    <td>{formatRegistrationDate(resolvedRegistrationDate)}</td>
                    <td>
                      <span className={`fi-status-badge ${statusBadgeClass}`}>
                        {resolvedStatus}
                      </span>
                      {row.allowAlternativeAttendance && (
                        <div className="fi-emp-dept" style={{ marginTop: 4 }}>
                          Alternative mode
                        </div>
                      )}
                    </td>
                    <td>
                      <div className="fi-actions-group">
                        {canManageActions && (
                          <button
                            type="button"
                            className="fi-btn fi-btn-sm"
                            onClick={() => onReRegisterClick?.(row)}
                            title="Initiate re-registration"
                          >
                            <RefreshCw size={14} aria-hidden="true" />
                            Re-Register
                          </button>
                        )}

                        {canManageActions &&
                          String(row.rawStatus || "").trim().toLowerCase() !== "revoked" && (
                            <button
                              type="button"
                              className="fi-btn fi-btn-danger-outline fi-btn-sm"
                              onClick={() => onRevokeClick?.(row)}
                              title="Revoke face profile"
                            >
                              <UserX size={14} aria-hidden="true" />
                              Revoke
                            </button>
                          )}

                        {canManageActions && (
                          <button
                            type="button"
                            className="fi-btn fi-btn-sm"
                            onClick={() => onToggleAlternativeClick?.(row)}
                            title="Toggle alternative attendance fallback"
                          >
                            <UserCheck size={14} aria-hidden="true" />
                            {row.allowAlternativeAttendance
                              ? "Disable Fallback"
                              : "Allow Fallback"}
                          </button>
                        )}

                        {(canViewHistory || canManageActions) && (
                          <button
                            type="button"
                            className="fi-btn fi-btn-sm"
                            onClick={() => onAuditHistoryClick?.(row)}
                            title="Review verification audit history"
                          >
                            <History size={14} aria-hidden="true" />
                            Audit History
                          </button>
                        )}
                      </div>
                    </td>
                  </tr>
                );
              })
            )}
          </tbody>
        </table>
      </div>

      <div className="fi-table-footer">
        <span>
          Showing{" "}
          <strong>
            {totalCount === 0 ? 0 : serialOffset + 1}–
            {Math.min(serialOffset + items.length, totalCount)}
          </strong>{" "}
          of <strong>{totalCount}</strong> employees
        </span>

        <div className="fi-pagination-controls">
          <button
            type="button"
            className="fi-btn fi-btn-sm"
            disabled={loading || pageNumber <= 1}
            onClick={() => onPageChange?.(pageNumber - 1)}
          >
            Previous
          </button>
          <span>
            Page <strong>{pageNumber}</strong> of <strong>{Math.max(1, totalPages)}</strong>
          </span>
          <button
            type="button"
            className="fi-btn fi-btn-sm"
            disabled={loading || pageNumber >= totalPages}
            onClick={() => onPageChange?.(pageNumber + 1)}
          >
            Next
          </button>
        </div>
      </div>
    </section>
  );
}

export default FaceIdentityTable;
