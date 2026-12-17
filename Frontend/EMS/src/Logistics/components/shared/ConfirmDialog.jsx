import React, { useEffect, useId, useRef } from "react";
import { FaTimes } from "react-icons/fa";

/**
 * Accessible confirmation dialog powered by --log-* tokens.
 */
function ConfirmDialog({
  open,
  title = "Confirm Action",
  message = "Are you sure you want to proceed?",
  confirmLabel = "Confirm",
  confirmTone = "bad",
  loading = false,
  onConfirm,
  onCancel,
}) {
  const titleId = useId();
  const dialogRef = useRef(null);

  useEffect(() => {
    if (!open) return undefined;
    const timer = window.setTimeout(() => dialogRef.current?.focus(), 10);
    const onKeyDown = (e) => {
      if (e.key === "Escape" && !loading) onCancel?.();
    };
    window.addEventListener("keydown", onKeyDown);
    return () => {
      window.clearTimeout(timer);
      window.removeEventListener("keydown", onKeyDown);
    };
  }, [loading, onCancel, open]);

  if (!open) return null;

  return (
    <div
      className="log-modal-backdrop"
      role="presentation"
      onClick={(e) => {
        if (e.target === e.currentTarget && !loading) onCancel?.();
      }}
    >
      <div
        ref={dialogRef}
        className="log-modal"
        role="alertdialog"
        aria-modal="true"
        aria-labelledby={titleId}
        tabIndex={-1}
      >
        <div className="log-modal-header">
          <h2 id={titleId} className="log-card-title">
            {title}
          </h2>
          <button
            type="button"
            className="log-btn log-btn-sm"
            onClick={onCancel}
            disabled={loading}
            aria-label="Close confirmation"
          >
            <FaTimes />
          </button>
        </div>

        <div className="log-modal-body">{message}</div>

        <div className="log-modal-footer">
          <button type="button" className="log-btn" onClick={onCancel} disabled={loading}>
            Cancel
          </button>
          <button
            type="button"
            className={`log-btn log-btn-${confirmTone}`}
            onClick={onConfirm}
            disabled={loading}
          >
            {loading ? "Processing..." : confirmLabel}
          </button>
        </div>
      </div>
    </div>
  );
}

export default ConfirmDialog;
