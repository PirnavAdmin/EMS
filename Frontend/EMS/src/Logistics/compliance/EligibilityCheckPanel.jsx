import React, { useState } from "react";
import { FaCheckCircle, FaShieldAlt, FaTimesCircle } from "react-icons/fa";
import { toastError, toastWarning } from "../../components/common/Toast/toastService";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import eligibilityService from "../services/eligibilityService";

function EligibilityCheckPanel({ vehicles = [], drivers = [], materialCategories = [] }) {
  const [vehicleId, setVehicleId] = useState("");
  const [driverProfileId, setDriverProfileId] = useState("");
  const [materialCategoryId, setMaterialCategoryId] = useState("");
  const [result, setResult] = useState(null);
  const [checking, setChecking] = useState(false);

  const handleCheck = async (e) => {
    e.preventDefault();
    if (!vehicleId && !driverProfileId) {
      toastWarning("Select at least a vehicle or a driver to evaluate dispatch eligibility.");
      return;
    }
    setChecking(true);
    try {
      const data = await eligibilityService.checkEligibility({
        vehicleId: vehicleId || undefined,
        driverProfileId: driverProfileId || undefined,
        materialCategoryId: materialCategoryId || undefined,
      });
      setResult(data);
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to evaluate dispatch eligibility.");
    } finally {
      setChecking(false);
    }
  };

  return (
    <div className="logistics-card">
      <div className="logistics-card-header">
        <h2 className="logistics-card-title"><FaShieldAlt /> Dispatch Eligibility Pre-Check</h2>
        {result && (
          <LogisticsStatusBadge
            status={result.isEligible ? "PASSED" : "BLOCKED"}
            label={result.isEligible ? "ELIGIBLE FOR DISPATCH" : "DISPATCH BLOCKED"}
          />
        )}
      </div>

      <form onSubmit={handleCheck} className="logistics-grid-4" style={{ alignItems: "end" }}>
        <div className="logistics-field">
          <label>Vehicle</label>
          <select className="logistics-select" value={vehicleId} onChange={(e) => setVehicleId(e.target.value)}>
            <option value="">-- Select Vehicle --</option>
            {vehicles.map((v) => <option key={v.id} value={v.id}>{v.registrationNumber} ({v.currentStatus})</option>)}
          </select>
        </div>
        <div className="logistics-field">
          <label>Driver</label>
          <select className="logistics-select" value={driverProfileId} onChange={(e) => setDriverProfileId(e.target.value)}>
            <option value="">-- Select Driver --</option>
            {drivers.map((d) => <option key={d.id} value={d.id}>{d.employeeName} ({d.availabilityStatus})</option>)}
          </select>
        </div>
        <div className="logistics-field">
          <label>Material Category (Optional)</label>
          <select className="logistics-select" value={materialCategoryId} onChange={(e) => setMaterialCategoryId(e.target.value)}>
            <option value="">-- Optional --</option>
            {materialCategories.map((m) => <option key={m.id} value={m.id}>{m.name}{m.isHazardous ? " (HAZMAT)" : ""}</option>)}
          </select>
        </div>
        <button type="submit" className="logistics-btn logistics-btn-primary" disabled={checking}>
          {checking ? "Evaluating..." : "Run Eligibility Check"}
        </button>
      </form>

      {result && (
        <div style={{ marginTop: "16px", padding: "14px", borderRadius: "10px", background: result.isEligible ? "#f0fdf4" : "#fef2f2", border: `1px solid ${result.isEligible ? "#bbf7d0" : "#fecaca"}` }}>
          <div style={{ display: "flex", alignItems: "center", gap: "8px", fontWeight: 700, color: result.isEligible ? "#166534" : "#991b1b" }}>
            {result.isEligible ? <FaCheckCircle /> : <FaTimesCircle />}
            <span>{result.isEligible ? "All vehicle, driver, licence, inspection, and leave checks passed." : "Dispatch blocked for the following reasons:"}</span>
          </div>

          {Array.isArray(result.blockReasons) && result.blockReasons.length > 0 && (
            <ul style={{ margin: "8px 0 0 18px", color: "#991b1b" }}>
              {result.blockReasons.map((r, idx) => <li key={idx}>{r}</li>)}
            </ul>
          )}

          {Array.isArray(result.warnings) && result.warnings.length > 0 && (
            <ul style={{ margin: "8px 0 0 18px", color: "#92400e" }}>
              {result.warnings.map((w, idx) => <li key={idx}>Warning: {w}</li>)}
            </ul>
          )}
        </div>
      )}
    </div>
  );
}

export default EligibilityCheckPanel;
