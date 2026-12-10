import React, { useState } from "react";
import { FaCheck, FaTimes, FaTrash } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import { buildServerUrl } from "../../api/endpoints";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import driverService from "../services/driverService";

function DriverLicencesTab({ driverProfileId, licences, perms, onReload }) {
  const [form, setForm] = useState({
    licenceNumber: "",
    licenceClass: "HMV",
    issuingAuthority: "",
    issueDate: "",
    expiryDate: "",
    hazmatEndorsementExpiry: "",
    file: null,
  });
  const [saving, setSaving] = useState(false);

  const handleAdd = async (e) => {
    e.preventDefault();
    if (!form.licenceNumber.trim() || !form.expiryDate) {
      toastError("Licence number and expiry date are required.");
      return;
    }
    setSaving(true);
    try {
      const fd = new FormData();
      fd.append("licenceNumber", form.licenceNumber.trim());
      fd.append("licenceClass", form.licenceClass);
      if (form.issuingAuthority) fd.append("issuingAuthority", form.issuingAuthority);
      if (form.issueDate) fd.append("issueDate", form.issueDate);
      fd.append("expiryDate", form.expiryDate);
      if (form.hazmatEndorsementExpiry) fd.append("hazmatEndorsementExpiry", form.hazmatEndorsementExpiry);
      if (form.file) fd.append("file", form.file);

      await driverService.addLicence(driverProfileId, fd);
      toastSuccess("Driver licence added.");
      setForm({ licenceNumber: "", licenceClass: "HMV", issuingAuthority: "", issueDate: "", expiryDate: "", hazmatEndorsementExpiry: "", file: null });
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to add licence.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div>
      {perms.canAdd && (
        <form onSubmit={handleAdd} className="logistics-grid-3" style={{ marginBottom: "16px", padding: "12px", background: "var(--bg-subtle, #f8fafc)", borderRadius: "10px" }}>
          <div className="logistics-field"><label>Licence Number *</label><input required className="logistics-input" value={form.licenceNumber} onChange={(e) => setForm({ ...form, licenceNumber: e.target.value })} /></div>
          <div className="logistics-field"><label>Licence Class</label><select className="logistics-select" value={form.licenceClass} onChange={(e) => setForm({ ...form, licenceClass: e.target.value })}><option value="HMV">HMV</option><option value="TRANS">TRANS</option><option value="LMV">LMV</option><option value="HAZMAT">HAZMAT</option></select></div>
          <div className="logistics-field"><label>Expiry Date *</label><input required type="date" className="logistics-input" value={form.expiryDate} onChange={(e) => setForm({ ...form, expiryDate: e.target.value })} /></div>
          <div className="logistics-field"><label>Hazmat Endorsement Expiry</label><input type="date" className="logistics-input" value={form.hazmatEndorsementExpiry} onChange={(e) => setForm({ ...form, hazmatEndorsementExpiry: e.target.value })} /></div>
          <div className="logistics-field"><label>Scan Copy</label><input type="file" className="logistics-input" onChange={(e) => setForm({ ...form, file: e.target.files?.[0] || null })} /></div>
          <div className="logistics-field" style={{ justifyContent: "flex-end" }}>
            <button type="submit" className="logistics-btn logistics-btn-primary logistics-btn-sm" disabled={saving}>{saving ? "Saving..." : "Add Licence"}</button>
          </div>
        </form>
      )}

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead><tr><th>Number</th><th>Class</th><th>Expiry</th><th>Hazmat Exp.</th><th>File</th><th>Verification</th><th>Actions</th></tr></thead>
          <tbody>
            {licences.length === 0 ? (
              <tr><td colSpan={7}><EmptyState message="No licences recorded for this driver." /></td></tr>
            ) : (
              licences.map((l) => (
                <tr key={l.id}>
                  <td><strong>{l.licenceNumber}</strong></td>
                  <td>{l.licenceClass}</td>
                  <td>{String(l.expiryDate).slice(0, 10)}</td>
                  <td>{l.hazmatEndorsementExpiry ? String(l.hazmatEndorsementExpiry).slice(0, 10) : "—"}</td>
                  <td>{l.filePath ? <a href={buildServerUrl(l.filePath)} target="_blank" rel="noreferrer">{l.originalFileName || "View"}</a> : "—"}</td>
                  <td><LogisticsStatusBadge status={l.verificationStatus} /></td>
                  <td>
                    <div style={{ display: "flex", gap: "6px" }}>
                      {perms.canApprove && l.verificationStatus !== "VERIFIED" && (
                        <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-success" onClick={async () => { await driverService.verifyLicence(l.id, { verificationStatus: "VERIFIED" }); toastSuccess("Licence verified."); await onReload(); }}><FaCheck /></button>
                      )}
                      {perms.canReject && l.verificationStatus !== "REJECTED" && (
                        <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={async () => { await driverService.verifyLicence(l.id, { verificationStatus: "REJECTED" }); toastSuccess("Licence rejected."); await onReload(); }}><FaTimes /></button>
                      )}
                      {perms.canDelete && (
                        <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={async () => { await driverService.deleteLicence(l.id); toastSuccess("Licence deleted."); await onReload(); }}><FaTrash /></button>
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

export default DriverLicencesTab;
