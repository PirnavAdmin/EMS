import { useMemo } from "react";
import { usePermissionScope } from "../../context/usePermissionScope";
import { useTenantFeatures } from "../../context/TenantFeatureContext";
import { isSuperAdmin } from "../../utils/authorization";

export const useLogisticsPermissions = (moduleId, moduleName) => {
  const {
    allowedModules = [],
    getPermissionForModule,
    authenticatedRole,
  } = usePermissionScope();
  const { isLogisticsEnabled, loadingTenantFeatures } = useTenantFeatures();
  const superAdmin = isSuperAdmin(authenticatedRole);

  return useMemo(() => {
    if (superAdmin) {
      return {
        isSuperAdminUser: true,
        isLogisticsEnabled: true,
        loadingTenantFeatures,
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
        canDownload: true,
        permission: {
          moduleId,
          moduleName,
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
          canDownload: true,
        },
      };
    }

    const byId = allowedModules.find(
      (item) => Number(item?.moduleId ?? item?.ModuleId ?? 0) === Number(moduleId)
    );
    const permission = byId || getPermissionForModule?.(moduleName) || null;

    return {
      isSuperAdminUser: false,
      isLogisticsEnabled: Boolean(isLogisticsEnabled),
      loadingTenantFeatures,
      canAccess: Boolean(permission?.canAccess || permission?.canView),
      canView: Boolean(permission?.canView || permission?.canAccess),
      canAdd: Boolean(permission?.canAdd),
      canEdit: Boolean(permission?.canEdit),
      canDelete: Boolean(permission?.canDelete),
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
    allowedModules,
    getPermissionForModule,
    isLogisticsEnabled,
    loadingTenantFeatures,
    moduleId,
    moduleName,
    superAdmin,
  ]);
};

export default useLogisticsPermissions;
