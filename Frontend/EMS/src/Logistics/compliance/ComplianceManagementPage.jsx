import React, { useEffect, useState } from "react";
import { FaCheckCircle, FaClipboardCheck, FaExclamationCircle, FaFileInvoiceDollar, FaGavel, FaListUl, FaShieldAlt } from "react-icons/fa";
import { TableSkeleton } from "../../components/Skeletons";
import { toastError } from "../../components/common/Toast/toastService";
import LogisticsShell from "../components/LogisticsShell";
import LogisticsTabs from "../components/LogisticsTabs";
import useLogisticsPermissions from "../hooks/useLogisticsPermissions";
import complianceService from "../services/complianceService";
import fleetService from "../services/fleetService";
import driverService from "../services/driverService";
import logisticsMastersService from "../services/logisticsMastersService";
import ExpiryAlertsBanner from "./ExpiryAlertsBanner";
import InspectionTemplatesTab from "./InspectionTemplatesTab";
import VehicleInspectionsTab from "./VehicleInspectionsTab";
import IncidentsTab from "./IncidentsTab";
import InsuranceClaimsTab from "./InsuranceClaimsTab";
import SafetyViolationsTab from "./SafetyViolationsTab";
import EligibilityCheckPanel from "./EligibilityCheckPanel";

function ComplianceManagementPage() {
  const perms = useLogisticsPermissions(1012, "Compliance & Safety");
  const [activeTab, setActiveTab] = useState("inspections");
  const [loading, setLoading] = useState(true);

  const [templates, setTemplates] = useState([]);
  const [inspections, setInspections] = useState([]);
  const [incidents, setIncidents] = useState([]);
  const [claims, setClaims] = useState([]);
  const [violations, setViolations] = useState([]);
  const [vehicles, setVehicles] = useState([]);
  const [drivers, setDrivers] = useState([]);
  const [vehicleTypes, setVehicleTypes] = useState([]);
  const [materialCategories, setMaterialCategories] = useState([]);

  const loadAll = async () => {
    setLoading(true);
    try {
      const [t, i, inc, c, v, veh, drv, vt, mat] = await Promise.all([
        complianceService.getTemplates(),
        complianceService.getInspections(),
        complianceService.getIncidents(),
        complianceService.getClaims(),
        complianceService.getViolations(),
        fleetService.getVehicles().catch(() => []),
        driverService.getDrivers().catch(() => []),
        logisticsMastersService.getVehicleTypes().catch(() => []),
        logisticsMastersService.getMaterialCategories().catch(() => []),
      ]);
      setTemplates(t || []);
      setInspections(i || []);
      setIncidents(inc || []);
      setClaims(c || []);
      setViolations(v || []);
      setVehicles(veh || []);
      setDrivers(drv || []);
      setVehicleTypes(vt || []);
      setMaterialCategories(mat || []);
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to load compliance module.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadAll();
  }, []);

  const tabs = [
    { key: "templates", label: "Inspection Templates", icon: FaListUl, count: templates.length },
    { key: "inspections", label: "Vehicle Inspections", icon: FaClipboardCheck, count: inspections.length },
    { key: "incidents", label: "Incidents", icon: FaExclamationCircle, count: incidents.length },
    { key: "claims", label: "Insurance Claims", icon: FaFileInvoiceDollar, count: claims.length },
    { key: "violations", label: "Safety Violations", icon: FaGavel, count: violations.length },
    { key: "eligibility", label: "Dispatch Eligibility Check", icon: FaCheckCircle },
  ];

  return (
    <LogisticsShell
      moduleId={1012}
      title="Compliance & Safety"
      subtitle="Pre-trip inspection checklists, vehicle sign-offs, incidents, insurance claims, safety violations, expiry alerts, and dispatch readiness."
      icon={FaShieldAlt}
      banner={<ExpiryAlertsBanner canScan={perms.canEdit} canResolve={perms.canEdit} onChanged={loadAll} />}
    >
      <LogisticsTabs tabs={tabs} activeTab={activeTab} onChange={setActiveTab} />

      {loading ? (
        <div className="logistics-card"><TableSkeleton rows={6} columns={6} /></div>
      ) : (
        <>
          {activeTab === "templates" && (
            <InspectionTemplatesTab items={templates} vehicleTypes={vehicleTypes} perms={perms} onReload={loadAll} />
          )}
          {activeTab === "inspections" && (
            <VehicleInspectionsTab items={inspections} vehicles={vehicles} templates={templates} perms={perms} onReload={loadAll} />
          )}
          {activeTab === "incidents" && (
            <IncidentsTab items={incidents} vehicles={vehicles} drivers={drivers} perms={perms} onReload={loadAll} />
          )}
          {activeTab === "claims" && (
            <InsuranceClaimsTab items={claims} vehicles={vehicles} incidents={incidents} perms={perms} onReload={loadAll} />
          )}
          {activeTab === "violations" && (
            <SafetyViolationsTab items={violations} drivers={drivers} vehicles={vehicles} perms={perms} onReload={loadAll} />
          )}
          {activeTab === "eligibility" && (
            <EligibilityCheckPanel vehicles={vehicles} drivers={drivers} materialCategories={materialCategories} />
          )}
        </>
      )}
    </LogisticsShell>
  );
}

export default ComplianceManagementPage;
