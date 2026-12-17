import React, { useState } from "react";
import { FaEdit, FaMapPin, FaTrash } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import LogisticsModal from "../components/LogisticsModal";
import logisticsMastersService from "../services/logisticsMastersService";

const EMPTY_ADDR = {
  addressLabel: "",
  addressLine1: "",
  addressLine2: "",
  city: "",
  state: "",
  postalCode: "",
  country: "India",
  latitude: "",
  longitude: "",
  contactName: "",
  contactPhone: "",
  isDefaultPickup: false,
  isDefaultDrop: false,
  isActive: true,
};

function CustomerAddressesModal({ customer, perms, onClose, onReload }) {
  const [editingAddr, setEditingAddr] = useState(null);
  const [addrForm, setAddrForm] = useState(EMPTY_ADDR);
  const [saving, setSaving] = useState(false);

  if (!customer) return null;

  const addresses = customer.addresses || [];

  const handleSaveAddr = async (e) => {
    e.preventDefault();
    if (!addrForm.addressLabel.trim() || !addrForm.addressLine1.trim() || !addrForm.city.trim()) {
      toastError("Address label, line 1, and city are required.");
      return;
    }
    setSaving(true);
    try {
      const payload = {
        ...addrForm,
        latitude: addrForm.latitude === "" || addrForm.latitude == null ? null : Number(addrForm.latitude),
        longitude: addrForm.longitude === "" || addrForm.longitude == null ? null : Number(addrForm.longitude),
      };
      if (editingAddr) {
        await logisticsMastersService.updateCustomerAddress(customer.id, editingAddr.id, payload);
        toastSuccess("Customer address updated.");
      } else {
        await logisticsMastersService.createCustomerAddress(customer.id, payload);
        toastSuccess("Customer address added.");
      }
      setEditingAddr(null);
      setAddrForm(EMPTY_ADDR);
      await onReload();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to save customer address.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <LogisticsModal open busy={saving} onClose={onClose} modalStyle={{ maxWidth: "880px" }}>
      {({ requestClose }) => (
        <>
          <div className="logistics-modal-header">
            <h3 className="logistics-card-title">
              <FaMapPin /> Addresses for {customer.customerName} ({customer.customerCode})
            </h3>
            <button type="button" className="logistics-btn logistics-btn-sm" onClick={requestClose} disabled={saving}>Close</button>
          </div>

        <div className="logistics-modal-body">
          {(perms.canAdd || (editingAddr && perms.canEdit)) && (
            <form onSubmit={handleSaveAddr} style={{ padding: "14px", background: "var(--bg-subtle, rgba(148, 163, 184, 0.08))", borderRadius: "10px", marginBottom: "16px" }}>
              <div className="logistics-grid-3">
                <div className="logistics-field"><label>Address Label *</label><input required className="logistics-input" placeholder="e.g. Warehouse A" value={addrForm.addressLabel} onChange={(e) => setAddrForm({ ...addrForm, addressLabel: e.target.value })} /></div>
                <div className="logistics-field"><label>Address Line 1 *</label><input required className="logistics-input" value={addrForm.addressLine1} onChange={(e) => setAddrForm({ ...addrForm, addressLine1: e.target.value })} /></div>
                <div className="logistics-field"><label>City *</label><input required className="logistics-input" value={addrForm.city} onChange={(e) => setAddrForm({ ...addrForm, city: e.target.value })} /></div>
                <div className="logistics-field"><label>State</label><input className="logistics-input" value={addrForm.state || ""} onChange={(e) => setAddrForm({ ...addrForm, state: e.target.value })} /></div>
                <div className="logistics-field"><label>Latitude</label><input type="number" step="0.000001" className="logistics-input" value={addrForm.latitude} onChange={(e) => setAddrForm({ ...addrForm, latitude: e.target.value })} /></div>
                <div className="logistics-field"><label>Longitude</label><input type="number" step="0.000001" className="logistics-input" value={addrForm.longitude} onChange={(e) => setAddrForm({ ...addrForm, longitude: e.target.value })} /></div>
              </div>
              <div className="logistics-toolbar" style={{ marginTop: "12px", marginBottom: 0 }}>
                <div className="logistics-toolbar-group">
                  <label className="logistics-checkbox-row"><input type="checkbox" checked={Boolean(addrForm.isDefaultPickup)} onChange={(e) => setAddrForm({ ...addrForm, isDefaultPickup: e.target.checked })} /> Default Pickup</label>
                  <label className="logistics-checkbox-row"><input type="checkbox" checked={Boolean(addrForm.isDefaultDrop)} onChange={(e) => setAddrForm({ ...addrForm, isDefaultDrop: e.target.checked })} /> Default Drop</label>
                </div>
                <div style={{ display: "flex", gap: "8px" }}>
                  {editingAddr && (
                    <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => { setEditingAddr(null); setAddrForm(EMPTY_ADDR); }}>Cancel Edit</button>
                  )}
                  <button type="submit" className="logistics-btn logistics-btn-primary logistics-btn-sm" disabled={saving}>
                    {saving ? "Saving..." : editingAddr ? "Update Address" : "Add Address"}
                  </button>
                </div>
              </div>
            </form>
          )}

          <div className="logistics-table-wrap">
            <table className="logistics-table">
              <thead>
                <tr><th>Label</th><th>Address</th><th>City / State</th><th>Lat / Lng</th><th>Defaults</th><th>Actions</th></tr>
              </thead>
              <tbody>
                {addresses.length === 0 ? (
                  <tr><td colSpan={6}><EmptyState message="No addresses registered for this customer." /></td></tr>
                ) : (
                  addresses.map((a) => (
                    <tr key={a.id}>
                      <td><strong>{a.addressLabel}</strong></td>
                      <td>{a.addressLine1}</td>
                      <td>{a.city}{a.state ? `, ${a.state}` : ""}</td>
                      <td>{a.latitude != null && a.longitude != null ? `${a.latitude}, ${a.longitude}` : "—"}</td>
                      <td>
                        <div style={{ display: "flex", gap: "6px" }}>
                          {a.isDefaultPickup && <LogisticsStatusBadge status="ACTIVE" label="Default Pickup" />}
                          {a.isDefaultDrop && <LogisticsStatusBadge status="OPEN" label="Default Drop" />}
                        </div>
                      </td>
                      <td>
                        <div style={{ display: "flex", gap: "6px" }}>
                          {perms.canEdit && (
                            <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => { setEditingAddr(a); setAddrForm({ ...EMPTY_ADDR, ...a, latitude: a.latitude ?? "", longitude: a.longitude ?? "" }); }}>
                              <FaEdit />
                            </button>
                          )}
                          {perms.canDelete && (
                            <button
                              type="button"
                              className="logistics-btn logistics-btn-sm logistics-btn-danger"
                              onClick={async () => {
                                try {
                                  await logisticsMastersService.deleteCustomerAddress(customer.id, a.id);
                                  toastSuccess("Address removed.");
                                  await onReload();
                                } catch (err) {
                                  toastError(err?.response?.data?.message || "Failed to delete address.");
                                }
                              }}
                            >
                              <FaTrash />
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
        </div>
        </>
      )}
    </LogisticsModal>
  );
}

export default CustomerAddressesModal;
