import React from "react";
import { FaSave } from "react-icons/fa";

function GeneralSettingsTab({ settings, setSettings, canEdit, saving, onSubmit }) {
  return (
    <form onSubmit={onSubmit} className="logistics-card">
      <div className="logistics-card-header">
        <h2 className="logistics-card-title">General & Compliance Rules</h2>
        {canEdit && (
          <button type="submit" className="logistics-btn logistics-btn-primary" disabled={saving}>
            <FaSave /> {saving ? "Saving..." : "Save Settings"}
          </button>
        )}
      </div>

      <div className="logistics-grid-2" style={{ marginBottom: "18px" }}>
        <label className="logistics-checkbox-row">
          <input
            type="checkbox"
            checked={Boolean(settings.blockDispatchOnExpiredVehicleDoc)}
            disabled={!canEdit}
            onChange={(e) => setSettings({ ...settings, blockDispatchOnExpiredVehicleDoc: e.target.checked })}
          />
          Block Dispatch on Expired Mandatory Vehicle Document
        </label>
        <label className="logistics-checkbox-row">
          <input
            type="checkbox"
            checked={Boolean(settings.blockDispatchOnExpiredLicense)}
            disabled={!canEdit}
            onChange={(e) => setSettings({ ...settings, blockDispatchOnExpiredLicense: e.target.checked })}
          />
          Block Dispatch on Expired Driver Licence
        </label>
        <label className="logistics-checkbox-row">
          <input
            type="checkbox"
            checked={Boolean(settings.blockDispatchOnFailedInspection)}
            disabled={!canEdit}
            onChange={(e) => setSettings({ ...settings, blockDispatchOnFailedInspection: e.target.checked })}
          />
          Block Dispatch on Failed Vehicle Inspection
        </label>
        <label className="logistics-checkbox-row">
          <input
            type="checkbox"
            checked={Boolean(settings.requireActiveDutyLog)}
            disabled={!canEdit}
            onChange={(e) => setSettings({ ...settings, requireActiveDutyLog: e.target.checked })}
          />
          Require Active Driver Duty Log for Dispatch
        </label>
        <label className="logistics-checkbox-row">
          <input
            type="checkbox"
            checked={Boolean(settings.requirePreDispatchInspection)}
            disabled={!canEdit}
            onChange={(e) => setSettings({ ...settings, requirePreDispatchInspection: e.target.checked })}
          />
          Require Pre-Dispatch Inspection Checklist
        </label>
        <label className="logistics-checkbox-row">
          <input
            type="checkbox"
            checked={Boolean(settings.allowRateOverride)}
            disabled={!canEdit}
            onChange={(e) => setSettings({ ...settings, allowRateOverride: e.target.checked })}
          />
          Allow Audited Commercial Rate Overrides
        </label>
        <label className="logistics-checkbox-row">
          <input
            type="checkbox"
            checked={Boolean(settings.allowDriverCrossBranchDispatch)}
            disabled={!canEdit}
            onChange={(e) => setSettings({ ...settings, allowDriverCrossBranchDispatch: e.target.checked })}
          />
          Allow Driver Cross-Branch Dispatch
        </label>
      </div>

      <div className="logistics-grid-3" style={{ marginBottom: "16px" }}>
        <div className="logistics-field">
          <label>License Expiry Alert Days</label>
          <input
            type="number"
            min={1}
            max={365}
            required
            className="logistics-input"
            value={settings.licenseExpiryAlertDays}
            disabled={!canEdit}
            onChange={(e) => setSettings({ ...settings, licenseExpiryAlertDays: Number(e.target.value) })}
          />
        </div>
        <div className="logistics-field">
          <label>Document Expiry Alert Days</label>
          <input
            type="number"
            min={1}
            max={365}
            required
            className="logistics-input"
            value={settings.documentExpiryAlertDays}
            disabled={!canEdit}
            onChange={(e) => setSettings({ ...settings, documentExpiryAlertDays: Number(e.target.value) })}
          />
        </div>
        <div className="logistics-field">
          <label>Maintenance Alert Days</label>
          <input
            type="number"
            min={1}
            max={365}
            required
            className="logistics-input"
            value={settings.maintenanceAlertDays}
            disabled={!canEdit}
            onChange={(e) => setSettings({ ...settings, maintenanceAlertDays: Number(e.target.value) })}
          />
        </div>
      </div>

      <div className="logistics-grid-4">
        <div className="logistics-field">
          <label>Default Currency</label>
          <input
            required
            className="logistics-input"
            value={settings.defaultCurrency}
            disabled={!canEdit}
            onChange={(e) => setSettings({ ...settings, defaultCurrency: e.target.value })}
          />
        </div>
        <div className="logistics-field">
          <label>Distance Unit</label>
          <select
            className="logistics-select"
            value={settings.defaultDistanceUnit}
            disabled={!canEdit}
            onChange={(e) => setSettings({ ...settings, defaultDistanceUnit: e.target.value })}
          >
            <option value="KM">KM</option>
            <option value="MI">MI</option>
          </select>
        </div>
        <div className="logistics-field">
          <label>Weight / Volume Units</label>
          <div style={{ display: "flex", gap: "6px" }}>
            <select
              className="logistics-select"
              value={settings.defaultWeightUnit}
              disabled={!canEdit}
              onChange={(e) => setSettings({ ...settings, defaultWeightUnit: e.target.value })}
            >
              <option value="KG">KG</option>
              <option value="TON">TON</option>
            </select>
            <select
              className="logistics-select"
              value={settings.defaultVolumeUnit || "CBM"}
              disabled={!canEdit}
              onChange={(e) => setSettings({ ...settings, defaultVolumeUnit: e.target.value })}
            >
              <option value="CBM">CBM</option>
              <option value="CFT">CFT</option>
            </select>
          </div>
        </div>
        <div className="logistics-field">
          <label>Default Geofence Radius (Meters)</label>
          <input
            type="number"
            min={10}
            className="logistics-input"
            value={settings.defaultGeofenceRadiusMeters}
            disabled={!canEdit}
            onChange={(e) => setSettings({ ...settings, defaultGeofenceRadiusMeters: Number(e.target.value) })}
          />
        </div>
      </div>
    </form>
  );
}

export default GeneralSettingsTab;
