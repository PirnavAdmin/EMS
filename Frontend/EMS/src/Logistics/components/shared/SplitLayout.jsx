import React from "react";

/**
 * Reusable 3fr / 2fr SplitLayout collapsing to 1 column on viewports <= 1080px.
 */
function SplitLayout({ left, right, className = "" }) {
  return (
    <div className={`log-split-layout ${className}`.trim()}>
      <div style={{ minWidth: 0 }}>{left}</div>
      <div style={{ minWidth: 0 }}>{right}</div>
    </div>
  );
}

export default SplitLayout;
