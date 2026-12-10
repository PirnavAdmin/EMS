import React, { useMemo, useState } from "react";
import { FaCheck, FaPlus } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import complianceService from "../services/complianceService";

function VehicleInspectionsTab({ items, vehicles, templates, perms, onReload }) {
  const [form, setForm] = useState({ vehicleId: "", templateId: "", overallStatus: "PASSED", blocksDispatch: false, notes: "" });
  const [checklistResults, setChecklistResults] = useState({});
  const [saving, setSaving] = useState(false);

  const selectedTemplateItems = useMemo(() => {
    const t = templates.find((x) => String(x.id) === String(form.templateId));
    if (!t?.checklistItemsJson) return [];
    try {
      const arr = JSON.parse(t.checklistItemsJson);
      return Array.isArray(arr) ? arr.map((x) => (typeof x === "string" ? x : x?.label || String(x))) : [];
    } catch {
      return [];
    }
  }, [templates, form.templateId]);

  const handleTemplateSelect = (templateId) => {
    const t = templates.find((x) => String(x.id) === String(templateId));
    let nextResults = {};
    if (t?.checklistItemsJson) {
      try {
        const arr = JSON.parse(t.checklistItemsJson);
        if (Array.isArray(arr)) {
          arr.forEach((item) => {
            const label = typeof item === "string" ? item : item?.label || String(item);
            nextResults[label] = "PASS";
          });
        }
      } catch {
        nextResults = {};
      }
    }
    setChecklistResults(nextResults);
    setForm((prev) => ({ ...prev, templateId }));
  };

  const handleToggleItem = (label, status) => {
    const updated = { ...checklistResults, [label]: status };
    setChecklistResults(updated);
    const anyFailed = Object.values(updated).some((v) => v === "FAIL");
    setForm((prev) => ({
      ...prev,
      overallStatus: anyFailed ? "FAILED" : "PASSED",
      blocksDispatch: anyFailed ? true : prev.blocksDispatch,
    }));
  };

  const handleCreate = async (e) => {
    e.preventDefault();
    if (!form.vehicleId) {
      toastError("Select a vehicle.");
      return;
    }
    setSaving(true);
    try {
      await complianceService.createInspection({
        vehicleId: Number(form.vehicleId),
        templateId: form.templateId === "" ? null : Number(form.templateId),
        overallStatus: form.overallStatus,
        blocksDispatch: form.overallStatus === "FAILED" ? form.blocksDispatch : false,
        checklistResultsJson: Object.keys(checklistResults).length ? JSON.stringify(checklistResults) : null,
        notes: form.notes,
      });
      toastSuccess("Vehicle inspection recorded.");
      setForm({ vehicleId: "", templateId: "", overallStatus: "PASSED", blocksDispatch: false, notes: "" });
      setChecklistResults({});
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to record inspection.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="logistics-card">
      <div className="logistics-card-header"><h2 className="logistics-card-title">Vehicle Inspections</h2></div>

      {perms.canAdd && (
        <form onSubmit={handleCreate} style={{ marginBottom: "16px", padding: "14px", background: "var(--bg-subtle, #f8fafc)", borderRadius: "10px" }}>
          <div className="logistics-grid-3">
            <div className="logistics-field">
              <label>Vehicle *</label>
              <select required className="logistics-select" value={form.vehicleId} onChange={(e) => setForm({ ...form, vehicleId: e.target.value })}>
                <option value="">-- Select Vehicle --</option>
                {vehicles.map((v) => <option key={v.id} value={v.id}>{v.registrationNumber} ({v.currentStatus})</option>)}
              </select>
            </div>
            <div className="logistics-field">
              <label>Checklist Template (Optional)</label>
              <select className="logistics-select" value={form.templateId} onChange={(e) => handleTemplateSelect(e.target.value)}>
                <option value="">-- Ad-hoc Inspection --</option>
                {templates.map((t) => <option key={t.id} value={t.id}>{t.templateName}</option>)}
              </select>
            </div>
            <div className="logistics-field">
              <label>Overall Status *</label>
              <select className="logistics-select" value={form.overallStatus} onChange={(e) => setForm({ ...form, overallStatus: e.target.value })}>
                <option value="PASSED">PASSED</option>
                <option value="FAILED">FAILED</option>
                <option value="CONDITIONAL">CONDITIONAL</option>
              </select>
            </div>
          </div>

          {selectedTemplateItems.length > 0 && (
            <div style={{ marginTop: "12px", display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(260px, 1fr))", gap: "8px" }}>
              {selectedTemplateItems.map((label) => (
                <div key={label} style={{ display: "flex", justifyContent: "space-between", alignItems: "center", padding: "8px 10px", background: "var(--bg-card, #fff)", border: "1px solid var(--border-soft, #e2e8f0)", borderRadius: "8px" }}>
                  <span style={{ fontSize: "12.5px", fontWeight: 600 }}>{label}</span>
                  <div style={{ display: "flex", gap: "4px" }}>
                    <button type="button" className={`logistics-btn logistics-btn-sm ${checklistResults[label] === "PASS" ? "logistics-btn-success" : ""}`} onClick={() => handleToggleItem(label, "PASS")}>Pass</button>
                    <button type="button" className={`logistics-btn logistics-btn-sm ${checklistResults[label] === "FAIL" ? "logistics-btn-danger" : ""}`} onClick={() => handleToggleItem(label, "FAIL")}>Fail</button>
                  </div>
                </div>
              ))}
            </div>
          )}

          <div className="logistics-grid-3" style={{ marginTop: "12px", alignItems: "end" }}>
            <div className="logistics-field"><label>Notes</label><input className="logistics-input" value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} /></div>
            <label className="logistics-checkbox-row"><input type="checkbox" disabled={form.overallStatus !== "FAILED"} checked={form.blocksDispatch} onChange={(e) => setForm({ ...form, blocksDispatch: e.target.checked })} /> Blocks Dispatch (on FAILED)</label>
            <button type="submit" className="logistics-btn logistics-btn-primary" disabled={saving}><FaPlus /> {saving ? "Recording..." : "Record Inspection"}</button>
          </div>
        </form>
      )}

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead><tr><th>Code</th><th>Vehicle</th><th>Inspector</th><th>Date</th><th>Overall Status</th><th>Dispatch Block</th><th>Sign-Off</th></tr></thead>
          <tbody>
            {items.length === 0 ? (
              <tr><td colSpan={7}><EmptyState message="No vehicle inspections recorded yet." /></td></tr>
            ) : (
              items.map((i) => (
                <tr key={i.id}>
                  <td><strong>{i.inspectionCode}</strong></td>
                  <td>{i.vehicleRegistrationNumber || i.vehicleId}</td>
                  <td>{i.inspectorName || "—"}</td>
                  <td>{new Date(i.inspectionDate).toLocaleDateString()}</td>
                  <td><LogisticsStatusBadge status={i.overallStatus || i.overallResult} /></td>
                  <td>{i.blocksDispatch ? <LogisticsStatusBadge status={i.blockCleared ? "CLEAR" : "BLOCKED"} label={i.blockCleared ? "CLEARED" : "BLOCKING"} /> : "None"}</td>
                  <td>
                    {perms.canApprove && i.blocksDispatch && !i.blockCleared ? (
                      <button
                        type="button"
                        className="logistics-btn logistics-btn-sm logistics-btn-success"
                        onClick={async () => {
                          await complianceService.signoffInspection(i.id, "Admin sign-off");
                          toastSuccess("Dispatch block signed off.");
                          await onReload();
                        }}
                      >
                        <FaCheck /> Admin Sign-Off
                      </button>
                    ) : (
                      i.signoffBy ? `Signed by ${i.signoffBy}` : "—"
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

export default VehicleInspectionsTab;
