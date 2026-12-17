import React, { useCallback, useEffect, useState } from "react";
import {
  FaHistory,
  FaRedo,
  FaShieldAlt,
  FaSpinner,
  FaTimes,
  FaUserCheck,
  FaUserSlash,
} from "react-icons/fa";
import { toastError, toastSuccess } from "@/components/common/Toast/toastService";
import {
  getAdminFaceLogs,
  getAdminFaceProfiles,
  getFaceRecognitionErrorMessage,
  reRegisterFace,
  revokeFaceProfile,
  setAlternativeAttendance,
} from "../services/faceRecognitionService";
import { formatDateTime } from "../utils/date";
import "./FaceRecognition.css";

const STATUS_OPTIONS = [
  "All",
  "Active",
  "Pending",
  "ReRegistrationRequired",
  "Revoked",
  "Exempt",
];

function FaceManagementSection() {
  const [profiles, setProfiles] = useState([]);
  const [loading, setLoading] = useState(true);
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("All");

  const [actionModal, setActionModal] = useState(null); // { type: 'reRegister'|'revoke'|'alternative', profile }
  const [actionReason, setActionReason] = useState("");
  const [actionSubmitting, setActionSubmitting] = useState(false);

  const [logsModal, setLogsModal] = useState(null); // { employeeId, employeeName, logs, loading }

  const fetchProfiles = useCallback(async () => {
    try {
      setLoading(true);
      const res = await getAdminFaceProfiles({
        search: search.trim(),
        status: statusFilter,
      });
      const list = Array.isArray(res?.data) ? res.data : [];
      setProfiles(list);
    } catch (error) {
      toastError(
        getFaceRecognitionErrorMessage(
          error,
          "Unable to load employee face registration records."
        )
      );
      setProfiles([]);
    } finally {
      setLoading(false);
    }
  }, [search, statusFilter]);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      fetchProfiles();
    }, 200);
    return () => window.clearTimeout(timer);
  }, [fetchProfiles]);

  const openLogsModal = async (profile) => {
    setLogsModal({
      employeeId: profile.employeeId,
      employeeName: profile.employeeName,
      logs: [],
      loading: true,
    });

    try {
      const res = await getAdminFaceLogs({
        employeeId: profile.employeeId,
        limit: 50,
      });
      setLogsModal({
        employeeId: profile.employeeId,
        employeeName: profile.employeeName,
        logs: Array.isArray(res?.data) ? res.data : [],
        loading: false,
      });
    } catch (error) {
      toastError(
        getFaceRecognitionErrorMessage(
          error,
          "Unable to load verification audit history."
        )
      );
      setLogsModal((prev) => (prev ? { ...prev, loading: false } : null));
    }
  };

  const handleConfirmAction = async () => {
    if (!actionModal?.profile || actionSubmitting) {
      return;
    }

    const { type, profile } = actionModal;
    setActionSubmitting(true);

    try {
      if (type === "reRegister") {
        await reRegisterFace({
          employeeId: profile.employeeId,
          reason: actionReason.trim(),
        });
        toastSuccess(`Re-registration initiated for ${profile.employeeName}.`);
      } else if (type === "revoke") {
        await revokeFaceProfile({
          employeeId: profile.employeeId,
          reason: actionReason.trim(),
        });
        toastSuccess(`Face profile revoked for ${profile.employeeName}.`);
      } else if (type === "alternative") {
        const nextAllowed = !profile.allowAlternativeAttendance;
        await setAlternativeAttendance({
          employeeId: profile.employeeId,
          allowAlternativeAttendance: nextAllowed,
          reason: actionReason.trim(),
        });
        toastSuccess(
          `Alternative attendance ${nextAllowed ? "enabled" : "disabled"} for ${
            profile.employeeName
          }.`
        );
      }

      setActionModal(null);
      setActionReason("");
      await fetchProfiles();
    } catch (error) {
      toastError(
        getFaceRecognitionErrorMessage(
          error,
          "Failed to update employee face profile."
        )
      );
    } finally {
      setActionSubmitting(false);
    }
  };

  const getBadgeClass = (status) =>
    String(status || "pending")
      .trim()
      .toLowerCase()
      .replace(/\s+/g, "");

  return (
    <div className="face-mgmt-section">
      <div className="face-mgmt-toolbar">
        <div>
          <h3 style={{ margin: 0 }}>Face Recognition Management</h3>
          <p style={{ margin: "4px 0 0", fontSize: "0.85rem", color: "var(--attendance-muted)" }}>
            Review biometric registration status, manage revocations, and audit verification attempts.
          </p>
        </div>

        <div className="face-mgmt-filters">
          <input
            type="text"
            className="face-mgmt-input"
            placeholder="Search employee name or ID..."
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
          <select
            className="face-mgmt-select"
            value={statusFilter}
            onChange={(e) => setStatusFilter(e.target.value)}
          >
            {STATUS_OPTIONS.map((opt) => (
              <option key={opt} value={opt}>
                {opt}
              </option>
            ))}
          </select>
        </div>
      </div>

      {loading ? (
        <div className="face-result-panel">
          <FaSpinner className="face-spin" size={24} aria-hidden="true" />
          <span>Loading face recognition profiles...</span>
        </div>
      ) : profiles.length === 0 ? (
        <div className="face-result-panel">
          <span>No matching employee face profiles found.</span>
        </div>
      ) : (
        <div className="face-mgmt-table-wrap">
          <table className="face-mgmt-table">
            <thead>
              <tr>
                <th>Employee</th>
                <th>Department</th>
                <th>Status</th>
                <th>Registered Date</th>
                <th>Last Verified</th>
                <th>Failures</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              {profiles.map((profile) => (
                <tr key={profile.employeeId}>
                  <td>
                    <strong>{profile.employeeName}</strong>
                    <div style={{ fontSize: "0.78rem", color: "var(--attendance-muted)" }}>
                      {profile.employeeId}
                    </div>
                  </td>
                  <td>{profile.department || "-"}</td>
                  <td>
                    <span className={`face-badge ${getBadgeClass(profile.status)}`}>
                      {profile.status}
                    </span>
                    {profile.allowAlternativeAttendance && (
                      <div style={{ fontSize: "0.74rem", color: "var(--attendance-muted)", marginTop: 4 }}>
                        Alternative mode
                      </div>
                    )}
                  </td>
                  <td>
                    {profile.registeredAt ? formatDateTime(profile.registeredAt) : "-"}
                  </td>
                  <td>
                    {profile.lastVerifiedAt ? formatDateTime(profile.lastVerifiedAt) : "-"}
                  </td>
                  <td>{profile.failureCount ?? 0}</td>
                  <td>
                    <div className="face-mgmt-actions">
                      <button
                        type="button"
                        className="face-mgmt-action-btn"
                        onClick={() => {
                          setActionReason("");
                          setActionModal({ type: "reRegister", profile });
                        }}
                        title="Initiate re-registration"
                      >
                        <FaRedo style={{ marginRight: 4 }} aria-hidden="true" />
                        Re-Register
                      </button>

                      {profile.status !== "Revoked" && (
                        <button
                          type="button"
                          className="face-mgmt-action-btn danger"
                          onClick={() => {
                            setActionReason("");
                            setActionModal({ type: "revoke", profile });
                          }}
                          title="Revoke face profile"
                        >
                          <FaUserSlash style={{ marginRight: 4 }} aria-hidden="true" />
                          Revoke
                        </button>
                      )}

                      <button
                        type="button"
                        className="face-mgmt-action-btn"
                        onClick={() => {
                          setActionReason(profile.alternativeAttendanceReason || "");
                          setActionModal({ type: "alternative", profile });
                        }}
                        title="Toggle alternative attendance fallback"
                      >
                        <FaUserCheck style={{ marginRight: 4 }} aria-hidden="true" />
                        {profile.allowAlternativeAttendance ? "Disable Fallback" : "Allow Fallback"}
                      </button>

                      <button
                        type="button"
                        className="face-mgmt-action-btn"
                        onClick={() => openLogsModal(profile)}
                        title="Review verification audit history"
                      >
                        <FaHistory style={{ marginRight: 4 }} aria-hidden="true" />
                        Audit History
                      </button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {actionModal && (
        <div className="face-modal-overlay" onClick={() => !actionSubmitting && setActionModal(null)}>
          <section
            className="face-modal"
            style={{ maxWidth: 460 }}
            onClick={(e) => e.stopPropagation()}
            role="dialog"
            aria-modal="true"
          >
            <header className="face-modal-header">
              <div>
                <h2>
                  {actionModal.type === "reRegister"
                    ? "Initiate Face Re-Registration"
                    : actionModal.type === "revoke"
                      ? "Revoke Face Profile"
                      : actionModal.profile.allowAlternativeAttendance
                        ? "Disable Alternative Attendance"
                        : "Enable Alternative Attendance"}
                </h2>
                <p>
                  {actionModal.profile.employeeName} ({actionModal.profile.employeeId})
                </p>
              </div>
              <button
                type="button"
                className="face-close-btn"
                onClick={() => setActionModal(null)}
                disabled={actionSubmitting}
              >
                <FaTimes />
              </button>
            </header>

            <div style={{ display: "flex", flexDirection: "column", gap: 10 }}>
              <label style={{ fontSize: "0.86rem", fontWeight: 600 }}>
                Reason / Audit Note
              </label>
              <textarea
                className="face-mgmt-input"
                rows={3}
                value={actionReason}
                onChange={(e) => setActionReason(e.target.value)}
                placeholder="Enter reason for audit log..."
                disabled={actionSubmitting}
              />
            </div>

            <div className="face-modal-actions">
              <button
                type="button"
                className="face-btn-secondary"
                onClick={() => setActionModal(null)}
                disabled={actionSubmitting}
              >
                Cancel
              </button>
              <button
                type="button"
                className={actionModal.type === "revoke" ? "face-btn-danger" : "face-btn-primary"}
                onClick={handleConfirmAction}
                disabled={actionSubmitting}
              >
                {actionSubmitting && <FaSpinner className="face-spin" aria-hidden="true" />}
                Confirm
              </button>
            </div>
          </section>
        </div>
      )}

      {logsModal && (
        <div className="face-modal-overlay" onClick={() => setLogsModal(null)}>
          <section
            className="face-modal"
            style={{ maxWidth: 760 }}
            onClick={(e) => e.stopPropagation()}
            role="dialog"
            aria-modal="true"
          >
            <header className="face-modal-header">
              <div>
                <h2>
                  <FaShieldAlt style={{ marginRight: 8 }} aria-hidden="true" />
                  Verification Audit History
                </h2>
                <p>
                  {logsModal.employeeName} ({logsModal.employeeId})
                </p>
              </div>
              <button
                type="button"
                className="face-close-btn"
                onClick={() => setLogsModal(null)}
              >
                <FaTimes />
              </button>
            </header>

            {logsModal.loading ? (
              <div className="face-result-panel">
                <FaSpinner className="face-spin" size={22} aria-hidden="true" />
                <span>Loading audit history...</span>
              </div>
            ) : logsModal.logs.length === 0 ? (
              <div className="face-result-panel">
                <span>No verification attempts logged yet.</span>
              </div>
            ) : (
              <div className="face-mgmt-table-wrap">
                <table className="face-mgmt-table" style={{ minWidth: 620 }}>
                  <thead>
                    <tr>
                      <th>Time</th>
                      <th>Action</th>
                      <th>Blink</th>
                      <th>Liveness</th>
                      <th>Match</th>
                      <th>Score</th>
                      <th>Failure Reason</th>
                    </tr>
                  </thead>
                  <tbody>
                    {logsModal.logs.map((log) => (
                      <tr key={log.id}>
                        <td>{formatDateTime(log.createdAt)}</td>
                        <td>{log.attendanceType}</td>
                        <td>{log.blinkStatus}</td>
                        <td>{log.livenessStatus}</td>
                        <td>{log.matchStatus}</td>
                        <td>{log.matchScore !== null && log.matchScore !== undefined ? `${log.matchScore}%` : "-"}</td>
                        <td>{log.failureReason || "-"}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>
        </div>
      )}
    </div>
  );
}

export default FaceManagementSection;
