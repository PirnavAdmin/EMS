import React, { useEffect, useMemo, useState } from "react";
import { FaEye, FaSearch, FaTrash, FaUserPlus, FaUsers } from "react-icons/fa";
import EmptyState from "../../components/EmptyState";
import { TableSkeleton } from "../../components/Skeletons";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import ConfirmActionModal from "../components/ConfirmActionModal";
import LogisticsShell from "../components/LogisticsShell";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import ExpiryAlertsBanner from "../compliance/ExpiryAlertsBanner";
import useLogisticsPermissions from "../hooks/useLogisticsPermissions";
import driverService from "../services/driverService";
import fleetService from "../services/fleetService";
import logisticsMastersService from "../services/logisticsMastersService";
import DriverOnboardingModal from "./DriverOnboardingModal";
import DriverDetailDrawer from "./DriverDetailDrawer";

function DriverManagementPage() {
  const perms = useLogisticsPermissions(1004, "Driver Management");
  const [drivers, setDrivers] = useState([]);
  const [eligibleEmployees, setEligibleEmployees] = useState([]);
  const [vehicles, setVehicles] = useState([]);
  const [locations, setLocations] = useState([]);
  const [search, setSearch] = useState("");
  const [loading, setLoading] = useState(true);

  const [onboardOpen, setOnboardOpen] = useState(false);
  const [drawerDriver, setDrawerDriver] = useState(null);
  const [deleteTarget, setDeleteTarget] = useState(null);
  const [deleting, setDeleting] = useState(false);

  const loadDrivers = async () => {
    setLoading(true);
    try {
      const [drvList, eligList, vehList, locList] = await Promise.all([
        driverService.getDrivers(),
        driverService.getEligibleEmployees().catch(() => []),
        fleetService.getVehicles().catch(() => []),
        logisticsMastersService.getLocations().catch(() => []),
      ]);
      const list = Array.isArray(drvList) ? drvList : [];
      setDrivers(list);
      setEligibleEmployees(eligList || []);
      setVehicles(vehList || []);
      setLocations(locList || []);
      if (drawerDriver) {
        setDrawerDriver(list.find((d) => d.id === drawerDriver.id) || null);
      }
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to load drivers.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadDrivers();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const filteredDrivers = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return drivers;
    return drivers.filter((d) =>
      `${d.driverCode || ""} ${d.employeeId || ""} ${d.employeeName || ""} ${d.departmentName || ""}`.toLowerCase().includes(q)
    );
  }, [drivers, search]);

  return (
    <LogisticsShell
      moduleId={1004}
      title="Driver Management"
      subtitle="Onboard active EMS employees as drivers, verify commercial licences, manage vehicle assignments, and log duty hours."
      icon={FaUsers}
      banner={<ExpiryAlertsBanner entityType="DRIVER" compact canScan={perms.canEdit} onChanged={loadDrivers} />}
      actions={
        perms.canAdd && (
          <button type="button" className="logistics-btn logistics-btn-primary" onClick={() => setOnboardOpen(true)}>
            <FaUserPlus /> Onboard Employee Driver
          </button>
        )
      }
    >
      <div className="logistics-card">
        <div className="logistics-toolbar">
          <h2 className="logistics-card-title">Driver Directory ({filteredDrivers.length})</h2>
          <div style={{ position: "relative" }}>
            <input
              className="logistics-input"
              style={{ width: "260px", paddingLeft: "30px" }}
              placeholder="Search code, employee ID, name..."
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
            <FaSearch style={{ position: "absolute", left: "10px", top: "11px", color: "#94a3b8", fontSize: "12px" }} />
          </div>
        </div>

        {loading ? (
          <TableSkeleton rows={6} columns={7} />
        ) : (
          <div className="logistics-table-wrap">
            <table className="logistics-table">
              <thead>
                <tr>
                  <th>Driver Code</th>
                  <th>Employee ID</th>
                  <th>Driver Name</th>
                  <th>Department</th>
                  <th>EMS Status</th>
                  <th>Availability</th>
                  <th>Hazmat</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                {filteredDrivers.length === 0 ? (
                  <tr><td colSpan={8}><EmptyState message="No drivers onboarded yet." /></td></tr>
                ) : (
                  filteredDrivers.map((d) => (
                    <tr key={d.id} className={drawerDriver?.id === d.id ? "is-selected" : ""}>
                      <td><strong>{d.driverCode}</strong></td>
                      <td>{d.employeeId}</td>
                      <td>{d.employeeName}</td>
                      <td>{d.departmentName || "—"}</td>
                      <td><LogisticsStatusBadge status={d.employeeStatus || "Active"} /></td>
                      <td><LogisticsStatusBadge status={d.availabilityStatus} /></td>
                      <td>{d.isHazmatCertified ? <LogisticsStatusBadge status="ACTIVE" label="Certified" /> : "No"}</td>
                      <td>
                        <div style={{ display: "flex", gap: "6px" }}>
                          <button type="button" className="logistics-btn logistics-btn-sm" onClick={() => setDrawerDriver(d)}><FaEye /> Details</button>
                          {perms.canDelete && (
                            <button type="button" className="logistics-btn logistics-btn-sm logistics-btn-danger" onClick={() => setDeleteTarget(d)}><FaTrash /></button>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <DriverOnboardingModal
        open={onboardOpen}
        eligibleEmployees={eligibleEmployees}
        locations={locations}
        onClose={() => setOnboardOpen(false)}
        onSaved={loadDrivers}
      />

      <DriverDetailDrawer
        driver={drawerDriver}
        vehicles={vehicles}
        eligibleEmployees={eligibleEmployees}
        perms={perms}
        onClose={() => setDrawerDriver(null)}
        onReloadDrivers={loadDrivers}
      />

      <ConfirmActionModal
        open={Boolean(deleteTarget)}
        title="Remove Driver Profile"
        message={`Remove driver profile "${deleteTarget?.employeeName}" (${deleteTarget?.driverCode})?`}
        confirmLabel="Remove"
        loading={deleting}
        onCancel={() => setDeleteTarget(null)}
        onConfirm={async () => {
          setDeleting(true);
          try {
            await driverService.deleteDriver(deleteTarget.id);
            toastSuccess("Driver removed.");
            setDeleteTarget(null);
            await loadDrivers();
          } catch (err) {
            toastError(err?.response?.data?.message || "Failed to remove driver.");
          } finally {
            setDeleting(false);
          }
        }}
      />
    </LogisticsShell>
  );
}

export default DriverManagementPage;
