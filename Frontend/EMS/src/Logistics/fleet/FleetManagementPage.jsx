import React, { useEffect, useMemo, useState } from "react";
import { FaEdit, FaEye, FaPlus, FaSearch, FaTrash, FaTruck } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { TableSkeleton } from "../../components/Skeletons";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import ConfirmActionModal from "../components/ConfirmActionModal";
import LogisticsShell from "../components/LogisticsShell";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import ExpiryAlertsBanner from "../compliance/ExpiryAlertsBanner";
import useLogisticsPermissions from "../hooks/useLogisticsPermissions";
import fleetService from "../services/fleetService";
import logisticsMastersService from "../services/logisticsMastersService";
import VehicleFormModal from "./VehicleFormModal";
import VehicleDetailDrawer from "./VehicleDetailDrawer";

const STATUS_FILTERS = ["ALL", "AVAILABLE", "ON_TRIP", "UNDER_MAINTENANCE", "BLOCKED", "INACTIVE"];

function FleetManagementPage() {
  const perms = useLogisticsPermissions(1003, "Fleet Management");
  const [vehicles, setVehicles] = useState([]);
  const [vehicleTypes, setVehicleTypes] = useState([]);
  const [locations, setLocations] = useState([]);
  const [statusFilter, setStatusFilter] = useState("ALL");
  const [search, setSearch] = useState("");
  const [loading, setLoading] = useState(true);

  const [formOpen, setFormOpen] = useState(false);
  const [editingVehicle, setEditingVehicle] = useState(null);
  const [drawerVehicle, setDrawerVehicle] = useState(null);
  const [deleteTarget, setDeleteTarget] = useState(null);
  const [deleting, setDeleting] = useState(false);

  const loadFleet = async () => {
    setLoading(true);
    try {
      const [vehList, vtList, locList] = await Promise.all([
        fleetService.getVehicles(statusFilter),
        logisticsMastersService.getVehicleTypes().catch(() => []),
        logisticsMastersService.getLocations().catch(() => []),
      ]);
      const list = Array.isArray(vehList) ? vehList : [];
      setVehicles(list);
      setVehicleTypes(vtList || []);
      setLocations(locList || []);
      if (drawerVehicle) {
        const refreshed = list.find((v) => v.id === drawerVehicle.id) || null;
        setDrawerVehicle(refreshed);
      }
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to load fleet vehicles.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadFleet();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [statusFilter]);

  const filteredVehicles = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return vehicles;
    return vehicles.filter((v) =>
      `${v.registrationNumber || ""} ${v.vehicleCode || ""} ${v.make || ""} ${v.model || ""}`.toLowerCase().includes(q)
    );
  }, [vehicles, search]);

  return (
    <LogisticsShell
      moduleId={1003}
      title="Fleet Management"
      subtitle="Manage vehicles, compliance documents, maintenance schedules, and fuel efficiency."
      icon={FaTruck}
      banner={<ExpiryAlertsBanner entityType="VEHICLE" compact canScan={perms.canEdit} onChanged={loadFleet} />}
      actions={
        perms.canAdd && (
          <button
            type="button"
            className="logistics-btn logistics-btn-primary"
            onClick={() => {
              setEditingVehicle(null);
              setFormOpen(true);
            }}
          >
            <FaPlus /> Add Vehicle
          </button>
        )
      }
    >
      <div className="logistics-card">
        <div className="logistics-toolbar">
          <div className="logistics-chip-group">
            {STATUS_FILTERS.map((st) => (
              <button
                key={st}
                type="button"
                className={`logistics-chip ${statusFilter === st ? "is-active" : ""}`}
                onClick={() => setStatusFilter(st)}
              >
                {st}
              </button>
            ))}
          </div>
          <div style={{ position: "relative" }}>
            <input
              className="logistics-input"
              style={{ width: "240px", paddingLeft: "30px" }}
              placeholder="Search reg #, code, make..."
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
            <FaSearch style={{ position: "absolute", left: "10px", top: "11px", color: "#94a3b8", fontSize: "12px" }} />
          </div>
        </div>

        {loading ? (
          <TableSkeleton rows={6} columns={7} />
        ) : (
          <div className="logistics-table-wrap">
            <table className="logistics-table">
              <thead>
                <tr>
                  <th>Reg #</th>
                  <th>Code</th>
                  <th>Vehicle Type</th>
                  <th>Make / Model</th>
                  <th>Odometer (KM)</th>
                  <th>Home Hub</th>
                  <th>Status</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                {filteredVehicles.length === 0 ? (
                  <tr><td colSpan={8}><EmptyState message="No vehicles match the selected filters." /></td></tr>
                ) : (
                  filteredVehicles.map((v) => (
                    <tr key={v.id} className={drawerVehicle?.id === v.id ? "is-selected" : ""}>
                      <td><strong>{v.registrationNumber}</strong></td>
                      <td>{v.vehicleCode}</td>
                      <td>{v.vehicleTypeName || "—"}</td>
                      <td>{`${v.make || ""} ${v.model || ""}`.trim() || "—"}</td>
                      <td>{v.odometerKm}</td>
                      <td>{v.homeLocationName || "—"}</td>
                      <td><LogisticsStatusBadge status={v.currentStatus} /></td>
                      <td>
                        <div style={{ display: "flex", gap: "6px" }}>
                          <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => setDrawerVehicle(v)} title="Inspect Details"><FaEye /> Details</button>
                          {perms.canEdit && (
                            <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => { setEditingVehicle(v); setFormOpen(true); }}><FaEdit /></button>
                          )}
                          {perms.canDelete && (
                            <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={() => setDeleteTarget(v)}><FaTrash /></button>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <VehicleFormModal
        open={formOpen}
        editing={editingVehicle}
        vehicleTypes={vehicleTypes}
        locations={locations}
        onClose={() => setFormOpen(false)}
        onSaved={loadFleet}
      />

      <VehicleDetailDrawer
        vehicle={drawerVehicle}
        perms={perms}
        onClose={() => setDrawerVehicle(null)}
        onReloadFleet={loadFleet}
      />

      <ConfirmActionModal
        open={Boolean(deleteTarget)}
        title="Delete Vehicle"
        message={`Soft-delete vehicle "${deleteTarget?.registrationNumber}"?`}
        confirmLabel="Delete"
        loading={deleting}
        onCancel={() => setDeleteTarget(null)}
        onConfirm={async () => {
          setDeleting(true);
          try {
            await fleetService.deleteVehicle(deleteTarget.id);
            toastSuccess("Vehicle deleted.");
            setDeleteTarget(null);
            await loadFleet();
          } catch (err) {
            toastError(err?.response?.data?.message || "Failed to delete vehicle.");
          } finally {
            setDeleting(false);
          }
        }}
      />
    </LogisticsShell>
  );
}

export default FleetManagementPage;
