import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Download, RefreshCw, ScanFace } from "lucide-react";
import { toastError, toastSuccess } from "../components/common/Toast/toastService";
import { usePermissionScope } from "../context/usePermissionScope";
import { resolveFaceIdentityCapabilities } from "../utils/faceIdentityPermissions";
import {
  getFaceIdentityRegistrations,
  getFaceIdentitySummary,
  getFaceRecognitionErrorMessage,
} from "../services/faceRecognitionService";
import FaceIdentitySummary from "./FaceIdentitySummary";
import FaceIdentityFilters from "./FaceIdentityFilters";
import FaceIdentityTable from "./FaceIdentityTable";
import FaceReRegistrationModal from "./FaceReRegistrationModal";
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

  const [modalAction, setModalAction] = useState(null); // { employee, isReRegistration }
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

  const handleRegistrationSuccess = () => {
    const label =
      modalAction?.employee?.employeeName ||
      modalAction?.employee?.employeeId ||
      "employee";
    const verb = modalAction?.isReRegistration ? "re-registered" : "registered";
    toastSuccess(`Face ${verb} successfully for ${label}.`);
    setModalAction(null);
    setRefreshVersion((prev) => prev + 1);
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
        onRegisterClick={(employee) =>
          setModalAction({ employee, isReRegistration: false })
        }
        onReRegisterClick={(employee) =>
          setModalAction({ employee, isReRegistration: true })
        }
        onViewDetailsClick={(row, imageUrl) => {
          setDetailTarget(row);
          setDetailImageUrl(imageUrl || "");
        }}
      />

      <FaceReRegistrationModal
        employee={modalAction?.employee}
        isReRegistration={Boolean(modalAction?.isReRegistration)}
        onSuccess={handleRegistrationSuccess}
        onClose={() => setModalAction(null)}
      />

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
