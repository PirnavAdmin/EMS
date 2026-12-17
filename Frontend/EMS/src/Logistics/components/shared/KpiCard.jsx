import React from "react";

/**
 * KPI metric card with semantic tone, skeleton state, and optional interactive filter click.
 */
function KpiCard({
  label,
  value,
  hint,
  icon = null,
  tone = "accent",
  loading = false,
  active = false,
  onClick,
}) {
  const Tag = typeof onClick === "function" ? "button" : "div";
  const IconComponent = icon;

  return (
    <Tag
      type={typeof onClick === "function" ? "button" : undefined}
      className={`log-kpi-card ${active ? "is-active" : ""}`.trim()}
      onClick={onClick}
      aria-pressed={typeof onClick === "function" ? active : undefined}
    >
      <div style={{ minWidth: 0, flex: 1 }}>
        <div className="log-kpi-label">{label}</div>
        {loading ? (
          <div className="log-skeleton" style={{ height: "28px", width: "68%", marginTop: "8px" }} />
        ) : (
          <div className="log-kpi-value">{value}</div>
        )}
        {hint && (
          <div className="log-kpi-hint">
            {loading ? (
              <div className="log-skeleton" style={{ height: "12px", width: "80%" }} />
            ) : (
              hint
            )}
          </div>
        )}
      </div>

      {IconComponent && (
        <span className={`log-kpi-icon tone-${tone}`} aria-hidden="true">
          <IconComponent />
        </span>
      )}
    </Tag>
  );
}

export default KpiCard;
