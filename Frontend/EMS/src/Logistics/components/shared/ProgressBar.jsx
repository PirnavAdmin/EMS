import React from "react";

/**
 * Accessible horizontal ProgressBar using --log-* semantic tokens.
 */
function ProgressBar({
  value = 0,
  max = 100,
  label = "",
  rightLabel = "",
  tone = "accent",
}) {
  const safeMax = Math.max(1, Number(max || 100));
  const pct = Math.max(0, Math.min(100, Math.round((Number(value || 0) / safeMax) * 100)));

  return (
    <div className="log-progress-wrap">
      {(label || rightLabel) && (
        <div className="log-progress-header">
          <span>{label}</span>
          <span className="log-muted">{rightLabel || `${pct}%`}</span>
        </div>
      )}
      <div
        className="log-progress-track"
        role="progressbar"
        aria-label={label || "Progress"}
        aria-valuenow={pct}
        aria-valuemin={0}
        aria-valuemax={100}
      >
        <div className={`log-progress-bar tone-${tone}`} style={{ width: `${pct}%` }} />
      </div>
    </div>
  );
}

export default ProgressBar;
