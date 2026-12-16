import React from "react";
import { FaDownload, FaFilePdf } from "react-icons/fa";
import StatusPill from "./StatusPill";

/**
 * Reusable Logistics DocCard with 30px icon tile, metadata, status pill, and Generate PDF button.
 */
function DocCard({
  title,
  subtitle,
  meta,
  status = "VERIFIED",
  icon = FaFilePdf,
  actionLabel = "Generate PDF",
  disabled = false,
  onAction,
}) {
  const IconComponent = icon;
  return (
    <article className="log-doc-card">
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "flex-start", gap: "10px" }}>
        <div style={{ display: "flex", alignItems: "center", gap: "10px", minWidth: 0 }}>
          <span className="log-icon-tile" aria-hidden="true">
            <IconComponent />
          </span>
          <div style={{ minWidth: 0 }}>
            <h3 style={{ margin: 0, fontSize: "14px", fontWeight: 700 }}>{title}</h3>
            {subtitle && (
              <div className="log-muted" style={{ fontSize: "12px" }}>
                {subtitle}
              </div>
            )}
          </div>
        </div>
        {status && <StatusPill status={status} size="sm" />}
      </div>

      {meta && (
        <div className="log-muted" style={{ fontSize: "12px" }}>
          {meta}
        </div>
      )}

      {typeof onAction === "function" && (
        <div style={{ display: "flex", justifyContent: "flex-end", marginTop: "4px" }}>
          <button
            type="button"
            className="log-btn log-btn-primary log-btn-sm"
            disabled={disabled}
            onClick={onAction}
          >
            <FaDownload /> {actionLabel}
          </button>
        </div>
      )}
    </article>
  );
}

export default DocCard;
