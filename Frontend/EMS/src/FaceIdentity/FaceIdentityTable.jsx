import React, { useEffect, useState } from "react";
import {
  History,
  Loader2,
  MoreVertical,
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

  const [openMenu, setOpenMenu] = useState(null); // { row, top, left, openUp }
  const [hoverTooltip, setHoverTooltip] = useState(null); // { text, top, left }

  useEffect(() => {
    if (!openMenu) return undefined;

    const closeMenu = (event) => {
      if (
        event?.type === "mousedown" &&
        event.target?.closest?.(".fi-action-menu, .fi-menu-trigger-btn")
      ) {
        return;
      }
      setOpenMenu(null);
    };

    const handleKeyDown = (event) => {
      if (event.key === "Escape") {
        setOpenMenu(null);
      }
    };

    document.addEventListener("mousedown", closeMenu);
    window.addEventListener("scroll", closeMenu, true);
    window.addEventListener("resize", closeMenu);
    document.addEventListener("keydown", handleKeyDown);

    return () => {
      document.removeEventListener("mousedown", closeMenu);
      window.removeEventListener("scroll", closeMenu, true);
      window.removeEventListener("resize", closeMenu);
      document.removeEventListener("keydown", handleKeyDown);
    };
  }, [openMenu]);

  const handleToggleMenu = (event, row) => {
    setHoverTooltip(null);
    if (openMenu?.row?.employeeId === row.employeeId) {
      setOpenMenu(null);
      return;
    }

    const rect = event.currentTarget.getBoundingClientRect();
    const menuWidth = 196;
    const estimatedHeight = 144;
    const openUp = window.innerHeight - rect.bottom < estimatedHeight + 12;
    const left = Math.max(
      12,
      Math.min(rect.right - menuWidth, window.innerWidth - menuWidth - 12)
    );
    const top = openUp ? Math.max(12, rect.top - 6) : rect.bottom + 6;

    setOpenMenu({ row, top, left, openUp });
  };

  const showButtonTooltip = (event, text) => {
    const rect = event.currentTarget.getBoundingClientRect();
    setHoverTooltip({
      text,
      top: rect.top - 8,
      left: rect.left + rect.width / 2,
    });
  };

  const hideButtonTooltip = () => setHoverTooltip(null);

  const serialOffset = Math.max(0, (pageNumber - 1) * pageSize);

  return (
    <section className="fi-table-card" aria-label="Employee face identities table">
      <div className="fi-table-scroll">
        <table className="fi-table">
          <thead>
            <tr>
              <th>S.No.</th>
              <th>Employee</th>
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
                <td colSpan={7} className="fi-empty-state">
                  <Loader2 size={22} className="fi-thumb-spin" aria-hidden="true" />
                  <div style={{ marginTop: 8 }}>Loading employee face identities...</div>
                </td>
              </tr>
            ) : items.length === 0 ? (
              <tr>
                <td colSpan={7} className="fi-empty-state">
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
                      <div className="fi-emp-name-cell">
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
                        <span className="fi-emp-id-sub">{row.employeeId}</span>
                      </div>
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
                            className="fi-icon-action-btn primary"
                            onClick={() => {
                              hideButtonTooltip();
                              onReRegisterClick?.(row);
                            }}
                            onMouseEnter={(e) => showButtonTooltip(e, "Re-Register")}
                            onMouseLeave={hideButtonTooltip}
                            onFocus={(e) => showButtonTooltip(e, "Re-Register")}
                            onBlur={hideButtonTooltip}
                            title="Re-Register"
                            aria-label={`Re-Register ${row.employeeName || row.employeeId}`}
                          >
                            <RefreshCw size={16} strokeWidth={2.1} aria-hidden="true" />
                          </button>
                        )}

                        {(canManageActions || canViewHistory) && (
                          <button
                            type="button"
                            className={`fi-icon-action-btn fi-menu-trigger-btn ${
                              openMenu?.row?.employeeId === row.employeeId ? "active" : ""
                            }`}
                            onClick={(e) => handleToggleMenu(e, row)}
                            onMouseEnter={(e) => {
                              if (openMenu?.row?.employeeId !== row.employeeId) {
                                showButtonTooltip(e, "More actions");
                              }
                            }}
                            onMouseLeave={hideButtonTooltip}
                            onBlur={hideButtonTooltip}
                            title="More actions"
                            aria-label={`More actions for ${row.employeeName || row.employeeId}`}
                            aria-expanded={openMenu?.row?.employeeId === row.employeeId}
                            aria-haspopup="menu"
                          >
                            <MoreVertical size={16} strokeWidth={2.1} aria-hidden="true" />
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
      {hoverTooltip && !openMenu && (
        <div
          className="fi-action-tooltip"
          role="tooltip"
          style={{ top: `${hoverTooltip.top}px`, left: `${hoverTooltip.left}px` }}
        >
          {hoverTooltip.text}
        </div>
      )}

      {openMenu && (
        <div
          className={`fi-action-menu ${openMenu.openUp ? "open-up" : ""}`}
          role="menu"
          style={{ top: `${openMenu.top}px`, left: `${openMenu.left}px` }}
        >
          {canManageActions &&
            String(openMenu.row?.rawStatus || "").trim().toLowerCase() !== "revoked" && (
              <button
                type="button"
                role="menuitem"
                className="fi-action-menu-item danger"
                onClick={() => {
                  const target = openMenu.row;
                  setOpenMenu(null);
                  onRevokeClick?.(target);
                }}
              >
                <UserX size={15} aria-hidden="true" />
                <span>Revoke</span>
              </button>
            )}

          {canManageActions && (
            <button
              type="button"
              role="menuitem"
              className="fi-action-menu-item"
              onClick={() => {
                const target = openMenu.row;
                setOpenMenu(null);
                onToggleAlternativeClick?.(target);
              }}
            >
              <UserCheck size={15} aria-hidden="true" />
              <span>
                {openMenu.row?.allowAlternativeAttendance
                  ? "Disable Fallback"
                  : "Allow Fallback"}
              </span>
            </button>
          )}

          {(canViewHistory || canManageActions) && (
            <button
              type="button"
              role="menuitem"
              className="fi-action-menu-item"
              onClick={() => {
                const target = openMenu.row;
                setOpenMenu(null);
                onAuditHistoryClick?.(target);
              }}
            >
              <History size={15} aria-hidden="true" />
              <span>Audit History</span>
            </button>
          )}
        </div>
      )}
    </section>
  );
}

export default FaceIdentityTable;
