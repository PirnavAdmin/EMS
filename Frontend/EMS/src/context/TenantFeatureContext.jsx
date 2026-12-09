/* eslint-disable react-refresh/only-export-components */
import React, {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState
} from "react";
import { useLocation } from "react-router-dom";
import axiosInstance from "../api/axiosInstance";
import { API_ENDPOINTS } from "../api/endpoints";
import {
  getAuthenticatedUserSnapshot,
  getStoredToken
} from "../utils/authStorage";
import { isSuperAdmin } from "../utils/authorization";

const TenantFeatureContext = createContext(null);

const normalizeFeatureMap = (rawModules = {}) => {
  if (!rawModules || typeof rawModules !== "object") {
    return {};
  }

  return Object.entries(rawModules).reduce((acc, [key, value]) => {
    const normalizedKey = String(key ?? "").trim().toUpperCase();
    if (normalizedKey) {
      acc[normalizedKey] = Boolean(value);
    }
    return acc;
  }, {});
};

export const TenantFeatureProvider = ({ children }) => {
  const location = useLocation();
  const [tenantModules, setTenantModules] = useState({});
  const [organizationCode, setOrganizationCode] = useState("");
  const [loadingTenantFeatures, setLoadingTenantFeatures] = useState(false);
  const lastFetchedTokenRef = useRef("");

  const refreshTenantFeatures = useCallback(async ({ force = false } = {}) => {
    const token = getStoredToken();
    const snapshot = getAuthenticatedUserSnapshot();
    const resolvedRole = snapshot?.role || snapshot?.roleName || "";

    if (!token || String(resolvedRole).toLowerCase() === "onboarding") {
      lastFetchedTokenRef.current = "";
      setTenantModules({});
      setOrganizationCode("");
      return {};
    }

    lastFetchedTokenRef.current = token;
    setLoadingTenantFeatures(true);
    try {
      const response = await axiosInstance.get(
        API_ENDPOINTS.superAdminPermissions.tenantModules,
        force ? { skipCache: true } : undefined
      );
      const data = response?.data || {};
      const normalized = normalizeFeatureMap(data?.modules ?? data?.Modules ?? {});
      const topLevelLogistics = data?.logisticsEnabled ?? data?.LogisticsEnabled;
      if (typeof topLevelLogistics === "boolean" && !("LOGISTICS" in normalized)) {
        normalized.LOGISTICS = topLevelLogistics;
      }
      setTenantModules(normalized);
      setOrganizationCode(
        String(data?.organizationCode ?? data?.OrganizationCode ?? "").trim()
      );
      return normalized;
    } catch {
      return {};
    } finally {
      setLoadingTenantFeatures(false);
    }
  }, []);

  useEffect(() => {
    const token = getStoredToken() || "";
    if (token !== lastFetchedTokenRef.current) {
      refreshTenantFeatures({ force: true });
    }
  }, [location.pathname, refreshTenantFeatures]);

  useEffect(() => {
    const handleStorageOrAuthSync = () => {
      refreshTenantFeatures();
    };

    window.addEventListener("storage", handleStorageOrAuthSync);
    window.addEventListener("ems-auth-changed", handleStorageOrAuthSync);
    return () => {
      window.removeEventListener("storage", handleStorageOrAuthSync);
      window.removeEventListener("ems-auth-changed", handleStorageOrAuthSync);
    };
  }, [refreshTenantFeatures]);

  const isFeatureEnabled = useCallback(
    (moduleKey) => {
      const normalizedKey = String(moduleKey ?? "").trim().toUpperCase();
      if (!normalizedKey) {
        return false;
      }

      if (normalizedKey in tenantModules) {
        return Boolean(tenantModules[normalizedKey]);
      }

      const snapshot = getAuthenticatedUserSnapshot();
      const resolvedRole = snapshot?.role || snapshot?.roleName || "";
      if (isSuperAdmin(resolvedRole)) {
        return true;
      }

      return false;
    },
    [tenantModules]
  );

  const isLogisticsEnabled = useMemo(
    () => isFeatureEnabled("LOGISTICS"),
    [isFeatureEnabled]
  );

  const value = useMemo(
    () => ({
      tenantModules,
      organizationCode,
      loadingTenantFeatures,
      isFeatureEnabled,
      isLogisticsEnabled,
      refreshTenantFeatures
    }),
    [
      isFeatureEnabled,
      isLogisticsEnabled,
      loadingTenantFeatures,
      organizationCode,
      refreshTenantFeatures,
      tenantModules
    ]
  );

  return (
    <TenantFeatureContext.Provider value={value}>
      {children}
    </TenantFeatureContext.Provider>
  );
};

export const useTenantFeatures = () => {
  const context = useContext(TenantFeatureContext);
  if (!context) {
    return {
      tenantModules: {},
      organizationCode: "",
      loadingTenantFeatures: false,
      isFeatureEnabled: () => false,
      isLogisticsEnabled: false,
      refreshTenantFeatures: async () => ({})
    };
  }
  return context;
};
