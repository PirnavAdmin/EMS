import { useMemo } from "react";
import { usePermissionScope } from "../../context/usePermissionScope";
import { useTenantFeatures } from "../../context/TenantFeatureContext";
import { isSuperAdmin } from "../../utils/authorization";

export const useLogisticsPermissions = (moduleId, moduleName) => {
  const {
    allowedModules: rawAllowedModules = [],
    getPermissionForModule,
    authenticatedRole,
    loadingPermissions = false,
    isReady = true,
  } = usePermissionScope();
  const { isLogisticsEnabled, loadingTenantFeatures = false } = useTenantFeatures();
  const superAdmin = isSuperAdmin(authenticatedRole);

  return useMemo(() => {
    const permissionsLoading = !superAdmin && (Boolean(loadingPermissions) || Boolean(loadingTenantFeatures));

    if (superAdmin) {
      return {
        isSuperAdminUser: true,
        isLogisticsEnabled: true,
        loadingTenantFeatures,
        loadingPermissions: false,
        isReady: true,
        canAccess: true,
        canView: true,
        canAdd: true,
        canEdit: true,
        canDelete: true,
        canUpload: true,
        canSubmit: true,
        canApprove: true,
        canReject: true,
        canAssign: true,
        canDispatch: true,
        canClose: true,
        canExport: true,
        canDownload: true,
        permission: {
          moduleId,
          moduleName,
          canAccess: true,
          canView: true,
          canAdd: true,
          canEdit: true,
          canDelete: true,
          canUpload: true,
          canSubmit: true,
          canApprove: true,
          canReject: true,
          canAssign: true,
          canDispatch: true,
          canClose: true,
          canExport: true,
          canDownload: true,
        },
      };
    }

    const allowedModules = Array.isArray(rawAllowedModules) ? rawAllowedModules : [];
    const byId = allowedModules.find(
      (item) => Number(item?.moduleId ?? item?.ModuleId ?? 0) === Number(moduleId)
    );
    const permission = byId || getPermissionForModule?.(moduleName) || null;

    return {
      isSuperAdminUser: false,
      isLogisticsEnabled: Boolean(isLogisticsEnabled),
      loadingTenantFeatures,
      loadingPermissions: permissionsLoading,
      isReady: Boolean(isReady),
      canAccess: Boolean(permission?.canAccess || permission?.canView),
      canView: Boolean(permission?.canView || permission?.canAccess),
      canAdd: Boolean(permission?.canAdd),
      canEdit: Boolean(permission?.canEdit),
      canDelete: Boolean(permission?.canDelete),
      canUpload: Boolean(permission?.canUpload ?? permission?.canAdd),
      canSubmit: Boolean(permission?.canSubmit ?? permission?.canAdd),
      canApprove: Boolean(permission?.canApprove),
      canReject: Boolean(permission?.canReject),
      canAssign: Boolean(permission?.canAssign),
      canDispatch: Boolean(permission?.canDispatch),
      canClose: Boolean(permission?.canClose),
      canExport: Boolean(permission?.canExport),
      canDownload: Boolean(permission?.canDownload),
      permission,
    };
  }, [
    rawAllowedModules,
    getPermissionForModule,
    isLogisticsEnabled,
    isReady,
    loadingPermissions,
    loadingTenantFeatures,
    moduleId,
    moduleName,
    superAdmin,
  ]);
};

export default useLogisticsPermissions;
