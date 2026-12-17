import React from "react";
import { FaTruck } from "react-icons/fa";
import { AppShell, ErrorBoundary, LogisticsModuleHeader } from "./components/shared";

/**
 * Fallback workspace wrapper for Logistics modules not yet expanded with dedicated panels,
 * preserving the slim PageHeader card inside AppShell and ErrorBoundary.
 */
function LogisticsModulePage({
  moduleId,
  moduleName,
  description = "Suite-isolated Logistics workspace ready for operations.",
  icon = FaTruck,
  children = null,
}) {
  return (
    <ErrorBoundary moduleName={moduleName}>
      <AppShell>
        <LogisticsModuleHeader
          moduleId={moduleId}
          moduleName={moduleName}
          description={description}
          icon={icon}
        />
        {children}
      </AppShell>
    </ErrorBoundary>
  );
}

export default LogisticsModulePage;
