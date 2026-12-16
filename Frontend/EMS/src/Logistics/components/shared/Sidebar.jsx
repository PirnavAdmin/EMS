import React, { useMemo } from "react";
import { NavLink, useLocation } from "react-router-dom";
import { FaChevronLeft, FaChevronRight, FaTimes, FaTruck } from "react-icons/fa";
import { usePermissionScope } from "../../../context/usePermissionScope";
import { useTenantFeatures } from "../../../context/TenantFeatureContext";
import { isSuperAdmin, modulePermissionMatches } from "../../../utils/authorization";
import { LOGISTICS_NAV_ITEMS } from "./logisticsNavConfig";

/**
 * Flat, permission-gated 14-module Logistics navigation sidebar with "N steps" hints.
 */
function Sidebar({
  items = LOGISTICS_NAV_ITEMS,
  activePath,
  collapsed = false,
  mobileOpen = false,
  onToggleCollapse,
  onCloseMobile,
  onNavigate,
  permissionsCheck,
  headerTitle = "PeopleHRSync",
  headerSubtitle = "Logistics Suite",
}) {
  const location = useLocation();
  const currentPath = activePath || location.pathname;
  const {
    allowedModules: rawAllowedModules = [],
    loadingPermissions = false,
    authenticatedRole,
  } = usePermissionScope();
  const { isLogisticsEnabled, loadingTenantFeatures = false } = useTenantFeatures();
  const superAdmin = isSuperAdmin(authenticatedRole);
  const permissionsLoading =
    !superAdmin && typeof permissionsCheck !== "function" && (loadingPermissions || loadingTenantFeatures);

  const visibleItems = useMemo(() => {
    const allowedModules = Array.isArray(rawAllowedModules) ? rawAllowedModules : [];
    if (permissionsLoading) {
      return [];
    }

    return items.filter((item) => {
      if (typeof permissionsCheck === "function") {
        return permissionsCheck(item);
      }
      if (superAdmin) return true;
      if (!isLogisticsEnabled) return false;
      const allowedIds = Array.isArray(item.permissionId)
        ? item.permissionId.map((id) => Number(id))
        : item.permissionId != null
          ? [Number(item.permissionId)]
          : [];
      const allowedNames = Array.isArray(item.permission)
        ? item.permission
        : [item.permission || item.label];

      return allowedModules.some((perm) => {
        const idMatch = allowedIds.includes(Number(perm?.moduleId ?? perm?.ModuleId ?? 0));
        const nameMatch = allowedNames.some((name) =>
          modulePermissionMatches(perm?.moduleName ?? perm?.ModuleName ?? "", name)
        );
        return (idMatch || nameMatch) && Boolean(perm?.canAccess || perm?.canView);
      });
    });
  }, [rawAllowedModules, isLogisticsEnabled, items, permissionsCheck, permissionsLoading, superAdmin]);

  return (
    <aside
      className={`log-sidebar ${collapsed ? "is-collapsed" : ""} ${mobileOpen ? "is-mobile-open" : ""}`.trim()}
      aria-label="Logistics module navigation"
    >
      <div className="log-sidebar-header">
        <div className="log-sidebar-brand">
          <span className="log-icon-tile" aria-hidden="true">
            <FaTruck />
          </span>
          {!collapsed && (
            <div className="log-sidebar-brand-copy">
              <div className="log-sidebar-brand-title">{headerTitle}</div>
              <div className="log-sidebar-brand-sub">{headerSubtitle}</div>
            </div>
          )}
        </div>

        {onToggleCollapse && (
          <button
            type="button"
            className="log-btn log-btn-ghost log-btn-sm"
            onClick={onToggleCollapse}
            aria-label={collapsed ? "Expand sidebar" : "Collapse sidebar"}
          >
            {collapsed ? <FaChevronRight /> : <FaChevronLeft />}
          </button>
        )}

        {onCloseMobile && (
          <button
            type="button"
            className="log-btn log-btn-ghost log-btn-sm"
            onClick={onCloseMobile}
            aria-label="Close navigation menu"
          >
            <FaTimes />
          </button>
        )}
      </div>

      <nav className="log-sidebar-nav" aria-label="Logistics screens" aria-busy={permissionsLoading}>
        {permissionsLoading && !collapsed && (
          <div className="log-muted" style={{ fontSize: "12px", padding: "8px 10px" }}>
            Loading permissions…
          </div>
        )}
        {visibleItems.map((item) => {
          const IconComponent = item.icon;
          const isStepMatch = Array.isArray(item.stepPaths)
            ? item.stepPaths.includes(currentPath)
            : false;
          const isActive =
            isStepMatch || currentPath === item.to || currentPath.startsWith(`${item.to}/`);

          return (
            <NavLink
              key={item.to}
              to={item.to}
              className={`log-sidebar-link ${isActive ? "is-active" : ""}`.trim()}
              title={item.label}
              aria-current={isActive ? "page" : undefined}
              onClick={() => onNavigate?.(item)}
            >
              {IconComponent && (
                <span className="log-icon-tile" aria-hidden="true">
                  <IconComponent />
                </span>
              )}
              {!collapsed && <span className="log-sidebar-link-label">{item.label}</span>}
            </NavLink>
          );
        })}
      </nav>
    </aside>
  );
}

export default Sidebar;
