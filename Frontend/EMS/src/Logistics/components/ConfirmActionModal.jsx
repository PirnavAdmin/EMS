import React from "react";
import useModalBehavior from "../hooks/useModalBehavior";

function ConfirmActionModal({
  open,
  title = "Confirm Action",
  message = "Are you sure you want to proceed?",
  confirmLabel = "Confirm",
  confirmVariant = "danger",
  loading = false,
  onConfirm,
  onCancel,
}) {
  const { backdropProps, containerProps, requestClose } = useModalBehavior({
    open,
    busy: loading,
    trackFormDirty: false,
    onClose: onCancel,
  });

  if (!open) return null;

  return (
    <div className="logistics-modal-backdrop" role="presentation" {...backdropProps}>
      <div
        {...containerProps}
        className="logistics-modal"
        role="alertdialog"
        aria-modal="true"
        style={{ maxWidth: "440px" }}
      >
        <div className="logistics-modal-header">
          <h3 className="logistics-card-title">{title}</h3>
          <button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose} disabled={loading}>
            Close
          </button>
        </div>
        <div className="logistics-modal-body">
          <p style={{ margin: 0, lineHeight: 1.5 }}>{message}</p>
        </div>
        <div className="logistics-modal-footer">
          <button type="button" className="logistics-btn" onClick={requestClose} disabled={loading}>
            Cancel
          </button>
          <button
            type="button"
            className={`logistics-btn ${confirmVariant === "danger" ? "logistics-btn-danger" : "logistics-btn-primary"}`}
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

export default ConfirmActionModal;
