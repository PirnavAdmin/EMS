import React from "react";
import {
  FaCheckCircle,
  FaExclamationCircle,
  FaExclamationTriangle,
  FaInfoCircle,
  FaTimes,
} from "react-icons/fa";

const VARIANT_ICON = {
  ok: FaCheckCircle,
  warn: FaExclamationTriangle,
  bad: FaExclamationCircle,
  accent: FaInfoCircle,
};

/**
 * Inline status / toast notification banner using --log-* semantic tokens.
 * For floating global notifications, use `logisticsToast` from `./toastAdapter`.
 */
function Toast({
  variant = "accent",
  title,
  message,
  action = null,
  onDismiss,
}) {
  if (!message && !title) return null;
  const Icon = VARIANT_ICON[variant] || FaInfoCircle;

  return (
    <div
      className={`log-toast-banner tone-${variant}`}
      role={variant === "bad" ? "alert" : "status"}
    >
      <div style={{ display: "flex", alignItems: "flex-start", gap: "10px", minWidth: 0, flex: 1 }}>
        <Icon style={{ marginTop: "2px", flexShrink: 0 }} aria-hidden="true" />
        <div style={{ minWidth: 0 }}>
          {title && <div style={{ fontWeight: 700, fontSize: "13px" }}>{title}</div>}
          {message && <div style={{ fontSize: "13px", opacity: 0.94 }}>{message}</div>}
        </div>
      </div>

      <div style={{ display: "flex", alignItems: "center", gap: "8px" }}>
        {action}
        {typeof onDismiss === "function" && (
          <button
            type="button"
            className="log-btn log-btn-ghost log-btn-sm"
            onClick={onDismiss}
            aria-label="Dismiss notification"
          >
            <FaTimes />
          </button>
        )}
      </div>
    </div>
  );
}

export default Toast;
