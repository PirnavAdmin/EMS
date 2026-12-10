import React, { useEffect, useState } from "react";
import { FaCog, FaHashtag, FaSlidersH } from "react-icons/fa";
import { TableSkeleton } from "../../components/Skeletons";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsShell from "../components/LogisticsShell";
import LogisticsTabs from "../components/LogisticsTabs";
import useLogisticsPermissions from "../hooks/useLogisticsPermissions";
import logisticsSettingsService from "../services/logisticsSettingsService";
import GeneralSettingsTab from "./GeneralSettingsTab";
import NumberSequencesTab from "./NumberSequencesTab";

const DEFAULT_SETTINGS = {
  blockDispatchOnExpiredVehicleDoc: true,
  blockDispatchOnExpiredLicense: true,
  blockDispatchOnFailedInspection: true,
  requireActiveDutyLog: false,
  requirePreDispatchInspection: true,
  allowRateOverride: true,
  allowDriverCrossBranchDispatch: true,
  documentExpiryAlertDays: 30,
  licenseExpiryAlertDays: 30,
  maintenanceAlertDays: 15,
  defaultCurrency: "INR",
  defaultDistanceUnit: "KM",
  defaultWeightUnit: "KG",
  defaultVolumeUnit: "CBM",
  defaultGeofenceRadiusMeters: 250,
};

function LogisticsSettingsPage() {
  const perms = useLogisticsPermissions(1014, "Logistics Settings");
  const [activeTab, setActiveTab] = useState("general");
  const [settings, setSettings] = useState(DEFAULT_SETTINGS);
  const [sequences, setSequences] = useState([]);
  const [loading, setLoading] = useState(true);
  const [savingSettings, setSavingSettings] = useState(false);

  const loadData = async () => {
    setLoading(true);
    try {
      const [settingsData, seqData] = await Promise.all([
        logisticsSettingsService.getSettings(),
        logisticsSettingsService.getNumberSequences(),
      ]);
      setSettings({ ...DEFAULT_SETTINGS, ...(settingsData || {}) });
      setSequences(Array.isArray(seqData) ? seqData : []);
    } catch (error) {
      toastError(error?.response?.data?.message || "Failed to load Logistics settings.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData();
  }, []);

  const handleSaveSettings = async (e) => {
    e.preventDefault();
    setSavingSettings(true);
    try {
      const updated = await logisticsSettingsService.updateSettings(settings);
      setSettings({ ...DEFAULT_SETTINGS, ...updated });
      toastSuccess("Logistics settings updated.");
    } catch (error) {
      toastError(error?.response?.data?.message || "Failed to update Logistics settings.");
    } finally {
      setSavingSettings(false);
    }
  };

  const tabs = [
    { key: "general", label: "General & Compliance Rules", icon: FaSlidersH },
    { key: "sequences", label: "Document Number Sequences", icon: FaHashtag, count: sequences.length },
  ];

  return (
    <LogisticsShell
      moduleId={1014}
      title="Logistics Settings"
      subtitle="Configure organization-level compliance rules, expiry windows, units, and document number sequences."
      icon={FaCog}
    >
      <LogisticsTabs tabs={tabs} activeTab={activeTab} onChange={setActiveTab} />

      {loading ? (
        <div className="logistics-card"><TableSkeleton rows={6} columns={4} /></div>
      ) : activeTab === "general" ? (
        <GeneralSettingsTab
          settings={settings}
          setSettings={setSettings}
          canEdit={perms.canEdit}
          saving={savingSettings}
          onSubmit={handleSaveSettings}
        />
      ) : (
        <NumberSequencesTab
          sequences={sequences}
          canAdd={perms.canAdd}
          canEdit={perms.canEdit}
          onReload={loadData}
        />
      )}
    </LogisticsShell>
  );
}

export default LogisticsSettingsPage;
