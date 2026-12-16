import React, { useEffect, useId, useRef } from "react";
import { FaTimes } from "react-icons/fa";

/**
 * Accessible slide-over FormDrawer with Escape key handling, focus restoration,
 * and optional `<form>` wrapper for submit flows.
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
  children,
}) {
  const titleId = useId();
  const drawerRef = useRef(null);
  const previousFocusRef = useRef(null);

  useEffect(() => {
    if (!open) return undefined;

    previousFocusRef.current = document.activeElement;
    const focusTimer = window.setTimeout(() => {
      drawerRef.current?.focus();
    }, 10);

    const handleKeyDown = (event) => {
      if (event.key === "Escape" && !busy) {
        onClose?.();
      }
    };

    window.addEventListener("keydown", handleKeyDown);
    return () => {
      window.clearTimeout(focusTimer);
      window.removeEventListener("keydown", handleKeyDown);
      if (previousFocusRef.current && typeof previousFocusRef.current.focus === "function") {
        previousFocusRef.current.focus();
      }
    };
  }, [busy, onClose, open]);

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
            onClick={onClose}
            disabled={busy}
            aria-label="Close drawer"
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
    <div
      className={`log-drawer-backdrop${fitViewport ? " is-centered" : ""}`}
      role="presentation"
      onClick={(e) => {
        if (e.target === e.currentTarget && !busy) {
          onClose?.();
        }
      }}
    >
      <div
        ref={drawerRef}
        className={`log-drawer size-${size}${fitViewport ? " fit-viewport" : ""}`}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        tabIndex={-1}
      >
        {isForm ? (
          <form
            id={formId}
            onSubmit={onSubmit}
            onKeyDown={onFormKeyDown}
            style={{ display: "flex", flexDirection: "column", height: "100%" }}
          >
            {content}
          </form>
        ) : (
          content
        )}
      </div>
    </div>
  );
}

export default FormDrawer;
