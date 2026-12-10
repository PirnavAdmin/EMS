import React, { useState } from "react";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import fleetService from "../services/fleetService";

function FuelLogsTab({ vehicleId, fuelLogs, perms, onReload }) {
  const [form, setForm] = useState({ fuelStation: "", quantityLiters: "", pricePerLiter: "", odometerKm: "", receiptReference: "" });
  const [saving, setSaving] = useState(false);

  const handleAddFuel = async (e) => {
    e.preventDefault();
    if (!form.quantityLiters || !form.odometerKm) {
      toastError("Quantity liters and odometer KM are required.");
      return;
    }
    setSaving(true);
    try {
      await fleetService.addFuelLog(vehicleId, {
        fuelStation: form.fuelStation,
        quantityLiters: Number(form.quantityLiters),
        pricePerLiter: Number(form.pricePerLiter || 0),
        odometerKm: Number(form.odometerKm),
        receiptReference: form.receiptReference,
      });
      toastSuccess("Fuel log added & mileage calculated.");
      setForm({ fuelStation: "", quantityLiters: "", pricePerLiter: "", odometerKm: "", receiptReference: "" });
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to log fuel.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div>
      {perms.canAdd && (
        <form onSubmit={handleAddFuel} className="logistics-grid-4" style={{ marginBottom: "16px", padding: "12px", background: "var(--bg-subtle, #f8fafc)", borderRadius: "10px" }}>
          <div className="logistics-field"><label>Odometer (KM) *</label><input required type="number" step="0.1" className="logistics-input" value={form.odometerKm} onChange={(e) => setForm({ ...form, odometerKm: e.target.value })} /></div>
          <div className="logistics-field"><label>Liters *</label><input required type="number" step="0.01" className="logistics-input" value={form.quantityLiters} onChange={(e) => setForm({ ...form, quantityLiters: e.target.value })} /></div>
          <div className="logistics-field"><label>Cost / Liter</label><input type="number" step="0.01" className="logistics-input" value={form.pricePerLiter} onChange={(e) => setForm({ ...form, pricePerLiter: e.target.value })} /></div>
          <div className="logistics-field"><label>Station / Receipt</label><input className="logistics-input" placeholder="Station or receipt #" value={form.fuelStation} onChange={(e) => setForm({ ...form, fuelStation: e.target.value })} /></div>
          <div style={{ gridColumn: "1 / -1", display: "flex", justifyContent: "flex-end" }}>
            <button type="submit" className="logistics-btn logistics-btn-primary logistics-btn-sm" disabled={saving}>{saving ? "Saving..." : "Log Fuel Fill"}</button>
          </div>
        </form>
      )}

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead>
            <tr><th>Date</th><th>Station</th><th>Prev Odo</th><th>New Odo</th><th>Dist (KM)</th><th>Liters</th><th>Mileage (km/L)</th><th>Total Cost</th></tr>
          </thead>
          <tbody>
            {fuelLogs.length === 0 ? (
              <tr><td colSpan={8}><EmptyState message="No fuel fills logged yet." /></td></tr>
            ) : (
              fuelLogs.map((f) => (
                <tr key={f.id}>
                  <td>{String(f.fuelDate).slice(0, 10)}</td>
                  <td>{f.fuelStation || f.receiptReference || "—"}</td>
                  <td>{f.previousOdometerKm}</td>
                  <td>{f.odometerKm}</td>
                  <td>{f.distanceCoveredKm}</td>
                  <td>{f.quantityLiters}</td>
                  <td><strong>{f.calculatedMileageKmPerL ?? "—"}</strong></td>
                  <td>{f.totalCost}</td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}

export default FuelLogsTab;
