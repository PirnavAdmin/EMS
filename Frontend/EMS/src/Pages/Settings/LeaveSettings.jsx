import React, { useEffect, useMemo, useState } from "react";
import { toastError, toastSuccess } from "@/components/common/Toast/toastService";
import { getRoles } from "../../services/roleService";
import {
  fetchNotificationEmployees,
  fetchWfhSettings,
  getSettingsErrorMessage,
  saveWfhSettings,
} from "../../services/settingsService";
import { extractCollection } from "../../utils/collections";
import NotificationEmployeePicker from "./NotificationEmployeePicker";
import {
  SettingsBanner,
  SettingsCard,
  SettingsField,
} from "./SettingsShared";
import { formatSettingsTimestamp } from "./settingsHelpers";

const EXCLUDED_NOTIFICATION_ROLES = new Set(["it", "employee"]);

const isSelectableNotificationRole = (roleName) =>
  !EXCLUDED_NOTIFICATION_ROLES.has(String(roleName || "").trim().toLowerCase());

const parseRoleNames = (value) =>
  String(value || "")
    .split(",")
    .map((roleName) => roleName.trim())
    .filter((roleName) => roleName && isSelectableNotificationRole(roleName));

const filterEmployeesForRoles = (employees, roleNames) => {
  const selectedRoleNames = new Set(
    roleNames.map((roleName) => roleName.trim().toLowerCase())
  );

  return employees.filter((employee) =>
    selectedRoleNames.has(String(employee.roleName || "").trim().toLowerCase())
  );
};

const getRoleSelectionOptions = (availableRoles, configuredRoleNames) => [
  ...availableRoles,
  ...configuredRoleNames
    .filter(
      (configuredRole) =>
        !availableRoles.some(
          (role) =>
            role.roleName.toLowerCase() === configuredRole.toLowerCase()
        )
    )
    .map((roleName) => ({ roleName, isActive: false, unavailable: true })),
];

function LeaveSettings({
  values,
  errors,
  onChange,
  lastUpdated,
  loadError,
  loading = false,
  disabled = false,
}) {
  const timestamp = formatSettingsTimestamp(lastUpdated);
  const [roles, setRoles] = useState([]);
  const [rolesLoading, setRolesLoading] = useState(true);
  const [rolesError, setRolesError] = useState("");
  const [employees, setEmployees] = useState([]);
  const [employeesLoading, setEmployeesLoading] = useState(true);
  const [employeesError, setEmployeesError] = useState("");
  const [wfhRoles, setWfhRoles] = useState("");
  const [initialWfhRoles, setInitialWfhRoles] = useState("");
  const [selectedWfhEmployeeIds, setSelectedWfhEmployeeIds] = useState([]);
  const [initialWfhSelectedEmployeeIds, setInitialWfhSelectedEmployeeIds] =
    useState([]);
  const [wfhLastUpdated, setWfhLastUpdated] = useState("");
  const [wfhLoading, setWfhLoading] = useState(true);
  const [wfhSaving, setWfhSaving] = useState(false);
  const [wfhLoadError, setWfhLoadError] = useState("");
  const [wfhSaveError, setWfhSaveError] = useState("");

  useEffect(() => {
    let isMounted = true;

    const loadRoles = async () => {
      setRolesLoading(true);
      setRolesError("");

      try {
        const response = await getRoles();
        const availableRoles = extractCollection(response?.data)
          .map((role) => {
            const activeValue =
              role.isActive ??
              role.IsActive ??
              role.active ??
              role.Active;

            return {
              roleName: String(
                role.name ??
                  role.Name ??
                  role.roleName ??
                  role.RoleName ??
                  ""
              ).trim(),
              isActive:
                activeValue === true ||
                activeValue === 1 ||
                String(activeValue).toLowerCase() === "true",
            };
          })
          .filter(
            (role) =>
              role.roleName && isSelectableNotificationRole(role.roleName)
          );

        if (isMounted) {
          setRoles(availableRoles);
        }
      } catch (error) {
        if (isMounted) {
          setRolesError(
            String(
              error?.response?.data?.message ||
                error?.response?.data?.error ||
                error?.message ||
                "Could not load roles."
            )
          );
        }
      } finally {
        if (isMounted) {
          setRolesLoading(false);
        }
      }
    };

    loadRoles();

    return () => {
      isMounted = false;
    };
  }, []);

  useEffect(() => {
    let isMounted = true;

    const loadEmployees = async () => {
      setEmployeesLoading(true);
      setEmployeesError("");

      try {
        const availableEmployees = await fetchNotificationEmployees();

        if (isMounted) {
          setEmployees(availableEmployees);
        }
      } catch (error) {
        if (isMounted) {
          setEmployeesError(
            getSettingsErrorMessage(
              error,
              "Could not load active employees."
            )
          );
        }
      } finally {
        if (isMounted) {
          setEmployeesLoading(false);
        }
      }
    };

    loadEmployees();

    return () => {
      isMounted = false;
    };
  }, []);

  useEffect(() => {
    let isMounted = true;

    const loadWfhSettings = async () => {
      setWfhLoading(true);
      setWfhLoadError("");

      try {
        const result = await fetchWfhSettings();
        const savedRoles = result.values.wfhApprovalRoles;

        if (isMounted) {
          setWfhRoles(savedRoles);
          setInitialWfhRoles(savedRoles);
          setSelectedWfhEmployeeIds(result.values.selectedEmployeeIds);
          setInitialWfhSelectedEmployeeIds([
            ...result.values.selectedEmployeeIds,
          ]);
          setWfhLastUpdated(result.lastUpdated);
        }
      } catch (error) {
        if (isMounted) {
          setWfhLoadError(
            getSettingsErrorMessage(
              error,
              "Could not load WFH notification roles."
            )
          );
        }
      } finally {
        if (isMounted) {
          setWfhLoading(false);
        }
      }
    };

    loadWfhSettings();

    return () => {
      isMounted = false;
    };
  }, []);

  const selectedLeaveRoles = useMemo(
    () => parseRoleNames(values?.approvalRoles),
    [values?.approvalRoles]
  );
  const selectedWfhRoles = useMemo(
    () => parseRoleNames(wfhRoles),
    [wfhRoles]
  );
  const selectedLeaveEmployeeIds = useMemo(
    () =>
      Array.isArray(values?.selectedEmployeeIds)
        ? values.selectedEmployeeIds
        : [],
    [values?.selectedEmployeeIds]
  );
  const leaveRoleKey = selectedLeaveRoles
    .map((roleName) => roleName.toLowerCase())
    .join("|");
  const wfhRoleKey = selectedWfhRoles
    .map((roleName) => roleName.toLowerCase())
    .join("|");
  const leaveEmployees = useMemo(
    () => filterEmployeesForRoles(employees, selectedLeaveRoles),
    [employees, selectedLeaveRoles]
  );
  const wfhEmployees = useMemo(
    () => filterEmployeesForRoles(employees, selectedWfhRoles),
    [employees, selectedWfhRoles]
  );
  const selectionRoles = getRoleSelectionOptions(roles, selectedLeaveRoles);
  const wfhSelectionRoles = getRoleSelectionOptions(roles, selectedWfhRoles);

  useEffect(() => {
    let nextEmployeeIds = selectedLeaveEmployeeIds;

    if (!leaveRoleKey) {
      nextEmployeeIds = [];
    } else if (!employeesLoading && !employeesError) {
      const eligibleEmployeeIds = new Set(
        leaveEmployees.map((employee) => employee.employeeId)
      );
      nextEmployeeIds = selectedLeaveEmployeeIds.filter((employeeId) =>
        eligibleEmployeeIds.has(String(employeeId))
      );
    } else {
      return;
    }

    if (
      JSON.stringify(nextEmployeeIds) !==
      JSON.stringify(selectedLeaveEmployeeIds)
    ) {
      onChange({
        target: {
          name: "selectedEmployeeIds",
          type: "text",
          value: nextEmployeeIds,
        },
      });
    }
  }, [
    leaveRoleKey,
    selectedLeaveEmployeeIds,
    leaveEmployees,
    employeesLoading,
    employeesError,
    onChange,
  ]);

  useEffect(() => {
    let nextEmployeeIds = selectedWfhEmployeeIds;

    if (!wfhRoleKey) {
      nextEmployeeIds = [];
    } else if (!employeesLoading && !employeesError) {
      const eligibleEmployeeIds = new Set(
        wfhEmployees.map((employee) => employee.employeeId)
      );
      nextEmployeeIds = selectedWfhEmployeeIds.filter((employeeId) =>
        eligibleEmployeeIds.has(String(employeeId))
      );
    } else {
      return;
    }

    if (
      JSON.stringify(nextEmployeeIds) !==
      JSON.stringify(selectedWfhEmployeeIds)
    ) {
      setSelectedWfhEmployeeIds(nextEmployeeIds);
      setWfhSaveError("");
    }
  }, [
    wfhRoleKey,
    selectedWfhEmployeeIds,
    wfhEmployees,
    employeesLoading,
    employeesError,
  ]);

  const handleRoleChange = (event, roleName) => {
    const selected = new Map(
      selectedLeaveRoles.map((configuredRole) => [
        configuredRole.toLowerCase(),
        configuredRole,
      ])
    );
    const normalizedRoleName = roleName.toLowerCase();

    if (event.target.checked) {
      selected.set(normalizedRoleName, roleName);
    } else {
      selected.delete(normalizedRoleName);
    }

    onChange({
      target: {
        name: "approvalRoles",
        type: "text",
        value: Array.from(selected.values()).join(", "),
      },
    });
  };

  const handleLeaveEmployeeSelection = (selectedEmployeeIds) => {
    onChange({
      target: {
        name: "selectedEmployeeIds",
        type: "text",
        value: selectedEmployeeIds,
      },
    });
  };

  const handleWfhEmployeeSelection = (selectedEmployeeIds) => {
    setSelectedWfhEmployeeIds(selectedEmployeeIds);
    setWfhSaveError("");
  };

  const handleWfhRoleChange = (event, roleName) => {
    const selected = new Map(
      selectedWfhRoles.map((configuredRole) => [
        configuredRole.toLowerCase(),
        configuredRole,
      ])
    );
    const normalizedRoleName = roleName.toLowerCase();

    if (event.target.checked) {
      selected.set(normalizedRoleName, roleName);
    } else {
      selected.delete(normalizedRoleName);
    }

    setWfhRoles(Array.from(selected.values()).join(", "));
    setWfhSaveError("");
  };

  const handleSaveWfhSettings = async () => {
    setWfhSaving(true);
    setWfhSaveError("");

    try {
      const result = await saveWfhSettings({
        approvalRoles: selectedWfhRoles.join(","),
        selectedEmployeeIds: selectedWfhEmployeeIds,
      });

      setWfhRoles(selectedWfhRoles.join(", "));
      setInitialWfhRoles(selectedWfhRoles.join(", "));
      setInitialWfhSelectedEmployeeIds([...selectedWfhEmployeeIds]);
      setWfhLastUpdated(result.lastUpdated);
      toastSuccess("WFH notification settings saved successfully.");
    } catch (error) {
      const message = getSettingsErrorMessage(
        error,
        "Unable to save WFH notification roles."
      );

      setWfhSaveError(message);
      toastError(message);
    } finally {
      setWfhSaving(false);
    }
  };

  return (
    <div className="settings-tab-panel">
      {loadError && (
        <SettingsBanner
          title="Leave settings not loaded"
          message={loadError}
          tone="error"
        />
      )}

      {loading && !loadError && (
        <SettingsBanner
          title="Loading leave settings"
          message="Fetching the latest leave configuration from the backend."
          tone="info"
        />
      )}

      <SettingsCard
        title="Leave Settings"
        description="Configure Leave notification roles, approval routing, notice periods, and attachment rules."
        meta={
          timestamp ? (
            <span className="settings-last-updated">
              Last updated {timestamp}
            </span>
          ) : null
        }
      >
        <div className="settings-form-grid settings-grid settings-grid-2">
          <SettingsField
            label="Leave Notification Roles"
            hint="When no employees are selected below, the backend filters these roles by effective Leave Management access."
            error={errors?.approvalRoles}
            className="settings-field--full"
          >
            {rolesLoading && (
              <p className="settings-role-status" role="status">
                Loading available roles...
              </p>
            )}

            {rolesError && (
              <SettingsBanner
                title="Roles not loaded"
                message={rolesError}
                tone="error"
              />
            )}

            {!rolesLoading && !rolesError && selectionRoles.length === 0 && (
              <p className="settings-role-status">
                No roles are available to configure.
              </p>
            )}

            {selectionRoles.length > 0 && (
              <div className="settings-role-list">
                {selectionRoles.map((role) => {
                  const checked = selectedLeaveRoles.some(
                    (configuredRole) =>
                      configuredRole.toLowerCase() ===
                      role.roleName.toLowerCase()
                  );

                  return (
                    <label
                      className="settings-role-option"
                      key={role.roleName.toLowerCase()}
                    >
                      <input
                        type="checkbox"
                        checked={checked}
                        onChange={(event) =>
                          handleRoleChange(event, role.roleName)
                        }
                        disabled={
                          disabled ||
                          rolesLoading ||
                          Boolean(rolesError) ||
                          employeesLoading ||
                          Boolean(employeesError)
                        }
                      />
                      <span>{role.roleName}</span>
                      {!role.isActive && (
                        <small>
                          {role.unavailable
                            ? "Not in the current role list"
                            : "Inactive"}
                        </small>
                      )}
                    </label>
                  );
                })}
              </div>
            )}
          </SettingsField>

          <SettingsField
            label="Leave Notification Employees"
            hint="When selected, notifications go only to these active employees. Clear the selection to use roles and permission filtering."
            className="settings-field--full"
          >
            {selectedLeaveRoles.length === 0 ? (
              <p className="settings-role-status">
                Select at least one Leave role above to view and pick employees.
              </p>
            ) : (
              <NotificationEmployeePicker
                employees={leaveEmployees}
                selectedEmployeeIds={selectedLeaveEmployeeIds}
                onChange={handleLeaveEmployeeSelection}
                loading={employeesLoading}
                error={employeesError}
                disabled={disabled}
              />
            )}
          </SettingsField>

          <SettingsField
            label="External Emails"
            required
            error={errors?.externalEmails}
            className="settings-field--full"
          >
            <textarea
              className="settings-textarea"
              name="externalEmails"
              value={values?.externalEmails || ""}
              onChange={onChange}
              disabled={disabled}
              rows={4}
              placeholder="leave-approvals@company.com, manager@company.com"
              aria-invalid={Boolean(errors?.externalEmails)}
            />
          </SettingsField>

          <SettingsField
            label="Cc Emails"
            required
            error={errors?.ccEmails}
            className="settings-field--full"
          >
            <textarea
              className="settings-textarea"
              name="ccEmails"
              value={values?.ccEmails || ""}
              onChange={onChange}
              disabled={disabled}
              rows={4}
              placeholder="hr@company.com, admin@company.com"
              aria-invalid={Boolean(errors?.ccEmails)}
            />
          </SettingsField>

          <SettingsField
            label="Allow Half Day"
            error={errors?.allowHalfDay}
            className="settings-field--toggle"
          >
            <label className="settings-switch" aria-disabled={disabled}>
              <input
                type="checkbox"
                name="allowHalfDay"
                checked={Boolean(values?.allowHalfDay)}
                onChange={onChange}
                disabled={disabled}
              />
              <span className="settings-switch-track" aria-hidden="true">
                <span className="settings-switch-thumb" />
              </span>
              <span className="settings-switch-copy">
                {values?.allowHalfDay ? "Enabled" : "Disabled"}
              </span>
            </label>
          </SettingsField>

          <SettingsField
            label="Max Leave Days"
            required
            error={errors?.maxLeaveDays}
          >
            <input
              className="settings-input"
              type="number"
              name="maxLeaveDays"
              value={values?.maxLeaveDays || ""}
              onChange={onChange}
              disabled={disabled}
              min="0"
              step="1"
              inputMode="numeric"
              placeholder="12"
              aria-invalid={Boolean(errors?.maxLeaveDays)}
            />
          </SettingsField>

          <SettingsField
            label="Advance Notice Days"
            required
            error={errors?.advanceNoticeDays}
          >
            <input
              className="settings-input"
              type="number"
              name="advanceNoticeDays"
              value={values?.advanceNoticeDays || ""}
              onChange={onChange}
              disabled={disabled}
              min="0"
              step="1"
              inputMode="numeric"
              placeholder="3"
              aria-invalid={Boolean(errors?.advanceNoticeDays)}
            />
          </SettingsField>

          <SettingsField
            label="Attachment Required"
            error={errors?.attachmentRequired}
            className="settings-field--toggle"
          >
            <label className="settings-switch" aria-disabled={disabled}>
              <input
                type="checkbox"
                name="attachmentRequired"
                checked={Boolean(values?.attachmentRequired)}
                onChange={onChange}
                disabled={disabled}
              />
              <span className="settings-switch-track" aria-hidden="true">
                <span className="settings-switch-thumb" />
              </span>
              <span className="settings-switch-copy">
                {values?.attachmentRequired ? "Required" : "Optional"}
              </span>
            </label>
          </SettingsField>
        </div>
      </SettingsCard>

      <SettingsCard
        title="Work From Home (WFH)"
        description="Configure which roles receive WFH notification emails."
        meta={
          formatSettingsTimestamp(wfhLastUpdated) ? (
            <span className="settings-last-updated">
              Last updated {formatSettingsTimestamp(wfhLastUpdated)}
            </span>
          ) : null
        }
      >
        {wfhLoadError && (
          <SettingsBanner
            title="WFH settings not loaded"
            message={wfhLoadError}
            tone="error"
          />
        )}

        {wfhLoading && !wfhLoadError && (
          <SettingsBanner
            title="Loading WFH settings"
            message="Fetching the latest WFH notification roles."
            tone="info"
          />
        )}

        {wfhSaveError && (
          <SettingsBanner
            title="WFH settings not saved"
            message={wfhSaveError}
            tone="error"
          />
        )}

        <SettingsField
          label="WFH Notification Roles"
          hint="When no employees are selected below, the backend filters these roles by effective Leave Management access."
          className="settings-field--full"
        >
          {rolesLoading && (
            <p className="settings-role-status" role="status">
              Loading available roles...
            </p>
          )}

          {!rolesLoading && !rolesError && wfhSelectionRoles.length === 0 && (
            <p className="settings-role-status">
              No roles are available to configure.
            </p>
          )}

          {wfhSelectionRoles.length > 0 && (
            <div className="settings-role-list">
              {wfhSelectionRoles.map((role) => {
                const checked = selectedWfhRoles.some(
                  (configuredRole) =>
                    configuredRole.toLowerCase() ===
                    role.roleName.toLowerCase()
                );

                return (
                  <label
                    className="settings-role-option"
                    key={role.roleName.toLowerCase()}
                  >
                    <input
                      type="checkbox"
                      checked={checked}
                      onChange={(event) =>
                        handleWfhRoleChange(event, role.roleName)
                      }
                      disabled={
                        disabled ||
                        wfhLoading ||
                        wfhSaving ||
                        Boolean(wfhLoadError) ||
                        rolesLoading ||
                        Boolean(rolesError) ||
                        employeesLoading ||
                        Boolean(employeesError)
                      }
                    />
                    <span>{role.roleName}</span>
                    {!role.isActive && (
                      <small>
                        {role.unavailable
                          ? "Not in the current role list"
                          : "Inactive"}
                      </small>
                    )}
                  </label>
                );
              })}
            </div>
          )}
        </SettingsField>

        <SettingsField
          label="WFH Notification Employees"
          hint="When selected, notifications go only to these active employees. Clear the selection to use roles and permission filtering."
          className="settings-field--full"
        >
          {selectedWfhRoles.length === 0 ? (
            <p className="settings-role-status">
              Select at least one WFH role above to view and pick employees.
            </p>
          ) : (
            <NotificationEmployeePicker
              employees={wfhEmployees}
              selectedEmployeeIds={selectedWfhEmployeeIds}
              onChange={handleWfhEmployeeSelection}
              loading={employeesLoading}
              error={employeesError}
              disabled={
                disabled ||
                wfhLoading ||
                wfhSaving ||
                Boolean(wfhLoadError)
              }
            />
          )}
        </SettingsField>

        {rolesError && (
          <SettingsBanner
            title="Roles not loaded"
            message={rolesError}
            tone="error"
          />
        )}

        <div className="settings-footer-actions wfh-settings-actions">
          <button
            type="button"
            className="app-button-primary settings-save-btn"
            onClick={handleSaveWfhSettings}
            disabled={
              wfhLoading ||
              wfhSaving ||
              Boolean(wfhLoadError) ||
              rolesLoading ||
              Boolean(rolesError) ||
              employeesLoading ||
              (wfhRoles === initialWfhRoles &&
                JSON.stringify(selectedWfhEmployeeIds) ===
                  JSON.stringify(initialWfhSelectedEmployeeIds))
            }
          >
            {wfhSaving ? "Saving..." : "Save WFH Settings"}
          </button>
        </div>
      </SettingsCard>
    </div>
  );
}

export default LeaveSettings;
