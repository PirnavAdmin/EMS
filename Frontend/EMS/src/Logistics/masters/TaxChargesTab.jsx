import React, { useState } from "react";
import { FaEdit, FaPlus, FaTrash } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import ConfirmActionModal from "../components/ConfirmActionModal";
import LogisticsModal from "../components/LogisticsModal";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import logisticsMastersService from "../services/logisticsMastersService";

const EMPTY_TAX = {
  code: "",
  name: "",
  chargeType: "TAX",
  calculationMode: "PERCENTAGE",
  rateValue: 18,
  appliesOn: "BASE_PLUS_SLAB",
  isDefault: true,
  isActive: true,
};

function TaxChargesTab({ items, perms, onReload }) {
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState(null);
  const [form, setForm] = useState(EMPTY_TAX);
  const [saving, setSaving] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState(null);

  const openModal = (row = null) => {
    setEditing(row);
    setForm(row ? { ...EMPTY_TAX, ...row } : EMPTY_TAX);
    setModalOpen(true);
  };

  const handleSave = async (e) => {
    e.preventDefault();
    setSaving(true);
    try {
      const payload = { ...form, rateValue: Number(form.rateValue || 0) };
      if (editing) {
        await logisticsMastersService.updateTaxCharge(editing.id, payload);
        toastSuccess("Tax/charge updated.");
      } else {
        await logisticsMastersService.createTaxCharge(payload);
        toastSuccess("Tax/charge created.");
      }
      setModalOpen(false);
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to save tax/charge.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="logistics-card">
      <div className="logistics-card-header">
        <h2 className="logistics-card-title">Taxes, Surcharges & Discounts</h2>
        {perms.canAdd && (
          <button type="button" className="logistics-btn logistics-btn-primary" onClick={() => openModal(null)}>
            <FaPlus /> Add Tax / Charge
          </button>
        )}
      </div>

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead>
            <tr>
              <th>Code</th>
              <th>Name</th>
              <th>Charge Type</th>
              <th>Mode</th>
              <th>Rate Value</th>
              <th>Default Applied</th>
              <th>Status</th>
              <th>Actions</th>
            </tr>
          </thead>
          <tbody>
            {items.length === 0 ? (
              <tr><td colSpan={8}><EmptyState message="No taxes or charges configured." /></td></tr>
            ) : (
              items.map((t) => (
                <tr key={t.id}>
                  <td><strong>{t.code}</strong></td>
                  <td>{t.name}</td>
                  <td>{t.chargeType}</td>
                  <td>{t.calculationMode}</td>
                  <td>{t.rateValue}{t.calculationMode === "PERCENTAGE" ? "%" : ""}</td>
                  <td>{t.isDefault ? "Yes" : "No"}</td>
                  <td><LogisticsStatusBadge status={t.isActive ? "ACTIVE" : "INACTIVE"} /></td>
                  <td>
                    <div style={{ display: "flex", gap: "6px" }}>
                      {perms.canEdit && <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => openModal(t)}><FaEdit /></button>}
                      {perms.canDelete && <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={() => setDeleteTarget(t)}><FaTrash /></button>}
                    </div>
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>

      <LogisticsModal open={modalOpen} busy={saving} onClose={() => setModalOpen(false)} modalStyle={{ maxWidth: "580px" }}>
        {({ requestClose }) => (
          <form onSubmit={handleSave}>
            <div className="logistics-modal-header">
              <h3 className="logistics-card-title">{editing ? "Edit Tax / Charge" : "Add Tax / Charge"}</h3>
              <button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose} disabled={saving}>Close</button>
            </div>
            <div className="logistics-modal-body">
              <div className="logistics-grid-2">
                <div className="logistics-field"><label>Code *</label><input required className="logistics-input" value={form.code} onChange={(e) => setForm({ ...form, code: e.target.value })} /></div>
                <div className="logistics-field"><label>Name *</label><input required className="logistics-input" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} /></div>
                <div className="logistics-field">
                  <label>Charge Type</label>
                  <select className="logistics-select" value={form.chargeType} onChange={(e) => setForm({ ...form, chargeType: e.target.value })}>
                    <option value="TAX">TAX</option>
                    <option value="SURCHARGE">SURCHARGE</option>
                    <option value="FUEL_SURCHARGE">FUEL_SURCHARGE</option>
                    <option value="TOLL">TOLL</option>
                    <option value="DETENTION">DETENTION</option>
                    <option value="HANDLING">HANDLING</option>
                    <option value="DISCOUNT">DISCOUNT</option>
                  </select>
                </div>
                <div className="logistics-field">
                  <label>Calculation Mode</label>
                  <select className="logistics-select" value={form.calculationMode} onChange={(e) => setForm({ ...form, calculationMode: e.target.value })}>
                    <option value="PERCENTAGE">PERCENTAGE</option>
                    <option value="FIXED">FIXED</option>
                  </select>
                </div>
                <div className="logistics-field"><label>Rate Value *</label><input required type="number" step="0.01" className="logistics-input" value={form.rateValue} onChange={(e) => setForm({ ...form, rateValue: e.target.value })} /></div>
                <div className="logistics-field" style={{ justifyContent: "flex-end" }}><label className="logistics-checkbox-row"><input type="checkbox" checked={Boolean(form.isActive)} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} /> Active</label></div>
                <div className="logistics-field" style={{ justifyContent: "flex-end" }}>
                  <label className="logistics-checkbox-row"><input type="checkbox" checked={Boolean(form.isDefault)} onChange={(e) => setForm({ ...form, isDefault: e.target.checked })} /> Apply by default on quotes</label>
                </div>
              </div>
            </div>
            <div className="logistics-modal-footer">
              <button type="button" className="logistics-btn" onClick={() => setModalOpen(false)} disabled={saving}>Cancel</button>
              <button type="submit" className="logistics-btn logistics-btn-primary" disabled={saving}>{saving ? "Saving..." : "Save"}</button>
            </div>
          </form>
        )}
      </LogisticsModal>

      <ConfirmActionModal
        open={Boolean(deleteTarget)}
        title="Delete Tax / Charge"
        message={`Delete "${deleteTarget?.name}" (${deleteTarget?.code})?`}
        confirmLabel="Delete"
        loading={saving}
        onCancel={() => setDeleteTarget(null)}
        onConfirm={async () => {
          setSaving(true);
          try {
            await logisticsMastersService.deleteTaxCharge(deleteTarget.id);
            toastSuccess("Tax/charge deleted.");
            setDeleteTarget(null);
            await onReload();
          } catch (err) {
            toastError(err?.response?.data?.message || "Failed to delete tax/charge.");
          } finally {
            setSaving(false);
          }
        }}
      />
    </div>
  );
}

export default TaxChargesTab;
