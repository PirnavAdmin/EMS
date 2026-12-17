import React, { useState } from "react";
import { FaEdit, FaPlus, FaTrash } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import ConfirmActionModal from "../components/ConfirmActionModal";
import LogisticsModal from "../components/LogisticsModal";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import complianceService from "../services/complianceService";

const EMPTY_TMPL = {
  templateCode: "",
  templateName: "",
  inspectionType: "PRE_TRIP",
  vehicleTypeId: "",
  items: ["Brakes & Air Pressure", "Tyres & Wheel Nuts", "Headlights & Indicators", "RC / Insurance / Permit Copies"],
  isActive: true,
};

function InspectionTemplatesTab({ items, vehicleTypes, perms, onReload }) {
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState(null);
  const [form, setForm] = useState(EMPTY_TMPL);
  const [newItemText, setNewItemText] = useState("");
  const [saving, setSaving] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState(null);

  const openModal = (row = null) => {
    setEditing(row);
    let parsedItems = EMPTY_TMPL.items;
    if (row?.checklistItemsJson) {
      try {
        const arr = JSON.parse(row.checklistItemsJson);
        if (Array.isArray(arr)) parsedItems = arr.map((x) => (typeof x === "string" ? x : x?.label || String(x)));
      } catch {
        parsedItems = [];
      }
    }
    setForm(
      row
        ? { ...EMPTY_TMPL, ...row, vehicleTypeId: row.vehicleTypeId ?? "", items: parsedItems }
        : EMPTY_TMPL
    );
    setModalOpen(true);
  };

  const handleSave = async (e) => {
    e.preventDefault();
    if (!form.templateCode.trim() || !form.templateName.trim()) {
      toastError("Template code and name are required.");
      return;
    }
    setSaving(true);
    try {
      const payload = {
        templateCode: form.templateCode.trim().toUpperCase(),
        templateName: form.templateName.trim(),
        inspectionType: form.inspectionType,
        vehicleTypeId: form.vehicleTypeId === "" ? null : Number(form.vehicleId || form.vehicleTypeId),
        checklistItemsJson: JSON.stringify(form.items || []),
        isActive: form.isActive,
      };
      if (editing) {
        await complianceService.updateTemplate(editing.id, payload);
        toastSuccess("Inspection template updated.");
      } else {
        await complianceService.createTemplate(payload);
        toastSuccess("Inspection template created.");
      }
      setModalOpen(false);
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to save inspection template.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="logistics-card">
      <div className="logistics-card-header">
        <h2 className="logistics-card-title">Inspection Templates</h2>
        {perms.canAdd && (
          <button type="button" className="logistics-btn logistics-btn-primary" onClick={() => openModal(null)}>
            <FaPlus /> Add Template
          </button>
        )}
      </div>

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead><tr><th>Code</th><th>Template Name</th><th>Frequency / Type</th><th>Checklist Items</th><th>Status</th><th>Actions</th></tr></thead>
          <tbody>
            {items.length === 0 ? (
              <tr><td colSpan={6}><EmptyState message="No inspection templates configured." /></td></tr>
            ) : (
              items.map((t) => {
                let count = 0;
                try { count = JSON.parse(t.checklistItemsJson || "[]").length; } catch { count = 0; }
                return (
                  <tr key={t.id}>
                    <td><strong>{t.templateCode}</strong></td>
                    <td>{t.templateName}</td>
                    <td>{t.inspectionType}</td>
                    <td>{count} checklist item(s)</td>
                    <td><LogisticsStatusBadge status={t.isActive ? "ACTIVE" : "INACTIVE"} /></td>
                    <td>
                      <div style={{ display: "flex", gap: "6px" }}>
                        {perms.canEdit && <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => openModal(t)}><FaEdit /></button>}
                        {perms.canDelete && <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={() => setDeleteTarget(t)}><FaTrash /></button>}
                      </div>
                    </td>
                  </tr>
                );
              })
            )}
          </tbody>
        </table>
      </div>

      <LogisticsModal open={modalOpen} busy={saving} onClose={() => setModalOpen(false)}>
        {({ requestClose }) => (
          <form onSubmit={handleSave}>
            <div className="logistics-modal-header">
              <h3 className="logistics-card-title">{editing ? "Edit Inspection Template" : "New Inspection Template"}</h3>
              <button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose} disabled={saving}>Close</button>
            </div>
            <div className="logistics-modal-body">
              <div className="logistics-grid-2">
                <div className="logistics-field"><label>Template Code *</label><input required className="logistics-input" value={form.templateCode} onChange={(e) => setForm({ ...form, templateCode: e.target.value })} /></div>
                <div className="logistics-field"><label>Template Name *</label><input required className="logistics-input" value={form.templateName} onChange={(e) => setForm({ ...form, templateName: e.target.value })} /></div>
                <div className="logistics-field">
                  <label>Frequency / Type</label>
                  <select className="logistics-select" value={form.inspectionType} onChange={(e) => setForm({ ...form, inspectionType: e.target.value })}>
                    <option value="PRE_TRIP">PRE_TRIP</option>
                    <option value="POST_TRIP">POST_TRIP</option>
                    <option value="WEEKLY">WEEKLY</option>
                    <option value="MONTHLY">MONTHLY</option>
                  </select>
                </div>
                <div className="logistics-field">
                  <label>Vehicle Type (Optional)</label>
                  <select className="logistics-select" value={form.vehicleTypeId} onChange={(e) => setForm({ ...form, vehicleTypeId: e.target.value })}>
                    <option value="">-- All Vehicle Types --</option>
                    {vehicleTypes.map((v) => <option key={v.id} value={v.id}>{v.name}</option>)}
                  </select>
                </div>
              </div>

              <div style={{ marginTop: "14px" }}>
                <label style={{ fontSize: "12.5px", fontWeight: 600 }}>Checklist Items Builder</label>
                <div style={{ display: "flex", gap: "8px", marginTop: "6px", marginBottom: "10px" }}>
                  <input className="logistics-input" placeholder="Add checklist item..." value={newItemText} onChange={(e) => setNewItemText(e.target.value)} />
                  <button
                    type="button"
                    className="logistics-btn logistics-btn-sm"
                    onClick={() => {
                      if (!newItemText.trim()) return;
                      setForm((p) => ({ ...p, items: [...p.items, newItemText.trim()] }));
                      setNewItemText("");
                    }}
                  >
                    <FaPlus /> Add Item
                  </button>
                </div>
                <div style={{ display: "flex", flexDirection: "column", gap: "6px" }}>
                  {(form.items || []).map((item, idx) => (
                    <div key={idx} style={{ display: "flex", justifyContent: "space-between", alignItems: "center", padding: "6px 10px", background: "var(--bg-subtle, #f8fafc)", borderRadius: "6px" }}>
                      <span>{idx + 1}. {item}</span>
                      <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={() => setForm((p) => ({ ...p, items: p.items.filter((_, i) => i !== idx) }))}><FaTrash /></button>
                    </div>
                  ))}
                </div>
              </div>
            </div>
            <div className="logistics-modal-footer">
              <button type="button" className="logistics-btn" onClick={() => setModalOpen(false)} disabled={saving}>Cancel</button>
              <button type="submit" className="logistics-btn logistics-btn-primary" disabled={saving}>{saving ? "Saving..." : "Save Template"}</button>
            </div>
          </form>
        )}
      </LogisticsModal>

      <ConfirmActionModal
        open={Boolean(deleteTarget)}
        title="Delete Template"
        message={`Delete template "${deleteTarget?.templateName}"?`}
        confirmLabel="Delete"
        loading={saving}
        onCancel={() => setDeleteTarget(null)}
        onConfirm={async () => {
          setSaving(true);
          try {
            await complianceService.deleteTemplate(deleteTarget.id);
            toastSuccess("Template deleted.");
            setDeleteTarget(null);
            await onReload();
          } catch (err) {
            toastError(err?.response?.data?.message || "Failed to delete template.");
          } finally {
            setSaving(false);
          }
        }}
      />
    </div>
  );
}

export default InspectionTemplatesTab;
