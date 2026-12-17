import React, { useState } from "react";
import { FaEdit, FaPlus, FaTrash } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import ConfirmActionModal from "../components/ConfirmActionModal";
import LogisticsModal from "../components/LogisticsModal";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import logisticsMastersService from "../services/logisticsMastersService";

const EMPTY_RC = {
  rateCardCode: "",
  rateCardName: "",
  customerId: "",
  routeId: "",
  vehicleTypeId: "",
  materialCategoryId: "",
  pricingModel: "PER_KM",
  baseRate: 0,
  minimumCharge: 0,
  currency: "INR",
  effectiveFrom: new Date().toISOString().slice(0, 10),
  effectiveTo: "",
  priority: 1,
  notes: "",
  isActive: true,
  slabs: [],
};

function RateCardsTab({ items, customers, routes, vehicleTypes, categories, perms, onReload }) {
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState(null);
  const [form, setForm] = useState(EMPTY_RC);
  const [errorMsg, setErrorMsg] = useState("");
  const [saving, setSaving] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState(null);

  const openModal = (row = null) => {
    setErrorMsg("");
    setEditing(row);
    setForm(
      row
        ? {
            ...EMPTY_RC,
            ...row,
            customerId: row.customerId ?? "",
            routeId: row.routeId ?? "",
            vehicleTypeId: row.vehicleTypeId ?? "",
            materialCategoryId: row.materialCategoryId ?? "",
            effectiveFrom: row.effectiveFrom ? String(row.effectiveFrom).slice(0, 10) : EMPTY_RC.effectiveFrom,
            effectiveTo: row.effectiveTo ? String(row.effectiveTo).slice(0, 10) : "",
            slabs: (row.slabs || []).map((s) => ({ ...s })),
          }
        : EMPTY_RC
    );
    setModalOpen(true);
  };

  const addSlab = () => {
    setForm((p) => ({
      ...p,
      slabs: [...p.slabs, { fromValue: 0, toValue: 1000, ratePerUnit: 0, fixedCharge: 0, unitType: "KG" }],
    }));
  };

  const handleSave = async (e) => {
    e.preventDefault();
    setErrorMsg("");
    setSaving(true);
    try {
      const payload = {
        ...form,
        customerId: form.customerId === "" ? null : Number(form.customerId),
        routeId: form.routeId === "" ? null : Number(form.routeId),
        vehicleTypeId: form.vehicleTypeId === "" ? null : Number(form.vehicleTypeId),
        materialCategoryId: form.materialCategoryId === "" ? null : Number(form.materialCategoryId),
        baseRate: Number(form.baseRate || 0),
        minimumCharge: Number(form.minimumCharge || 0),
        priority: Number(form.priority || 1),
        effectiveTo: form.effectiveTo || null,
        slabs: (form.slabs || []).map((s) => ({
          ...s,
          fromValue: Number(s.fromValue),
          toValue: Number(s.toValue),
          ratePerUnit: Number(s.ratePerUnit),
          fixedCharge: Number(s.fixedCharge),
        })),
      };
      if (editing) {
        await logisticsMastersService.updateRateCard(editing.id, payload);
        toastSuccess("Rate card updated.");
      } else {
        await logisticsMastersService.createRateCard(payload);
        toastSuccess("Rate card created.");
      }
      setModalOpen(false);
      await onReload();
    } catch (err) {
      const msg = err?.response?.data?.message || "Failed to save rate card.";
      setErrorMsg(msg);
      toastError(msg);
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="logistics-card">
      <div className="logistics-card-header">
        <h2 className="logistics-card-title">Rate Cards & Slabs</h2>
        {perms.canAdd && (
          <button type="button" className="logistics-btn logistics-btn-primary" onClick={() => openModal(null)}>
            <FaPlus /> Add Rate Card
          </button>
        )}
      </div>

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead>
            <tr>
              <th>Code</th>
              <th>Name</th>
              <th>Model</th>
              <th>Scope (Cust / Route / Veh / Mat)</th>
              <th>Base / Min</th>
              <th>Effective Window</th>
              <th>Slabs</th>
              <th>Status</th>
              <th>Actions</th>
            </tr>
          </thead>
          <tbody>
            {items.length === 0 ? (
              <tr><td colSpan={9}><EmptyState message="No rate cards configured yet." /></td></tr>
            ) : (
              items.map((rc) => (
                <tr key={rc.id}>
                  <td><strong>{rc.rateCardCode}</strong></td>
                  <td>{rc.rateCardName}</td>
                  <td>{rc.pricingModel}</td>
                  <td style={{ fontSize: "12px" }}>
                    {rc.customerName || "All"} / {rc.routeName || "All"} / {rc.vehicleTypeName || "All"} / {rc.materialCategoryName || "All"}
                  </td>
                  <td>{rc.currency} {rc.baseRate} (Min {rc.minimumCharge})</td>
                  <td style={{ fontSize: "12px" }}>{String(rc.effectiveFrom).slice(0, 10)} → {rc.effectiveTo ? String(rc.effectiveTo).slice(0, 10) : "Open"}</td>
                  <td>{(rc.slabs || []).length}</td>
                  <td><LogisticsStatusBadge status={rc.isActive ? "ACTIVE" : "INACTIVE"} /></td>
                  <td>
                    <div style={{ display: "flex", gap: "6px" }}>
                      {perms.canEdit && <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => openModal(rc)}><FaEdit /></button>}
                      {perms.canDelete && <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={() => setDeleteTarget(rc)}><FaTrash /></button>}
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
              <h3 className="logistics-card-title">{editing ? "Edit Rate Card" : "Add Rate Card"}</h3>
              <button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose} disabled={saving}>Close</button>
            </div>
            <div className="logistics-modal-body">
              {errorMsg && <div className="logistics-error-box">{errorMsg}</div>}
              <div className="logistics-grid-2">
                <div className="logistics-field"><label>Rate Card Code (blank = auto RC)</label><input className="logistics-input" value={form.rateCardCode || ""} onChange={(e) => setForm({ ...form, rateCardCode: e.target.value })} /></div>
                <div className="logistics-field"><label>Rate Card Name *</label><input required className="logistics-input" value={form.rateCardName} onChange={(e) => setForm({ ...form, rateCardName: e.target.value })} /></div>
                <div className="logistics-field"><label>Pricing Model</label><select className="logistics-select" value={form.pricingModel} onChange={(e) => setForm({ ...form, pricingModel: e.target.value })}><option value="PER_KM">PER_KM</option><option value="PER_KG">PER_KG</option><option value="FLAT">FLAT</option><option value="SLAB_WEIGHT">SLAB_WEIGHT</option><option value="SLAB_DISTANCE">SLAB_DISTANCE</option></select></div>
                <div className="logistics-field"><label>Base Rate ({form.currency})</label><input type="number" step="0.01" className="logistics-input" value={form.baseRate} onChange={(e) => setForm({ ...form, baseRate: e.target.value })} /></div>
                <div className="logistics-field"><label>Minimum Charge</label><input type="number" step="0.01" className="logistics-input" value={form.minimumCharge} onChange={(e) => setForm({ ...form, minimumCharge: e.target.value })} /></div>
                <div className="logistics-field"><label>Priority</label><input type="number" min={1} className="logistics-input" value={form.priority} onChange={(e) => setForm({ ...form, priority: e.target.value })} /></div>
                <div className="logistics-field"><label>Customer (Optional)</label><select className="logistics-select" value={form.customerId} onChange={(e) => setForm({ ...form, customerId: e.target.value })}><option value="">-- Any Customer --</option>{customers.map((c) => <option key={c.id} value={c.id}>{c.customerName}</option>)}</select></div>
                <div className="logistics-field"><label>Route (Optional)</label><select className="logistics-select" value={form.routeId} onChange={(e) => setForm({ ...form, routeId: e.target.value })}><option value="">-- Any Route --</option>{routes.map((r) => <option key={r.id} value={r.id}>{r.routeName}</option>)}</select></div>
                <div className="logistics-field"><label>Vehicle Type (Optional)</label><select className="logistics-select" value={form.vehicleTypeId} onChange={(e) => setForm({ ...form, vehicleTypeId: e.target.value })}><option value="">-- Any Vehicle Type --</option>{vehicleTypes.map((v) => <option key={v.id} value={v.id}>{v.name}</option>)}</select></div>
                <div className="logistics-field"><label>Material Category (Optional)</label><select className="logistics-select" value={form.materialCategoryId} onChange={(e) => setForm({ ...form, materialCategoryId: e.target.value })}><option value="">-- Any Material --</option>{categories.map((m) => <option key={m.id} value={m.id}>{m.name}</option>)}</select></div>
                <div className="logistics-field" style={{ justifyContent: "flex-end" }}><label className="logistics-checkbox-row"><input type="checkbox" checked={Boolean(form.isActive)} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} /> Active Rate Card</label></div>
                <div className="logistics-field"><label>Effective From *</label><input required type="date" className="logistics-input" value={form.effectiveFrom} onChange={(e) => setForm({ ...form, effectiveFrom: e.target.value })} /></div>
                <div className="logistics-field"><label>Effective To (Optional)</label><input type="date" className="logistics-input" value={form.effectiveTo} onChange={(e) => setForm({ ...form, effectiveTo: e.target.value })} /></div>
              </div>

              <div className="logistics-toolbar" style={{ marginTop: "14px" }}>
                <strong>Rate Slabs (Non-overlapping From → To ranges)</strong>
                <button type="button" className="logistics-btn logistics-btn-sm" onClick={addSlab}><FaPlus /> Add Slab</button>
              </div>
              {(form.slabs || []).map((slab, idx) => (
                <div key={idx} className="logistics-grid-4" style={{ marginBottom: "8px", alignItems: "end", padding: "8px", background: "var(--bg-subtle, #f8fafc)", borderRadius: "8px" }}>
                  <div className="logistics-field"><label>From → To</label><div style={{ display: "flex", gap: "4px" }}><input type="number" step="0.01" className="logistics-input" value={slab.fromValue} onChange={(e) => setForm((p) => ({ ...p, slabs: p.slabs.map((x, i) => i === idx ? { ...x, fromValue: e.target.value } : x) }))} /><input type="number" step="0.01" className="logistics-input" value={slab.toValue} onChange={(e) => setForm((p) => ({ ...p, slabs: p.slabs.map((x, i) => i === idx ? { ...x, toValue: e.target.value } : x) }))} /></div></div>
                  <div className="logistics-field"><label>Unit Rate</label><input type="number" step="0.01" className="logistics-input" value={slab.ratePerUnit} onChange={(e) => setForm((p) => ({ ...p, slabs: p.slabs.map((x, i) => i === idx ? { ...x, ratePerUnit: e.target.value } : x) }))} /></div>
                  <div className="logistics-field"><label>Flat / Fixed Charge</label><input type="number" step="0.01" className="logistics-input" value={slab.fixedCharge} onChange={(e) => setForm((p) => ({ ...p, slabs: p.slabs.map((x, i) => i === idx ? { ...x, fixedCharge: e.target.value } : x) }))} /></div>
                  <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={() => setForm((p) => ({ ...p, slabs: p.slabs.filter((_, i) => i !== idx) }))}>Remove</button>
                </div>
              ))}

            </div>
            <div className="logistics-modal-footer">
              <button type="button" className="logistics-btn" onClick={() => setModalOpen(false)} disabled={saving}>Cancel</button>
              <button type="submit" className="logistics-btn logistics-btn-primary" disabled={saving}>{saving ? "Saving..." : "Save Rate Card"}</button>
            </div>
          </form>
        )}
      </LogisticsModal>

      <ConfirmActionModal
        open={Boolean(deleteTarget)}
        title="Delete Rate Card"
        message={`Delete rate card "${deleteTarget?.rateCardName}"?`}
        confirmLabel="Delete"
        loading={saving}
        onCancel={() => setDeleteTarget(null)}
        onConfirm={async () => {
          setSaving(true);
          try {
            await logisticsMastersService.deleteRateCard(deleteTarget.id);
            toastSuccess("Rate card deleted.");
            setDeleteTarget(null);
            await onReload();
          } catch (err) {
            toastError(err?.response?.data?.message || "Failed to delete rate card.");
          } finally {
            setSaving(false);
          }
        }}
      />
    </div>
  );
}

export default RateCardsTab;
