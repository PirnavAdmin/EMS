import React from "react";
import { formatStatusLabel, resolveStatusTone } from "./statusToneMap";

/**
 * Semantic pill status badge powered strictly by --log-* tokens.
 */
function StatusPill({ status, label, tone, dot = true, size = "md" }) {
  const resolvedTone = resolveStatusTone(status, tone);
  const text = formatStatusLabel(status, label);

  return (
    <span className={`log-pill tone-${resolvedTone} size-${size}`}>
      {dot && <span className="log-pill-dot" aria-hidden="true" />}
      <span>{text}</span>
    </span>
  );
}

export default StatusPill;
