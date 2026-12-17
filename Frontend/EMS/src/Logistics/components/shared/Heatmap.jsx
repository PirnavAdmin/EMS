import React from "react";
import EmptyState from "./EmptyState";

function resolveTone(percent) {
  if (percent > 90) return "bad";
  if (percent > 70) return "warn";
  return "accent";
}

/**
 * Reusable capacity Heatmap grid using semantic token fills (zero hard-coded colors).
 */
function Heatmap({
  cells = [],
  selectedId = null,
  onSelectCell,
  emptyMessage = "No bins available for selected rack.",
  ariaLabel = "Capacity heatmap",
}) {
  if (!Array.isArray(cells) || cells.length === 0) {
    return <EmptyState variant="compact" title="Empty" message={emptyMessage} />;
  }

  return (
    <div className="log-heatmap-grid" role="list" aria-label={ariaLabel}>
      {cells.map((cell) => {
        const pct = Math.max(0, Math.min(100, Math.round(Number(cell.percent || 0))));
        const tone = cell.tone || resolveTone(pct);
        const isSelected = selectedId != null && selectedId === cell.id;

        return (
          <button
            key={cell.id}
            type="button"
            className={`log-heatmap-cell tone-${tone} ${isSelected ? "is-selected" : ""}`.trim()}
            onClick={() => onSelectCell?.(cell)}
            aria-pressed={isSelected}
          >
            <div style={{ display: "flex", justifyContent: "space-between", width: "100%" }}>
              <strong>{cell.label}</strong>
              <span>{pct}%</span>
            </div>
            {cell.sublabel && (
              <div className="log-muted" style={{ fontSize: "11.5px" }}>
                {cell.sublabel}
              </div>
            )}
            {cell.meta && (
              <div className="log-muted" style={{ fontSize: "11px" }}>
                {cell.meta}
              </div>
            )}
          </button>
        );
      })}
    </div>
  );
}

export default Heatmap;
