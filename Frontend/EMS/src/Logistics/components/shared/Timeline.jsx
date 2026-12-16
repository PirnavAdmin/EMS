import React from "react";
import StatusPill from "./StatusPill";
import { resolveStatusTone } from "./statusToneMap";

/**
 * Vertical milestone / audit timeline using semantic status dots and card rows.
 */
function Timeline({ items = [], emptyText = "No timeline events recorded." }) {
  if (!items.length) {
    return (
      <div className="log-muted" style={{ fontSize: "13px", padding: "8px 0" }}>
        {emptyText}
      </div>
    );
  }

  return (
    <ol className="log-timeline">
      {items.map((item, idx) => {
        const tone = resolveStatusTone(item.status || "INFO", item.tone);
        return (
          <li key={item.id || `${item.title}-${idx}`} className="log-timeline-item">
            <span className={`log-timeline-dot tone-${tone}`} aria-hidden="true" />
            <div className="log-timeline-content">
              <div className="log-timeline-top">
                <div style={{ display: "flex", alignItems: "center", gap: "8px", flexWrap: "wrap" }}>
                  <strong style={{ fontSize: "13px" }}>{item.title}</strong>
                  {item.status && (
                    <StatusPill
                      status={item.status}
                      tone={item.tone}
                      label={item.statusLabel}
                      size="sm"
                    />
                  )}
                </div>
                {item.timestamp && (
                  <span className="log-muted" style={{ fontSize: "11.5px" }}>
                    {item.timestamp}
                  </span>
                )}
              </div>

              {(item.subtitle || item.actor || item.location) && (
                <div className="log-muted" style={{ fontSize: "12px", marginTop: "4px" }}>
                  {[item.subtitle, item.location, item.actor].filter(Boolean).join(" · ")}
                </div>
              )}

              {item.notes && (
                <div style={{ fontSize: "12.5px", marginTop: "6px" }}>{item.notes}</div>
              )}
            </div>
          </li>
        );
      })}
    </ol>
  );
}

export default Timeline;

