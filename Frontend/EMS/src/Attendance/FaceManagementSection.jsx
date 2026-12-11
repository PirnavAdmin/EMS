import React, { useCallback, useEffect, useState } from "react";
import {
  FaImage,
  FaRedo,
  FaSpinner,
  FaTimes,
} from "react-icons/fa";
import { toastError } from "@/components/common/Toast/toastService";
import { buildServerUrl } from "../api/endpoints";
import { getTodayAttendance } from "../services/attendanceService";
import {
  getAdminAttendanceFaceOverview,
  getAdminFaceProfiles,
  getFaceRecognitionErrorMessage,
  resolveFaceImagePath,
} from "../services/faceRecognitionService";
import "./FaceRecognition.css";

const STATUS_OPTIONS = [
  "All",
  "Active",
  "Pending",
  "ReRegistrationRequired",
  "Revoked",
  "Exempt",
];

const PAGE_SIZE = 10;

const getTodayInputDate = () => {
  const now = new Date();
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, "0")}-${String(
    now.getDate()
  ).padStart(2, "0")}`;
};

const formatTimeOnly = (value) => {
  if (!value) return "";
  const parsed = new Date(value);
  if (Number.isNaN(parsed.getTime())) return "";
  return parsed.toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
};

function FaceOverviewThumb({ imageUrl, label, subLabel = "", emptyTitle, onPreview }) {
  const resolvedUrl = buildServerUrl(imageUrl);
  const [failedUrl, setFailedUrl] = useState("");

  if (!resolvedUrl || failedUrl === resolvedUrl) {
    return (
      <div className="face-thumb-cell">
        <span className="face-thumb-dash" title={emptyTitle}>
          —
        </span>
        {subLabel ? <span className="face-thumb-time">{subLabel}</span> : null}
      </div>
    );
  }

  return (
    <div className="face-thumb-cell">
      <button
        type="button"
        className="face-thumb-btn"
        onClick={() => onPreview?.({ url: resolvedUrl, label, subLabel })}
        title={`View ${label}`}
      >
        <img
          src={resolvedUrl}
          alt={label}
          className="face-thumb-img"
          loading="lazy"
          onError={() => setFailedUrl(resolvedUrl)}
        />
      </button>
      {subLabel ? <span className="face-thumb-time">{subLabel}</span> : null}
    </div>
  );
}

function FaceManagementSection({ selectedDate: propSelectedDate, onDateChange }) {
  const [internalDate, setInternalDate] = useState(getTodayInputDate);
  const activeDate = propSelectedDate || internalDate;

  const [profiles, setProfiles] = useState([]);
  const [departments, setDepartments] = useState([]);
  const [loading, setLoading] = useState(true);
  const [search, setSearch] = useState("");
  const [departmentFilter, setDepartmentFilter] = useState("");
  const [statusFilter, setStatusFilter] = useState("All");
  const [pageNumber, setPageNumber] = useState(1);
  const [totalCount, setTotalCount] = useState(0);
  const [totalPages, setTotalPages] = useState(1);

  const [previewModal, setPreviewModal] = useState(null); // { employeeName, employeeId, url, label, subLabel }

  const handleDateInputChange = (nextDate) => {
    setPageNumber(1);
    if (typeof onDateChange === "function") {
      onDateChange(nextDate);
    } else {
      setInternalDate(nextDate);
    }
  };

  const fetchProfiles = useCallback(async () => {
    try {
      setLoading(true);
      const res = await getAdminAttendanceFaceOverview({
        date: activeDate,
        search: search.trim(),
        department: departmentFilter,
        status: statusFilter,
        pageNumber,
        pageSize: PAGE_SIZE,
      });
      const payload = res?.data || {};
      const list = Array.isArray(payload.items)
        ? payload.items
        : Array.isArray(payload)
          ? payload
          : [];
      setProfiles(list);
      setTotalCount(Number(payload.totalCount ?? list.length));
      setTotalPages(Math.max(1, Number(payload.totalPages ?? 1)));
      if (Array.isArray(payload.departments)) {
        setDepartments(payload.departments);
      }
    } catch (error) {
      const httpStatus = error?.response?.status;
      if (httpStatus === 404 || httpStatus === 405) {
        try {
          const [profilesRes, attendanceRes] = await Promise.all([
            getAdminFaceProfiles({ search: "", status: "All" }),
            getTodayAttendance({ params: { date: activeDate } }),
          ]);

          const rawProfiles = Array.isArray(profilesRes?.data)
            ? profilesRes.data
            : Array.isArray(profilesRes?.data?.data)
              ? profilesRes.data.data
              : [];
          const rawAttendance = Array.isArray(attendanceRes?.data)
            ? attendanceRes.data
            : Array.isArray(attendanceRes?.data?.data)
              ? attendanceRes.data.data
              : [];

          const attendanceByEmp = new Map();
          for (const row of rawAttendance) {
            const empId = String(row?.employee_Id ?? row?.employeeId ?? "").trim();
            if (empId) {
              attendanceByEmp.set(empId.toLowerCase(), row);
            }
          }

          const merged = rawProfiles.map((p) => {
            const empId = String(p?.employeeId ?? "").trim();
            const att = attendanceByEmp.get(empId.toLowerCase());
            return {
              employeeId: empId,
              employeeName: p?.employeeName ?? att?.name ?? empId,
              department: p?.department ?? att?.department ?? "",
              status: p?.status ?? "Pending",
              registeredFaceImageUrl: resolveFaceImagePath(
                p?.registeredFaceImageUrl ?? p?.faceReferenceKey ?? null
              ),
              checkInImageUrl: att?.checkInSelfie ?? att?.CheckInSelfie ?? null,
              checkOutImageUrl: att?.checkOutSelfie ?? att?.CheckOutSelfie ?? null,
              checkInTime: att?.checkIn ?? att?.CheckIn ?? null,
              checkOutTime: att?.checkOut ?? att?.CheckOut ?? null,
              registeredAt: p?.registeredAt ?? null,
              lastVerifiedAt: p?.lastVerifiedAt ?? null,
              failureCount: p?.failureCount ?? 0,
              allowAlternativeAttendance: Boolean(p?.allowAlternativeAttendance),
              alternativeAttendanceReason: p?.alternativeAttendanceReason ?? null,
            };
          });

          const deptSet = Array.from(
            new Set(merged.map((x) => String(x.department || "").trim()).filter(Boolean))
          ).sort((a, b) => a.localeCompare(b));
          setDepartments(deptSet);

          const term = search.trim().toLowerCase();
          const filteredRows = merged.filter((row) => {
            if (term) {
              const matchesSearch =
                row.employeeId.toLowerCase().includes(term) ||
                String(row.employeeName || "").toLowerCase().includes(term) ||
                String(row.department || "").toLowerCase().includes(term);
              if (!matchesSearch) return false;
            }
            if (departmentFilter) {
              if (String(row.department || "").trim().toLowerCase() !== departmentFilter.toLowerCase()) {
                return false;
              }
            }
            if (statusFilter && statusFilter !== "All") {
              if (String(row.status || "").trim().toLowerCase() !== statusFilter.toLowerCase()) {
                return false;
              }
            }
            return true;
          });

          const nextTotal = filteredRows.length;
          const nextPages = Math.max(1, Math.ceil(nextTotal / PAGE_SIZE));
          const safePage = Math.min(Math.max(1, pageNumber), nextPages);
          const paged = filteredRows.slice((safePage - 1) * PAGE_SIZE, safePage * PAGE_SIZE);

          setProfiles(paged);
          setTotalCount(nextTotal);
          setTotalPages(nextPages);
          return;
        } catch (fallbackError) {
          toastError(
            getFaceRecognitionErrorMessage(
              fallbackError,
              "Unable to load employee daily face recognition overview."
            )
          );
          setProfiles([]);
          setTotalCount(0);
          setTotalPages(1);
          return;
        }
      }

      toastError(
        getFaceRecognitionErrorMessage(
          error,
          "Unable to load employee daily face recognition overview."
        )
      );
      setProfiles([]);
      setTotalCount(0);
      setTotalPages(1);
    } finally {
      setLoading(false);
    }
  }, [activeDate, departmentFilter, pageNumber, search, statusFilter]);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      fetchProfiles();
    }, 200);
    return () => window.clearTimeout(timer);
  }, [fetchProfiles]);

  useEffect(() => {
    const handleUpdated = () => {
      void fetchProfiles();
    };
    const handleVisible = () => {
      if (document.visibilityState === "visible") {
        void fetchProfiles();
      }
    };
    window.addEventListener("ems:face-identity-updated", handleUpdated);
    document.addEventListener("visibilitychange", handleVisible);
    return () => {
      window.removeEventListener("ems:face-identity-updated", handleUpdated);
      document.removeEventListener("visibilitychange", handleVisible);
    };
  }, [fetchProfiles]);

  return (
    <div className="face-mgmt-section">
      <div className="face-mgmt-toolbar">
        <div>
          <h3 style={{ margin: 0 }}>Face Recognition Management</h3>
          <p style={{ margin: "4px 0 0", fontSize: "0.85rem", color: "var(--attendance-muted)" }}>
            Review daily registered, check-in, and check-out face images, registration status, and verification audits.
          </p>
        </div>

        <div className="face-mgmt-filters">
          <input
            type="date"
            className="face-mgmt-input face-mgmt-date-input"
            aria-label="Select attendance date"
            value={activeDate}
            onChange={(e) => handleDateInputChange(e.target.value || getTodayInputDate())}
          />
          <input
            type="text"
            className="face-mgmt-input face-mgmt-search-input"
            placeholder="Search employee name or ID..."
            value={search}
            onChange={(e) => {
              setSearch(e.target.value);
              setPageNumber(1);
            }}
          />
          <select
            className="face-mgmt-select"
            aria-label="Filter by department"
            value={departmentFilter}
            onChange={(e) => {
              setDepartmentFilter(e.target.value);
              setPageNumber(1);
            }}
          >
            <option value="">All Departments</option>
            {departments.map((dept) => (
              <option key={dept} value={dept}>
                {dept}
              </option>
            ))}
          </select>
          <select
            className="face-mgmt-select"
            aria-label="Filter by status"
            value={statusFilter}
            onChange={(e) => {
              setStatusFilter(e.target.value);
              setPageNumber(1);
            }}
          >
            {STATUS_OPTIONS.map((opt) => (
              <option key={opt} value={opt}>
                {opt}
              </option>
            ))}
          </select>
          <button
            type="button"
            className="face-mgmt-action-btn"
            onClick={fetchProfiles}
            disabled={loading}
            title="Refresh daily overview"
          >
            <FaRedo style={{ marginRight: 4 }} aria-hidden="true" />
            Refresh
          </button>
        </div>
      </div>

      {loading ? (
        <div className="face-result-panel">
          <FaSpinner className="face-spin" size={24} aria-hidden="true" />
          <span>Loading daily face recognition overview...</span>
        </div>
      ) : profiles.length === 0 ? (
        <div className="face-result-panel">
          <span>No matching employee records found for {activeDate}.</span>
        </div>
      ) : (
        <>
          <div className="face-mgmt-table-wrap">
            <table className="face-mgmt-table">
              <thead>
                <tr>
                  <th>Employee</th>
                  <th>Department</th>
                  <th>Registered Face</th>
                  <th>Check-In Image</th>
                  <th>Check-Out Image</th>
                </tr>
              </thead>
              <tbody>
                {profiles.map((profile) => {
                  const checkInTimeLabel = formatTimeOnly(profile.checkInTime);
                  const checkOutTimeLabel = formatTimeOnly(profile.checkOutTime);

                  return (
                    <tr key={profile.employeeId}>
                      <td>
                        <strong>{profile.employeeName}</strong>
                        <div style={{ fontSize: "0.78rem", color: "var(--attendance-muted)" }}>
                          {profile.employeeId}
                        </div>
                      </td>
                      <td>{profile.department || "-"}</td>
                      <td>
                        <FaceOverviewThumb
                          imageUrl={profile.registeredFaceImageUrl}
                          label={`${profile.employeeName} — Registered Face`}
                          emptyTitle="No registered face image"
                          onPreview={(img) =>
                            setPreviewModal({
                              employeeName: profile.employeeName,
                              employeeId: profile.employeeId,
                              ...img,
                            })
                          }
                        />
                      </td>
                      <td>
                        <FaceOverviewThumb
                          imageUrl={profile.checkInImageUrl}
                          label={`${profile.employeeName} — Check-In Image (${activeDate})`}
                          subLabel={checkInTimeLabel ? `In: ${checkInTimeLabel}` : ""}
                          emptyTitle="No check-in image for selected date"
                          onPreview={(img) =>
                            setPreviewModal({
                              employeeName: profile.employeeName,
                              employeeId: profile.employeeId,
                              ...img,
                            })
                          }
                        />
                      </td>
                      <td>
                        <FaceOverviewThumb
                          imageUrl={profile.checkOutImageUrl}
                          label={`${profile.employeeName} — Check-Out Image (${activeDate})`}
                          subLabel={checkOutTimeLabel ? `Out: ${checkOutTimeLabel}` : ""}
                          emptyTitle="No check-out image for selected date"
                          onPreview={(img) =>
                            setPreviewModal({
                              employeeName: profile.employeeName,
                              employeeId: profile.employeeId,
                              ...img,
                            })
                          }
                        />
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>

          <div className="face-mgmt-pagination">
            <span>
              Showing{" "}
              <strong>
                {totalCount === 0 ? 0 : (pageNumber - 1) * PAGE_SIZE + 1}–
                {Math.min((pageNumber - 1) * PAGE_SIZE + profiles.length, totalCount)}
              </strong>{" "}
              of <strong>{totalCount}</strong> employees ({activeDate})
            </span>

            <div className="face-mgmt-pagination-controls">
              <button
                type="button"
                className="face-mgmt-action-btn"
                disabled={loading || pageNumber <= 1}
                onClick={() => setPageNumber((p) => Math.max(1, p - 1))}
              >
                Previous
              </button>
              <span>
                Page <strong>{pageNumber}</strong> of <strong>{totalPages}</strong>
              </span>
              <button
                type="button"
                className="face-mgmt-action-btn"
                disabled={loading || pageNumber >= totalPages}
                onClick={() => setPageNumber((p) => Math.min(totalPages, p + 1))}
              >
                Next
              </button>
            </div>
          </div>
        </>
      )}

      {previewModal && (
        <div className="face-modal-overlay" onClick={() => setPreviewModal(null)}>
          <section
            className="face-modal"
            style={{ maxWidth: 520 }}
            onClick={(e) => e.stopPropagation()}
            role="dialog"
            aria-modal="true"
          >
            <header className="face-modal-header">
              <div>
                <h2>
                  <FaImage style={{ marginRight: 8 }} aria-hidden="true" />
                  {previewModal.label}
                </h2>
                <p>
                  {previewModal.employeeName} ({previewModal.employeeId})
                  {previewModal.subLabel ? ` • ${previewModal.subLabel}` : ""}
                </p>
              </div>
              <button
                type="button"
                className="face-close-btn"
                onClick={() => setPreviewModal(null)}
                aria-label="Close image preview"
              >
                <FaTimes />
              </button>
            </header>

            <div className="face-preview-modal-body">
              <img
                src={previewModal.url}
                alt={previewModal.label}
                className="face-preview-modal-img"
              />
            </div>

            <div className="face-modal-actions">
              <button
                type="button"
                className="face-btn-secondary"
                onClick={() => setPreviewModal(null)}
              >
                Close
              </button>
            </div>
          </section>
        </div>
      )}
    </div>
  );
}

export default FaceManagementSection;
