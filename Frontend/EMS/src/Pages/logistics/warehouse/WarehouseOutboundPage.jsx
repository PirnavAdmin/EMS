import React from "react";
import { Link } from "react-router-dom";
import { FaBoxes, FaWarehouse } from "react-icons/fa";
import {
  AppShell,
  EmptyState,
  ErrorBoundary,
  LogisticsModuleHeader,
  StepFlow,
} from "../../../Logistics/components/shared";

/**
 * Warehouse Management · Step 2 Placeholder (/logistics/warehouse/outbound, Module #1009 / #1010).
 */
function WarehouseOutboundPage() {
  return (
    <ErrorBoundary moduleName="Warehouse Management">
      <AppShell>
        <LogisticsModuleHeader
          showHeader={false}
          moduleId={1009}
          moduleName="Warehouse Management"
          defaultCategory="Warehouse & Inventory"
          description="Outbound pick lists, barcode/QR packing, outward gate pass issuance, and inventory cycle counts."
          icon={FaWarehouse}
        />

        <StepFlow flowId="warehouse" currentStepKey="outbound" />

        <section className="log-card" aria-label="Outbound and inventory placeholder">
          <EmptyState
            icon={FaBoxes}
            title="Outbound and inventory workspace ready"
            message="Step 2 (/logistics/warehouse/outbound) route and navigation are active inside the shared Warehouse step bar."
          />
          <div style={{ display: "flex", justifyContent: "center", paddingBottom: "8px" }}>
            <Link to="/logistics/warehouse/inbound" className="log-btn log-btn-primary">
              Return to Warehouse and inbound
            </Link>
          </div>
        </section>
      </AppShell>
    </ErrorBoundary>
  );
}

export default WarehouseOutboundPage;

