import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { FaArrowLeft, FaRedo, FaSave } from "react-icons/fa";
import { useLocation, useNavigate, useParams } from "react-router-dom";
import { TableSkeleton } from "../../components/Skeletons";
import { toastError, toastSuccess } from "../../components/common/Toast/toastService";
import { extractCollection } from "../../utils/collections";
import {
  getRolePermissionErrorMessage,
  saveRolePermissions
} from
  "../../services/rolePermissionService";
import {
  fetchUserPermissionsByEmployeeId,
  getUserPermissionErrorMessage,
  saveUserPermissions
} from
  "../../services/permissionService";
import { fetchRolePermissionsByRoleName } from "../../services/rolePermissionService";
import { getRoles } from "../../services/roleService";
import { useAdminPermissions } from "../../context/AdminPermissionContext";
import FaceIdentityPermissionRows from "../../components/permissions/FaceIdentityPermissionRows";
import { buildGroupedPermissionRows } from "../../utils/faceIdentityPermissions";
import { useTenantFeatures } from "../../context/TenantFeatureContext";
import "./ScreenPermissions.css";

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

const GRANULAR_FIELDS = new Set(ALL_ACTIONS.map((action) => action.key));

const SUITE_META = {
  HRMS: { key: "HRMS", label: "Core HRMS", badgeClass: "suite-hrms" },
  Logistics: { key: "Logistics", label: "Logistics", badgeClass: "suite-logistics" },
  Shared: { key: "Shared", label: "Shared", badgeClass: "suite-shared" }
};

const SUITE_ORDER = ["HRMS", "Logistics", "Shared"];

const normalizeRoleSuiteValue = (suiteType, fallbackDeptName = "") => {
  const normalized = String(suiteType ?? "").trim().toLowerCase();
  if (normalized === "logistics") {
    return "Logistics";
  }
  if (normalized === "shared" || normalized === "shared self-service" || normalized === "shared_self_service") {
    return "Shared";
  }
  if (normalized === "hrms" || normalized === "core hrms" || normalized === "core_hrms") {
    return "HRMS";
  }
  if (String(fallbackDeptName ?? "").trim().toLowerCase() === "logistics") {
    return "Logistics";
  }
  return "HRMS";
};

const normalizeSuiteValue = (permission = {}) => {
  const rawSuite = String(permission?.suite ?? permission?.Suite ?? "").trim();
  const normalized = rawSuite.toLowerCase();
  const numericModuleId = Number(permission?.moduleId ?? permission?.ModuleId ?? 0);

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

const safeDecodeURIComponent = (value) => {
  const normalized = String(value ?? "").trim();

  if (!normalized) {
    return "";
  }

  try {
    return decodeURIComponent(normalized);
  } catch {
    return normalized;
  }
};

const normalizeComparableText = (value) =>
  normalizeId(value).toLowerCase().replace(/\s+/g, " ");

const isNumericRoleKey = (value) => /^\d+$/.test(normalizeId(value));

const getRoleIdValue = (role = {}) =>
  normalizeId(
    role.roleId ??
    role.RoleId ??
    role.id ??
    role.Id ??
    role.role_Id ??
    role.Role_Id ??
    ""
  );

const getRoleSelectionKey = (role = {}) => {
  const normalizedRoleId = normalizeId(getRoleIdValue(role));
  const normalizedRoleName = normalizeComparableText(getRoleNameValue(role));

  return normalizedRoleId || normalizedRoleName ? `${normalizedRoleId}|${normalizedRoleName}` : "";
};

const getRolePermissionParameterCandidates = (role = {}) => {
  const roleName = getRoleNameValue(role);
  const roleId = getRoleIdValue(role);
  const candidates = [];

  if (roleName && roleId) {
    candidates.push(isNumericRoleKey(roleName) ? roleId : roleName);
    candidates.push(isNumericRoleKey(roleName) ? roleName : roleId);
  } else {
    candidates.push(roleName, roleId);
  }

  return candidates.
    filter(Boolean).
    filter((value, index, values) => index === values.findIndex((candidate) => candidate === value));
};

const compareModuleOrder = (left, right) => {
  const leftOrder = Number(left?.displayOrder ?? left?.DisplayOrder ?? 0);
  const rightOrder = Number(right?.displayOrder ?? right?.DisplayOrder ?? 0);

  if (leftOrder > 0 && rightOrder > 0 && leftOrder !== rightOrder) {
    return leftOrder - rightOrder;
  }

  const leftId = left?.moduleId ?? left?.ModuleId;
  const rightId = right?.moduleId ?? right?.ModuleId;
  const leftNumber = Number(leftId);
  const rightNumber = Number(rightId);

  if (Number.isFinite(leftNumber) && Number.isFinite(rightNumber)) {
    return leftNumber - rightNumber;
  }

  return String(leftId ?? "").localeCompare(String(rightId ?? ""), undefined, {
    numeric: true,
    sensitivity: "base"
  });
};

const sortPermissions = (permissions = []) =>
  [...permissions].
    filter((permission) => permission?.moduleName || permission?.moduleId).
    sort(compareModuleOrder);

const normalizeScreenPermissionRow = (permission = {}, { strictAccess = false } = {}) => {
  const suite = normalizeSuiteValue(permission);
  const normalizedPermission = {
    ...permission,
    moduleId: normalizeId(permission.moduleId ?? permission.ModuleId ?? ""),
    moduleName: normalizeId(permission.moduleName ?? permission.ModuleName ?? ""),
    suite,
    category: normalizeId(permission.category ?? permission.Category ?? ""),
    displayOrder: Number(permission.displayOrder ?? permission.DisplayOrder ?? 0) || 0,
    canAccess: Boolean(permission.canAccess ?? permission.CanAccess ?? false),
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

  const hasCoreAccess = CORE_ACTIONS.every((action) => Boolean(normalizedPermission[action.key]));

  return {
    ...normalizedPermission,
    canAccess: strictAccess ?
      Boolean(normalizedPermission.canAccess && hasCoreAccess) :
      hasCoreAccess
  };
};

const normalizeRoleRecord = (role = {}) => ({
  roleId: normalizeId(
    role.roleId ??
    role.id ??
    role.role_Id ??
    role.RoleId ??
    role.Role_Id ??
    ""
  ),
  roleName: normalizeId(
    role.roleName ??
    role.name ??
    role.RoleName ??
    role.Name ??
    "No Name"
  ),
  departmentId: role.departmentId ?? role.DepartmentId ?? null,
  departmentName: normalizeId(role.departmentName ?? role.DepartmentName ?? ""),
  rootDepartmentName: normalizeId(role.rootDepartmentName ?? role.RootDepartmentName ?? ""),
  suiteType: normalizeRoleSuiteValue(
    role.suiteType ?? role.SuiteType,
    role.rootDepartmentName ?? role.RootDepartmentName ?? role.departmentName ?? role.DepartmentName
  )
});

const getRoleNameValue = (role = {}) =>
  normalizeId(
    role.roleName ??
    role.RoleName ??
    role.name ??
    role.Name ??
    ""
  );

const getEmployeeNameValue = (employee) =>
  normalizeId(
    (employee ?? {}).employeeName ??
    (employee ?? {}).EmployeeName ??
    (employee ?? {}).name ??
    (employee ?? {}).Name ??
    (employee ?? {}).fullName ??
    (employee ?? {}).FullName ??
    ""
  );

function ScreenPermissions() {
  const navigate = useNavigate();
  const location = useLocation();
  const { refreshPermissions } = useAdminPermissions();
  const { isLogisticsEnabled, refreshTenantFeatures } = useTenantFeatures();
  const { roleName: routeRoleName } = useParams();
  const searchParams = useMemo(() => new URLSearchParams(location.search), [location.search]);
  const locationStateRoleId = normalizeId(location.state?.roleId);
  const locationStateRoleName = normalizeId(location.state?.roleName);
  const locationStateEmployee = location.state?.employee ?? location.state?.user ?? null;
  const locationStateEmployeeId = normalizeId(
    locationStateEmployee?.employeeId ??
    locationStateEmployee?.EmployeeId ??
    locationStateEmployee?.employee_Id ??
    locationStateEmployee?.Employee_Id ??
    location.state?.employeeId ??
    location.state?.EmployeeId ??
    location.state?.id ??
    location.state?.Id ??
    ""
  );
  const queryRoleId = normalizeId(searchParams.get("roleId") || searchParams.get("id"));
  const queryRoleName = normalizeId(searchParams.get("roleName"));
  const queryEmployeeId = normalizeId(searchParams.get("employeeId") || searchParams.get("userId"));
  const initialRoleId = locationStateRoleId || queryRoleId;
  const initialRoleName =
    locationStateRoleName || queryRoleName || safeDecodeURIComponent(routeRoleName);
  const initialEmployeeId = locationStateEmployeeId || queryEmployeeId;
  const permissionMode = initialEmployeeId ? "user" : "role";
  const locationStateEmployeeName =
    permissionMode === "user" ? getEmployeeNameValue(locationStateEmployee) : "";

  const [selectedRole, setSelectedRole] = useState(() => ({
    roleId: initialRoleId,
    roleName: initialRoleName,
    departmentId: location.state?.departmentId ?? null,
    departmentName: normalizeId(location.state?.departmentName ?? ""),
    rootDepartmentName: "",
    suiteType: normalizeRoleSuiteValue(
      location.state?.suiteType,
      location.state?.departmentName ?? ""
    )
  }));
  const [permissions, setPermissions] = useState([]);
  const [activeSuiteTab, setActiveSuiteTab] = useState("ALL");
  const [showExtendedActions, setShowExtendedActions] = useState(false);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const permissionRequestIdRef = useRef(0);
  const lastLoadedRoleNameRef = useRef("");
  const permissionsRef = useRef(permissions);

  useEffect(() => {
    permissionsRef.current = permissions;
  }, [permissions]);

  useEffect(() => {
    void refreshTenantFeatures({ force: true });
  }, [refreshTenantFeatures]);

  const roleEffectiveSuite = useMemo(
    () =>
      normalizeRoleSuiteValue(
        selectedRole.suiteType,
        selectedRole.rootDepartmentName || selectedRole.departmentName
      ),
    [selectedRole.departmentName, selectedRole.rootDepartmentName, selectedRole.suiteType]
  );

  const permissionRows = useMemo(() => sortPermissions(permissions), [permissions]);
  const groupedPermissionRows = useMemo(
    () => buildGroupedPermissionRows(permissionRows),
    [permissionRows]
  );
  const visiblePermissionRows = useMemo(
    () =>
      permissionRows.filter((permission) => {
        const modSuite = permission.suite || "HRMS";
        if (modSuite === "Logistics" && !isLogisticsEnabled) {
          return false;
        }
        if (roleEffectiveSuite === "HRMS") {
          return modSuite === "HRMS" || modSuite === "Shared";
        }
        if (roleEffectiveSuite === "Logistics") {
          return modSuite === "Logistics" || modSuite === "Shared";
        }
        if (roleEffectiveSuite === "Shared") {
          return modSuite === "Shared" || Boolean(permission.canAccess);
        }
        return true;
      }),
    [isLogisticsEnabled, permissionRows, roleEffectiveSuite]
  );
  const suiteCounts = useMemo(() => {
    const counts = { ALL: visiblePermissionRows.length, HRMS: 0, Logistics: 0, Shared: 0 };
    visiblePermissionRows.forEach((permission) => {
      const suiteKey = permission.suite || "HRMS";
      counts[suiteKey] = (counts[suiteKey] || 0) + 1;
    });
    return counts;
  }, [visiblePermissionRows]);
  const availableSuiteTabs = useMemo(() => {
    const allowedSuites = new Set(["Shared"]);
    if (roleEffectiveSuite === "HRMS") {
      allowedSuites.add("HRMS");
    } else if (roleEffectiveSuite === "Logistics") {
      if (isLogisticsEnabled) {
        allowedSuites.add("Logistics");
      }
    } else if (roleEffectiveSuite === "Shared") {
      if ((suiteCounts.HRMS || 0) > 0) allowedSuites.add("HRMS");
      if (isLogisticsEnabled && (suiteCounts.Logistics || 0) > 0) allowedSuites.add("Logistics");
    }

    const tabs = [{ key: "ALL", label: "All Modules", count: suiteCounts.ALL }];
    SUITE_ORDER.forEach((suiteKey) => {
      if (!allowedSuites.has(suiteKey)) {
        return;
      }
      tabs.push({
        key: suiteKey,
        label: SUITE_META[suiteKey]?.label || suiteKey,
        count: suiteCounts[suiteKey] || 0
      });
    });
    return tabs;
  }, [isLogisticsEnabled, roleEffectiveSuite, suiteCounts]);

  useEffect(() => {
    if (!availableSuiteTabs.some((tab) => tab.key === activeSuiteTab)) {
      setActiveSuiteTab("ALL");
    }
  }, [activeSuiteTab, availableSuiteTabs]);
  const filteredPermissionRows = useMemo(() => {
    if (activeSuiteTab === "ALL") {
      return visiblePermissionRows;
    }
    return visiblePermissionRows.filter((permission) => permission.suite === activeSuiteTab);
  }, [activeSuiteTab, visiblePermissionRows]);
  const groupedSections = useMemo(() => {
    if (activeSuiteTab !== "ALL") {
      return [
        {
          suiteKey: activeSuiteTab,
          label: SUITE_META[activeSuiteTab]?.label || activeSuiteTab,
          badgeClass: SUITE_META[activeSuiteTab]?.badgeClass || "suite-hrms",
          rows: filteredPermissionRows
        }
      ];
    }

    return SUITE_ORDER.map((suiteKey) => ({
      suiteKey,
      label: SUITE_META[suiteKey]?.label || suiteKey,
      badgeClass: SUITE_META[suiteKey]?.badgeClass || "suite-hrms",
      rows: filteredPermissionRows.filter((permission) => (permission.suite || "HRMS") === suiteKey)
    })).filter((section) => section.rows.length > 0);
  }, [activeSuiteTab, filteredPermissionRows]);
  const displayedActions = useMemo(
    () => (showExtendedActions || activeSuiteTab === "Logistics" ? ALL_ACTIONS : CORE_ACTIONS),
    [activeSuiteTab, showExtendedActions]
  );
  const hasPermissions = filteredPermissionRows.length > 0;
  const currentRoleId = initialRoleId || selectedRole.roleId || "";
  const currentRoleName = getRoleNameValue(selectedRole) || initialRoleName || "";
  const selectedEmployeeLabel = useMemo(() => {
    if (permissionMode !== "user") {
      return "";
    }

    if (locationStateEmployeeName) {
      return locationStateEmployeeName;
    }

    if (initialEmployeeId) {
      return `Employee ${initialEmployeeId}`;
    }

    return "the selected employee";
  }, [initialEmployeeId, locationStateEmployeeName, permissionMode]);
  const selectedRoleLabel = useMemo(() => {
    if (currentRoleName) {
      return currentRoleName;
    }

    return "the selected role";
  }, [currentRoleName]);
  const selectedPermissionLabel =
    permissionMode === "user" ? selectedEmployeeLabel : selectedRoleLabel;
  const selectedPermissionTitle =
    permissionMode === "user" ? "User Permissions" : "Role Permissions";
  const isBusy = loading || saving;

  const resolveRoleSelection = useCallback(async () => {
    const baseRoleId = initialRoleId;
    const baseRoleName = initialRoleName;

    if (!baseRoleId && !baseRoleName) {
      return {
        roleId: "",
        roleName: "",
        departmentId: null,
        departmentName: "",
        rootDepartmentName: "",
        suiteType: "HRMS"
      };
    }

    try {
      const response = await getRoles({
        headers: {
          Accept: "application/json"
        }
      });

      const roles = extractCollection(response.data).map(normalizeRoleRecord);
      const matchedRole = roles.find((role) => {
        const matchesId = baseRoleId && normalizeId(role.roleId) === baseRoleId;
        const matchesName =
          baseRoleName &&
          normalizeComparableText(role.roleName) === normalizeComparableText(baseRoleName);
        const matchesNumericName =
          baseRoleName &&
          isNumericRoleKey(baseRoleName) &&
          normalizeId(role.roleId) === baseRoleName;

        return matchesId || matchesName || matchesNumericName;
      });

      if (matchedRole) {
        return {
          roleId: matchedRole.roleId || baseRoleId,
          roleName: matchedRole.roleName || baseRoleName,
          departmentId: matchedRole.departmentId ?? null,
          departmentName: matchedRole.departmentName || "",
          rootDepartmentName: matchedRole.rootDepartmentName || "",
          suiteType: matchedRole.suiteType || "HRMS"
        };
      }
    } catch {
      // Fallback to base role selection when role catalog lookup fails.
    }

    return {
      roleId: baseRoleId,
      roleName: baseRoleName,
      departmentId: location.state?.departmentId ?? null,
      departmentName: normalizeId(location.state?.departmentName ?? ""),
      rootDepartmentName: "",
      suiteType: normalizeRoleSuiteValue(
        location.state?.suiteType,
        location.state?.departmentName ?? ""
      )
    };
  }, [initialRoleId, initialRoleName, location.state?.departmentId, location.state?.departmentName, location.state?.suiteType]);

  const loadPermissionsForRole = useCallback(
    async (roleInput, { clearCurrent = false, force = false } = {}) => {
      const selectedRole =
        roleInput && typeof roleInput === "object" && !Array.isArray(roleInput) ?
          {
            roleId: getRoleIdValue(roleInput),
            roleName: getRoleNameValue(roleInput)
          } :
          {
            roleId: "",
            roleName: normalizeId(roleInput)
          };

      const roleSelectionKey = getRoleSelectionKey(selectedRole);

      if (!force && roleSelectionKey && lastLoadedRoleNameRef.current === roleSelectionKey) {
        return permissionsRef.current;
      }

      const permissionParameterCandidates = getRolePermissionParameterCandidates(selectedRole);

      if (!permissionParameterCandidates.length) {
        if (clearCurrent) {
          setPermissions([]);
        }

        setLoading(false);
        return [];
      }

      const requestId = ++permissionRequestIdRef.current;

      if (roleSelectionKey && lastLoadedRoleNameRef.current !== roleSelectionKey) {
        setPermissions([]);
      } else if (clearCurrent) {
        setPermissions([]);
      }

      setLoading(true);
      setError("");

      try {
        for (let index = 0; index < permissionParameterCandidates.length; index += 1) {
          const permissionParameter = permissionParameterCandidates[index];

          try {
            const snapshot = await fetchRolePermissionsByRoleName(permissionParameter);

            if (requestId !== permissionRequestIdRef.current) {
              return permissionsRef.current;
            }

            const nextPermissions = sortPermissions(
              (snapshot.permissions || []).map((permission) =>
                normalizeScreenPermissionRow(permission, { strictAccess: true })
              )
            );

            setPermissions(nextPermissions);
            setSelectedRole((prev) => ({
              ...prev,
              roleId: snapshot.roleId || selectedRole.roleId || prev.roleId || initialRoleId || "",
              roleName:
                snapshot.roleName ||
                selectedRole.roleName ||
                prev.roleName ||
                initialRoleName ||
                ""
            }));
            if (roleSelectionKey) {
              lastLoadedRoleNameRef.current = roleSelectionKey;
            }

            return nextPermissions;
          } catch (error) {
            if (requestId !== permissionRequestIdRef.current) {
              return [];
            }

            if (index < permissionParameterCandidates.length - 1) {
              continue;
            }

            const message = getRolePermissionErrorMessage(
              error,
              "Unable to load permissions."
            );
            setError(message);
            toastError(message);

            return [];
          }
        }

        return [];
      } finally {
        if (requestId === permissionRequestIdRef.current) {
          setLoading(false);
        }
      }
    },
    [initialRoleId, initialRoleName]
  );

  const loadPermissionsForEmployee = useCallback(
    async (employeeId, { roleId = "", roleName = "", clearCurrent = false } = {}) => {
      const normalizedEmployeeId = normalizeId(employeeId);

      if (!normalizedEmployeeId) {
        if (clearCurrent) {
          setPermissions([]);
        }

        setLoading(false);
        return [];
      }

      const requestId = ++permissionRequestIdRef.current;

      if (clearCurrent) {
        setPermissions([]);
      }

      setLoading(true);
      setError("");

      try {
        const snapshot = await fetchUserPermissionsByEmployeeId(normalizedEmployeeId);

        if (requestId !== permissionRequestIdRef.current) {
          return snapshot.permissions || [];
        }

        const nextPermissions = sortPermissions(
          (snapshot.permissions || []).map((permission) =>
            normalizeScreenPermissionRow(permission, { strictAccess: true })
          )
        );

        setPermissions(nextPermissions);
        setSelectedRole((prev) => ({
          roleId: roleId || prev.roleId || initialRoleId || "",
          roleName:
            roleName ||
            prev.roleName ||
            initialRoleName ||
            ""
        }));

        return nextPermissions;
      } catch (requestError) {
        if (requestId !== permissionRequestIdRef.current) {
          return [];
        }

        const message = getUserPermissionErrorMessage(
          requestError,
          "Unable to load permissions."
        );
        setError(message);
        toastError(message);

        return [];
      } finally {
        if (requestId === permissionRequestIdRef.current) {
          setLoading(false);
        }
      }
    },
    [initialRoleId, initialRoleName]
  );

  useEffect(() => {
    let isMounted = true;

    const bootstrap = async () => {
      if (permissionMode === "user") {
        setLoading(true);
        setError("");
        lastLoadedRoleNameRef.current = "";

        if (!initialEmployeeId) {
          setPermissions([]);
          setError("Unable to determine the selected employee.");
          setLoading(false);
          return;
        }

        setSelectedRole((prev) => ({
          roleId: initialRoleId || prev.roleId || "",
          roleName: initialRoleName || prev.roleName || ""
        }));

        await loadPermissionsForEmployee(initialEmployeeId, {
          employeeName: locationStateEmployeeName,
          roleId: initialRoleId,
          roleName: initialRoleName,
          clearCurrent: true
        });

        return;
      }

      const requestedRoleKey = getRoleSelectionKey({
        roleId: initialRoleId,
        roleName: initialRoleName
      });

      if (requestedRoleKey && lastLoadedRoleNameRef.current === requestedRoleKey) {
        return;
      }

      setLoading(true);
      setError("");

      const resolvedRole = await resolveRoleSelection();

      if (!isMounted) {
        return;
      }

      setSelectedRole((prev) => ({
        ...prev,
        roleId: resolvedRole.roleId || prev.roleId || "",
        roleName: resolvedRole.roleName || prev.roleName || "",
        departmentId: resolvedRole.departmentId ?? prev.departmentId ?? null,
        departmentName: resolvedRole.departmentName || prev.departmentName || "",
        rootDepartmentName: resolvedRole.rootDepartmentName || prev.rootDepartmentName || "",
        suiteType: resolvedRole.suiteType || prev.suiteType || "HRMS"
      }));

      if (!resolvedRole.roleId && !resolvedRole.roleName) {
        setPermissions([]);
        setError("Unable to determine the selected role.");
        setLoading(false);
        return;
      }

      await loadPermissionsForRole(resolvedRole, {
        clearCurrent: true
      });
    };

    void bootstrap();

    return () => {
      isMounted = false;
      permissionRequestIdRef.current += 1;
    };
  }, [
    initialEmployeeId,
    initialRoleId,
    initialRoleName,
    locationStateEmployeeName,
    loadPermissionsForEmployee,
    loadPermissionsForRole,
    permissionMode,
    resolveRoleSelection]
  );

  const handlePermissionChange = (moduleId, field, value) => {
    const normalizedModuleId = normalizeId(moduleId);

    if (!normalizedModuleId || !GRANULAR_FIELDS.has(field) && field !== "canAccess") {
      return;
    }

    setPermissions((current) =>
      sortPermissions(
        current.map((permission) => {
          const currentModuleId = normalizeId(permission.moduleId ?? permission.ModuleId ?? "");

          if (currentModuleId !== normalizedModuleId) {
            return permission;
          }

          const currentPermission = normalizeScreenPermissionRow(permission, {
            strictAccess: false
          });

          let nextPermission = currentPermission;
          const nextValue = Boolean(value);

          if (field === "canAccess") {
            const allFlagsState = ALL_ACTIONS.reduce((acc, action) => {
              acc[action.key] = nextValue;
              return acc;
            }, {});
            nextPermission = normalizeScreenPermissionRow(
              {
                ...currentPermission,
                canAccess: nextValue,
                ...allFlagsState
              },
              { strictAccess: true }
            );
          } else {
            nextPermission = normalizeScreenPermissionRow(
              {
                ...currentPermission,
                [field]: nextValue
              },
              { strictAccess: false }
            );
          }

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
          const currentModuleId = normalizeId(permission.moduleId ?? permission.ModuleId ?? "");
          if (!idSet.has(currentModuleId)) {
            return permission;
          }

          const currentPermission = normalizeScreenPermissionRow(permission, {
            strictAccess: false,
          });

          if (field === "canAccess") {
            return normalizeScreenPermissionRow(
              {
                ...currentPermission,
                canAccess: nextValue,
                canView: nextValue,
                canAdd: nextValue,
                canEdit: nextValue,
                canDelete: nextValue,
              },
              { strictAccess: true }
            );
          }

          return normalizeScreenPermissionRow(
            {
              ...currentPermission,
              [field]: nextValue,
            },
            { strictAccess: false }
          );
        })
      )
    );
  };

  const handleSelectAll = () => {
    const visibleModuleIds = new Set(
      filteredPermissionRows.map((row) => normalizeId(row.moduleId ?? row.ModuleId ?? ""))
    );

    setPermissions((current) =>
      sortPermissions(
        current.map((permission) => {
          const currentModuleId = normalizeId(permission.moduleId ?? permission.ModuleId ?? "");
          if (visibleModuleIds.size > 0 && !visibleModuleIds.has(currentModuleId)) {
            return permission;
          }

          const updatedFlags = displayedActions.reduce((acc, action) => {
            acc[action.key] = true;
            return acc;
          }, {});

          return normalizeScreenPermissionRow(
            {
              ...permission,
              ...updatedFlags,
              canView: true,
              canAdd: true,
              canEdit: true,
              canDelete: true,
              canAccess: true
            },
            { strictAccess: true }
          );
        })
      )
    );
  };

  const handleRefresh = () => {
    void refreshTenantFeatures({ force: true });

    if (permissionMode === "user") {
      if (!initialEmployeeId) {
        return;
      }

      void loadPermissionsForEmployee(initialEmployeeId, {
        employeeName: locationStateEmployeeName,
        roleId: initialRoleId,
        roleName: initialRoleName,
        clearCurrent: false
      });

      return;
    }

    if (!currentRoleName && !currentRoleId) {
      return;
    }

    void loadPermissionsForRole(selectedRole, {
      clearCurrent: false,
      force: true
    });
  };

  const handleSave = async () => {
    const visibleModuleIds = new Set(
      visiblePermissionRows.map((permission) =>
        normalizeId(permission.moduleId ?? permission.ModuleId ?? "")
      )
    );
    const currentPermissions = sortPermissions(
      permissionsRef.current.filter((permission) =>
        visibleModuleIds.has(normalizeId(permission.moduleId ?? permission.ModuleId ?? ""))
      )
    ).map((permission) =>
      normalizeScreenPermissionRow(permission, { strictAccess: true })
    );

    if (permissionMode === "user") {
      if (!initialEmployeeId) {
        const message = "Please select an employee before saving permissions.";
        setError(message);
        toastError(message);
        return;
      }

      setSaving(true);
      setError("");

      try {
        await saveUserPermissions({
          employeeId: initialEmployeeId,
          permissions: currentPermissions
        });

        toastSuccess("User permissions saved successfully.");

        await loadPermissionsForEmployee(initialEmployeeId, {
          employeeName: locationStateEmployeeName,
          roleId: initialRoleId,
          roleName: initialRoleName,
          clearCurrent: false
        });
      } catch (requestError) {

        const message = getUserPermissionErrorMessage(
          requestError,
          "Unable to save permissions."
        );
        setError(message);
        toastError(message);
      } finally {
        setSaving(false);
      }

      return;
    }

    if (!currentRoleName) {
      const message = "Please select a role before saving permissions.";
      setError(message);
      toastError(message);
      return;
    }

    setSaving(true);
    setError("");

    try {
      await saveRolePermissions({
        roleId: currentRoleId,
        roleName: currentRoleName,
        permissions: currentPermissions
      });

      toastSuccess("Permissions saved successfully.");

      try {
        await loadPermissionsForRole(selectedRole, {
          clearCurrent: false,
          force: true
        });

        await refreshPermissions({ force: true });
      } catch (refreshError) {

        const message = getRolePermissionErrorMessage(
          refreshError,
          "Permissions were saved, but the latest modules could not be reloaded."
        );

        setError(message);
        toastError(message);
      }
    } catch (requestError) {

      const message = getRolePermissionErrorMessage(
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
    <div className="permission-page">
      <div className="permission-top">
        <div className="permission-employee-header">
          <div>
            <h2>{selectedPermissionTitle}</h2>
            <p>
              Configure module access for {selectedPermissionLabel}
              {permissionMode === "user" && initialEmployeeId ? ` (ID: ${initialEmployeeId})` : ""}.
            </p>
          </div>

          <dl>
            {permissionMode === "user" ?
              <>
                <div>
                  <dt>Employee Name</dt>
                  <dd>{selectedEmployeeLabel}</dd>
                </div>
                <div>
                  <dt>Employee ID</dt>
                  <dd>{initialEmployeeId || "Pending"}</dd>
                </div>
                <div>
                  <dt>Role Name</dt>
                  <dd>{currentRoleName || initialRoleName || "Pending"}</dd>
                </div>
              </> :

              <>
                <div>
                  <dt>Role Name</dt>
                  <dd>{selectedRoleLabel}</dd>
                </div>
                <div>
                  <dt>Role ID</dt>
                  <dd>{currentRoleId || "Pending"}</dd>
                </div>
                {selectedRole.departmentName ? (
                  <div>
                    <dt>Department</dt>
                    <dd>{selectedRole.departmentName}</dd>
                  </div>
                ) : null}
                <div>
                  <dt>Suite</dt>
                  <dd>{SUITE_META[roleEffectiveSuite]?.label || roleEffectiveSuite}</dd>
                </div>
              </>
            }
          </dl>
        </div>

        <div className="permission-actions">
          <button
            className="permission-secondary-btn"
            type="button"
            onClick={() => navigate("/roles")}
            disabled={saving}>

            <FaArrowLeft /> Back to Roles
          </button>
          <button
            className="permission-secondary-btn"
            type="button"
            onClick={handleRefresh}
            disabled={isBusy || !currentRoleName}>

            <FaRedo /> Refresh
          </button>
          {permissionMode !== "user" ?
            <button
              className="select-all-btn"
              type="button"
              onClick={handleSelectAll}
              disabled={isBusy}>

              Select All
            </button> :
            null}
          <button
            className="select-all-btn"
            type="button"
            onClick={handleSave}
            disabled={
              isBusy || (
                permissionMode === "user" ?
                  !initialEmployeeId :
                  !currentRoleName)
            }>

            <FaSave />
            {saving ?
              "Saving..." :
              permissionMode === "user" ?
                "Save User Permissions" :
                "Save Permissions"}
          </button>
        </div>
      </div>

      {loading && !hasPermissions ?
        <div style={{ marginBottom: 16 }}>
          <TableSkeleton rows={8} columns={6} />
        </div> :
        null}

      {loading && hasPermissions ?
        <div className="permission-loading">Loading permissions...</div> :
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

          <button
            type="button"
            className="sidebar-status-retry"
            onClick={handleRefresh}
            disabled={
              isBusy || (
                permissionMode === "user" ? !initialEmployeeId : !currentRoleName)
            }>

            Retry
          </button>
        </div> :
        null}

      {roleEffectiveSuite === "Logistics" && !isLogisticsEnabled ? (
        <div
          className="sidebar-status-panel"
          style={{ marginBottom: 16, borderColor: "#f59e0b", background: "rgba(245, 158, 11, 0.08)" }}>
          <div className="sidebar-status-copy">
            <div>
              <div className="sidebar-status-title">Logistics Suite Disabled for Tenant</div>
              <div className="sidebar-status-text">
                Logistics modules are currently disabled by SuperAdmin for this organization. Shared modules remain configurable below.
              </div>
            </div>
          </div>
        </div>
      ) : null}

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

      {hasPermissions ?
        groupedSections.map((section) => (
          <div key={section.suiteKey} className="permission-group permission-suite-section">
            <div className="group-header permission-group-header-row">
              <span>{section.label.toUpperCase()}</span>
              <span className={`permission-suite-badge ${section.badgeClass}`}>
                {section.rows.length} {section.rows.length === 1 ? "Module" : "Modules"}
              </span>
            </div>

            <div className="permission-matrix-wrap" aria-busy={isBusy}>
              <table className={`permission-matrix ${displayedActions.length > 4 ? "has-extended" : ""}`}>
                <colgroup>
                  <col className="permission-col-module" />
                  {displayedActions.map((action) => (
                    <col key={action.key} className="permission-col-action" />
                  ))}
                  <col className="permission-col-access" />
                </colgroup>
                <thead>
                  <tr>
                    <th scope="col" className="permission-module-col">Module</th>
                    {displayedActions.map((action) =>
                      <th key={action.key} scope="col" className="permission-action-col">{action.label}</th>
                    )}
                    <th scope="col" className="permission-access-col">Full Access</th>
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
                            actions={ACTIONS}
                            isBusy={isBusy}
                            onPermissionChange={handlePermissionChange}
                            onGroupPermissionChange={handleGroupPermissionChange}
                            resolveModuleId={(permission) =>
                              normalizeId(permission.moduleId ?? permission.ModuleId ?? "")
                            }
                          />
                        );
                      }

                      const { permission } = entry;
                      const moduleKey =
                        normalizeId(permission.moduleId ?? permission.ModuleId ?? "") ||
                        permission.moduleName ||
                        rowIndex;

                      return (
                        <tr key={moduleKey}>
                          <td className="permission-module-col">
                            <div className="permission-module-meta">
                              <span>{permission.moduleName}</span>
                              {permission.category ? (
                                <span className="permission-module-category">{permission.category}</span>
                              ) : null}
                            </div>
                          </td>
                          {displayedActions.map((action) =>
                            <td key={action.key} className="permission-action-col">
                              <input
                                type="checkbox"
                                className="permission-checkbox"
                                checked={Boolean(permission[action.key])}
                                disabled={isBusy}
                                onChange={(event) =>
                                  handlePermissionChange(
                                    permission.moduleId ?? permission.ModuleId,
                                    action.key,
                                    event.target.checked
                                  )
                                }
                                aria-label={`${permission.moduleName} ${action.label}`} />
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
                                    permission.moduleId ?? permission.ModuleId,
                                    "canAccess",
                                    event.target.checked
                                  )
                                }
                                aria-label={`${permission.moduleName} Full Access`} />
                              <span className="permission-slider" aria-hidden="true" />
                            </label>
                          </td>
                        </tr>
                      );
                    })}
                </tbody>
              </table>
            </div>
          </div>
        )) :
        <div className="permission-group">
          <div className="group-header">MODULES</div>

          <div className="permission-matrix-wrap" aria-busy={isBusy}>
            {loading && !hasPermissions ? null :
              <table className="permission-matrix">
                <colgroup>
                  <col className="permission-col-module" />
                  {displayedActions.map((action) => (
                    <col key={action.key} className="permission-col-action" />
                  ))}
                  <col className="permission-col-access" />
                </colgroup>
                <thead>
                  <tr>
                    <th scope="col" className="permission-module-col">Module</th>
                    {displayedActions.map((action) =>
                      <th key={action.key} scope="col" className="permission-action-col">{action.label}</th>
                    )}
                    <th scope="col" className="permission-access-col">Full Access</th>
                  </tr>
                </thead>
                <tbody>
                  {error ?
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
                        No modules were returned for this suite filter.
                      </td>
                    </tr>}
                </tbody>
              </table>
            }
          </div>
        </div>}
    </div>);

}

export default ScreenPermissions;
