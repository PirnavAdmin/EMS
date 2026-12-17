import React, { useId } from "react";
import { FaTimes } from "react-icons/fa";
import useModalBehavior from "../../hooks/useModalBehavior";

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
  const { backdropProps, containerProps, requestClose } = useModalBehavior({
    open,
    busy: loading,
    trackFormDirty: false,
    onClose: onCancel,
  });

  if (!open) return null;

  return (
    <div
      className="log-modal-backdrop"
      role="presentation"
      {...backdropProps}
    >
      <div
        {...containerProps}
        className="log-modal"
        role="alertdialog"
        aria-modal="true"
        aria-labelledby={titleId}
      >
        <div className="log-modal-header">
          <h2 id={titleId} className="log-card-title">
            {title}
          </h2>
          <button
            type="button"
            className="log-btn log-btn-sm"
            onClick={requestClose}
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
