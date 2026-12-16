import React from "react";
import "../../styles/logistics-tokens.css";
import "../../styles/logistics-shared.css";
import Sidebar from "./Sidebar";

/**
 * Shared Logistics AppShell wrapping HRMS Logistics screens.
 * Supports `embedded` mode (inside PeopleHRSync MainLayout) and `standalone` mode (with Logistics Sidebar).
 */
function AppShell({
  standalone = false,
  themeOverride = "auto",
  sidebarProps = {},
  mainId = "logistics-main-content",
  className = "",
  children,
}) {
  const themeAttr =
    themeOverride === "dark" || themeOverride === "light" ? themeOverride : undefined;

  return (
    <div
      className={`logistics-scope log-app-shell ${standalone ? "is-standalone" : ""} ${className}`.trim()}
      data-logistics-theme={themeAttr}
    >
      <a href={`#${mainId}`} className="log-skip-link">
        Skip to logistics content
      </a>

      {standalone && <Sidebar {...sidebarProps} />}

      <div id={mainId} className="log-app-shell-main" tabIndex={-1}>
        {children}
      </div>
    </div>
  );
}

export default AppShell;
