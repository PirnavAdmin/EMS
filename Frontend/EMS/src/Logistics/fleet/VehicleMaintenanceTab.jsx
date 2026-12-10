import React, { useState } from "react";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import fleetService from "../services/fleetService";

function VehicleMaintenanceTab({ vehicleId, maintenance, perms, onReload }) {
  const [form, setForm] = useState({
    maintenanceType: "PREVENTIVE",
    serviceProvider: "",
    description: "",
    estimatedCost: "",
    nextServiceDueDate: "",
    nextServiceDueOdometerKm: "",
    startImmediately: true,
  });
  const [saving, setSaving] = useState(false);

  const handleCreate = async (e) => {
    e.preventDefault();
    if (!form.description.trim()) {
      toastError("Maintenance description is required.");
      return;
    }
    setSaving(true);
    try {
      await fleetService.startMaintenance(vehicleId, {
        ...form,
        estimatedCost: form.estimatedCost === "" ? null : Number(form.estimatedCost),
        nextServiceDueDate: form.nextServiceDueDate || null,
        nextServiceDueOdometerKm: form.nextServiceDueOdometerKm === "" ? null : Number(form.nextServiceDueOdometerKm),
      });
      toastSuccess("Maintenance logged.");
      setForm({ maintenanceType: "PREVENTIVE", serviceProvider: "", description: "", estimatedCost: "", nextServiceDueDate: "", nextServiceDueOdometerKm: "", startImmediately: true });
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to log maintenance.");
    } finally {
      setSaving(false);
    }
  };

  const handleStatusChange = async (id, status) => {
    try {
      await fleetService.updateMaintenanceStatus(id, { status });
      toastSuccess(`Maintenance marked ${status}.`);
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to update maintenance status.");
    }
  };

  return (
    <div>
      {perms.canAdd && (
        <form onSubmit={handleCreate} className="logistics-grid-3" style={{ marginBottom: "16px", padding: "12px", background: "var(--bg-subtle, #f8fafc)", borderRadius: "10px" }}>
          <div className="logistics-field">
            <label>Type</label>
            <select className="logistics-select" value={form.maintenanceType} onChange={(e) => setForm({ ...form, maintenanceType: e.target.value })}>
              <option value="PREVENTIVE">PREVENTIVE</option>
              <option value="BREAKDOWN">BREAKDOWN</option>
              <option value="TYRE">TYRE</option>
              <option value="SERVICE">SERVICE</option>
              <option value="REPAIR">REPAIR</option>
            </select>
          </div>
          <div className="logistics-field"><label>Description *</label><input required className="logistics-input" value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} /></div>
          <div className="logistics-field"><label>Service Provider</label><input className="logistics-input" value={form.serviceProvider} onChange={(e) => setForm({ ...form, serviceProvider: e.target.value })} /></div>
          <div className="logistics-field"><label>Next Service Due Date</label><input type="date" className="logistics-input" value={form.nextServiceDueDate} onChange={(e) => setForm({ ...form, nextServiceDueDate: e.target.value })} /></div>
          <div className="logistics-field"><label>Next Service Due KM</label><input type="number" className="logistics-input" value={form.nextServiceDueOdometerKm} onChange={(e) => setForm({ ...form, nextServiceDueOdometerKm: e.target.value })} /></div>
          <div className="logistics-field" style={{ justifyContent: "space-between" }}>
            <label className="logistics-checkbox-row"><input type="checkbox" checked={form.startImmediately} onChange={(e) => setForm({ ...form, startImmediately: e.target.checked })} /> Start Immediately</label>
            <button type="submit" className="logistics-btn logistics-btn-primary logistics-btn-sm" disabled={saving}>{saving ? "Saving..." : "Schedule / Log"}</button>
          </div>
        </form>
      )}

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead>
            <tr><th>Code</th><th>Type</th><th>Description</th><th>Next Due</th><th>Status</th><th>Actions</th></tr>
          </thead>
          <tbody>
            {maintenance.length === 0 ? (
              <tr><td colSpan={6}><EmptyState message="No maintenance records for this vehicle." /></td></tr>
            ) : (
              maintenance.map((m) => (
                <tr key={m.id}>
                  <td><strong>{m.maintenanceCode || `#${m.id}`}</strong></td>
                  <td>{m.maintenanceType}</td>
                  <td>{m.description}</td>
                  <td style={{ fontSize: "12px" }}>{m.nextServiceDueDate ? String(m.nextServiceDueDate).slice(0, 10) : "—"} {m.nextServiceDueOdometerKm ? `/ ${m.nextServiceDueOdometerKm} km` : ""}</td>
                  <td><LogisticsStatusBadge status={m.status} /></td>
                  <td>
                    {perms.canEdit && m.status !== "COMPLETED" && m.status !== "CANCELLED" && (
                      <div style={{ display: "flex", gap: "6px" }}>
                        {m.status === "SCHEDULED" && (
                          <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => handleStatusChange(m.id, "IN_PROGRESS")}>Start</button>
                        )}
                        <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-success" onClick={() => handleStatusChange(m.id, "COMPLETED")}>Complete</button>
                        <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={() => handleStatusChange(m.id, "CANCELLED")}>Cancel</button>
                      </div>
                    )}
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}

export default VehicleMaintenanceTab;
