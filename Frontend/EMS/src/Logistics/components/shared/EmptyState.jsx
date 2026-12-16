import React from "react";
import { FaExclamationTriangle, FaInbox } from "react-icons/fa";

/**
 * Shared Empty / Error State panel with optional permission-gated action.
 */
function EmptyState({
  icon,
  title,
  message = "No records available.",
  actionLabel,
  onAction,
  canAction = true,
  variant = "default",
}) {
  const Icon = icon || (variant === "error" ? FaExclamationTriangle : FaInbox);
  const resolvedTitle =
    title || (variant === "error" ? "Unable to load data" : "Nothing here yet");

  return (
    <div
      className={`log-empty-state ${variant === "compact" ? "is-compact" : ""} ${variant === "error" ? "is-error" : ""}`.trim()}
      role={variant === "error" ? "alert" : "status"}
    >
      <div className="log-empty-icon" aria-hidden="true">
        <Icon />
      </div>
      <h3 className="log-empty-title">{resolvedTitle}</h3>
      <p className="log-empty-message">{message}</p>
      {actionLabel && typeof onAction === "function" && canAction && (
        <button
          type="button"
          className={`log-btn ${variant === "error" ? "log-btn-bad" : "log-btn-primary"}`}
          onClick={onAction}
        >
          {actionLabel}
        </button>
      )}
    </div>
  );
}

export default EmptyState;
