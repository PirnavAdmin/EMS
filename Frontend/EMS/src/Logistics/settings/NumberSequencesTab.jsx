import React, { useMemo, useState } from "react";
import { FaEdit, FaEye, FaPlus } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import LogisticsModal from "../components/LogisticsModal";
import logisticsSettingsService from "../services/logisticsSettingsService";

const STANDARD_KEYS = ["VEH", "DRV", "LOC", "RTE", "CUST", "RATE", "MNT", "INSP", "INC", "CLM", "VIOL", "BKG", "TRP", "INV"];

const EMPTY_SEQUENCE = {
  sequenceKey: "",
  prefix: "",
  dateFormat: "NONE",
  paddingLength: 4,
  currentNumber: 0,
  resetPeriod: "NEVER",
  isActive: true,
};

function NumberSequencesTab({ sequences, canAdd, canEdit, onReload }) {
  const [modalOpen, setModalOpen] = useState(false);
  const [editingSeq, setEditingSeq] = useState(null);
  const [seqForm, setSeqForm] = useState(EMPTY_SEQUENCE);
  const [saving, setSaving] = useState(false);
  const [previewMap, setPreviewMap] = useState({});

  const mergedRows = useMemo(() => {
    const byKey = new Map(
      (sequences || []).map((s) => [String(s.sequenceKey || "").toUpperCase(), s])
    );
    const ordered = STANDARD_KEYS.map((key) => {
      const existing = byKey.get(key);
      if (existing) {
        byKey.delete(key);
        return existing;
      }
      return {
        id: null,
        sequenceKey: key,
        prefix: `${key}-`,
        dateFormat: "NONE",
        paddingLength: 4,
        currentNumber: 0,
        resetPeriod: "NEVER",
        isActive: true,
        previewCode: `${key}-0001`,
        uninitialized: true,
      };
    });
    return [...ordered, ...Array.from(byKey.values())];
  }, [sequences]);

  const openModal = (seq = null) => {
    setEditingSeq(seq?.id ? seq : null);
    setSeqForm(
      seq
        ? {
            sequenceKey: seq.sequenceKey,
            prefix: seq.prefix,
            dateFormat: seq.dateFormat || "NONE",
            paddingLength: seq.paddingLength ?? 4,
            currentNumber: seq.currentNumber ?? 0,
            resetPeriod: seq.resetPeriod || "NEVER",
            isActive: seq.isActive !== false,
          }
        : EMPTY_SEQUENCE
    );
    setModalOpen(true);
  };

  const handleSave = async (e) => {
    e.preventDefault();
    if (!seqForm.sequenceKey.trim() || !seqForm.prefix.trim()) {
      toastError("Sequence key and prefix are required.");
      return;
    }
    setSaving(true);
    try {
      const payload = {
        ...seqForm,
        sequenceKey: seqForm.sequenceKey.trim().toUpperCase(),
        prefix: seqForm.prefix.trim(),
        paddingLength: Number(seqForm.paddingLength),
        currentNumber: Number(seqForm.currentNumber),
      };
      if (editingSeq?.id) {
        await logisticsSettingsService.updateNumberSequence(editingSeq.id, payload);
        toastSuccess("Number sequence updated.");
      } else {
        await logisticsSettingsService.createNumberSequence(payload);
        toastSuccess("Number sequence saved.");
      }
      setModalOpen(false);
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to save number sequence.");
    } finally {
      setSaving(false);
    }
  };

  const handlePreview = async (key) => {
    try {
      const data = await logisticsSettingsService.previewNumberSequence(key);
      setPreviewMap((prev) => ({ ...prev, [key]: data?.previewCode || "" }));
      toastSuccess(`Next ${key} preview: ${data?.previewCode || ""}`);
    } catch (err) {
      toastError(err?.response?.data?.message || `Failed to preview ${key}`);
    }
  };

  return (
    <div className="logistics-card">
      <div className="logistics-toolbar">
        <div>
          <h2 className="logistics-card-title">Document Number Sequences</h2>
          <div style={{ fontSize: "12.5px", color: "#64748b" }}>
            Standard keys across Group 1–3 (`VEH`, `DRV`, `LOC`, `RTE`, `CUST`, `RATE`, `MNT`, `INSP`, `INC`, `CLM`, `VIOL`, `BKG`, `TRP`, `INV`).
          </div>
        </div>
        {canAdd && (
          <button type="button" className="logistics-btn logistics-btn-primary" onClick={() => openModal(null)}>
            <FaPlus /> Add Custom Sequence
          </button>
        )}
      </div>

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead>
            <tr>
              <th>Key</th>
              <th>Prefix</th>
              <th>Date Format</th>
              <th>Padding</th>
              <th>Current #</th>
              <th>Reset</th>
              <th>Next Preview</th>
              <th>Status</th>
              <th>Actions</th>
            </tr>
          </thead>
          <tbody>
            {mergedRows.length === 0 ? (
              <tr><td colSpan={9}><EmptyState message="No number sequences found." /></td></tr>
            ) : (
              mergedRows.map((seq) => (
                <tr key={seq.sequenceKey}>
                  <td><strong>{seq.sequenceKey}</strong></td>
                  <td>{seq.prefix}</td>
                  <td>{seq.dateFormat}</td>
                  <td>{seq.paddingLength}</td>
                  <td>{seq.currentNumber}</td>
                  <td>{seq.resetPeriod}</td>
                  <td><code>{previewMap[seq.sequenceKey] || seq.previewCode}</code></td>
                  <td>
                    <LogisticsStatusBadge
                      status={seq.uninitialized ? "PENDING" : seq.isActive ? "ACTIVE" : "INACTIVE"}
                      label={seq.uninitialized ? "DEFAULT" : seq.isActive ? "ACTIVE" : "INACTIVE"}
                    />
                  </td>
                  <td>
                    <div style={{ display: "flex", gap: "6px" }}>
                      <button
                        type="button"
                        className="logistics-btn logistics-btn-sm"
                        onClick={() => handlePreview(seq.sequenceKey)}
                      >
                        <FaEye /> Preview Next Code
                      </button>
                      {(seq.id ? canEdit : canAdd) && (
                        <button
                          type="button"
                          className="logistics-btn logistics-btn-sm"
                          onClick={() => openModal(seq)}
                        >
                          <FaEdit /> {seq.id ? "Edit" : "Configure"}
                        </button>
                      )}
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
              <h3 className="logistics-card-title">{editingSeq ? "Edit Number Sequence" : "Configure Number Sequence"}</h3>
              <button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose} disabled={saving}>Close</button>
            </div>
            <div className="logistics-modal-body">
              <div className="logistics-grid-2">
                <div className="logistics-field">
                  <label>Sequence Key *</label>
                  <input
                    required
                    className="logistics-input"
                    value={seqForm.sequenceKey}
                    disabled={Boolean(editingSeq)}
                    onChange={(e) => setSeqForm({ ...seqForm, sequenceKey: e.target.value })}
                  />
                </div>
                <div className="logistics-field">
                  <label>Prefix *</label>
                  <input
                    required
                    className="logistics-input"
                    value={seqForm.prefix}
                    onChange={(e) => setSeqForm({ ...seqForm, prefix: e.target.value })}
                  />
                </div>
                <div className="logistics-field">
                  <label>Date Format</label>
                  <select className="logistics-select" value={seqForm.dateFormat} onChange={(e) => setSeqForm({ ...seqForm, dateFormat: e.target.value })}>
                    <option value="NONE">NONE</option>
                    <option value="YYYYMM">YYYYMM</option>
                    <option value="YYYYMMDD">YYYYMMDD</option>
                  </select>
                </div>
                <div className="logistics-field">
                  <label>Reset Period</label>
                  <select className="logistics-select" value={seqForm.resetPeriod} onChange={(e) => setSeqForm({ ...seqForm, resetPeriod: e.target.value })}>
                    <option value="NEVER">NEVER</option>
                    <option value="MONTHLY">MONTHLY</option>
                    <option value="YEARLY">YEARLY</option>
                  </select>
                </div>
                <div className="logistics-field">
                  <label>Padding Length</label>
                  <input type="number" min={1} max={12} className="logistics-input" value={seqForm.paddingLength} onChange={(e) => setSeqForm({ ...seqForm, paddingLength: e.target.value })} />
                </div>
                <div className="logistics-field">
                  <label>Current Number</label>
                  <input type="number" min={0} className="logistics-input" value={seqForm.currentNumber} onChange={(e) => setSeqForm({ ...seqForm, currentNumber: e.target.value })} />
                </div>
              </div>
              <div style={{ marginTop: "12px" }}>
                <label className="logistics-checkbox-row">
                  <input type="checkbox" checked={Boolean(seqForm.isActive)} onChange={(e) => setSeqForm({ ...seqForm, isActive: e.target.checked })} />
                  Active Sequence
                </label>
              </div>
            </div>
            <div className="logistics-modal-footer">
              <button type="button" className="logistics-btn" onClick={() => setModalOpen(false)} disabled={saving}>Cancel</button>
              <button type="submit" className="logistics-btn logistics-btn-primary" disabled={saving}>
                {saving ? "Saving..." : "Save Sequence"}
              </button>
            </div>
          </form>
        )}
      </LogisticsModal>
    </div>
  );
}

export default NumberSequencesTab;
