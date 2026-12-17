import React, { useId } from "react";
import { FaTimes } from "react-icons/fa";
import ConfirmDialog from "./ConfirmDialog";
import useModalBehavior from "../../hooks/useModalBehavior";

/**
 * Standardized centered Logistics modal shell with:
 * - Horizontal & vertical viewport centering across desktop/tablet/mobile
 * - Background page scroll lock while open
 * - Fixed header & footer with a single scrollable body (no nested scrollbars)
 * - Escape key & safe backdrop closing with unsaved-changes confirmation guard
 */
function FormDrawer({
  open,
  title,
  subtitle,
  size = "md",
  onClose,
  onSubmit,
  formId,
  onFormKeyDown,
  bodyRef,
  footer = null,
  headerExtra = null,
  busy = false,
  fitViewport = false,
  centered = true,
  isDirty = false,
  trackFormDirty = true,
  children,
}) {
  const titleId = useId();
  const {
    backdropProps,
    containerProps,
    requestClose,
    showDiscardConfirm,
    confirmDiscard,
    cancelDiscard,
  } = useModalBehavior({
    open,
    busy,
    isDirty,
    trackFormDirty,
    onClose,
  });

  if (!open) return null;

  const isForm = typeof onSubmit === "function";

  const content = (
    <>
      <div className="log-drawer-header">
        <div style={{ minWidth: 0 }}>
          <h2 id={titleId} className="log-drawer-title">
            {title}
          </h2>
          {subtitle && <p className="log-drawer-subtitle">{subtitle}</p>}
        </div>
        <div style={{ display: "flex", alignItems: "center", gap: "8px", flexShrink: 0 }}>
          {headerExtra}
          <button
            type="button"
            className="log-btn log-btn-sm"
            onClick={requestClose}
            disabled={busy}
            aria-label="Close modal"
          >
            <FaTimes />
          </button>
        </div>
      </div>

      <div ref={bodyRef} className="log-drawer-body">{children}</div>

      {footer && <div className="log-drawer-footer">{footer}</div>}
    </>
  );

  return (
    <>
      <div
        className={`log-drawer-backdrop${centered || fitViewport ? " is-centered" : ""}`}
        role="presentation"
        {...backdropProps}
      >
        <div
          {...containerProps}
          className={`log-drawer size-${size}${fitViewport ? " fit-viewport" : ""}${centered || fitViewport ? " is-centered" : ""}`}
          role="dialog"
          aria-modal="true"
          aria-labelledby={titleId}
        >
          {isForm ? (
            <form
              id={formId}
              onSubmit={onSubmit}
              onKeyDown={onFormKeyDown}
              style={{ display: "flex", flexDirection: "column", flex: "1 1 auto", minHeight: 0, maxHeight: "100%" }}
            >
              {content}
            </form>
          ) : (
            content
          )}
        </div>
      </div>

      <ConfirmDialog
        open={showDiscardConfirm}
        title="Discard unsaved changes?"
        message="You have unsaved edits in this form. Closing now will discard your changes."
        confirmLabel="Discard Changes"
        confirmTone="bad"
        onConfirm={confirmDiscard}
        onCancel={cancelDiscard}
      />
    </>
  );
}

export default FormDrawer;
