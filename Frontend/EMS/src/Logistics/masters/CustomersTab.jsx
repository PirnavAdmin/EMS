import React, { useMemo, useState } from "react";
import { FaEdit, FaMapPin, FaPlus, FaSearch, FaTrash } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import ConfirmActionModal from "../components/ConfirmActionModal";
import LogisticsModal from "../components/LogisticsModal";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import logisticsMastersService from "../services/logisticsMastersService";
import CustomerAddressesModal from "./CustomerAddressesModal";

const EMPTY_CUST = {
  customerCode: "",
  customerName: "",
  customerType: "CORPORATE",
  contactPerson: "",
  phone: "",
  email: "",
  taxNumber: "",
  creditLimit: 0,
  paymentTermsDays: 30,
  billingAddress: "",
  notes: "",
  isActive: true,
};

function CustomersTab({ items, perms, onReload }) {
  const [search, setSearch] = useState("");
  const [custModal, setCustModal] = useState(false);
  const [editingCust, setEditingCust] = useState(null);
  const [custForm, setCustForm] = useState(EMPTY_CUST);
  const [saving, setSaving] = useState(false);
  const [addressCustomerId, setAddressCustomerId] = useState(null);
  const [deleteTarget, setDeleteTarget] = useState(null);

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return items;
    return items.filter((c) =>
      `${c.customerCode || ""} ${c.customerName || ""} ${c.contactPerson || ""}`.toLowerCase().includes(q)
    );
  }, [items, search]);

  const activeAddressCustomer = useMemo(
    () => items.find((c) => c.id === addressCustomerId) || null,
    [items, addressCustomerId]
  );

  const openCustModal = (cust = null) => {
    setEditingCust(cust);
    setCustForm(cust ? { ...EMPTY_CUST, ...cust } : EMPTY_CUST);
    setCustModal(true);
  };

  const handleSaveCust = async (e) => {
    e.preventDefault();
    if (!custForm.customerName.trim()) {
      toastError("Customer name is required.");
      return;
    }
    setSaving(true);
    try {
      const payload = {
        ...custForm,
        creditLimit: Number(custForm.creditLimit || 0),
        paymentTermsDays: Number(custForm.paymentTermsDays || 30),
      };
      if (editingCust) {
        await logisticsMastersService.updateCustomer(editingCust.id, payload);
        toastSuccess("Customer updated.");
      } else {
        await logisticsMastersService.createCustomer(payload);
        toastSuccess("Customer created.");
      }
      setCustModal(false);
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to save customer.");
    } finally {
      setSaving(false);
    }
  };

  const handleConfirmDelete = async () => {
    if (!deleteTarget) return;
    setSaving(true);
    try {
      await logisticsMastersService.deleteCustomer(deleteTarget.id);
      toastSuccess("Customer deleted.");
      setDeleteTarget(null);
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to delete customer.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="logistics-card">
      <div className="logistics-toolbar">
        <div className="logistics-toolbar-group">
          <h2 className="logistics-card-title">Customers & Addresses</h2>
          <div style={{ position: "relative" }}>
            <input
              className="logistics-input"
              style={{ width: "240px", paddingLeft: "30px" }}
              placeholder="Search customer code or name..."
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
            <FaSearch style={{ position: "absolute", left: "10px", top: "11px", color: "#94a3b8", fontSize: "12px" }} />
          </div>
        </div>
        {perms.canAdd && (
          <button type="button" className="logistics-btn logistics-btn-primary" onClick={() => openCustModal(null)}>
            <FaPlus /> Add Customer
          </button>
        )}
      </div>

      <div className="logistics-table-wrap">
        <table className="logistics-table">
          <thead>
            <tr>
              <th>Code</th>
              <th>Customer Name</th>
              <th>Type</th>
              <th>Contact</th>
              <th>Terms (Days)</th>
              <th>Addresses</th>
              <th>Status</th>
              <th>Actions</th>
            </tr>
          </thead>
          <tbody>
            {filtered.length === 0 ? (
              <tr><td colSpan={8}><EmptyState message="No logistics customers found." /></td></tr>
            ) : (
              filtered.map((c) => (
                <tr key={c.id}>
                  <td><strong>{c.customerCode}</strong></td>
                  <td>{c.customerName}</td>
                  <td>{c.customerType}</td>
                  <td>{c.contactPerson || "—"} {c.phone ? `(${c.phone})` : ""}</td>
                  <td>{c.paymentTermsDays}</td>
                  <td>
                    <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => setAddressCustomerId(c.id)}>
                      <FaMapPin /> Manage ({(c.addresses || []).length})
                    </button>
                  </td>
                  <td><LogisticsStatusBadge status={c.isActive ? "ACTIVE" : "INACTIVE"} /></td>
                  <td>
                    <div style={{ display: "flex", gap: "6px" }}>
                      {perms.canEdit && <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => openCustModal(c)}><FaEdit /></button>}
                      {perms.canDelete && <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={() => setDeleteTarget(c)}><FaTrash /></button>}
                    </div>
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>

      <LogisticsModal open={custModal} busy={saving} onClose={() => setCustModal(false)}>
        {({ requestClose }) => (
          <form onSubmit={handleSaveCust}>
            <div className="logistics-modal-header">
              <h3 className="logistics-card-title">{editingCust ? "Edit Customer" : "Add Customer"}</h3>
              <button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose} disabled={saving}>Close</button>
            </div>
            <div className="logistics-modal-body">
              <div className="logistics-grid-2">
                <div className="logistics-field"><label>Customer Code (blank = auto CUST)</label><input className="logistics-input" value={custForm.customerCode || ""} onChange={(e) => setCustForm({ ...custForm, customerCode: e.target.value })} /></div>
                <div className="logistics-field"><label>Customer Name *</label><input required className="logistics-input" value={custForm.customerName} onChange={(e) => setCustForm({ ...custForm, customerName: e.target.value })} /></div>
                <div className="logistics-field"><label>Customer Type</label><select className="logistics-select" value={custForm.customerType} onChange={(e) => setCustForm({ ...custForm, customerType: e.target.value })}><option value="CORPORATE">CORPORATE</option><option value="BROKER">BROKER</option><option value="RETAIL">RETAIL</option></select></div>
                <div className="logistics-field"><label>Contact Person</label><input className="logistics-input" value={custForm.contactPerson || ""} onChange={(e) => setCustForm({ ...custForm, contactPerson: e.target.value })} /></div>
                <div className="logistics-field"><label>Phone</label><input className="logistics-input" value={custForm.phone || ""} onChange={(e) => setCustForm({ ...custForm, phone: e.target.value })} /></div>
                <div className="logistics-field"><label>Email</label><input type="email" className="logistics-input" value={custForm.email || ""} onChange={(e) => setCustForm({ ...custForm, email: e.target.value })} /></div>
                <div className="logistics-field"><label>Tax / GST #</label><input className="logistics-input" value={custForm.taxNumber || ""} onChange={(e) => setCustForm({ ...custForm, taxNumber: e.target.value })} /></div>
                <div className="logistics-field" style={{ justifyContent: "flex-end" }}><label className="logistics-checkbox-row"><input type="checkbox" checked={Boolean(custForm.isActive)} onChange={(e) => setCustForm({ ...custForm, isActive: e.target.checked })} /> Active</label></div>
                <div className="logistics-field"><label>Payment Terms (Days)</label><input type="number" className="logistics-input" value={custForm.paymentTermsDays} onChange={(e) => setCustForm({ ...custForm, paymentTermsDays: e.target.value })} /></div>
              </div>
              <div className="logistics-field" style={{ marginTop: "12px" }}><label>Billing Address</label><textarea rows={2} className="logistics-textarea" value={custForm.billingAddress || ""} onChange={(e) => setCustForm({ ...custForm, billingAddress: e.target.value })} /></div>
            </div>
            <div className="logistics-modal-footer">
              <button type="button" className="logistics-btn" onClick={() => setCustModal(false)} disabled={saving}>Cancel</button>
              <button type="submit" className="logistics-btn logistics-btn-primary" disabled={saving}>{saving ? "Saving..." : "Save Customer"}</button>
            </div>
          </form>
        )}
      </LogisticsModal>

      <CustomerAddressesModal
        customer={activeAddressCustomer}
        perms={perms}
        onClose={() => setAddressCustomerId(null)}
        onReload={onReload}
      />

      <ConfirmActionModal
        open={Boolean(deleteTarget)}
        title="Delete Customer"
        message={`Delete customer "${deleteTarget?.customerName}"?`}
        confirmLabel="Delete"
        loading={saving}
        onCancel={() => setDeleteTarget(null)}
        onConfirm={handleConfirmDelete}
      />
    </div>
  );
}

export default CustomersTab;
