import React, { useMemo, useState } from "react";
import { FaEdit, FaPlus, FaTrash } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import ConfirmActionModal from "../components/ConfirmActionModal";
import LogisticsModal from "../components/LogisticsModal";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import logisticsMastersService from "../services/logisticsMastersService";

const EMPTY_ROUTE = {
  routeCode: "",
  routeName: "",
  originLocationId: "",
  destinationLocationId: "",
  totalDistanceKm: 0,
  estimatedDurationMinutes: 0,
  routeType: "STANDARD",
  notes: "",
  isActive: true,
  stops: [],
};

function RoutesTab({ items, locations, perms, onReload }) {
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState(null);
  const [form, setForm] = useState(EMPTY_ROUTE);
  const [saving, setSaving] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState(null);

  const liveTotals = useMemo(() => {
    const stops = form.stops || [];
    if (!stops.length) {
      return {
        distanceKm: Number(form.totalDistanceKm || 0),
        durationMinutes: Number(form.estimatedDurationMinutes || 0),
      };
    }
    return {
      distanceKm: stops.reduce((acc, s) => acc + Number(s.distanceFromPreviousKm || 0), 0),
      durationMinutes: stops.reduce((acc, s) => acc + Number(s.estimatedMinutesFromPrevious || 0) + Number(s.dwellMinutes || 0), 0),
    };
  }, [form.stops, form.totalDistanceKm, form.estimatedDurationMinutes]);

  const openModal = (row = null) => {
    setEditing(row);
    setForm(row ? { ...EMPTY_ROUTE, ...row, stops: (row.stops || []).map((s) => ({ ...s })) } : EMPTY_ROUTE);
    setModalOpen(true);
  };

  const addStop = () => {
    setForm((prev) => ({
      ...prev,
      stops: [
        ...prev.stops,
        {
          locationId: locations[0]?.id || "",
          stopOrder: prev.stops.length + 1,
          distanceFromPreviousKm: 0,
          estimatedMinutesFromPrevious: 0,
          stopType: "TRANSIT",
          dwellMinutes: 15,
        },
      ],
    }));
  };

  const handleSave = async (e) => {
    e.preventDefault();
    if (String(form.originLocationId) === String(form.destinationLocationId)) {
      toastError("Origin and Destination locations must be different.");
      return;
    }
    setSaving(true);
    try {
      const payload = {
        ...form,
        originLocationId: Number(form.originLocationId),
        destinationLocationId: Number(form.destinationLocationId),
        totalDistanceKm: Number(form.totalDistanceKm || 0),
        estimatedDurationMinutes: Number(form.estimatedDurationMinutes || 0),
        stops: (form.stops || []).map((s) => ({
          ...s,
          locationId: Number(s.locationId),
          stopOrder: Number(s.stopOrder),
          distanceFromPreviousKm: Number(s.distanceFromPreviousKm || 0),
          estimatedMinutesFromPrevious: Number(s.estimatedMinutesFromPrevious || 0),
          dwellMinutes: Number(s.dwellMinutes || 0),
        })),
      };
      if (editing) {
        await logisticsMastersService.updateRoute(editing.id, payload);
        toastSuccess("Route updated.");
      } else {
        await logisticsMastersService.createRoute(payload);
        toastSuccess("Route created.");
      }
      setModalOpen(false);
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to save route.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="logistics-card">
      <div className="logistics-card-header">
        <h2 className="logistics-card-title">Routes & Corridor Stops</h2>
        {perms.canAdd && (
          <button type="button" className="logistics-btn logistics-btn-primary" onClick={() => openModal(null)}>
            <FaPlus /> Add Route
          </button>
        )}
      </div>

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead>
            <tr>
              <th>Code</th>
              <th>Route Name</th>
              <th>Origin</th>
              <th>Destination</th>
              <th>Stops</th>
              <th>Total Distance (KM)</th>
              <th>Est. Minutes</th>
              <th>Status</th>
              <th>Actions</th>
            </tr>
          </thead>
          <tbody>
            {items.length === 0 ? (
              <tr><td colSpan={9}><EmptyState message="No routes configured yet." /></td></tr>
            ) : (
              items.map((r) => (
                <tr key={r.id}>
                  <td><strong>{r.routeCode}</strong></td>
                  <td>{r.routeName}</td>
                  <td>{r.originLocationName || r.originLocationId}</td>
                  <td>{r.destinationLocationName || r.destinationLocationId}</td>
                  <td>{(r.stops || []).length}</td>
                  <td>{r.totalDistanceKm}</td>
                  <td>{r.estimatedDurationMinutes}</td>
                  <td><LogisticsStatusBadge status={r.isActive ? "ACTIVE" : "INACTIVE"} /></td>
                  <td>
                    <div style={{ display: "flex", gap: "6px" }}>
                      {perms.canEdit && <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => openModal(r)}><FaEdit /></button>}
                      {perms.canDelete && <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={() => setDeleteTarget(r)}><FaTrash /></button>}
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
              <h3 className="logistics-card-title">{editing ? "Edit Route" : "Route Builder"}</h3>
              <button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose} disabled={saving}>Close</button>
            </div>
            <div className="logistics-modal-body">
              <div className="logistics-grid-2">
                <div className="logistics-field"><label>Route Code (blank = auto RTE)</label><input className="logistics-input" value={form.routeCode || ""} onChange={(e) => setForm({ ...form, routeCode: e.target.value })} /></div>
                <div className="logistics-field"><label>Route Name *</label><input required className="logistics-input" value={form.routeName} onChange={(e) => setForm({ ...form, routeName: e.target.value })} /></div>
                <div className="logistics-field">
                  <label>Origin Location *</label>
                  <select required className="logistics-select" value={form.originLocationId} onChange={(e) => setForm({ ...form, originLocationId: e.target.value })}>
                    <option value="">-- Select Origin --</option>
                    {locations.map((l) => <option key={l.id} value={l.id}>{l.locationName} ({l.locationCode})</option>)}
                  </select>
                </div>
                <div className="logistics-field">
                  <label>Destination Location *</label>
                  <select required className="logistics-select" value={form.destinationLocationId} onChange={(e) => setForm({ ...form, destinationLocationId: e.target.value })}>
                    <option value="">-- Select Destination --</option>
                    {locations.map((l) => <option key={l.id} value={l.id}>{l.locationName} ({l.locationCode})</option>)}
                  </select>
                </div>
                <div className="logistics-field"><label>Manual Distance (KM, if no stops)</label><input type="number" step="0.1" className="logistics-input" value={form.totalDistanceKm} onChange={(e) => setForm({ ...form, totalDistanceKm: e.target.value })} /></div>
                <div className="logistics-field"><label>Manual Duration (Min, if no stops)</label><input type="number" className="logistics-input" value={form.estimatedDurationMinutes} onChange={(e) => setForm({ ...form, estimatedDurationMinutes: e.target.value })} /></div>
              </div>

              <div className="logistics-toolbar" style={{ marginTop: "16px" }}>
                <div>
                  <strong>Ordered Stops</strong>
                  <span style={{ marginLeft: "10px", fontSize: "12.5px", color: "#64748b" }}>
                    Live Totals: <strong>{liveTotals.distanceKm} km</strong> · <strong>{liveTotals.durationMinutes} min</strong>
                  </span>
                </div>
                <button type="button" className="logistics-btn logistics-btn-sm" onClick={addStop}><FaPlus /> Add Stop</button>
              </div>

              {(form.stops || []).map((stop, idx) => (
                <div key={idx} className="logistics-grid-4" style={{ marginBottom: "8px", alignItems: "end", padding: "8px", background: "var(--bg-subtle, #f8fafc)", borderRadius: "8px" }}>
                  <div className="logistics-field"><label>Order / Type</label><div style={{ display: "flex", gap: "4px" }}><input type="number" min={1} className="logistics-input" value={stop.stopOrder} onChange={(e) => setForm((p) => ({ ...p, stops: p.stops.map((x, i) => i === idx ? { ...x, stopOrder: e.target.value } : x) }))} /><select className="logistics-select" value={stop.stopType} onChange={(e) => setForm((p) => ({ ...p, stops: p.stops.map((x, i) => i === idx ? { ...x, stopType: e.target.value } : x) }))}><option value="PICKUP">PICKUP</option><option value="TRANSIT">TRANSIT</option><option value="DELIVERY">DELIVERY</option></select></div></div>
                  <div className="logistics-field"><label>Location</label><select className="logistics-select" value={stop.locationId} onChange={(e) => setForm((p) => ({ ...p, stops: p.stops.map((x, i) => i === idx ? { ...x, locationId: e.target.value } : x) }))}>{locations.map((l) => <option key={l.id} value={l.id}>{l.locationName}</option>)}</select></div>
                  <div className="logistics-field"><label>KM / Transit / Dwell</label><div style={{ display: "flex", gap: "4px" }}><input type="number" className="logistics-input" placeholder="KM" value={stop.distanceFromPreviousKm} onChange={(e) => setForm((p) => ({ ...p, stops: p.stops.map((x, i) => i === idx ? { ...x, distanceFromPreviousKm: e.target.value } : x) }))} /><input type="number" className="logistics-input" placeholder="Min" value={stop.estimatedMinutesFromPrevious} onChange={(e) => setForm((p) => ({ ...p, stops: p.stops.map((x, i) => i === idx ? { ...x, estimatedMinutesFromPrevious: e.target.value } : x) }))} /><input type="number" className="logistics-input" placeholder="Dwell" value={stop.dwellMinutes} onChange={(e) => setForm((p) => ({ ...p, stops: p.stops.map((x, i) => i === idx ? { ...x, dwellMinutes: e.target.value } : x) }))} /></div></div>
                  <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={() => setForm((p) => ({ ...p, stops: p.stops.filter((_, i) => i !== idx) }))}><FaTrash /> Remove</button>
                </div>
              ))}
            </div>
            <div className="logistics-modal-footer">
              <button type="button" className="logistics-btn" onClick={() => setModalOpen(false)} disabled={saving}>Cancel</button>
              <button type="submit" className="logistics-btn logistics-btn-primary" disabled={saving}>{saving ? "Saving..." : "Save Route"}</button>
            </div>
          </form>
        )}
      </LogisticsModal>

      <ConfirmActionModal
        open={Boolean(deleteTarget)}
        title="Delete Route"
        message={`Delete route "${deleteTarget?.routeName}"?`}
        confirmLabel="Delete"
        loading={saving}
        onCancel={() => setDeleteTarget(null)}
        onConfirm={async () => {
          setSaving(true);
          try {
            await logisticsMastersService.deleteRoute(deleteTarget.id);
            toastSuccess("Route deleted.");
            setDeleteTarget(null);
            await onReload();
          } catch (err) {
            toastError(err?.response?.data?.message || "Failed to delete route.");
          } finally {
            setSaving(false);
          }
        }}
      />
    </div>
  );
}

export default RoutesTab;
