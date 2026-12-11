import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Download, Loader2, RefreshCw, ScanFace, Shield, X } from "lucide-react";
import { toastError, toastSuccess } from "../components/common/Toast/toastService";
import { usePermissionScope } from "../context/usePermissionScope";
import { resolveFaceIdentityCapabilities } from "../utils/faceIdentityPermissions";
import {
  getAdminFaceLogs,
  getFaceIdentityRegistrations,
  getFaceIdentitySummary,
  getFaceRecognitionErrorMessage,
  reRegisterFace,
  revokeFaceProfile,
  setAlternativeAttendance,
} from "../services/faceRecognitionService";
import { formatDateTime } from "../utils/date";
import FaceIdentitySummary from "./FaceIdentitySummary";
import FaceIdentityFilters from "./FaceIdentityFilters";
import FaceIdentityTable from "./FaceIdentityTable";
import FaceIdentityDetails from "./FaceIdentityDetails";
import "./FaceIdentityList.css";

const DEFAULT_FILTERS = {
  employeeId: "",
  employeeName: "",
  department: "",
  status: "All",
};

const PAGE_SIZE = 10;

const escapeCsvValue = (value) => {
  const text = String(value ?? "");
  return `"${text.replace(/"/g, '""')}"`;
};

function FaceIdentityList() {
  const {
    canAccessModule,
    getPermissionForModule,
    refreshPermissions,
  } = usePermissionScope();

  const checkModulePermission = useCallback(
    (moduleName) => {
      if (canAccessModule?.(moduleName)) {
        return true;
      }
      const record = getPermissionForModule?.(moduleName);
      return Boolean(
        record &&
          (record.canAccess ||
            record.canView ||
            record.canAdd ||
            record.canEdit ||
            record.canDelete)
      );
    },
    [canAccessModule, getPermissionForModule]
  );

  const capabilities = useMemo(
    () => resolveFaceIdentityCapabilities(checkModulePermission),
    [checkModulePermission]
  );

  const didRefreshPermissionsRef = useRef(false);
  useEffect(() => {
    if (
      didRefreshPermissionsRef.current ||
      typeof refreshPermissions !== "function"
    ) {
      return;
    }
    if (
      capabilities.canViewModule &&
      (!capabilities.canReRegister || !capabilities.canRegisterFace || !capabilities.canViewFaces)
    ) {
      didRefreshPermissionsRef.current = true;
      void refreshPermissions({ force: true }).catch(() => {});
    }
  }, [capabilities, refreshPermissions]);

  const [filters, setFilters] = useState(DEFAULT_FILTERS);
  const [debouncedSearch, setDebouncedSearch] = useState({
    employeeId: "",
    employeeName: "",
  });
  const [pageNumber, setPageNumber] = useState(1);

  const [summary, setSummary] = useState(null);
  const [summaryLoading, setSummaryLoading] = useState(true);
  const [items, setItems] = useState([]);
  const [departments, setDepartments] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [totalPages, setTotalPages] = useState(1);
  const [tableLoading, setTableLoading] = useState(true);
  const [error, setError] = useState("");
  const [refreshVersion, setRefreshVersion] = useState(0);

  const [actionModal, setActionModal] = useState(null); // { type: 'reRegister'|'revoke'|'alternative', employee }
  const [actionReason, setActionReason] = useState("");
  const [actionSubmitting, setActionSubmitting] = useState(false);
  const [logsModal, setLogsModal] = useState(null); // { employeeId, employeeName, logs, loading }
  const [detailTarget, setDetailTarget] = useState(null);
  const [detailImageUrl, setDetailImageUrl] = useState("");

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch({
        employeeId: filters.employeeId.trim(),
        employeeName: filters.employeeName.trim(),
      });
    }, 300);

    return () => window.clearTimeout(timer);
  }, [filters.employeeId, filters.employeeName]);

  const loadSummary = useCallback(async () => {
    setSummaryLoading(true);
    try {
      const response = await getFaceIdentitySummary();
      setSummary(response?.data || null);
    } catch {
      // Summary error is non-fatal when registrations list loads cleanly.
    } finally {
      setSummaryLoading(false);
    }
  }, []);

  const loadRegistrations = useCallback(async () => {
    setTableLoading(true);
    setError("");
    try {
      const response = await getFaceIdentityRegistrations({
        employeeId: debouncedSearch.employeeId,
        employeeName: debouncedSearch.employeeName,
        department: filters.department,
        status: filters.status,
        pageNumber,
        pageSize: PAGE_SIZE,
      });

      const payload = response?.data || {};
      setItems(Array.isArray(payload.items) ? payload.items : []);
      setTotalCount(Number(payload.totalCount || 0));
      setTotalPages(Math.max(1, Number(payload.totalPages || 1)));
      if (Array.isArray(payload.departments)) {
        setDepartments(payload.departments);
      }
    } catch (requestError) {
      setError(
        getFaceRecognitionErrorMessage(
          requestError,
          "Unable to load employee face registrations."
        )
      );
      setItems([]);
    } finally {
      setTableLoading(false);
    }
  }, [
    debouncedSearch.employeeId,
    debouncedSearch.employeeName,
    filters.department,
    filters.status,
    pageNumber,
  ]);

  useEffect(() => {
    void loadSummary();
  }, [loadSummary, refreshVersion]);

  useEffect(() => {
    void loadRegistrations();
  }, [loadRegistrations, refreshVersion]);

  useEffect(() => {
    const handleUpdated = () => setRefreshVersion((prev) => prev + 1);
    const handleVisible = () => {
      if (document.visibilityState === "visible") {
        setRefreshVersion((prev) => prev + 1);
      }
    };
    window.addEventListener("ems:face-identity-updated", handleUpdated);
    document.addEventListener("visibilitychange", handleVisible);
    return () => {
      window.removeEventListener("ems:face-identity-updated", handleUpdated);
      document.removeEventListener("visibilitychange", handleVisible);
    };
  }, []);

  const handleFilterChange = (field, value) => {
    setFilters((prev) => ({
      ...prev,
      [field]: value,
    }));
    setPageNumber(1);
  };

  const handleClearFilters = () => {
    setFilters(DEFAULT_FILTERS);
    setDebouncedSearch({ employeeId: "", employeeName: "" });
    setPageNumber(1);
  };

  const handleRefresh = () => {
    setRefreshVersion((prev) => prev + 1);
  };

  const openLogsModal = async (employee) => {
    setLogsModal({
      employeeId: employee.employeeId,
      employeeName: employee.employeeName,
      logs: [],
      loading: true,
    });

    try {
      const res = await getAdminFaceLogs({
        employeeId: employee.employeeId,
        limit: 50,
      });
      setLogsModal({
        employeeId: employee.employeeId,
        employeeName: employee.employeeName,
        logs: Array.isArray(res?.data) ? res.data : [],
        loading: false,
      });
    } catch (requestError) {
      toastError(
        getFaceRecognitionErrorMessage(
          requestError,
          "Unable to load verification audit history."
        )
      );
      setLogsModal((prev) => (prev ? { ...prev, loading: false } : null));
    }
  };

  const handleConfirmAction = async () => {
    if (!actionModal?.employee || actionSubmitting) {
      return;
    }

    const { type, employee } = actionModal;
    setActionSubmitting(true);

    try {
      if (type === "reRegister") {
        await reRegisterFace({
          employeeId: employee.employeeId,
          reason: actionReason.trim(),
        });
        toastSuccess(`Re-registration initiated for ${employee.employeeName}.`);
      } else if (type === "revoke") {
        await revokeFaceProfile({
          employeeId: employee.employeeId,
          reason: actionReason.trim(),
        });
        toastSuccess(`Face profile revoked for ${employee.employeeName}.`);
      } else if (type === "alternative") {
        const nextAllowed = !employee.allowAlternativeAttendance;
        await setAlternativeAttendance({
          employeeId: employee.employeeId,
          allowAlternativeAttendance: nextAllowed,
          reason: actionReason.trim(),
        });
        toastSuccess(
          `Alternative attendance ${nextAllowed ? "enabled" : "disabled"} for ${
            employee.employeeName
          }.`
        );
      }

      setActionModal(null);
      setActionReason("");
      window.dispatchEvent(new CustomEvent("ems:face-identity-updated"));
      setRefreshVersion((prev) => prev + 1);
    } catch (requestError) {
      toastError(
        getFaceRecognitionErrorMessage(
          requestError,
          "Failed to update employee face profile."
        )
      );
    } finally {
      setActionSubmitting(false);
    }
  };

  const handleExportCsv = () => {
    if (!items.length) {
      toastError("No rows available to export.");
      return;
    }

    const headers = [
      "S.No.",
      "Employee ID",
      "Employee Name",
      "Department",
      "Status",
      "Registration Date",
    ];
    const serialOffset = (pageNumber - 1) * PAGE_SIZE;
    const rows = items.map((row, idx) => [
      serialOffset + idx + 1,
      row.employeeId,
      row.employeeName,
      row.department || "",
      row.status || row.registrationStatus || "",
      row.registeredAt || row.registrationDate || "",
    ]);

    const csv = [headers, ...rows]
      .map((line) => line.map(escapeCsvValue).join(","))
      .join("\n");

    const blob = new Blob([csv], { type: "text/csv;charset=utf-8;" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.setAttribute(
      "download",
      `face-identity-page-${pageNumber}-${new Date().toISOString().slice(0, 10)}.csv`
    );
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
    URL.revokeObjectURL(url);
  };

  return (
    <div className="fi-page">
      <header className="fi-header">
        <div className="fi-title-block">
          <h2>
            <span className="fi-title-icon" aria-hidden="true">
              <ScanFace size={20} />
            </span>
            Face Identity Management
          </h2>
          <p>
            Manage employee face registrations, view registered face profiles, and
            securely register or re-register face identities.
          </p>
        </div>

        <div className="fi-header-actions">
          <button
            type="button"
            className="fi-btn"
            onClick={handleExportCsv}
            disabled={tableLoading || items.length === 0}
          >
            <Download size={15} aria-hidden="true" />
            Export CSV
          </button>
          <button
            type="button"
            className="fi-btn fi-btn-primary"
            onClick={handleRefresh}
            disabled={tableLoading || summaryLoading}
          >
            <RefreshCw size={15} aria-hidden="true" />
            Refresh
          </button>
        </div>
      </header>

      <FaceIdentitySummary summary={summary} loading={summaryLoading} />

      <FaceIdentityFilters
        filters={filters}
        departments={departments}
        onFilterChange={handleFilterChange}
        onClearFilters={handleClearFilters}
        disabled={tableLoading && !items.length}
      />

      {error && (
        <div className="fi-error-banner" role="alert">
          <span>{error}</span>
          <button type="button" className="fi-btn fi-btn-sm" onClick={handleRefresh}>
            Retry
          </button>
        </div>
      )}

      <FaceIdentityTable
        items={items}
        loading={tableLoading}
        pageNumber={pageNumber}
        pageSize={PAGE_SIZE}
        totalCount={totalCount}
        totalPages={totalPages}
        capabilities={capabilities}
        refreshVersion={refreshVersion}
        onPageChange={setPageNumber}
        onReRegisterClick={(employee) => {
          setActionReason("");
          setActionModal({ type: "reRegister", employee });
        }}
        onRevokeClick={(employee) => {
          setActionReason("");
          setActionModal({ type: "revoke", employee });
        }}
        onToggleAlternativeClick={(employee) => {
          setActionReason(employee.alternativeAttendanceReason || "");
          setActionModal({ type: "alternative", employee });
        }}
        onAuditHistoryClick={openLogsModal}
        onViewDetailsClick={(row, imageUrl) => {
          setDetailTarget(row);
          setDetailImageUrl(imageUrl || "");
        }}
      />

      {actionModal && (
        <div
          className="fi-modal-overlay"
          role="presentation"
          onClick={() => !actionSubmitting && setActionModal(null)}
        >
          <section
            className="fi-modal"
            onClick={(e) => e.stopPropagation()}
            role="dialog"
            aria-modal="true"
          >
            <header className="fi-modal-header">
              <div>
                <h3>
                  {actionModal.type === "reRegister"
                    ? "Initiate Face Re-Registration"
                    : actionModal.type === "revoke"
                      ? "Revoke Face Profile"
                      : actionModal.employee.allowAlternativeAttendance
                        ? "Disable Alternative Attendance"
                        : "Enable Alternative Attendance"}
                </h3>
                <p className="fi-modal-message" style={{ marginTop: 4 }}>
                  {actionModal.employee.employeeName} ({actionModal.employee.employeeId})
                </p>
              </div>
              <button
                type="button"
                className="fi-modal-close"
                onClick={() => setActionModal(null)}
                disabled={actionSubmitting}
                aria-label="Close action dialog"
              >
                <X size={18} />
              </button>
            </header>

            <div style={{ display: "flex", flexDirection: "column", gap: 8 }}>
              <label
                htmlFor="fi-action-reason"
                style={{ fontSize: "0.86rem", fontWeight: 600 }}
              >
                Reason / Audit Note
              </label>
              <textarea
                id="fi-action-reason"
                className="fi-textarea"
                rows={3}
                value={actionReason}
                onChange={(e) => setActionReason(e.target.value)}
                placeholder="Enter reason for audit log..."
                disabled={actionSubmitting}
              />
            </div>

            <div className="fi-modal-footer">
              <button
                type="button"
                className="fi-btn"
                onClick={() => setActionModal(null)}
                disabled={actionSubmitting}
              >
                Cancel
              </button>
              <button
                type="button"
                className={`fi-btn ${
                  actionModal.type === "revoke" ? "fi-btn-danger" : "fi-btn-primary"
                }`}
                onClick={handleConfirmAction}
                disabled={actionSubmitting}
              >
                {actionSubmitting && (
                  <Loader2 size={15} className="fi-thumb-spin" aria-hidden="true" />
                )}
                Confirm
              </button>
            </div>
          </section>
        </div>
      )}

      {logsModal && (
        <div
          className="fi-modal-overlay"
          role="presentation"
          onClick={() => setLogsModal(null)}
        >
          <section
            className="fi-modal wide"
            onClick={(e) => e.stopPropagation()}
            role="dialog"
            aria-modal="true"
          >
            <header className="fi-modal-header">
              <div>
                <h3 style={{ display: "flex", alignItems: "center", gap: 8 }}>
                  <Shield size={18} aria-hidden="true" />
                  Verification Audit History
                </h3>
                <p className="fi-modal-message" style={{ marginTop: 4 }}>
                  {logsModal.employeeName} ({logsModal.employeeId})
                </p>
              </div>
              <button
                type="button"
                className="fi-modal-close"
                onClick={() => setLogsModal(null)}
                aria-label="Close audit history modal"
              >
                <X size={18} />
              </button>
            </header>

            {logsModal.loading ? (
              <div className="fi-empty-state" style={{ padding: "24px 12px" }}>
                <Loader2 size={22} className="fi-thumb-spin" aria-hidden="true" />
                <div style={{ marginTop: 8 }}>Loading audit history...</div>
              </div>
            ) : logsModal.logs.length === 0 ? (
              <div className="fi-empty-state" style={{ padding: "24px 12px" }}>
                <span>No verification attempts logged yet.</span>
              </div>
            ) : (
              <div className="fi-history-list">
                <table className="fi-history-table">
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
                      <tr key={log.id || `${log.createdAt}-${log.attendanceType}`}>
                        <td>{formatDateTime(log.createdAt)}</td>
                        <td>{log.attendanceType || "—"}</td>
                        <td>{log.blinkStatus || "—"}</td>
                        <td>{log.livenessStatus || "—"}</td>
                        <td>{log.matchStatus || "—"}</td>
                        <td>
                          {log.matchScore !== null && log.matchScore !== undefined
                            ? `${log.matchScore}%`
                            : "—"}
                        </td>
                        <td>{log.failureReason || "—"}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}

            <div className="fi-modal-footer">
              <button type="button" className="fi-btn" onClick={() => setLogsModal(null)}>
                Close
              </button>
            </div>
          </section>
        </div>
      )}

      <FaceIdentityDetails
        key={detailTarget?.employeeId || "details-modal"}
        employee={detailTarget}
        initialImageUrl={detailImageUrl}
        capabilities={capabilities}
        onClose={() => {
          setDetailTarget(null);
          setDetailImageUrl("");
        }}
      />
    </div>
  );
}

export default FaceIdentityList;
