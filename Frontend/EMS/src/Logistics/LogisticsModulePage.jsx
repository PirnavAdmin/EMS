import React, { useMemo } from "react";
import { FaTruck } from "react-icons/fa";
import { usePermissionScope } from "../context/usePermissionScope";
import { useTenantFeatures } from "../context/TenantFeatureContext";
import { isSuperAdmin } from "../utils/authorization";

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
  { key: "canDownload", label: "Download" }
];

function LogisticsModulePage({
  moduleId,
  moduleName,
  description = "Suite-isolated Logistics workspace ready for operations."
}) {
  const { allowedModules = [] } = usePermissionScope();
  const { isLogisticsEnabled } = useTenantFeatures();

  const permissionRecord = useMemo(() => {
    if (isSuperAdmin()) {
      return ACTION_BADGES.reduce(
        (acc, action) => {
          acc[action.key] = true;
          return acc;
        },
        { moduleId, moduleName, suite: "Logistics", canAccess: true }
      );
    }

    return (
      allowedModules.find(
        (item) =>
          Number(item?.moduleId ?? item?.ModuleId ?? 0) === Number(moduleId) ||
          String(item?.moduleName ?? item?.ModuleName ?? "")
            .trim()
            .toLowerCase() === String(moduleName ?? "").trim().toLowerCase()
      ) || null
    );
  }, [allowedModules, moduleId, moduleName]);

  const grantedActions = useMemo(
    () =>
      ACTION_BADGES.filter((action) => Boolean(permissionRecord?.[action.key])).map(
        (action) => action.label
      ),
    [permissionRecord]
  );

  return (
    <div style={{ padding: "24px", maxWidth: "960px", margin: "0 auto" }}>
      <div
        style={{
          background: "var(--bg-card, #ffffff)",
          border: "1px solid var(--border-soft, #e2e8f0)",
          borderRadius: "14px",
          padding: "28px",
          boxShadow: "0 4px 16px rgba(15, 23, 42, 0.04)"
        }}
      >
        <div style={{ display: "flex", alignItems: "center", gap: "14px", marginBottom: "14px" }}>
          <div
            style={{
              width: "44px",
              height: "44px",
              borderRadius: "12px",
              display: "inline-flex",
              alignItems: "center",
              justifyContent: "center",
              background: "rgba(217, 119, 6, 0.14)",
              color: "#b45309",
              fontSize: "20px"
            }}
          >
            <FaTruck />
          </div>
          <div>
            <div style={{ fontSize: "12px", fontWeight: 700, color: "#b45309", textTransform: "uppercase" }}>
              Logistics Suite · Module #{moduleId}
            </div>
            <h2 style={{ margin: "2px 0 0", fontSize: "22px", color: "var(--text-strong, #0f172a)" }}>
              {permissionRecord?.moduleName || moduleName}
            </h2>
          </div>
        </div>

        <p style={{ margin: "0 0 18px", color: "var(--text-body, #475569)", lineHeight: 1.55 }}>
          {description}
        </p>

        <div
          style={{
            display: "flex",
            flexWrap: "wrap",
            gap: "12px",
            marginBottom: "16px",
            fontSize: "13px",
            color: "var(--text-secondary, #64748b)"
          }}
        >
          <span>
            Tenant Feature Status:{" "}
            <strong style={{ color: isLogisticsEnabled || isSuperAdmin() ? "#047857" : "#b91c1c" }}>
              {isLogisticsEnabled || isSuperAdmin() ? "Enabled" : "Disabled"}
            </strong>
          </span>
          {permissionRecord?.category ? (
            <span>
              Category: <strong>{permissionRecord.category}</strong>
            </span>
          ) : null}
        </div>

        <div>
          <div style={{ fontSize: "13px", fontWeight: 700, marginBottom: "8px", color: "var(--text-strong, #0f172a)" }}>
            Granted Actions for Current Role
          </div>
          {grantedActions.length > 0 ? (
            <div style={{ display: "flex", flexWrap: "wrap", gap: "8px" }}>
              {grantedActions.map((label) => (
                <span
                  key={label}
                  style={{
                    padding: "4px 10px",
                    borderRadius: "999px",
                    fontSize: "12px",
                    fontWeight: 700,
                    background: "rgba(37, 99, 235, 0.1)",
                    color: "#1d4ed8"
                  }}
                >
                  {label}
                </span>
              ))}
            </div>
          ) : (
            <div style={{ fontSize: "13px", color: "var(--text-secondary, #64748b)" }}>
              View access enabled for this workspace.
            </div>
          )}
        </div>
      </div>
    </div>
  );
}

export default LogisticsModulePage;
