import React, { useMemo, useState } from "react";
import { FaEdit, FaPlus, FaSearch, FaTrash } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import ConfirmActionModal from "../components/ConfirmActionModal";
import LogisticsModal from "../components/LogisticsModal";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import logisticsMastersService from "../services/logisticsMastersService";

const EMPTY_MC = {
  categoryCode: "",
  name: "",
  description: "",
  requiresTemperatureControl: false,
  isHazardous: false,
  requiresSpecialLicenseClass: "",
  defaultWeightUnit: "KG",
  isActive: true,
};

function MaterialCategoriesTab({ items, perms, onReload }) {
  const [search, setSearch] = useState("");
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState(null);
  const [form, setForm] = useState(EMPTY_MC);
  const [saving, setSaving] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState(null);

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return items;
    return items.filter((mc) =>
      `${mc.categoryCode || mc.code || ""} ${mc.name || ""}`.toLowerCase().includes(q)
    );
  }, [items, search]);

  const openModal = (row = null) => {
    setEditing(row);
    setForm(row ? { ...EMPTY_MC, ...row, categoryCode: row.categoryCode || row.code || "" } : EMPTY_MC);
    setModalOpen(true);
  };

  const handleSave = async (e) => {
    e.preventDefault();
    if (!form.categoryCode.trim() || !form.name.trim()) {
      toastError("Category Code and Name are required.");
      return;
    }
    setSaving(true);
    try {
      const payload = {
        ...form,
        categoryCode: form.categoryCode.trim().toUpperCase(),
        code: form.categoryCode.trim().toUpperCase(),
        name: form.name.trim(),
      };
      if (editing) {
        await logisticsMastersService.updateMaterialCategory(editing.id, payload);
        toastSuccess("Material category updated.");
      } else {
        await logisticsMastersService.createMaterialCategory(payload);
        toastSuccess("Material category created.");
      }
      setModalOpen(false);
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to save material category.");
    } finally {
      setSaving(false);
    }
  };

  const handleConfirmDelete = async () => {
    if (!deleteTarget) return;
    setSaving(true);
    try {
      await logisticsMastersService.deleteMaterialCategory(deleteTarget.id);
      toastSuccess("Material category deleted.");
      setDeleteTarget(null);
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to delete material category.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="logistics-card">
      <div className="logistics-toolbar">
        <div className="logistics-toolbar-group">
          <h2 className="logistics-card-title">Material Categories</h2>
          <div style={{ position: "relative" }}>
            <input
              className="logistics-input"
              style={{ width: "240px", paddingLeft: "30px" }}
              placeholder="Search code or category..."
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
            <FaSearch style={{ position: "absolute", left: "10px", top: "11px", color: "#94a3b8", fontSize: "12px" }} />
          </div>
        </div>
        {perms.canAdd && (
          <button type="button" className="logistics-btn logistics-btn-primary" onClick={() => openModal(null)}>
            <FaPlus /> Add Material Category
          </button>
        )}
      </div>

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead>
            <tr>
              <th>Category Code</th>
              <th>Name</th>
              <th>Cold Chain</th>
              <th>Hazardous</th>
              <th>Required Licence Class</th>
              <th>Unit</th>
              <th>Status</th>
              <th>Actions</th>
            </tr>
          </thead>
          <tbody>
            {filtered.length === 0 ? (
              <tr><td colSpan={8}><EmptyState message="No material categories found." /></td></tr>
            ) : (
              filtered.map((mc) => (
                <tr key={mc.id}>
                  <td><strong>{mc.categoryCode || mc.code}</strong></td>
                  <td>{mc.name}</td>
                  <td>{mc.requiresTemperatureControl ? "Yes" : "No"}</td>
                  <td>{mc.isHazardous ? <LogisticsStatusBadge status="CRITICAL" label="HAZARDOUS" /> : "No"}</td>
                  <td>{mc.requiresSpecialLicenseClass || "—"}</td>
                  <td>{mc.defaultWeightUnit}</td>
                  <td><LogisticsStatusBadge status={mc.isActive ? "ACTIVE" : "INACTIVE"} /></td>
                  <td>
                    <div style={{ display: "flex", gap: "6px" }}>
                      {perms.canEdit && <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => openModal(mc)}><FaEdit /></button>}
                      {perms.canDelete && <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={() => setDeleteTarget(mc)}><FaTrash /></button>}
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
              <h3 className="logistics-card-title">{editing ? "Edit Material Category" : "Add Material Category"}</h3>
              <button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose} disabled={saving}>Close</button>
            </div>
            <div className="logistics-modal-body">
              <div className="logistics-grid-2">
                <div className="logistics-field"><label>Category Code *</label><input required className="logistics-input" value={form.categoryCode} onChange={(e) => setForm({ ...form, categoryCode: e.target.value })} /></div>
                <div className="logistics-field"><label>Category Name *</label><input required className="logistics-input" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} /></div>
                <div className="logistics-field"><label>Required Licence Class / Hazmat Class</label><input className="logistics-input" placeholder="e.g. HAZMAT, HMV" value={form.requiresSpecialLicenseClass || ""} onChange={(e) => setForm({ ...form, requiresSpecialLicenseClass: e.target.value })} /></div>
                <div className="logistics-field">
                  <label>Default Weight Unit</label>
                  <select className="logistics-select" value={form.defaultWeightUnit} onChange={(e) => setForm({ ...form, defaultWeightUnit: e.target.value })}>
                    <option value="KG">KG</option>
                    <option value="TON">TON</option>
                  </select>
                </div>
              </div>
              <div className="logistics-field" style={{ marginTop: "12px" }}>
                <label>Handling Instructions / Description</label>
                <textarea rows={2} className="logistics-textarea" value={form.description || ""} onChange={(e) => setForm({ ...form, description: e.target.value })} />
              </div>
              <div className="logistics-grid-3" style={{ marginTop: "12px" }}>
                <label className="logistics-checkbox-row"><input type="checkbox" checked={Boolean(form.requiresTemperatureControl)} onChange={(e) => setForm({ ...form, requiresTemperatureControl: e.target.checked })} /> Requires Cold Chain</label>
                <label className="logistics-checkbox-row"><input type="checkbox" checked={Boolean(form.isHazardous)} onChange={(e) => setForm({ ...form, isHazardous: e.target.checked })} /> Hazardous Cargo</label>
                <label className="logistics-checkbox-row"><input type="checkbox" checked={Boolean(form.isActive)} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} /> Active</label>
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
        title="Delete Material Category"
        message={`Delete material category "${deleteTarget?.name}"?`}
        confirmLabel="Delete"
        loading={saving}
        onCancel={() => setDeleteTarget(null)}
        onConfirm={handleConfirmDelete}
      />
    </div>
  );
}

export default MaterialCategoriesTab;
