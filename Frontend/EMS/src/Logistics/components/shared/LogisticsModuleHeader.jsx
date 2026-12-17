import React, { useMemo } from "react";
import { FaTruck } from "react-icons/fa";
import { usePermissionScope } from "../../../context/usePermissionScope";
import { useTenantFeatures } from "../../../context/TenantFeatureContext";
import { isSuperAdmin, modulePermissionMatches } from "../../../utils/authorization";
import StatusPill from "./StatusPill";

const ACTION_BADGES = [
  { key: "canView", label: "View" },
  { key: "canAdd", label: "Add" },
  { key: "canEdit", label: "Edit" },
  { key: "canDelete", label: "Delete" },
  { key: "canApprove", label: "Approve" },
  { key: "canReject", label: "Reject" },
  { key: "canAssign", label: "Assign" },
  { key: "canDispatch", label: "Dispatch" },
  { key: "canClose", label: "Close" },
  { key: "canExport", label: "Export" },
  { key: "canDownload", label: "Download" },
];

/**
 * Slim PageHeader retaining the placeholder module identity card
 * (module #, title, description, tenant status, category, and Granted Actions chips)
 * powered strictly by existing HRMS & --log-* theme tokens.
 */
function LogisticsModuleHeader({
  moduleId,
  moduleName,
  description = "Suite-isolated Logistics workspace ready for operations.",
  defaultCategory = "",
  icon = FaTruck,
  badge = null,
  actions = null,
  banner = null,
  showHeader = true,
}) {
  const {
    allowedModules: rawAllowedModules = [],
    loadingPermissions = false,
    authenticatedRole,
  } = usePermissionScope();
  const { isLogisticsEnabled, loadingTenantFeatures = false } = useTenantFeatures();
  const IconComponent = icon;
  const superAdmin = isSuperAdmin(authenticatedRole);
  const permissionsLoading = !superAdmin && (loadingPermissions || loadingTenantFeatures);

  const permissionRecord = useMemo(() => {
    if (superAdmin) {
      return ACTION_BADGES.reduce(
        (acc, action) => {
          acc[action.key] = true;
          return acc;
        },
        { moduleId, moduleName, suite: "Logistics", canAccess: true }
      );
    }

    const allowedModules = Array.isArray(rawAllowedModules) ? rawAllowedModules : [];
    return (
      allowedModules.find(
        (item) =>
          Number(item?.moduleId ?? item?.ModuleId ?? 0) === Number(moduleId) ||
          modulePermissionMatches(item?.moduleName ?? item?.ModuleName ?? "", moduleName)
      ) || null
    );
  }, [rawAllowedModules, moduleId, moduleName, superAdmin]);

  const grantedActions = useMemo(
    () =>
      ACTION_BADGES.filter((action) => Boolean(permissionRecord?.[action.key])).map(
        (action) => action.label
      ),
    [permissionRecord]
  );

  const tenantActive = Boolean(isLogisticsEnabled || superAdmin);

  if (!showHeader) return null;

  return (
    <header className="log-page-header-wrap">
      <div className="log-mod-header">
        <div className="log-mod-header-top">
          <div className="log-mod-header-left">
            <span className="log-page-header-icon" aria-hidden="true">
              <IconComponent />
            </span>
            <div style={{ minWidth: 0 }}>
              <div className="log-mod-kicker-row">
                <span className="log-page-kicker">
                  Logistics Suite · Module #{moduleId}
                </span>
                <StatusPill
                  status={permissionsLoading ? "INFO" : tenantActive ? "ACTIVE" : "BLOCKED"}
                  tone={permissionsLoading ? "muted" : undefined}
                  label={
                    permissionsLoading
                      ? "Tenant: Checking..."
                      : `Tenant: ${tenantActive ? "Enabled" : "Disabled"}`
                  }
                  size="sm"
                />
                {(permissionRecord?.category || defaultCategory) && (
                  <StatusPill
                    status="INFO"
                    tone="muted"
                    label={`Category: ${permissionRecord?.category || defaultCategory}`}
                    size="sm"
                    dot={false}
                  />
                )}
                {badge}
              </div>
              <h1 className="log-page-title">
                {permissionRecord?.moduleName || moduleName}
              </h1>
              {description && <p className="log-mod-desc">{description}</p>}
            </div>
          </div>

          {actions && <div className="log-page-actions">{actions}</div>}
        </div>

        <div className="log-mod-actions-strip" aria-busy={permissionsLoading}>
          <span className="log-mod-actions-label">Granted Actions for Current Role:</span>
          {permissionsLoading ? (
            <span className="log-muted" style={{ fontSize: "12px" }}>
              Loading permissions…
            </span>
          ) : grantedActions.length > 0 ? (
            <div className="log-mod-actions-chips">
              {grantedActions.map((label) => (
                <StatusPill
                  key={label}
                  status="ACTIVE"
                  tone="accent"
                  label={label}
                  size="sm"
                  dot={false}
                />
              ))}
            </div>
          ) : (
            <span className="log-muted" style={{ fontSize: "12px" }}>
              View access enabled for this workspace.
            </span>
          )}
        </div>
      </div>

      {banner}
    </header>
  );
}

export default LogisticsModuleHeader;
