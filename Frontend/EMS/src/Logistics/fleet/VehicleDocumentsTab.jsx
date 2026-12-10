import React, { useState } from "react";
import { FaCheck, FaDownload, FaTimes, FaTrash } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import fleetService from "../services/fleetService";

function getExpiryCountdown(expiryDate) {
  if (!expiryDate) return null;
  const days = Math.ceil((new Date(expiryDate).setHours(0, 0, 0, 0) - new Date().setHours(0, 0, 0, 0)) / 86400000);
  if (days < 0) return { label: `Expired (${Math.abs(days)}d ago)`, tone: "EXPIRED" };
  if (days <= 30) return { label: `${days}d left`, tone: "EXPIRING_SOON" };
  return { label: `${days}d left`, tone: "ACTIVE" };
}

function VehicleDocumentsTab({ vehicleId, documents, perms, onReload }) {
  const [docForm, setDocForm] = useState({ documentType: "RC", documentNumber: "", issueDate: "", expiryDate: "", isMandatory: true, file: null });
  const [submitting, setSubmitting] = useState(false);

  const handleUpload = async (e) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      const fd = new FormData();
      fd.append("documentType", docForm.documentType);
      if (docForm.documentNumber) fd.append("documentNumber", docForm.documentNumber);
      if (docForm.issueDate) fd.append("issueDate", docForm.issueDate);
      if (docForm.expiryDate) fd.append("expiryDate", docForm.expiryDate);
      fd.append("isMandatory", String(docForm.isMandatory));
      if (docForm.file) fd.append("file", docForm.file);
      await fleetService.uploadDocument(vehicleId, fd);
      toastSuccess("Vehicle document uploaded.");
      setDocForm({ documentType: "RC", documentNumber: "", issueDate: "", expiryDate: "", isMandatory: true, file: null });
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to upload document.");
    } finally {
      setSubmitting(false);
    }
  };

  const handleDownload = async (doc) => {
    try {
      const blob = await fleetService.downloadDocumentBlob(doc.id);
      const url = window.URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = doc.originalFileName || `${doc.documentType}-${doc.id}`;
      a.click();
      window.URL.revokeObjectURL(url);
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to download file.");
    }
  };

  return (
    <div>
      {perms.canAdd && (
        <form onSubmit={handleUpload} className="logistics-grid-3" style={{ marginBottom: "16px", padding: "12px", background: "var(--bg-subtle, #f8fafc)", borderRadius: "10px" }}>
          <div className="logistics-field">
            <label>Document Type</label>
            <select className="logistics-select" value={docForm.documentType} onChange={(e) => setDocForm({ ...docForm, documentType: e.target.value })}>
              <option value="RC">RC</option>
              <option value="INSURANCE">INSURANCE</option>
              <option value="FITNESS">FITNESS</option>
              <option value="PERMIT">PERMIT</option>
              <option value="PUC">PUC</option>
              <option value="NATIONAL_PERMIT">NATIONAL_PERMIT</option>
            </select>
          </div>
          <div className="logistics-field"><label>Document Number</label><input className="logistics-input" value={docForm.documentNumber} onChange={(e) => setDocForm({ ...docForm, documentNumber: e.target.value })} /></div>
          <div className="logistics-field"><label>Issue Date</label><input type="date" className="logistics-input" value={docForm.issueDate} onChange={(e) => setDocForm({ ...docForm, issueDate: e.target.value })} /></div>
          <div className="logistics-field"><label>Expiry Date</label><input type="date" className="logistics-input" value={docForm.expiryDate} onChange={(e) => setDocForm({ ...docForm, expiryDate: e.target.value })} /></div>
          <div className="logistics-field"><label>Attachment</label><input type="file" className="logistics-input" onChange={(e) => setDocForm({ ...docForm, file: e.target.files?.[0] || null })} /></div>
          <div className="logistics-field" style={{ justifyContent: "space-between" }}>
            <label className="logistics-checkbox-row"><input type="checkbox" checked={docForm.isMandatory} onChange={(e) => setDocForm({ ...docForm, isMandatory: e.target.checked })} /> Mandatory</label>
            <button type="submit" className="logistics-btn logistics-btn-primary logistics-btn-sm" disabled={submitting}>
              {submitting ? "Uploading..." : "Upload Document"}
            </button>
          </div>
        </form>
      )}

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead>
            <tr><th>Type</th><th>Number</th><th>Expiry</th><th>Countdown</th><th>Verification</th><th>Actions</th></tr>
          </thead>
          <tbody>
            {documents.length === 0 ? (
              <tr><td colSpan={6}><EmptyState message="No documents uploaded for this vehicle." /></td></tr>
            ) : (
              documents.map((d) => {
                const cd = getExpiryCountdown(d.expiryDate);
                return (
                  <tr key={d.id}>
                    <td><strong>{d.documentType}</strong> {d.isMandatory ? "*" : ""}</td>
                    <td>{d.documentNumber || "—"}</td>
                    <td>{d.expiryDate ? String(d.expiryDate).slice(0, 10) : "—"}</td>
                    <td>{cd ? <LogisticsStatusBadge status={cd.tone} label={cd.label} /> : "—"}</td>
                    <td><LogisticsStatusBadge status={d.verificationStatus} /></td>
                    <td>
                      <div style={{ display: "flex", gap: "6px" }}>
                        {perms.canDownload && d.filePath && (
                          <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => handleDownload(d)} title="Download"><FaDownload /></button>
                        )}
                        {perms.canApprove && d.verificationStatus !== "VERIFIED" && (
                          <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-success" onClick={async () => { await fleetService.verifyDocument(d.id, { verificationStatus: "VERIFIED" }); toastSuccess("Verified."); await onReload(); }}><FaCheck /></button>
                        )}
                        {perms.canReject && d.verificationStatus !== "REJECTED" && (
                          <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={async () => { await fleetService.verifyDocument(d.id, { verificationStatus: "REJECTED" }); toastSuccess("Rejected."); await onReload(); }}><FaTimes /></button>
                        )}
                        {perms.canDelete && (
                          <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={async () => { await fleetService.deleteDocument(d.id); toastSuccess("Deleted."); await onReload(); }}><FaTrash /></button>
                        )}
                      </div>
                    </td>
                  </tr>
                );
              })
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}

export default VehicleDocumentsTab;
