import React, { useEffect, useState } from "react";
import { FaCheck, FaExclamationTriangle, FaSyncAlt } from "react-icons/fa";
import { Link } from "react-router-dom";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import LogisticsStatusBadge from "../components/LogisticsStatusBadge";
import complianceService from "../services/complianceService";

function ExpiryAlertsBanner({
  entityType = "",
  canScan = false,
  canResolve = false,
  compact = false,
  onChanged,
}) {
  const [alerts, setAlerts] = useState([]);
  const [scanning, setScanning] = useState(false);

  const loadAlerts = async () => {
    try {
      const data = await complianceService.getExpiryAlerts({
        entityType: entityType || undefined,
        unacknowledgedOnly: true,
      });
      setAlerts(Array.isArray(data) ? data : []);
    } catch {
      setAlerts([]);
    }
  };

  useEffect(() => {
    loadAlerts();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [entityType]);

  const handleScan = async () => {
    setScanning(true);
    try {
      const res = await complianceService.scanExpiryAlerts();
      toastSuccess(`Expiry scan finished (${res?.newAlertsCreated ?? 0} new alert(s)).`);
      await loadAlerts();
      onChanged?.();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to scan expiry alerts.");
    } finally {
      setScanning(false);
    }
  };

  const handleResolve = async (alertId) => {
    try {
      await complianceService.resolveExpiryAlert(alertId);
      toastSuccess("Expiry alert resolved.");
      await loadAlerts();
      onChanged?.();
    } catch (err) {
      toastError(err?.response?.data?.message || "Failed to resolve alert.");
    }
  };

  if (!alerts.length && compact) {
    return null;
  }

  const expiredCount = alerts.filter(
    (a) => String(a.alertLevel || "").toUpperCase() === "EXPIRED"
  ).length;

  return (
    <div style={{ marginBottom: "16px" }}>
      <div
        className={`logistics-alert-banner ${expiredCount > 0 ? "is-critical" : ""}`}
        role="status"
        style={{ marginBottom: !compact && alerts.length > 0 ? "10px" : 0 }}
      >
        <div style={{ display: "flex", alignItems: "center", gap: "10px" }}>
          <FaExclamationTriangle />
          <span>
            {alerts.length === 0 ? (
              "No active document, licence, or service expiry alerts."
            ) : (
              <>
                <strong>{alerts.length}</strong> unresolved compliance expiry alert
                {alerts.length === 1 ? "" : "s"}
                {expiredCount > 0 ? ` (${expiredCount} expired — dispatch may be blocked)` : ""}.
              </>
            )}
          </span>
        </div>
        <div style={{ display: "flex", gap: "8px", alignItems: "center" }}>
          {canScan && (
            <button
              type="button"
              className="logistics-btn logistics-btn-sm"
              onClick={handleScan}
              disabled={scanning}
            >
              <FaSyncAlt /> {scanning ? "Scanning..." : "Scan Now"}
            </button>
          )}
          {compact && (
            <Link to="/logistics/compliance" className="logistics-btn logistics-btn-sm">
              Open Compliance
            </Link>
          )}
        </div>
      </div>

      {!compact && alerts.length > 0 && (
        <div className="logistics-table-wrap">
          <table className="logistics-table">
            <thead>
              <tr>
                <th>Type</th>
                <th>Title</th>
                <th>Due Date</th>
                <th>Days Remaining</th>
                <th>Level</th>
                {canResolve && <th>Action</th>}
              </tr>
            </thead>
            <tbody>
              {alerts.slice(0, 6).map((a) => (
                <tr key={a.id}>
                  <td>{a.entityType}</td>
                  <td>{a.title}</td>
                  <td>{String(a.dueDate).slice(0, 10)}</td>
                  <td>{a.daysRemaining}</td>
                  <td><LogisticsStatusBadge status={a.alertLevel} /></td>
                  {canResolve && (
                    <td>
                      <button
                        type="button"
                        className="logistics-btn logistics-btn-sm logistics-btn-success"
                        onClick={() => handleResolve(a.id)}
                      >
                        <FaCheck /> Resolve
                      </button>
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}

export default ExpiryAlertsBanner;
