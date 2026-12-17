import React, { useState } from "react";
import { FaCrosshairs, FaEdit, FaPlus, FaTrash } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import ConfirmActionModal from "../components/ConfirmActionModal";
import LogisticsModal from "../components/LogisticsModal";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import logisticsMastersService from "../services/logisticsMastersService";

const EMPTY_LOC = {
  locationCode: "",
  locationName: "",
  locationType: "HUB",
  branchId: "",
  addressLine1: "",
  city: "",
  state: "",
  postalCode: "",
  country: "India",
  latitude: "",
  longitude: "",
  geofenceRadiusMeters: 250,
  contactPerson: "",
  contactPhone: "",
  isActive: true,
};

function LocationsTab({ items, branches, perms, onReload }) {
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState(null);
  const [form, setForm] = useState(EMPTY_LOC);
  const [saving, setSaving] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState(null);

  const [geoModal, setGeoModal] = useState(null);
  const [probeCoords, setProbeCoords] = useState({ latitude: "", longitude: "" });
  const [geoResult, setGeoResult] = useState(null);

  const openModal = (row = null) => {
    setEditing(row);
    setForm(row ? { ...EMPTY_LOC, ...row, branchId: row.branchId ?? "", latitude: row.latitude ?? "", longitude: row.longitude ?? "" } : EMPTY_LOC);
    setModalOpen(true);
  };

  const handleSave = async (e) => {
    e.preventDefault();
    if (!form.locationName.trim()) {
      toastError("Location name is required.");
      return;
    }
    setSaving(true);
    try {
      const payload = {
        ...form,
        branchId: form.branchId === "" ? null : Number(form.branchId),
        latitude: form.latitude === "" ? null : Number(form.latitude),
        longitude: form.longitude === "" ? null : Number(form.longitude),
        geofenceRadiusMeters: Number(form.geofenceRadiusMeters || 250),
      };
      if (editing) {
        await logisticsMastersService.updateLocation(editing.id, payload);
        toastSuccess("Location updated.");
      } else {
        await logisticsMastersService.createLocation(payload);
        toastSuccess("Location created.");
      }
      setModalOpen(false);
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to save location.");
    } finally {
      setSaving(false);
    }
  };

  const handleTestGeofence = async (e) => {
    e.preventDefault();
    if (!geoModal) return;
    try {
      const res = await logisticsMastersService.checkGeofence(geoModal.id, {
        latitude: Number(probeCoords.latitude),
        longitude: Number(probeCoords.longitude),
      });
      setGeoResult(res);
    } catch (err) {
      toastError(err?.response?.data?.message || "Geofence check failed.");
    }
  };

  return (
    <div className="logistics-card">
      <div className="logistics-card-header">
        <h2 className="logistics-card-title">Locations & Geofencing</h2>
        {perms.canAdd && (
          <button type="button" className="logistics-btn logistics-btn-primary" onClick={() => openModal(null)}>
            <FaPlus /> Add Location
          </button>
        )}
      </div>

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead>
            <tr>
              <th>Code</th>
              <th>Name</th>
              <th>Type</th>
              <th>EMS Branch</th>
              <th>Coordinates</th>
              <th>Radius (m)</th>
              <th>Status</th>
              <th>Actions</th>
            </tr>
          </thead>
          <tbody>
            {items.length === 0 ? (
              <tr><td colSpan={8}><EmptyState message="No logistics locations defined yet." /></td></tr>
            ) : (
              items.map((loc) => (
                <tr key={loc.id}>
                  <td><strong>{loc.locationCode}</strong></td>
                  <td>{loc.locationName}</td>
                  <td>{loc.locationType}</td>
                  <td>{loc.branchName || "—"}</td>
                  <td>{loc.latitude != null && loc.longitude != null ? `${loc.latitude}, ${loc.longitude}` : "—"}</td>
                  <td>{loc.geofenceRadiusMeters}</td>
                  <td><LogisticsStatusBadge status={loc.isActive ? "ACTIVE" : "INACTIVE"} /></td>
                  <td>
                    <div style={{ display: "flex", gap: "6px" }}>
                      <button
                        type="button"
                        className="logistics-btn logistics-btn-sm"
                        title="Test Geofence"
                        onClick={() => {
                          setGeoModal(loc);
                          setGeoResult(null);
                          setProbeCoords({ latitude: loc.latitude ?? "", longitude: loc.longitude ?? "" });
                        }}
                      >
                        <FaCrosshairs /> Test Geofence
                      </button>
                      {perms.canEdit && <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => openModal(loc)}><FaEdit /></button>}
                      {perms.canDelete && <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={() => setDeleteTarget(loc)}><FaTrash /></button>}
                    </div>
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>

      <LogisticsModal open={modalOpen} busy={saving} onClose={() => setModalOpen(false)}>
        {({ requestClose }) => (
          <form onSubmit={handleSave}>
            <div className="logistics-modal-header">
              <h3 className="logistics-card-title">{editing ? "Edit Location" : "Add Location"}</h3>
              <button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose} disabled={saving}>Close</button>
            </div>
            <div className="logistics-modal-body">
              <div className="logistics-grid-2">
                <div className="logistics-field"><label>Location Code (blank = auto LOC)</label><input className="logistics-input" value={form.locationCode || ""} onChange={(e) => setForm({ ...form, locationCode: e.target.value })} /></div>
                <div className="logistics-field"><label>Location Name *</label><input required className="logistics-input" value={form.locationName} onChange={(e) => setForm({ ...form, locationName: e.target.value })} /></div>
                <div className="logistics-field">
                  <label>Location Type</label>
                  <select className="logistics-select" value={form.locationType} onChange={(e) => setForm({ ...form, locationType: e.target.value })}>
                    <option value="HUB">HUB</option>
                    <option value="WAREHOUSE">WAREHOUSE</option>
                    <option value="BRANCH">BRANCH</option>
                    <option value="YARD">YARD</option>
                    <option value="PORT">PORT</option>
                    <option value="CUSTOMER_SITE">CUSTOMER_SITE</option>
                  </select>
                </div>
                <div className="logistics-field">
                  <label>Link EMS Branch (Optional)</label>
                  <select className="logistics-select" value={form.branchId} onChange={(e) => setForm({ ...form, branchId: e.target.value })}>
                    <option value="">-- None --</option>
                    {branches.map((b) => <option key={b.id} value={b.id}>{b.branchName}</option>)}
                  </select>
                </div>
                <div className="logistics-field"><label>City</label><input className="logistics-input" value={form.city || ""} onChange={(e) => setForm({ ...form, city: e.target.value })} /></div>
                <div className="logistics-field"><label>Geofence Radius (m)</label><input type="number" min={10} className="logistics-input" value={form.geofenceRadiusMeters} onChange={(e) => setForm({ ...form, geofenceRadiusMeters: e.target.value })} /></div>
                <div className="logistics-field" style={{ justifyContent: "flex-end" }}><label className="logistics-checkbox-row"><input type="checkbox" checked={Boolean(form.isActive)} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} /> Active</label></div>
                <div className="logistics-field"><label>Latitude</label><input type="number" step="0.000001" className="logistics-input" value={form.latitude} onChange={(e) => setForm({ ...form, latitude: e.target.value })} /></div>
                <div className="logistics-field"><label>Longitude</label><input type="number" step="0.000001" className="logistics-input" value={form.longitude} onChange={(e) => setForm({ ...form, longitude: e.target.value })} /></div>
              </div>
            </div>
            <div className="logistics-modal-footer">
              <button type="button" className="logistics-btn" onClick={() => setModalOpen(false)} disabled={saving}>Cancel</button>
              <button type="submit" className="logistics-btn logistics-btn-primary" disabled={saving}>{saving ? "Saving..." : "Save Location"}</button>
            </div>
          </form>
        )}
      </LogisticsModal>

      <LogisticsModal open={Boolean(geoModal)} onClose={() => setGeoModal(null)} modalStyle={{ maxWidth: "480px" }} trackFormDirty={false}>
        {({ requestClose }) => geoModal && (
          <form onSubmit={handleTestGeofence}>
            <div className="logistics-modal-header">
              <h3 className="logistics-card-title">Test Geofence: {geoModal.locationName}</h3>
              <button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose}>Close</button>
            </div>
            <div className="logistics-modal-body">
              <div className="logistics-grid-2">
                <div className="logistics-field"><label>Probe Latitude *</label><input required type="number" step="0.000001" className="logistics-input" value={probeCoords.latitude} onChange={(e) => setProbeCoords({ ...probeCoords, latitude: e.target.value })} /></div>
                <div className="logistics-field"><label>Probe Longitude *</label><input required type="number" step="0.000001" className="logistics-input" value={probeCoords.longitude} onChange={(e) => setProbeCoords({ ...probeCoords, longitude: e.target.value })} /></div>
              </div>
              {geoResult && (
                <div style={{ marginTop: "14px", padding: "12px", borderRadius: "10px", background: "var(--bg-subtle, #f8fafc)", border: "1px solid var(--border-soft, #e2e8f0)" }}>
                  <div>Distance: <strong>{geoResult.distanceMeters} m</strong> (Allowed: {geoResult.geofenceRadiusMeters} m)</div>
                  <div style={{ marginTop: "6px" }}>
                    <LogisticsStatusBadge status={geoResult.isWithinGeofence ? "PASSED" : "FAILED"} label={geoResult.isWithinGeofence ? "INSIDE GEOFENCE" : "OUTSIDE GEOFENCE"} />
                  </div>
                </div>
              )}
            </div>
            <div className="logistics-modal-footer">
              <button type="button" className="logistics-btn" onClick={() => setGeoModal(null)}>Close</button>
              <button type="submit" className="logistics-btn logistics-btn-primary">Check Distance</button>
            </div>
          </form>
        )}
      </LogisticsModal>

      <ConfirmActionModal
        open={Boolean(deleteTarget)}
        title="Delete Location"
        message={`Delete location "${deleteTarget?.locationName}"?`}
        confirmLabel="Delete"
        loading={saving}
        onCancel={() => setDeleteTarget(null)}
        onConfirm={async () => {
          setSaving(true);
          try {
            await logisticsMastersService.deleteLocation(deleteTarget.id);
            toastSuccess("Location deleted.");
            setDeleteTarget(null);
            await onReload();
          } catch (err) {
            toastError(err?.response?.data?.message || "Failed to delete location.");
          } finally {
            setSaving(false);
          }
        }}
      />
    </div>
  );
}

export default LocationsTab;
