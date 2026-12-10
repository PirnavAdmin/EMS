import React, { useState } from "react";
import { FaCalculator } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import logisticsMastersService from "../services/logisticsMastersService";

function QuoteSimulatorTab({ customers, routes, vehicleTypes, categories, audits, perms, onReload }) {
  const [req, setReq] = useState({
    customerId: "",
    routeId: "",
    vehicleTypeId: "",
    materialCategoryId: "",
    distanceKm: 120,
    weightKg: 1500,
    manualOverrideAmount: "",
    overrideReason: "",
    recordOverrideAudit: false,
  });
  const [quote, setQuote] = useState(null);
  const [calculating, setCalculating] = useState(false);

  const handleCalculate = async (e) => {
    e.preventDefault();
    setCalculating(true);
    try {
      const payload = {
        customerId: req.customerId === "" ? null : Number(req.customerId),
        routeId: req.routeId === "" ? null : Number(req.routeId),
        vehicleTypeId: req.vehicleTypeId === "" ? null : Number(req.vehicleTypeId),
        materialCategoryId: req.materialCategoryId === "" ? null : Number(req.materialCategoryId),
        distanceKm: Number(req.distanceKm || 0),
        weightKg: Number(req.weightKg || 0),
        manualOverrideAmount: req.manualOverrideAmount === "" ? null : Number(req.manualOverrideAmount),
        overrideReason: req.overrideReason || null,
        recordOverrideAudit: Boolean(req.manualOverrideAmount !== "" && req.recordOverrideAudit),
      };
      const res = await logisticsMastersService.calculateQuote(payload);
      setQuote(res);
      if (payload.recordOverrideAudit) {
        toastSuccess("Quote calculated and rate override logged.");
        await onReload();
      }
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to calculate quote.");
    } finally {
      setCalculating(false);
    }
  };

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "18px" }}>
      <form onSubmit={handleCalculate} className="logistics-card">
        <div className="logistics-card-header">
          <h2 className="logistics-card-title"><FaCalculator /> Quote Simulator</h2>
          <button type="submit" className="logistics-btn logistics-btn-primary" disabled={calculating}>
            <FaCalculator /> {calculating ? "Calculating..." : "Calculate Quote"}
          </button>
        </div>

        <div className="logistics-grid-3">
          <div className="logistics-field"><label>Customer</label><select className="logistics-select" value={req.customerId} onChange={(e) => setReq({ ...req, customerId: e.target.value })}><option value="">-- Any --</option>{customers.map((c) => <option key={c.id} value={c.id}>{c.customerName}</option>)}</select></div>
          <div className="logistics-field"><label>Route</label><select className="logistics-select" value={req.routeId} onChange={(e) => setReq({ ...req, routeId: e.target.value })}><option value="">-- Any --</option>{routes.map((r) => <option key={r.id} value={r.id}>{r.routeName}</option>)}</select></div>
          <div className="logistics-field"><label>Vehicle Type</label><select className="logistics-select" value={req.vehicleTypeId} onChange={(e) => setReq({ ...req, vehicleTypeId: e.target.value })}><option value="">-- Any --</option>{vehicleTypes.map((v) => <option key={v.id} value={v.id}>{v.name}</option>)}</select></div>
          <div className="logistics-field"><label>Material Category</label><select className="logistics-select" value={req.materialCategoryId} onChange={(e) => setReq({ ...req, materialCategoryId: e.target.value })}><option value="">-- Any --</option>{categories.map((m) => <option key={m.id} value={m.id}>{m.name}</option>)}</select></div>
          <div className="logistics-field"><label>Distance (KM)</label><input type="number" step="0.1" className="logistics-input" value={req.distanceKm} onChange={(e) => setReq({ ...req, distanceKm: e.target.value })} /></div>
          <div className="logistics-field"><label>Weight (KG)</label><input type="number" step="0.1" className="logistics-input" value={req.weightKg} onChange={(e) => setReq({ ...req, weightKg: e.target.value })} /></div>

          {(perms.canEdit || perms.canApprove) && (
            <>
              <div className="logistics-field"><label>Manual Override Amount (Optional)</label><input type="number" step="0.01" className="logistics-input" value={req.manualOverrideAmount} onChange={(e) => setReq({ ...req, manualOverrideAmount: e.target.value })} /></div>
              <div className="logistics-field"><label>Override Reason</label><input className="logistics-input" value={req.overrideReason} onChange={(e) => setReq({ ...req, overrideReason: e.target.value })} /></div>
              <div className="logistics-field" style={{ justifyContent: "flex-end" }}>
                <label className="logistics-checkbox-row"><input type="checkbox" checked={req.recordOverrideAudit} onChange={(e) => setReq({ ...req, recordOverrideAudit: e.target.checked })} /> Log Override Audit</label>
              </div>
            </>
          )}
        </div>

        {quote && (
          <div style={{ marginTop: "16px", padding: "14px", borderRadius: "10px", background: "var(--bg-subtle, #f8fafc)", border: "1px solid var(--border-soft, #e2e8f0)" }}>
            <div>Matched Rate Card: <strong>{quote.rateCardName || "None"}</strong> ({quote.pricingModel})</div>
            <div style={{ marginTop: "4px" }}>Base: {quote.currency} {quote.baseAmount} · Slab: {quote.slabAmount} · Taxes/Charges: {quote.totalTaxAndCharges}</div>
            <div style={{ fontSize: "17px", marginTop: "6px" }}>
              Quoted Total: <strong>{quote.currency} {quote.quotedTotal}</strong>
              {quote.wasOverridden && <span style={{ marginLeft: "12px", color: "#b45309" }}>→ Overridden Final Total: <strong>{quote.currency} {quote.finalTotal}</strong></span>}
            </div>
          </div>
        )}
      </form>

      <div className="logistics-card">
        <div className="logistics-card-header"><h2 className="logistics-card-title">Rate Override Audit History</h2></div>
        <div className="logistics-table-wrap">
          <table className="logistics-table">
            <thead>
              <tr><th>Date</th><th>Reference</th><th>Quoted</th><th>Overridden</th><th>Reason</th><th>Overridden By</th></tr>
            </thead>
            <tbody>
              {audits.length === 0 ? (
                <tr><td colSpan={6}><EmptyState message="No rate overrides recorded yet." /></td></tr>
              ) : (
                audits.map((a) => (
                  <tr key={a.id}>
                    <td>{new Date(a.overriddenAt).toLocaleString()}</td>
                    <td>{a.referenceType} {a.referenceId || ""}</td>
                    <td>{a.quotedAmount}</td>
                    <td><strong>{a.overriddenAmount}</strong></td>
                    <td>{a.overrideReason}</td>
                    <td>{a.overriddenBy}</td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}

export default QuoteSimulatorTab;
