import React, { useEffect, useState } from "react";
import { FaClock, FaIdCard, FaLink, FaUsers } from "react-icons/fa";
import { TableSkeleton } from "../../components/Skeletons";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsTabs from "../components/LogisticsTabs";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import driverService from "../services/driverService";
import DriverLicencesTab from "./DriverLicencesTab";
import DriverAssignmentsTab from "./DriverAssignmentsTab";
import DriverDutyLogsTab from "./DriverDutyLogsTab";

function DriverDetailDrawer({ driver, vehicles, perms, onClose, onReloadDrivers }) {
  const [tab, setTab] = useState("profile");
  const [loading, setLoading] = useState(false);
  const [licences, setLicences] = useState([]);
  const [assignments, setAssignments] = useState([]);
  const [dutyLogs, setDutyLogs] = useState([]);
  const [nextStatus, setNextStatus] = useState("AVAILABLE");
  const [updatingStatus, setUpdatingStatus] = useState(false);

  const loadDetails = async () => {
    if (!driver?.id) return;
    setLoading(true);
    try {
      const [lic, asgn, duty] = await Promise.all([
        driverService.getLicences(driver.id),
        driverService.getAssignments(driver.id),
        driverService.getDutyLogs(driver.id),
      ]);
      setLicences(lic || []);
      setAssignments(asgn || []);
      setDutyLogs(duty || []);
    } catch {
      setLicences([]);
      setAssignments([]);
      setDutyLogs([]);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (driver?.id) {
      setNextStatus(driver.availabilityStatus || "AVAILABLE");
      loadDetails();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [driver?.id]);

  if (!driver) return null;

  const handleStatusUpdate = async (e) => {
    e.preventDefault();
    setUpdatingStatus(true);
    try {
      await driverService.updateDriverStatus(driver.id, { status: nextStatus });
      toastSuccess("Driver availability updated.");
      await onReloadDrivers?.();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to update availability.");
    } finally {
      setUpdatingStatus(false);
    }
  };

  const tabs = [
    { key: "profile", label: "Profile & Availability", icon: FaUsers },
    { key: "licences", label: "Licences", icon: FaIdCard, count: licences.length },
    { key: "assignments", label: "Vehicle Assignments", icon: FaLink, count: assignments.length },
    { key: "duty", label: "Duty Logs", icon: FaClock, count: dutyLogs.length },
  ];

  return (
    <div className="logistics-drawer-backdrop" role="dialog" aria-modal="true">
      <div className="logistics-drawer">
        <div className="logistics-card-header">
          <div>
            <h2 className="logistics-card-title">{driver.employeeName} ({driver.driverCode})</h2>
            <div style={{ fontSize: "12.5px", color: "#64748b" }}>
              Emp #{driver.employeeId} · {driver.roleName || "Driver"} · {driver.departmentName || "—"}
            </div>
          </div>
          <div style={{ display: "flex", gap: "8px", alignItems: "center" }}>
            <LogisticsStatusBadge status={driver.availabilityStatus} />
            <button type="button" className="logistics-btn logistics-btn-sm" onClick={onClose}>Close</button>
          </div>
        </div>

        <LogisticsTabs tabs={tabs} activeTab={tab} onChange={setTab} />

        {loading ? (
          <TableSkeleton rows={4} columns={4} />
        ) : (
          <>
            {tab === "profile" && (
              <div style={{ display: "flex", flexDirection: "column", gap: "18px" }}>
                <div className="logistics-grid-3">
                  <div><strong>EMS Employment Status:</strong><div><LogisticsStatusBadge status={driver.employeeStatus || "Active"} /></div></div>
                  <div><strong>Home Hub:</strong><div>{driver.homeLocationName || "—"}</div></div>
                  <div><strong>Experience:</strong><div>{driver.experienceYears ?? 0} years</div></div>
                  <div><strong>Hazmat Certified:</strong><div>{driver.isHazmatCertified ? "Yes" : "No"}</div></div>
                  <div><strong>Blood Group:</strong><div>{driver.bloodGroup || "—"}</div></div>
                  <div><strong>Emergency Contact:</strong><div>{driver.emergencyContactName || "—"} {driver.emergencyContactPhone || ""}</div></div>
                </div>

                {perms.canEdit && (
                  <form onSubmit={handleStatusUpdate} style={{ padding: "14px", background: "var(--bg-subtle, #f8fafc)", borderRadius: "10px" }}>
                    <h4 style={{ margin: "0 0 10px" }}>Availability Control</h4>
                    <div className="logistics-grid-2" style={{ alignItems: "end" }}>
                      <div className="logistics-field">
                        <label>Availability Status</label>
                        <select className="logistics-select" value={nextStatus} onChange={(e) => setNextStatus(e.target.value)}>
                          <option value="AVAILABLE">AVAILABLE</option>
                          <option value="ON_DUTY">ON_DUTY</option>
                          <option value="ON_TRIP">ON_TRIP</option>
                          <option value="OFF_DUTY">OFF_DUTY</option>
                          <option value="SUSPENDED">SUSPENDED</option>
                        </select>
                      </div>
                      <button type="submit" className="logistics-btn logistics-btn-primary" disabled={updatingStatus}>{updatingStatus ? "Updating..." : "Update Availability"}</button>
                    </div>
                  </form>
                )}
              </div>
            )}

            {tab === "licences" && (
              <DriverLicencesTab
                driverProfileId={driver.id}
                licences={licences}
                perms={perms}
                onReload={loadDetails}
              />
            )}

            {tab === "assignments" && (
              <DriverAssignmentsTab
                driverProfileId={driver.id}
                assignments={assignments}
                vehicles={vehicles}
                perms={perms}
                onReload={loadDetails}
              />
            )}

            {tab === "duty" && (
              <DriverDutyLogsTab
                driverProfileId={driver.id}
                dutyLogs={dutyLogs}
                vehicles={vehicles}
                perms={perms}
                onReload={async () => {
                  await Promise.all([loadDetails(), onReloadDrivers?.()]);
                }}
              />
            )}
          </>
        )}
      </div>
    </div>
  );
}

export default DriverDetailDrawer;
