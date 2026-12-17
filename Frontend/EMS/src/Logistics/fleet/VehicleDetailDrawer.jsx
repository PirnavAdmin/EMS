import React, { useEffect, useState } from "react";
import { FaFileAlt, FaGasPump, FaTools, FaTruck } from "react-icons/fa";
import { TableSkeleton } from "../../components/Skeletons";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsTabs from "../components/LogisticsTabs";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import ConfirmActionModal from "../components/ConfirmActionModal";
import useModalBehavior from "../hooks/useModalBehavior";
import fleetService from "../services/fleetService";
import VehicleDocumentsTab from "./VehicleDocumentsTab";
import VehicleMaintenanceTab from "./VehicleMaintenanceTab";
import FuelLogsTab from "./FuelLogsTab";

function VehicleDetailDrawer({ vehicle, perms, onClose, onReloadFleet }) {
  const [tab, setTab] = useState("overview");
  const [loading, setLoading] = useState(false);
  const [documents, setDocuments] = useState([]);
  const [maintenance, setMaintenance] = useState([]);
  const [fuelLogs, setFuelLogs] = useState([]);
  const [nextStatus, setNextStatus] = useState("AVAILABLE");
  const [statusReason, setStatusReason] = useState("");
  const [updatingStatus, setUpdatingStatus] = useState(false);

  const {
    backdropProps,
    containerProps,
    requestClose,
    showDiscardConfirm,
    confirmDiscard,
    cancelDiscard,
  } = useModalBehavior({
    open: Boolean(vehicle),
    busy: updatingStatus,
    trackFormDirty: true,
    onClose,
  });

  const loadDetails = async () => {
    if (!vehicle?.id) return;
    setLoading(true);
    try {
      const [docs, maint, fuel] = await Promise.all([
        fleetService.getDocuments(vehicle.id),
        fleetService.getMaintenance(vehicle.id),
        fleetService.getFuelLogs(vehicle.id),
      ]);
      setDocuments(docs || []);
      setMaintenance(maint || []);
      setFuelLogs(fuel || []);
    } catch {
      setDocuments([]);
      setMaintenance([]);
      setFuelLogs([]);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (vehicle?.id) {
      setNextStatus(vehicle.currentStatus || "AVAILABLE");
      setStatusReason(vehicle.statusReason || "");
      loadDetails();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [vehicle?.id]);

  if (!vehicle) return null;

  const handleStatusUpdate = async (e) => {
    e.preventDefault();
    setUpdatingStatus(true);
    try {
      await fleetService.updateVehicleStatus(vehicle.id, { currentStatus: nextStatus, reason: statusReason });
      toastSuccess("Vehicle operational status updated.");
      await onReloadFleet?.();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to update vehicle status.");
    } finally {
      setUpdatingStatus(false);
    }
  };

  const tabs = [
    { key: "overview", label: "Overview & Status", icon: FaTruck },
    { key: "documents", label: "Documents", icon: FaFileAlt, count: documents.length },
    { key: "maintenance", label: "Maintenance", icon: FaTools, count: maintenance.length },
    { key: "fuel", label: "Fuel Logs", icon: FaGasPump, count: fuelLogs.length },
  ];

  return (
    <>
      <div className="logistics-drawer-backdrop" role="presentation" {...backdropProps}>
        <div {...containerProps} className="logistics-drawer" role="dialog" aria-modal="true">
          <div className="logistics-modal-header">
            <div>
              <h2 className="logistics-card-title">{vehicle.registrationNumber} ({vehicle.vehicleCode})</h2>
              <div style={{ fontSize: "12.5px", color: "#64748b" }}>
                {vehicle.vehicleTypeName || "Fleet Unit"} · {vehicle.make} {vehicle.model} · Odometer: {vehicle.odometerKm} km
              </div>
            </div>
            <div style={{ display: "flex", gap: "8px", alignItems: "center" }}>
              <LogisticsStatusBadge status={vehicle.currentStatus} />
              <button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose}>Close</button>
            </div>
          </div>

          <div className="logistics-modal-body">
            <LogisticsTabs tabs={tabs} activeTab={tab} onChange={setTab} />

            {loading ? (
              <TableSkeleton rows={4} columns={4} />
            ) : (
          <>
            {tab === "overview" && (
              <div style={{ display: "flex", flexDirection: "column", gap: "18px" }}>
                <div className="logistics-grid-3">
                  <div><strong>Ownership:</strong><div>{vehicle.ownershipType}</div></div>
                  <div><strong>Fuel Type:</strong><div>{vehicle.fuelType}</div></div>
                  <div><strong>Home Hub:</strong><div>{vehicle.homeLocationName || "—"}</div></div>
                  <div><strong>VIN / Chassis:</strong><div>{vehicle.vinChassisNumber || "—"}</div></div>
                  <div><strong>Engine #:</strong><div>{vehicle.engineNumber || "—"}</div></div>
                  <div><strong>Model Year:</strong><div>{vehicle.modelYear || "—"}</div></div>
                </div>

                {perms.canEdit && (
                  <form onSubmit={handleStatusUpdate} style={{ padding: "14px", background: "var(--bg-subtle, #f8fafc)", borderRadius: "10px" }}>
                    <h4 style={{ margin: "0 0 10px" }}>Change Operational Status</h4>
                    <div className="logistics-grid-3" style={{ alignItems: "end" }}>
                      <div className="logistics-field">
                        <label>Status</label>
                        <select className="logistics-select" value={nextStatus} onChange={(e) => setNextStatus(e.target.value)}>
                          <option value="AVAILABLE">AVAILABLE</option>
                          <option value="ON_TRIP">ON_TRIP</option>
                          <option value="UNDER_MAINTENANCE">UNDER_MAINTENANCE</option>
                          <option value="BLOCKED">BLOCKED</option>
                          <option value="INACTIVE">INACTIVE</option>
                        </select>
                      </div>
                      <div className="logistics-field"><label>Reason</label><input className="logistics-input" value={statusReason} onChange={(e) => setStatusReason(e.target.value)} /></div>
                      <button type="submit" className="logistics-btn logistics-btn-primary" disabled={updatingStatus}>{updatingStatus ? "Updating..." : "Update Status"}</button>
                    </div>
                  </form>
                )}
              </div>
            )}

            {tab === "documents" && (
              <VehicleDocumentsTab
                vehicleId={vehicle.id}
                documents={documents}
                perms={perms}
                onReload={loadDetails}
              />
            )}

            {tab === "maintenance" && (
              <VehicleMaintenanceTab
                vehicleId={vehicle.id}
                maintenance={maintenance}
                perms={perms}
                onReload={async () => {
                  await Promise.all([loadDetails(), onReloadFleet?.()]);
                }}
              />
            )}

            {tab === "fuel" && (
              <FuelLogsTab
                vehicleId={vehicle.id}
                fuelLogs={fuelLogs}
                perms={perms}
                onReload={async () => {
                  await Promise.all([loadDetails(), onReloadFleet?.()]);
                }}
              />
            )}
          </>
        )}
        </div>
      </div>
    </div>

    <ConfirmActionModal
      open={showDiscardConfirm}
      title="Discard unsaved changes?"
      message="You have unsaved edits in this vehicle panel. Closing now will discard them."
      confirmLabel="Discard Changes"
      onConfirm={confirmDiscard}
      onCancel={cancelDiscard}
    />
  </>
  );
}

export default VehicleDetailDrawer;
