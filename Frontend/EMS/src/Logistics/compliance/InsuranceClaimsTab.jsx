import React, { useState } from "react";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import complianceService from "../services/complianceService";

function InsuranceClaimsTab({ items, vehicles, incidents, perms, onReload }) {
  const [form, setForm] = useState({ vehicleId: "", incidentId: "", policyNumber: "", insurerName: "", claimAmount: 0, notes: "" });
  const [saving, setSaving] = useState(false);

  const handleCreate = async (e) => {
    e.preventDefault();
    if (!form.vehicleId) {
      toastError("Select a vehicle.");
      return;
    }
    setSaving(true);
    try {
      await complianceService.createClaim({
        vehicleId: Number(form.vehicleId),
        incidentId: form.incidentId === "" ? null : Number(form.incidentId),
        policyNumber: form.policyNumber,
        insurerName: form.insurerName,
        claimAmount: Number(form.claimAmount || 0),
        notes: form.notes,
      });
      toastSuccess("Insurance claim submitted.");
      setForm({ vehicleId: "", incidentId: "", policyNumber: "", insurerName: "", claimAmount: 0, notes: "" });
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to submit claim.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="logistics-card">
      <div className="logistics-card-header"><h2 className="logistics-card-title">Insurance Claims</h2></div>
      {perms.canAdd && (
        <form onSubmit={handleCreate} className="logistics-grid-3" style={{ marginBottom: "16px", padding: "12px", background: "var(--bg-subtle, #f8fafc)", borderRadius: "10px" }}>
          <div className="logistics-field"><label>Vehicle *</label><select required className="logistics-select" value={form.vehicleId} onChange={(e) => setForm({ ...form, vehicleId: e.target.value })}><option value="">-- Select Vehicle --</option>{vehicles.map((v) => <option key={v.id} value={v.id}>{v.registrationNumber}</option>)}</select></div>
          <div className="logistics-field"><label>Linked Incident</label><select className="logistics-select" value={form.incidentId} onChange={(e) => setForm({ ...form, incidentId: e.target.value })}><option value="">-- Optional --</option>{incidents.map((i) => <option key={i.id} value={i.id}>{i.incidentCode}</option>)}</select></div>
          <div className="logistics-field"><label>Claim Amount</label><input type="number" step="0.01" className="logistics-input" value={form.claimAmount} onChange={(e) => setForm({ ...form, claimAmount: e.target.value })} /></div>
          <div className="logistics-field"><label>Policy #</label><input className="logistics-input" value={form.policyNumber} onChange={(e) => setForm({ ...form, policyNumber: e.target.value })} /></div>
          <div className="logistics-field"><label>Insurer Name</label><input className="logistics-input" value={form.insurerName} onChange={(e) => setForm({ ...form, insurerName: e.target.value })} /></div>
          <div className="logistics-field" style={{ justifyContent: "flex-end" }}><button type="submit" className="logistics-btn logistics-btn-primary" disabled={saving}>{saving ? "Submitting..." : "Submit Claim"}</button></div>
        </form>
      )}
      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead><tr><th>Code</th><th>Vehicle</th><th>Insurer / Policy</th><th>Claim Amount</th><th>Approved</th><th>Status</th><th>Actions</th></tr></thead>
          <tbody>
            {items.length === 0 ? (
              <tr><td colSpan={7}><EmptyState message="No insurance claims submitted." /></td></tr>
            ) : (
              items.map((c) => (
                <tr key={c.id}>
                  <td><strong>{c.claimCode}</strong></td>
                  <td>{c.vehicleRegistrationNumber || c.vehicleId}</td>
                  <td>{c.insurerName || "—"} ({c.policyNumber || "—"})</td>
                  <td>{c.claimAmount}</td>
                  <td>{c.approvedAmount ?? "—"}</td>
                  <td><LogisticsStatusBadge status={c.status} /></td>
                  <td>
                    <div style={{ display: "flex", gap: "6px" }}>
                      {perms.canApprove && c.status !== "APPROVED" && c.status !== "SETTLED" && (
                        <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-success" onClick={async () => { await complianceService.approveClaim(c.id, c.claimAmount); toastSuccess("Claim approved."); await onReload(); }}>Approve</button>
                      )}
                      {perms.canEdit && c.status === "APPROVED" && (
                        <button type="button" className="logistics-btn logistics-btn-sm" onClick={async () => { await complianceService.updateClaimStatus(c.id, { status: "SETTLED" }); toastSuccess("Claim marked settled."); await onReload(); }}>Mark Settled</button>
                      )}
                    </div>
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

export default InsuranceClaimsTab;
