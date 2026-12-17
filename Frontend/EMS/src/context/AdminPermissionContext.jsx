/* eslint-disable react-refresh/only-export-components */
import React, {
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState } from
"react";
import { AdminPermissionContext } from "./adminPermissionContextState";
import { ticketPermissionMatches } from "../TicketManagement/ticketConfig";
import {
  clearAdminPermissionCache,
  createSuperAdminPermissionSnapshot,
  fetchAllowedModulesForRole,
  getAdminPermissionErrorMessage,
  isAdminPermissionAuthFailure,
  SUPER_ADMIN_FULL_ACCESS_MODULES } from
"../services/adminPermissionService";
import {
  clearAuthData,
  getAuthenticatedUserSnapshot,
  getStoredAdminEmail,
  getStoredAdminId,
  getStoredRefreshToken,
  getStoredLoginType,
  getStoredRole,
  getStoredRoleName,
  getStoredToken,
  getStoredUserRecord,
  persistAdminPermissions } from
"../utils/authStorage";
import {
  clearCurrentAdminAllowedModules,
  getCurrentAdminAllowedModules,
  setCurrentAdminAllowedModules } from
"../utils/adminPermissionState";
import {
  isAdmin,
  modulePermissionMatches,
  resolveAuthRole,
  normalizePermissionList,
  isSuperAdmin } from
"../utils/authorization";
import { logPermissionCollection } from "../utils/debugLogging";
import { getAuthenticatedAdminAuditLogsPermission } from "../services/auditLogsPermissionService";

const normalizeModuleName = (value) =>
String(value ?? "").
trim().
toLowerCase().
replace(/[^a-z0-9]/g, "");

const matchesModule = (permission, moduleName) => {
  const permissionName = String(
    permission?.moduleName ?? permission?.ModuleName ?? ""
  ).trim();

  if (!permissionName || !String(moduleName ?? "").trim()) {
    return false;
  }

  return (
    modulePermissionMatches(permissionName, moduleName) ||
    ticketPermissionMatches(permissionName, moduleName) ||
    modulePermissionMatches(
      normalizeModuleName(permissionName),
      normalizeModuleName(moduleName)
    ));

};

const normalizeSnapshot = (snapshot = {}) => {
  if (Array.isArray(snapshot)) {
    return {
      adminId: "",
      adminEmail: "",
      modules: normalizePermissionList(snapshot)
    };
  }

  const payload = snapshot?.data ?? snapshot ?? {};

  return {
    adminId: String(
      payload.adminId ??
      payload.AdminId ??
      payload.adminID ??
      snapshot.adminId ??
      snapshot.AdminId ??
      snapshot.adminID ??
      getStoredAdminId() ??
      ""
    ).trim(),
    adminEmail: String(
      payload.adminEmail ??
      payload.AdminEmail ??
      payload.email ??
      payload.Email ??
      snapshot.adminEmail ??
      snapshot.AdminEmail ??
      snapshot.email ??
      snapshot.Email ??
      getStoredAdminEmail() ??
      ""
    ).trim(),
    modules: normalizePermissionList(payload)
  };
};

const readCachedSnapshot = () => {
  const modules = getCurrentAdminAllowedModules();

  if (Array.isArray(modules) && modules.length > 0) {
    return {
      adminId: getStoredAdminId() || "",
      adminEmail: getStoredAdminEmail() || "",
      modules
    };
  }

  return null;
};

const resolvePermission = (permissions, moduleName) =>
permissions.find((permission) => matchesModule(permission, moduleName)) || null;

const resolvePermissionRole = () => {
  const storedRole = getStoredRole() || getStoredRoleName() || "";
  const loginType = getStoredLoginType();

  if (loginType === "super-admin") {
    return "superadmin";
  }

  if (loginType === "admin") {
    return "admin";
  }

  if (loginType === "user") {
    return "";
  }

  if (isSuperAdmin(storedRole)) {
    return "superadmin";
  }

  if (isAdmin(storedRole)) {
    return "admin";
  }

  return "";
};

export const AdminPermissionProvider = ({ children }) => {
  const initialSnapshot = readCachedSnapshot();
  const initialAuthSnapshot = getAuthenticatedUserSnapshot();
  const hasCachedPermissions = Boolean(initialSnapshot?.modules?.length);
  const initialResolvedRole = resolvePermissionRole();
  const isInitialSuperAdmin = isSuperAdmin(initialResolvedRole);
  const hasSyncedPermissionsRef = useRef(false);
  const [status, setStatus] = useState(
    () =>
    initialAuthSnapshot.token &&
    initialResolvedRole &&
    !hasCachedPermissions &&
    !isInitialSuperAdmin ?
    "loading" :
    "ready"
  );
  const [error, setError] = useState("");
  const [errorStatus, setErrorStatus] = useState(0);
  const [token, setToken] = useState(
    () => initialAuthSnapshot.token || getStoredToken() || ""
  );
  const [role, setRole] = useState(() =>
  resolveAuthRole(
    initialAuthSnapshot.role ||
    initialAuthSnapshot.roleName ||
    getStoredRole() ||
    getStoredRoleName() ||
    "admin",
    "admin"
  )
  );
  const [user, setUser] = useState(
    () => initialAuthSnapshot.user || getStoredUserRecord() || null
  );
  const [refreshToken, setRefreshToken] = useState(
    () => initialAuthSnapshot.refreshToken || getStoredRefreshToken() || ""
  );
  const [isAuthenticated, setIsAuthenticated] = useState(
    () => Boolean(initialAuthSnapshot.token || getStoredToken())
  );
  const [allowedModules, setAllowedModules] = useState(
    () =>
    initialSnapshot?.modules || (
    isInitialSuperAdmin ?
    SUPER_ADMIN_FULL_ACCESS_MODULES.map((module) => ({ ...module })) :
    [])
  );
  const [adminId, setAdminId] = useState(
    () => initialSnapshot?.adminId || getStoredAdminId() || ""
  );
  const [adminEmail, setAdminEmail] = useState(
    () => initialSnapshot?.adminEmail || getStoredAdminEmail() || ""
  );
  const [auditLogsPermission, setAuditLogsPermission] = useState(null);
  const [auditLogsPermissionError, setAuditLogsPermissionError] = useState("");

  const isLoading = status === "loading";
  const isReady = status === "ready";

  const syncAuthState = useCallback(() => {
    const authSnapshot = getAuthenticatedUserSnapshot();
    const normalizedRole = resolveAuthRole(
      authSnapshot.role ||
      authSnapshot.roleName ||
      getStoredRole() ||
      getStoredRoleName() ||
      "admin",
      "admin"
    );
    const normalizedUser =
    authSnapshot.user || getStoredUserRecord() || null;
    const normalizedRefreshToken =
    authSnapshot.refreshToken || getStoredRefreshToken() || "";

    setToken(authSnapshot.token || "");
    setRole(normalizedRole);
    setUser(normalizedUser);
    setRefreshToken(normalizedRefreshToken);
    setIsAuthenticated(Boolean(authSnapshot.token));

    return {
      ...authSnapshot,
      role: normalizedRole,
      user: normalizedUser,
      refreshToken: normalizedRefreshToken,
      isAuthenticated: Boolean(authSnapshot.token)
    };
  }, []);

  const applySnapshot = useCallback((snapshot) => {
    const normalizedSnapshot = normalizeSnapshot(snapshot);

    setAllowedModules(normalizedSnapshot.modules);
    setAdminId(normalizedSnapshot.adminId || "");
    setAdminEmail(normalizedSnapshot.adminEmail || "");
    setCurrentAdminAllowedModules(normalizedSnapshot.modules);
    setStatus("ready");
    setError("");
    setErrorStatus(0);

    return normalizedSnapshot;
  }, []);

  const clearPermissionState = useCallback(() => {
    hasSyncedPermissionsRef.current = false;
    clearAdminPermissionCache();
    clearCurrentAdminAllowedModules();
    clearAuthData();
    setStatus("ready");
    setError("");
    setErrorStatus(0);
    setToken("");
    setRole("");
    setUser(null);
    setRefreshToken("");
    setIsAuthenticated(false);
    setAllowedModules([]);
    setAdminId("");
    setAdminEmail("");
    setAuditLogsPermission(null);
    setAuditLogsPermissionError("");
  }, []);

  const canAccessModule = useCallback(
    (moduleName) =>
    isSuperAdmin(role) ||
    resolvePermission(allowedModules, moduleName)?.canAccess === true,
    [allowedModules, role]
  );

  const getPermissionForModule = useCallback(
    (moduleName) =>
    isSuperAdmin(role) ?
    {
      canAccess: true,
      canView: true,
      canAdd: true,
      canEdit: true,
      canDelete: true,
      canApprove: true,
      canReject: true,
      canAssign: true,
      canDispatch: true,
      canClose: true,
      canExport: true,
      canDownload: true
    } :
    resolvePermission(allowedModules, moduleName),
    [allowedModules, role]
  );

  const hasModuleAction = useCallback(
    (moduleName, field) => {
      if (isSuperAdmin(role)) {
        return true;
      }

      const permission = resolvePermission(allowedModules, moduleName);
      return permission?.canAccess === true && permission?.[field] === true;
    },
    [allowedModules, role]
  );

  const canViewModule = useCallback(
    (moduleName) => hasModuleAction(moduleName, "canView"),
    [hasModuleAction]
  );

  const canAddModule = useCallback(
    (moduleName) => hasModuleAction(moduleName, "canAdd"),
    [hasModuleAction]
  );

  const canEditModule = useCallback(
    (moduleName) => hasModuleAction(moduleName, "canEdit"),
    [hasModuleAction]
  );

  const canDeleteModule = useCallback(
    (moduleName) => hasModuleAction(moduleName, "canDelete"),
    [hasModuleAction]
  );

  const canApproveModule = useCallback(
    (moduleName) => hasModuleAction(moduleName, "canApprove"),
    [hasModuleAction]
  );

  const canRejectModule = useCallback(
    (moduleName) => hasModuleAction(moduleName, "canReject"),
    [hasModuleAction]
  );

  const canAssignModule = useCallback(
    (moduleName) => hasModuleAction(moduleName, "canAssign"),
    [hasModuleAction]
  );

  const canDispatchModule = useCallback(
    (moduleName) => hasModuleAction(moduleName, "canDispatch"),
    [hasModuleAction]
  );

  const canCloseModule = useCallback(
    (moduleName) => hasModuleAction(moduleName, "canClose"),
    [hasModuleAction]
  );

  const canExportModule = useCallback(
    (moduleName) => hasModuleAction(moduleName, "canExport"),
    [hasModuleAction]
  );

  const canDownloadModule = useCallback(
    (moduleName) => hasModuleAction(moduleName, "canDownload"),
    [hasModuleAction]
  );

  const refreshPermissions = useCallback(
    async ({ force = false } = {}) => {
      const authSnapshot = syncAuthState();
      hasSyncedPermissionsRef.current = true;

      if (!authSnapshot.token) {
        clearPermissionState();
        return [];
      }

      const currentRole = resolveAuthRole(
        authSnapshot.role || resolvePermissionRole() || "admin",
        "admin"
      );
      const currentLoginType = authSnapshot.loginType || getStoredLoginType() || "";
      const isSuperAdminRole =
      currentLoginType === "super-admin" ?
      true :
      currentLoginType ?
      false :
      isSuperAdmin(currentRole);
      const isAdminRole =
      currentLoginType === "admin" ?
      true :
      currentLoginType ?
      false :
      isAdmin(currentRole);

      if (isSuperAdminRole) {
        setAuditLogsPermission(null);
        setAuditLogsPermissionError("");

        const snapshot = persistAdminPermissions(
          createSuperAdminPermissionSnapshot({
            adminId: authSnapshot.adminId || getStoredAdminId() || "",
            adminEmail: authSnapshot.adminEmail || getStoredAdminEmail() || ""
          })
        );

        logPermissionCollection(snapshot.modules || []);
        applySnapshot(snapshot);

        return snapshot.modules;
      }

      if (!isAdminRole && !isSuperAdminRole) {
        clearCurrentAdminAllowedModules();
        setAllowedModules([]);
        setAuditLogsPermission(null);
        setAuditLogsPermissionError("");
        setStatus("ready");
        setError("");
        setErrorStatus(0);
        return [];
      }

      if (force) {
        clearCurrentAdminAllowedModules();
        setAllowedModules([]);
        setAuditLogsPermission(null);
        setAuditLogsPermissionError("");
      }

      if (!force) {
        const cachedSnapshot = readCachedSnapshot();

        if (cachedSnapshot?.modules?.length > 0) {
          applySnapshot(cachedSnapshot);
          return cachedSnapshot.modules;
        }
      }

      setStatus("loading");
      setError("");
      setErrorStatus(0);

      const currentAdminId =
      authSnapshot.adminId || getStoredAdminId() || "";
      const currentAdminEmail =
      authSnapshot.adminEmail || getStoredAdminEmail() || "";

      try {
        const modules = await fetchAllowedModulesForRole(currentRole, {
          force,
          adminId: currentAdminId,
          adminEmail: currentAdminEmail
        });

        let apiModules = Array.isArray(modules) ? modules : [];
        let hasAuditLogsPermission = false;
        let auditLogsPermissionErrorMessage = "";

        try {
          const auditStatus = await getAuthenticatedAdminAuditLogsPermission(currentAdminId);
          hasAuditLogsPermission = auditStatus.hasAuditLogsPermission;
        } catch (auditError) {
          if (isAdminPermissionAuthFailure(auditError)) {
            throw auditError;
          }
          auditLogsPermissionErrorMessage = getAdminPermissionErrorMessage(
            auditError,
            "Unable to verify Audit Logs access. Access is disabled until it can be verified."
          );
        }

        apiModules = [
          ...apiModules.filter((permission) =>
            normalizeModuleName(permission?.moduleName ?? permission?.ModuleName) !== "auditlogs"
          ),
          {
            moduleName: "Audit Logs",
            canAccess: hasAuditLogsPermission,
            canView: hasAuditLogsPermission,
            canAdd: false,
            canEdit: false,
            canDelete: false,
          },
        ];
        setAuditLogsPermission(hasAuditLogsPermission);
        setAuditLogsPermissionError(auditLogsPermissionErrorMessage);

        if (import.meta.env.DEV) {
          console.log("[Admin Permissions] Runtime permissions:", modules);
          console.log("[Admin Permissions] Normalized permissions:", apiModules);
        }
        const snapshot = {
          adminId: currentAdminId,
          adminEmail: currentAdminEmail,
          modules: apiModules
        };

        applySnapshot(snapshot);

        return apiModules;
      } catch (fetchError) {
        const errorStatusCode = Number(fetchError?.response?.status || 0);

        if (isAdminPermissionAuthFailure(fetchError)) {
          clearPermissionState();
          throw fetchError;
        }

        setAllowedModules([]);
        setStatus("error");
        setErrorStatus(errorStatusCode);
        setError(
          getAdminPermissionErrorMessage(
            fetchError,
            errorStatusCode === 403 ?
            "You do not have permission to access this resource." :
            "Unable to load your assigned modules."
          )
        );

        throw fetchError;
      }
    },
    [applySnapshot, clearPermissionState, syncAuthState]
  );

  useEffect(() => {
    if (
    !token ||
    !isAdmin(role) && !isSuperAdmin(role) ||
    hasSyncedPermissionsRef.current ||
    allowedModules.length > 0)
    {
      return;
    }

    const timer = window.setTimeout(() => {
      void refreshPermissions({ force: true }).catch(() => {});
    }, 0);

    return () => window.clearTimeout(timer);
  }, [allowedModules.length, refreshPermissions, role, token]);

  const value = useMemo(
    () => ({
      status,
      error,
      errorStatus,
      token,
      role,
      user,
      refreshToken,
      isAuthenticated,
      adminId,
      adminEmail,
      allowedModules,
      auditLogsPermission,
      auditLogsPermissionError,
      isLoading,
      loadingPermissions: isLoading,
      isReady,
      canAccessModule,
      canViewModule,
      canAddModule,
      canEditModule,
      canDeleteModule,
      canApproveModule,
      canRejectModule,
      canAssignModule,
      canDispatchModule,
      canCloseModule,
      canExportModule,
      canDownloadModule,
      getPermissionForModule,
      refreshPermissions,
      clearPermissionState
    }),
    [
    adminEmail,
    adminId,
    allowedModules,
    auditLogsPermission,
    auditLogsPermissionError,
    isAuthenticated,
    canAccessModule,
    canAddModule,
    canApproveModule,
    canAssignModule,
    canCloseModule,
    canDeleteModule,
    canDispatchModule,
    canDownloadModule,
    canEditModule,
    canExportModule,
    canRejectModule,
    canViewModule,
    clearPermissionState,
    error,
    errorStatus,
    getPermissionForModule,
    isLoading,
    isReady,
    refreshPermissions,
    refreshToken,
    role,
    status,
    token,
    user]

  );

  return (
    <AdminPermissionContext.Provider value={value}>
      {children}
    </AdminPermissionContext.Provider>);

};

/**
 * Optional variant returning null outside AdminPermissionProvider (intended only for
 * public or unauthenticated routes such as the login screen).
 */
export const useOptionalAdminPermissions = () => useContext(AdminPermissionContext);

export const useAdminPermissions = () => {
  const context = useContext(AdminPermissionContext);

  if (!context) {
    throw new Error("useAdminPermissions must be used within AdminPermissionProvider.");
  }

  return context;
};
