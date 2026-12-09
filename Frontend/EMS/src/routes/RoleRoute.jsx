import { Navigate } from "react-router-dom";
import { usePermissionScope } from "../context/usePermissionScope";
import {
  getStoredJwtRole,
  getStoredLoginType,
  getStoredRole,
  getStoredRoleName,
  getStoredToken
} from "../utils/authStorage";
import { normalizeLoginRole, normalizeRole } from "../utils/authorization";

const RoleRoute = ({ allowedRoles, children }) => {
  const { authenticatedRole, loadingPermissions, isReady, loginType: scopeLoginType } = usePermissionScope();
  const role =
    authenticatedRole ||
    getStoredRole() ||
    getStoredRoleName() ||
    getStoredJwtRole() ||
    "";
  const loginType = scopeLoginType || getStoredLoginType() || "";

  if (loadingPermissions || (!role && !loginType && getStoredToken() && !isReady)) {
    return (
      <div
        className="app-route-skeleton"
        aria-busy="true"
        aria-label="Loading account"
      />
    );
  }

  const normalizedRole = normalizeRole(role);
  const normalizedLoginRole = normalizeLoginRole(role || loginType, "");
  const isAllowed = allowedRoles.some((allowedRole) => {
    const targetRole = normalizeRole(allowedRole);
    const targetLoginRole = normalizeLoginRole(allowedRole, "");
    return (
      (normalizedRole && targetRole === normalizedRole) ||
      (normalizedLoginRole && targetLoginRole === normalizedLoginRole) ||
      (loginType === "admin" && targetLoginRole === "admin") ||
      (loginType === "super-admin" && targetLoginRole === "superadmin")
    );
  });

  return isAllowed ? children : <Navigate to="/403" replace />;
};

export default RoleRoute;
