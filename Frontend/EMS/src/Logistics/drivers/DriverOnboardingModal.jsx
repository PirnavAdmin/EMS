import React, { useState } from "react";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import driverService from "../services/driverService";

const EMPTY_ONBOARD = {
  employeeId: "",
  driverCode: "",
  homeLocationId: "",
  bloodGroup: "",
  emergencyContactName: "",
  emergencyContactPhone: "",
  experienceYears: 2,
  isHazmatCertified: false,
  notes: "",
  isActive: true,
};

function DriverOnboardingModal({ open, eligibleEmployees, locations, onClose, onSaved }) {
  const [form, setForm] = useState(EMPTY_ONBOARD);
  const [saving, setSaving] = useState(false);

  if (!open) return null;

  const handleSubmit = async (e) => {
    e.preventDefault();
    if (!form.employeeId) {
      toastError("Please select an active employee.");
      return;
    }
    setSaving(true);
    try {
      await driverService.createDriver({
        ...form,
        homeLocationId: form.homeLocationId === "" ? null : Number(form.homeLocationId),
        experienceYears: form.experienceYears === "" ? null : Number(form.experienceYears),
      });
      toastSuccess("Employee onboarded as Logistics driver.");
      setForm(EMPTY_ONBOARD);
      onSaved?.();
      onClose();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to onboard driver.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="logistics-modal-backdrop" role="dialog" aria-modal="true">
      <form onSubmit={handleSubmit} className="logistics-modal">
        <div className="logistics-modal-header">
          <h3 className="logistics-card-title">Onboard Active Employee as Driver</h3>
          <button type="button" className="logistics-btn logistics-btn-sm" onClick={onClose}>Close</button>
        </div>
        <div className="logistics-modal-body">
          <div className="logistics-grid-2">
            <div className="logistics-field">
              <label>Employee * (Logistics dept prioritized)</label>
              <select required className="logistics-select" value={form.employeeId} onChange={(e) => setForm({ ...form, employeeId: e.target.value })}>
                <option value="">-- Select Eligible Employee --</option>
                {eligibleEmployees.map((emp) => (
                  <option key={emp.employeeId} value={emp.employeeId}>
                    {emp.isLogisticsDepartment ? "[Logistics] " : ""}{emp.name} ({emp.employeeId}) · {emp.roleName}
                  </option>
                ))}
              </select>
            </div>
            <div className="logistics-field"><label>Driver Code / Badge (blank = auto DRV)</label><input className="logistics-input" value={form.driverCode} onChange={(e) => setForm({ ...form, driverCode: e.target.value })} /></div>
            <div className="logistics-field">
              <label>Home Location</label>
              <select className="logistics-select" value={form.homeLocationId} onChange={(e) => setForm({ ...form, homeLocationId: e.target.value })}>
                <option value="">-- None --</option>
                {locations.map((l) => <option key={l.id} value={l.id}>{l.locationName}</option>)}
              </select>
            </div>
            <div className="logistics-field"><label>Blood Group</label><input className="logistics-input" placeholder="e.g. O+" value={form.bloodGroup} onChange={(e) => setForm({ ...form, bloodGroup: e.target.value })} /></div>
            <div className="logistics-field"><label>Emergency Contact Name</label><input className="logistics-input" value={form.emergencyContactName} onChange={(e) => setForm({ ...form, emergencyContactName: e.target.value })} /></div>
            <div className="logistics-field"><label>Emergency Contact Phone</label><input className="logistics-input" value={form.emergencyContactPhone} onChange={(e) => setForm({ ...form, emergencyContactPhone: e.target.value })} /></div>
            <div className="logistics-field"><label>Experience (Years)</label><input type="number" min={0} className="logistics-input" value={form.experienceYears} onChange={(e) => setForm({ ...form, experienceYears: e.target.value })} /></div>
            <div className="logistics-field" style={{ justifyContent: "flex-end" }}>
              <label className="logistics-checkbox-row"><input type="checkbox" checked={form.isHazmatCertified} onChange={(e) => setForm({ ...form, isHazmatCertified: e.target.checked })} /> Hazmat Certified</label>
            </div>
          </div>
        </div>
        <div className="logistics-modal-footer">
          <button type="button" className="logistics-btn" onClick={onClose}>Cancel</button>
          <button type="submit" className="logistics-btn logistics-btn-primary" disabled={saving}>{saving ? "Onboarding..." : "Create Driver Profile"}</button>
        </div>
      </form>
    </div>
  );
}

export default DriverOnboardingModal;
