import React, { useState } from "react";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import driverService from "../services/driverService";

function DriverAssignmentsTab({ driverProfileId, assignments, vehicles, perms, onReload }) {
  const [form, setForm] = useState({ vehicleId: "", isPrimary: true, assignedFrom: new Date().toISOString().slice(0, 10), notes: "" });
  const [saving, setSaving] = useState(false);

  const handleAssign = async (e) => {
    e.preventDefault();
    if (!form.vehicleId) {
      toastError("Select a vehicle.");
      return;
    }
    setSaving(true);
    try {
      await driverService.assignVehicle(driverProfileId, {
        vehicleId: Number(form.vehicleId),
        isPrimary: form.isPrimary,
        assignedFrom: form.assignedFrom || null,
        notes: form.notes,
      });
      toastSuccess("Vehicle assigned to driver.");
      setForm({ vehicleId: "", isPrimary: true, assignedFrom: new Date().toISOString().slice(0, 10), notes: "" });
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to assign vehicle.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div>
      {perms.canAssign && (
        <form onSubmit={handleAssign} className="logistics-grid-4" style={{ marginBottom: "16px", padding: "12px", background: "var(--bg-subtle, #f8fafc)", borderRadius: "10px", alignItems: "end" }}>
          <div className="logistics-field">
            <label>Vehicle *</label>
            <select required className="logistics-select" value={form.vehicleId} onChange={(e) => setForm({ ...form, vehicleId: e.target.value })}>
              <option value="">-- Select Vehicle --</option>
              {vehicles.map((v) => <option key={v.id} value={v.id}>{v.registrationNumber} ({v.currentStatus})</option>)}
            </select>
          </div>
          <div className="logistics-field"><label>Assigned From</label><input type="date" className="logistics-input" value={form.assignedFrom} onChange={(e) => setForm({ ...form, assignedFrom: e.target.value })} /></div>
          <label className="logistics-checkbox-row"><input type="checkbox" checked={form.isPrimary} onChange={(e) => setForm({ ...form, isPrimary: e.target.checked })} /> Primary Driver</label>
          <button type="submit" className="logistics-btn logistics-btn-primary logistics-btn-sm" disabled={saving}>{saving ? "Assigning..." : "Assign Vehicle"}</button>
        </form>
      )}

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead><tr><th>Vehicle</th><th>Role</th><th>From</th><th>To</th><th>Status</th><th>Action</th></tr></thead>
          <tbody>
            {assignments.length === 0 ? (
              <tr><td colSpan={6}><EmptyState message="No vehicle assignments yet." /></td></tr>
            ) : (
              assignments.map((a) => (
                <tr key={a.id}>
                  <td><strong>{a.vehicleRegistrationNumber || a.vehicleId}</strong></td>
                  <td>{a.isPrimary ? "Primary" : "Secondary"}</td>
                  <td>{new Date(a.assignedFrom).toLocaleDateString()}</td>
                  <td>{a.assignedTo ? new Date(a.assignedTo).toLocaleDateString() : "Active"}</td>
                  <td><LogisticsStatusBadge status={a.status} /></td>
                  <td>
                    {perms.canAssign && a.status === "ACTIVE" && (
                      <button
                        type="button"
                        className="logistics-btn logistics-btn-sm"
                        onClick={async () => {
                          try {
                            await driverService.releaseAssignment(a.id);
                            toastSuccess("Vehicle assignment ended.");
                            await onReload();
                          } catch (err) {
                            toastError(err?.response?.data?.message || "Failed to end assignment.");
                          }
                        }}
                      >
                        End Assignment
                      </button>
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

export default DriverAssignmentsTab;
