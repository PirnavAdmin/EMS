import React, { useEffect, useMemo, useRef, useState } from "react";
import { FaRedo, FaSave } from "react-icons/fa";
import { useLocation } from "react-router-dom";
import "./SuperAdmin.css";
import "../Employees/EmployeeList.css";
import "../Employees/ScreenPermissions/ScreenPermissions.css";
import { TableSkeleton } from "../components/Skeletons";
import { toastError, toastSuccess } from "../components/common/Toast/toastService";
import api from "../api/axiosInstance";
import { API_ENDPOINTS } from "../api/endpoints";
import {
  fetchAdminModuleCatalog,
  fetchAdminPermissionsByAdminId,
  getAdminPermissionErrorMessage,
  saveAdminPermissions
} from
  "../services/adminPermissionService";
import { getAuditLogsPermission, updateAuditLogsPermission } from "../services/auditLogsPermissionService";
import {
  getAdmins,
  getApiErrorMessage
} from
  "../services/superAdminService";
import { getStoredToken } from "../utils/authStorage";
import FaceIdentityPermissionRows from "../components/permissions/FaceIdentityPermissionRows";
import { buildGroupedPermissionRows } from "../utils/faceIdentityPermissions";
import { useTenantFeatures } from "../context/TenantFeatureContext";

const CORE_ACTIONS = [
  { key: "canView", label: "View" },
  { key: "canAdd", label: "Add" },
  { key: "canEdit", label: "Edit" },
  { key: "canDelete", label: "Delete" }];

const EXTENDED_ACTIONS = [
  { key: "canApprove", label: "Approve" },
  { key: "canReject", label: "Reject" },
  { key: "canAssign", label: "Assign" },
  { key: "canDispatch", label: "Dispatch" },
  { key: "canClose", label: "Close" },
  { key: "canExport", label: "Export" },
  { key: "canDownload", label: "Download" }];

const ALL_ACTIONS = [...CORE_ACTIONS, ...EXTENDED_ACTIONS];

const SUITE_META = {
  HRMS: { key: "HRMS", label: "Core HRMS", badgeClass: "suite-hrms" },
  Logistics: { key: "Logistics", label: "Logistics", badgeClass: "suite-logistics" },
  Shared: { key: "Shared", label: "Shared", badgeClass: "suite-shared" }
};

const SUITE_ORDER = ["HRMS", "Logistics", "Shared"];

const normalizeSuiteValue = (permission = {}) => {
  const rawSuite = String(permission?.suite ?? permission?.Suite ?? "").trim();
  const normalized = rawSuite.toLowerCase();
  const numericModuleId = Number(
    permission?.moduleId ?? permission?.ModuleId ?? permission?.screenId ?? 0
  );

  if (normalized === "logistics") {
    return "Logistics";
  }

  if (normalized === "shared" || normalized === "shared self-service" || normalized === "shared_self_service") {
    return "Shared";
  }

  if (normalized === "hrms" || normalized === "core hrms" || normalized === "core_hrms") {
    return "HRMS";
  }

  if (numericModuleId >= 1001 && numericModuleId <= 1099) {
    return "Logistics";
  }

  return "HRMS";
};

const normalizeId = (value) => String(value ?? "").trim();

const sortPermissions = (permissions = []) =>
  [...permissions].
    filter((permission) => permission?.moduleName).
    sort((left, right) => {
      const leftOrder = Number(left?.displayOrder ?? left?.DisplayOrder ?? 0);
      const rightOrder = Number(right?.displayOrder ?? right?.DisplayOrder ?? 0);
      if (leftOrder > 0 && rightOrder > 0 && leftOrder !== rightOrder) {
        return leftOrder - rightOrder;
      }
      return Number(left.moduleId || 0) - Number(right.moduleId || 0);
    });

const calculateFullAccess = (permission = {}) =>
  Boolean(
    permission.canView &&
    permission.canAdd &&
    permission.canEdit &&
    permission.canDelete
  );

const normalizeAdminPermissionRow = (permission = {}) => {
  const suite = normalizeSuiteValue(permission);
  const normalizedPermission = {
    ...permission,
    moduleId: normalizeId(
      permission.moduleId ??
      permission.ModuleId ??
      permission.screenId ??
      permission.ScreenId ??
      permission.permissionId ??
      permission.PermissionId ??
      ""
    ),
    moduleName: normalizeId(permission.moduleName ?? permission.ModuleName ?? ""),
    suite,
    category: normalizeId(permission.category ?? permission.Category ?? ""),
    displayOrder: Number(permission.displayOrder ?? permission.DisplayOrder ?? 0) || 0,
    canView: Boolean(permission.canView ?? permission.CanView ?? false),
    canAdd: Boolean(permission.canAdd ?? permission.CanAdd ?? false),
    canEdit: Boolean(permission.canEdit ?? permission.CanEdit ?? false),
    canDelete: Boolean(permission.canDelete ?? permission.CanDelete ?? false),
    canApprove: Boolean(permission.canApprove ?? permission.CanApprove ?? false),
    canReject: Boolean(permission.canReject ?? permission.CanReject ?? false),
    canAssign: Boolean(permission.canAssign ?? permission.CanAssign ?? false),
    canDispatch: Boolean(permission.canDispatch ?? permission.CanDispatch ?? false),
    canClose: Boolean(permission.canClose ?? permission.CanClose ?? false),
    canExport: Boolean(permission.canExport ?? permission.CanExport ?? false),
    canDownload: Boolean(permission.canDownload ?? permission.CanDownload ?? false)
  };

  return {
    ...normalizedPermission,
    canAccess: calculateFullAccess(normalizedPermission)
  };
};

const isAuthFailure = (error) =>
  [401, 403].includes(Number(error?.response?.status)) ||
  error?.code === "ERR_CANCELED";

const permissionKeyLabel = (key) =>
  ALL_ACTIONS.find((action) => action.key === key)?.label || key;

const normalizeModuleId = (permission) =>
  [
    permission?.moduleId,
    permission?.ModuleId,
    permission?.screenId,
    permission?.ScreenId,
    permission?.permissionId,
    permission?.PermissionId,
    permission?.moduleName,
  ].map(normalizeId).find(Boolean) || "";

const isAuditLogsPermission = (permission) =>
  normalizeId(permission?.moduleName ?? permission?.ModuleName)
    .toLowerCase()
    .replace(/[^a-z0-9]/g, "") === "auditlogs";

function SuperAdminPermissions() {
  const location = useLocation();
  const searchParams = useMemo(() => new URLSearchParams(location.search), [location.search]);
  const queryAdminId = normalizeId(searchParams.get("adminId"));
  const queryAdminEmail = normalizeId(searchParams.get("adminEmail"));

  const { refreshTenantFeatures } = useTenantFeatures();
  const [admins, setAdmins] = useState([]);
  const [selectedAdminId, setSelectedAdminId] = useState(queryAdminId);
  const [selectedOrgCode, setSelectedOrgCode] = useState("");
  const [tenantLogisticsEnabled, setTenantLogisticsEnabled] = useState(null);
  const [togglingTenantLogistics, setTogglingTenantLogistics] = useState(false);
  const [permissions, setPermissions] = useState([]);
  const [moduleCatalog, setModuleCatalog] = useState([]);
  const [activeSuiteTab, setActiveSuiteTab] = useState("ALL");
  const [showExtendedActions, setShowExtendedActions] = useState(false);
  const [auditLogsPermission, setAuditLogsPermission] = useState(null);
  const [savedAuditLogsPermission, setSavedAuditLogsPermission] = useState(null);
  const [auditLogsPermissionError, setAuditLogsPermissionError] = useState("");
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const permissionRequestIdRef = useRef(0);
  const permissionsRef = useRef(permissions);
  const savedPermissionsRef = useRef([]);

  useEffect(() => {
    permissionsRef.current = permissions;
  }, [permissions]);

  useEffect(() => {

  }, [permissions]);

  const selectedAdmin = useMemo(
    () =>
      admins.find((admin) => normalizeId(admin.adminId) === selectedAdminId) || null,
    [admins, selectedAdminId]
  );

  const selectedAdminLabel = useMemo(() => {
    if (selectedAdmin?.name) {
      return selectedAdmin.name;
    }

    if (selectedAdmin?.email) {
      return selectedAdmin.email;
    }

    if (queryAdminEmail) {
      return queryAdminEmail;
    }

    return selectedAdminId ? `Admin ${selectedAdminId}` : "the selected admin";
  }, [queryAdminEmail, selectedAdmin, selectedAdminId]);

  const permissionRows = useMemo(() => sortPermissions(permissions), [permissions]);
  const groupedPermissionRows = useMemo(
    () => buildGroupedPermissionRows(permissionRows),
    [permissionRows]
  );
  const suiteCounts = useMemo(() => {
    const counts = { ALL: permissionRows.length, HRMS: 0, Logistics: 0, Shared: 0 };
    permissionRows.forEach((permission) => {
      const suiteKey = permission.suite || "HRMS";
      counts[suiteKey] = (counts[suiteKey] || 0) + 1;
    });
    return counts;
  }, [permissionRows]);
  const availableSuiteTabs = useMemo(() => {
    const tabs = [{ key: "ALL", label: "All Modules", count: suiteCounts.ALL }];
    // SuperAdmin always sees all 3 suites (Core HRMS, Logistics, Shared),
    // even when Logistics is currently disabled for the selected tenant.
    SUITE_ORDER.forEach((suiteKey) => {
      tabs.push({
        key: suiteKey,
        label: SUITE_META[suiteKey]?.label || suiteKey,
        count: suiteCounts[suiteKey] || 0
      });
    });
    return tabs;
  }, [suiteCounts]);
  const filteredPermissionRows = useMemo(() => {
    if (activeSuiteTab === "ALL") {
      return permissionRows;
    }
    return permissionRows.filter((permission) => permission.suite === activeSuiteTab);
  }, [activeSuiteTab, permissionRows]);
  const displayedActions = useMemo(
    () => (showExtendedActions || activeSuiteTab === "Logistics" ? ALL_ACTIONS : CORE_ACTIONS),
    [activeSuiteTab, showExtendedActions]
  );
  const hasPermissions = filteredPermissionRows.length > 0;
  const isBusy = loading || saving;
  const selectedAdminExists = Boolean(
    selectedAdminId &&
    admins.some((admin) => normalizeId(admin.adminId) === selectedAdminId)
  );

  const loadPermissionsForAdmin = async (adminId, { showLoading = true, catalog = moduleCatalog } = {}) => {
    const normalizedAdminId = normalizeId(adminId);

    if (!normalizedAdminId) {
      setPermissions([]);
      setSelectedOrgCode("");
      setTenantLogisticsEnabled(null);
      setAuditLogsPermission(null);
      setSavedAuditLogsPermission(null);
      setAuditLogsPermissionError("");
      return [];
    }

    const requestId = ++permissionRequestIdRef.current;

    if (showLoading) {
      setLoading(true);
    }

    setAuditLogsPermission(null);
    setSavedAuditLogsPermission(null);
    setAuditLogsPermissionError("");

    setError("");

    try {
      const snapshot = await fetchAdminPermissionsByAdminId(normalizedAdminId);

      if (requestId !== permissionRequestIdRef.current) {
        return snapshot.permissions || [];
      }

      const returnedPermissions = (Array.isArray(snapshot.permissions) ? snapshot.permissions : [])
        .filter((permission) => !isAuditLogsPermission(permission));
      const resolvedOrgCode =
        snapshot.organizationCode ||
        normalizeId(selectedAdmin?.organizationCode ?? selectedAdmin?.OrganizationCode ?? "");
      setSelectedOrgCode(resolvedOrgCode);
      if (typeof snapshot.isLogisticsEnabled === "boolean") {
        setTenantLogisticsEnabled(snapshot.isLogisticsEnabled);
      } else if (resolvedOrgCode) {
        try {
          const orgPermResp = await api.get(API_ENDPOINTS.superAdminPermissions.byOrg(resolvedOrgCode), {
            skipCache: true
          });
          const orgPerms = Array.isArray(orgPermResp?.data?.permissions)
            ? orgPermResp.data.permissions
            : [];
          const logisticsRow = orgPerms.find(
            (item) => String(item?.moduleKey ?? item?.ModuleKey ?? "").trim().toUpperCase() === "LOGISTICS"
          );
          setTenantLogisticsEnabled(Boolean(logisticsRow?.isEnabled ?? logisticsRow?.IsEnabled ?? false));
        } catch {
          setTenantLogisticsEnabled(null);
        }
      } else {
        setTenantLogisticsEnabled(null);
      }

      const returnedIds = new Set(
        returnedPermissions
          .map((item) => normalizeModuleId(item))
          .filter(Boolean)
      );
      const returnedNames = new Set(
        returnedPermissions
          .map((item) => normalizeId(item.moduleName ?? item.ModuleName).toLowerCase())
          .filter(Boolean)
      );
      const catalogRows = catalog
        .filter((module) => !isAuditLogsPermission(module))
        .map((module) => ({
          ...module,
          canView: false,
          canAdd: false,
          canEdit: false,
          canDelete: false,
          canApprove: false,
          canReject: false,
          canAssign: false,
          canDispatch: false,
          canClose: false,
          canExport: false,
          canDownload: false,
        }))
        .filter((module) => {
          const modId = normalizeModuleId(module);
          const modName = normalizeId(module.moduleName).toLowerCase();
          return (!modId || !returnedIds.has(modId)) && (!modName || !returnedNames.has(modName));
        });
      const mappedPermissions = sortPermissions(
        [...returnedPermissions, ...catalogRows].map((permission) => normalizeAdminPermissionRow(permission))
      );

      setPermissions(mappedPermissions);
      savedPermissionsRef.current = mappedPermissions;

      try {
        const auditStatus = await getAuditLogsPermission(normalizedAdminId);
        if (requestId === permissionRequestIdRef.current) {
          setAuditLogsPermission(auditStatus.hasAuditLogsPermission);
          setSavedAuditLogsPermission(auditStatus.hasAuditLogsPermission);
        }
      } catch (auditError) {
        if (requestId === permissionRequestIdRef.current) {
          setAuditLogsPermissionError(getAdminPermissionErrorMessage(auditError, "Unable to load Audit Logs permission."));
        }
      }

      return mappedPermissions;
    } catch (requestError) {
      if (requestId !== permissionRequestIdRef.current) {
        return [];
      }

      if (isAuthFailure(requestError)) {
        return [];
      }

      setError("Unable to load permissions.");
      toastError("Unable to load permissions.");

      return [];
    } finally {
      if (requestId === permissionRequestIdRef.current && showLoading) {
        setLoading(false);
      }
    }
  };

  useEffect(() => {
    let isMounted = true;

    const loadInitialData = async () => {
      setLoading(true);
      setError("");

      try {
        const adminList = await getAdmins();
        let catalog = [];
        try {
          catalog = await fetchAdminModuleCatalog();
        } catch {
          // Permission rows can still be loaded from the AdminPermission endpoint.
        }

        if (!isMounted) {
          return;
        }

        const normalizedAdmins = Array.isArray(adminList) ? adminList : [];
        setModuleCatalog(catalog);
        setAdmins(normalizedAdmins);

        const initialAdminId =
          queryAdminId ||
          selectedAdminId ||
          normalizeId(normalizedAdmins[0]?.adminId || "");

        if (initialAdminId && initialAdminId !== selectedAdminId) {
          setSelectedAdminId(initialAdminId);
        }

        if (initialAdminId) {
          await loadPermissionsForAdmin(initialAdminId, {
            showLoading: false,
            catalog,
          });
        } else {
          setPermissions([]);
        }
      } catch (requestError) {
        if (!isMounted) {
          return;
        }

        if (isAuthFailure(requestError)) {
          return;
        }

        const message = getApiErrorMessage(requestError, "Unable to load admins.");
        setError(message);
        toastError(message);
      } finally {
        if (isMounted) {
          setLoading(false);
        }
      }
    };

    void refreshTenantFeatures();
    void loadInitialData();

    return () => {
      isMounted = false;
      permissionRequestIdRef.current += 1;
    };
    // The initial admin selection is intentionally read once from the URL.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const handleAdminChange = (event) => {
    const nextAdminId = normalizeId(event.target.value);
    setSelectedAdminId(nextAdminId);

    if (!nextAdminId) {
      setPermissions([]);
      savedPermissionsRef.current = [];
      setError("");
      return;
    }

    void loadPermissionsForAdmin(nextAdminId);
  };

  const handleRefresh = () => {
    if (!selectedAdminId) {
      return;
    }

    void loadPermissionsForAdmin(selectedAdminId);
  };

  const handleToggleTenantLogistics = async () => {
    if (!selectedOrgCode || togglingTenantLogistics) {
      return;
    }

    const nextEnabled = !tenantLogisticsEnabled;
    setTogglingTenantLogistics(true);
    try {
      await api.post(API_ENDPOINTS.superAdminPermissions.toggle(selectedOrgCode), {
        moduleKey: "LOGISTICS",
        isEnabled: nextEnabled
      });
      setTenantLogisticsEnabled(nextEnabled);
      toastSuccess(
        `Logistics suite ${nextEnabled ? "enabled" : "disabled"} for organization ${selectedOrgCode}.`
      );
      await refreshTenantFeatures({ force: true });
      if (selectedAdminId) {
        await loadPermissionsForAdmin(selectedAdminId, { showLoading: false });
      }
    } catch (toggleError) {
      toastError(
        getAdminPermissionErrorMessage(toggleError, "Unable to update Logistics enablement for tenant.")
      );
    } finally {
      setTogglingTenantLogistics(false);
    }
  };

  const handleFullAccessToggle = (moduleId, enabled) => {
    const normalizedModuleId = normalizeId(moduleId);

    if (!normalizedModuleId) {
      return;
    }

    setPermissions((current) =>
      sortPermissions(
        current.map((permission) => {
          const currentModuleId = normalizeId(normalizeModuleId(permission));

          if (currentModuleId !== normalizedModuleId) {
            return permission;
          }

          const currentPermission = normalizeAdminPermissionRow(permission);
          const allFlagsState = ALL_ACTIONS.reduce((acc, action) => {
            acc[action.key] = Boolean(enabled);
            return acc;
          }, {});
          const nextPermission = normalizeAdminPermissionRow({
            ...currentPermission,
            ...allFlagsState
          });

          return nextPermission;
        })
      )
    );
  };

  const handlePermissionChange = (moduleId, field, value) => {
    const normalizedModuleId = normalizeId(moduleId);

    if (field === "canAccess") {
      handleFullAccessToggle(normalizedModuleId, Boolean(value));
      return;
    }

    setPermissions((current) =>
      sortPermissions(
        current.map((permission) => {
          const currentModuleId = normalizeId(normalizeModuleId(permission));

          if (currentModuleId !== normalizedModuleId) {
            return permission;
          }

          const currentPermission = normalizeAdminPermissionRow(permission);
          const nextPermission = normalizeAdminPermissionRow({
            ...currentPermission,
            [field]: Boolean(value)
          });

          return nextPermission;
        })
      )
    );
  };

  const handleGroupPermissionChange = (moduleIds = [], field, value) => {
    const idSet = new Set(moduleIds.map(normalizeId).filter(Boolean));
    if (idSet.size === 0) {
      return;
    }

    const nextValue = Boolean(value);

    setPermissions((current) =>
      sortPermissions(
        current.map((permission) => {
          const currentModuleId = normalizeId(normalizeModuleId(permission));
          if (!idSet.has(currentModuleId)) {
            return permission;
          }

          const currentPermission = normalizeAdminPermissionRow(permission);
          if (field === "canAccess") {
            return normalizeAdminPermissionRow({
              ...currentPermission,
              canView: nextValue,
              canAdd: nextValue,
              canEdit: nextValue,
              canDelete: nextValue,
            });
          }

          return normalizeAdminPermissionRow({
            ...currentPermission,
            [field]: nextValue,
          });
        })
      )
    );
  };

  const handleSave = async () => {
    if (!selectedAdminId) {
      return;
    }

    setSaving(true);
    setError("");

    try {
      const currentPermissions = sortPermissions(permissionsRef.current).map((permission) =>
        normalizeAdminPermissionRow(permission)
      );
      const comparable = (items) => JSON.stringify(items.map((permission) => ({
        moduleId: normalizeModuleId(permission),
        canView: Boolean(permission.canView),
        canAdd: Boolean(permission.canAdd),
        canEdit: Boolean(permission.canEdit),
        canDelete: Boolean(permission.canDelete),
        canApprove: Boolean(permission.canApprove),
        canReject: Boolean(permission.canReject),
        canAssign: Boolean(permission.canAssign),
        canDispatch: Boolean(permission.canDispatch),
        canClose: Boolean(permission.canClose),
        canExport: Boolean(permission.canExport),
        canDownload: Boolean(permission.canDownload),
      })));
      const genericPermissionsChanged = comparable(currentPermissions) !== comparable(savedPermissionsRef.current);
      const auditPermissionChanged =
        typeof auditLogsPermission === "boolean" &&
        auditLogsPermission !== savedAuditLogsPermission;
      const token = getStoredToken();

      if (!token) {
        const message = "Missing authentication token. Please sign in again.";
        setError(message);
        toastError(message);
        return;
      }

      if (genericPermissionsChanged) {
        await saveAdminPermissions({
          adminId: selectedAdminId,
          permissions: currentPermissions
        });
        savedPermissionsRef.current = currentPermissions;
      }

      if (auditPermissionChanged) {
        await updateAuditLogsPermission(selectedAdminId, auditLogsPermission);
        const verified = await getAuditLogsPermission(selectedAdminId);
        if (verified.hasAuditLogsPermission !== auditLogsPermission) {
          throw new Error("The Audit Logs permission could not be verified after saving.");
        }
        setSavedAuditLogsPermission(verified.hasAuditLogsPermission);
      }

      toastSuccess(
        auditPermissionChanged
          ? "Audit Logs permission saved and verified successfully."
          : genericPermissionsChanged
            ? "Permissions saved successfully."
            : "Permissions are already up to date."
      );
      await loadPermissionsForAdmin(selectedAdminId);
    } catch (requestError) {

      const message = getAdminPermissionErrorMessage(
        requestError,
        "Unable to save permissions."
      );
      setError(message);
      toastError(message);
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="emp-page-unique super-admin-page">
      <div className="emp-header-unique">
        <div>
          <h2>Admin Permissions</h2>
          <p>
            Configure module access for {selectedAdminLabel}
            {selectedAdminId ? ` (ID: ${selectedAdminId})` : ""}.
          </p>
        </div>

        <div className="emp-header-actions">
          <button
            className="emp-download-btn"
            type="button"
            onClick={handleRefresh}
            disabled={isBusy || !selectedAdminId}>

            <FaRedo /> Refresh
          </button>
          <button
            className="emp-add-btn"
            type="button"
            onClick={handleSave}
            disabled={isBusy || !selectedAdminId}>

            <FaSave /> Save Permissions
          </button>
        </div>
      </div>

      <div className="emp-toolbar" style={{ flexWrap: "wrap", gap: 14 }}>
        <label style={{ display: "flex", alignItems: "center", gap: 12, flex: "1 1 320px" }}>
          <span style={{ minWidth: 108, fontWeight: 600, color: "var(--text-primary)" }}>
            Select Admin
          </span>
          <select
            className="emp-filter-select"
            value={selectedAdminId}
            onChange={handleAdminChange}
            disabled={isBusy || admins.length === 0}>

            <option value="">{admins.length > 0 ? "Select Admin" : "No admins available"}</option>
            {selectedAdminId && !selectedAdminExists ?
              <option value={selectedAdminId}>{selectedAdminLabel}</option> :
              null}
            {admins.map((admin) => {
              const adminId = normalizeId(admin.adminId);
              const label = admin.name || admin.email || `Admin ${adminId}`;

              return (
                <option key={adminId || label} value={adminId}>
                  {label}
                  {admin.email ? ` (${admin.email})` : ""}
                </option>);

            })}
          </select>
        </label>

        {selectedAdminId && (
          <div style={{ display: "flex", alignItems: "center", gap: 12, flexWrap: "wrap" }}>
            {selectedOrgCode ? (
              <span style={{ fontSize: 13, fontWeight: 600, color: "var(--text-secondary)" }}>
                Org: <strong>{selectedOrgCode}</strong>
              </span>
            ) : null}

            <div style={{ display: "flex", alignItems: "center", gap: 8 }}>
              <span style={{ fontSize: 13, fontWeight: 700, color: "var(--text-primary)" }}>
                Tenant Logistics Suite:
              </span>
              {selectedOrgCode ? (
                <>
                  <label className={`permission-switch ${tenantLogisticsEnabled ? "active" : ""}`}>
                    <input
                      type="checkbox"
                      checked={Boolean(tenantLogisticsEnabled)}
                      disabled={isBusy || togglingTenantLogistics}
                      onChange={handleToggleTenantLogistics}
                      aria-label={`Toggle Logistics suite for organization ${selectedOrgCode}`}
                    />
                    <span className="permission-slider" aria-hidden="true" />
                  </label>
                  <span
                    className={`permission-suite-badge ${tenantLogisticsEnabled ? "suite-shared" : "suite-logistics"}`}>
                    {tenantLogisticsEnabled ? "Enabled for Tenant" : "Disabled for Tenant"}
                  </span>
                </>
              ) : (
                <span className="permission-suite-badge suite-logistics">
                  Org Not Linked
                </span>
              )}
            </div>
          </div>
        )}
      </div>

      {loading ?
        <div style={{ marginBottom: 16, color: "var(--text-secondary)" }}>
          Loading permissions...
        </div> :
        null}

      {error ?
        <div
          className="sidebar-status-panel sidebar-status-error"
          style={{ marginBottom: 20 }}>

          <div className="sidebar-status-copy">
            <div>
              <div className="sidebar-status-title">Permissions unavailable</div>
              <div className="sidebar-status-text">{error}</div>
            </div>
          </div>
        </div> :
        null}

      {auditLogsPermissionError ?
        <div className="sidebar-status-panel sidebar-status-error" style={{ marginBottom: 20 }}>
          <div className="sidebar-status-copy"><div><div className="sidebar-status-title">Audit Logs permission unavailable</div><div className="sidebar-status-text">{auditLogsPermissionError}</div></div></div>
        </div> : null}

      <div className="permission-suite-bar">
        <div className="permission-suite-tabs" role="tablist" aria-label="Module Suites">
          {availableSuiteTabs.map((tab) => (
            <button
              key={tab.key}
              type="button"
              role="tab"
              aria-selected={activeSuiteTab === tab.key}
              className={`permission-suite-tab ${activeSuiteTab === tab.key ? "active" : ""}`}
              onClick={() => setActiveSuiteTab(tab.key)}>
              <span>{tab.label}</span>
              <span className="permission-suite-count">{tab.count}</span>
            </button>
          ))}
        </div>

        <button
          type="button"
          className={`permission-extended-toggle ${showExtendedActions || activeSuiteTab === "Logistics" ? "active" : ""}`}
          onClick={() => setShowExtendedActions((prev) => !prev)}>
          {showExtendedActions || activeSuiteTab === "Logistics"
            ? "Hide Extended Actions"
            : "Extended Actions (Approve / Dispatch / Export)"}
        </button>
      </div>

      <div className="emp-table-container">
        {loading && !hasPermissions ?
          <TableSkeleton rows={8} columns={6} /> :

          <table className="emp-table super-admin-table--compact">
            <thead>
              <tr>
                <th>Module</th>
                {displayedActions.map((action) =>
                  <th key={action.key}>{action.label}</th>
                )}
                <th>Full Access</th>
              </tr>
            </thead>
            <tbody>
              {hasPermissions ?
                groupedPermissionRows.map((entry, rowIndex) => {
                  if (entry.type === "face-identity-group") {
                    return (
                      <FaceIdentityPermissionRows
                        key="face-identity-group"
                        childrenRows={entry.children}
                        actions={displayedActions}
                        isBusy={isBusy}
                        onPermissionChange={handlePermissionChange}
                        onGroupPermissionChange={handleGroupPermissionChange}
                        resolveModuleId={(permission) => normalizeId(normalizeModuleId(permission))}
                      />
                    );
                  }

                  const { permission } = entry;
                  return (
                    <tr key={normalizeModuleId(permission) || rowIndex}>
                      <td>
                        <div className="permission-module-meta">
                          <div style={{ display: "flex", alignItems: "center", gap: 8, flexWrap: "wrap" }}>
                            <span>{permission.moduleName}</span>
                            {permission.moduleId ? (
                              <span style={{ fontSize: 11, fontWeight: 700, color: "var(--text-secondary)" }}>
                                #{permission.moduleId}
                              </span>
                            ) : null}
                            <span className={`permission-suite-badge ${SUITE_META[permission.suite]?.badgeClass || "suite-hrms"}`}>
                              {SUITE_META[permission.suite]?.label || permission.suite}
                            </span>
                          </div>
                          {permission.category ? (
                            <span className="permission-module-category">Category: {permission.category}</span>
                          ) : null}
                        </div>
                      </td>
                      {displayedActions.map((action) =>
                        <td key={action.key}>
                          <input
                            type="checkbox"
                            className="permission-checkbox"
                            checked={Boolean(permission[action.key])}
                            disabled={isBusy}
                            onChange={(event) =>
                              handlePermissionChange(
                                normalizeModuleId(permission),
                                action.key,
                                event.target.checked
                              )
                            }
                            aria-label={`${permission.moduleName} ${permissionKeyLabel(action.key)}`} />

                        </td>
                      )}
                      <td className="permission-access-col">
                        <label
                          className={`permission-switch ${permission.canAccess === true ? "active" : ""}`
                          }>

                          <input
                            type="checkbox"
                            checked={Boolean(permission.canAccess)}
                            disabled={isBusy}
                            onChange={(event) =>
                              handlePermissionChange(
                                normalizeModuleId(permission),
                                "canAccess",
                                event.target.checked
                              )
                            }
                            aria-label={`${permission.moduleName} Full Access`} />

                          <span className="permission-slider" aria-hidden="true" />
                        </label>
                      </td>
                    </tr>);
                }) :
                error ?
                  <tr>
                    <td
                      colSpan={displayedActions.length + 2}
                      style={{ textAlign: "center", padding: "24px" }}>

                      Unable to load permissions.
                    </td>
                  </tr> :

                  <tr>
                    <td
                      colSpan={displayedActions.length + 2}
                      style={{ textAlign: "center", padding: "24px" }}>
                      {activeSuiteTab === "Logistics"
                        ? "No Logistics modules (ModuleId 1001–1014) were returned from the Module catalog API. Verify the Modules table has Suite = 'Logistics' rows in MySQL."
                        : "No modules were returned by the permission API for this suite."}
                    </td>
                  </tr>
              }
              {typeof auditLogsPermission === "boolean" && <tr>
                <td>Audit Logs</td>
                <td colSpan={displayedActions.length} />
                <td className="permission-access-col"><label className={`permission-switch ${auditLogsPermission ? "active" : ""}`}>
                  <input type="checkbox" checked={auditLogsPermission} disabled={isBusy} onChange={(event) => setAuditLogsPermission(event.target.checked)} aria-label="Audit Logs permission" />
                  <span className="permission-slider" aria-hidden="true" />
                </label></td>
              </tr>}
            </tbody>
          </table>
        }
      </div>
    </div>);

}

export default SuperAdminPermissions;
