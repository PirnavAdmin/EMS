import React, { useState } from "react";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import driverService from "../services/driverService";

function formatDuration(totalMinutes) {
  if (totalMinutes == null) return "—";
  const hrs = Math.floor(totalMinutes / 60);
  const mins = totalMinutes % 60;
  return `${hrs}h ${mins}m (${totalMinutes}m)`;
}

function DriverDutyLogsTab({ driverProfileId, dutyLogs, vehicles, perms, onReload }) {
  const [form, setForm] = useState({ vehicleId: "", shiftType: "DRIVE", notes: "" });
  const [saving, setSaving] = useState(false);

  const handleStart = async (e) => {
    e.preventDefault();
    setSaving(true);
    try {
      await driverService.startDuty(driverProfileId, {
        vehicleId: form.vehicleId === "" ? null : Number(form.vehicleId),
        shiftType: form.shiftType,
        notes: form.notes,
      });
      toastSuccess("Duty log started.");
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to start duty.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div>
      {perms.canAdd && (
        <form onSubmit={handleStart} className="logistics-grid-4" style={{ marginBottom: "16px", padding: "12px", background: "var(--bg-subtle, #f8fafc)", borderRadius: "10px", alignItems: "end" }}>
          <div className="logistics-field">
            <label>Vehicle (Optional)</label>
            <select className="logistics-select" value={form.vehicleId} onChange={(e) => setForm({ ...form, vehicleId: e.target.value })}>
              <option value="">-- Any / None --</option>
              {vehicles.map((v) => <option key={v.id} value={v.id}>{v.registrationNumber}</option>)}
            </select>
          </div>
          <div className="logistics-field">
            <label>Duty Activity</label>
            <select className="logistics-select" value={form.shiftType} onChange={(e) => setForm({ ...form, shiftType: e.target.value })}>
              <option value="DRIVE">DRIVE</option>
              <option value="REST">REST</option>
              <option value="STANDBY">STANDBY</option>
              <option value="LOADING">LOADING</option>
            </select>
          </div>
          <div className="logistics-field"><label>Notes</label><input className="logistics-input" value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} /></div>
          <button type="submit" className="logistics-btn logistics-btn-primary logistics-btn-sm" disabled={saving}>{saving ? "Starting..." : "Start Duty"}</button>
        </form>
      )}

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead><tr><th>Activity</th><th>Vehicle</th><th>Started</th><th>Ended</th><th>Duration</th><th>Status</th><th>Action</th></tr></thead>
          <tbody>
            {dutyLogs.length === 0 ? (
              <tr><td colSpan={7}><EmptyState message="No duty logs recorded." /></td></tr>
            ) : (
              dutyLogs.map((dl) => (
                <tr key={dl.id}>
                  <td><strong>{dl.shiftType}</strong></td>
                  <td>{dl.vehicleRegistrationNumber || "—"}</td>
                  <td>{new Date(dl.dutyStartAt).toLocaleString()}</td>
                  <td>{dl.dutyEndAt ? new Date(dl.dutyEndAt).toLocaleString() : "Active"}</td>
                  <td>{formatDuration(dl.totalMinutes)}</td>
                  <td><LogisticsStatusBadge status={dl.status} /></td>
                  <td>
                    {perms.canEdit && dl.status === "OPEN" && (
                      <button
                        type="button"
                        className="logistics-btn logistics-btn-sm logistics-btn-success"
                        onClick={async () => {
                          try {
                            await driverService.endDuty(dl.id, {});
                            toastSuccess("Duty log ended.");
                            await onReload();
                          } catch (err) {
                            toastError(err?.response?.data?.message || "Failed to end duty.");
                          }
                        }}
                      >
                        End Duty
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

export default DriverDutyLogsTab;
