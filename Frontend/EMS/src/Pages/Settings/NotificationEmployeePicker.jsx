import React, { useMemo, useState } from "react";
import { SettingsBanner } from "./SettingsShared";

function NotificationEmployeePicker({
  employees = [],
  selectedEmployeeIds = [],
  onChange,
  loading = false,
  error = "",
  disabled = false,
}) {
  const [search, setSearch] = useState("");
  const selectedIds = Array.isArray(selectedEmployeeIds) ?
    selectedEmployeeIds.map((employeeId) => String(employeeId)) :
    [];

  const visibleEmployees = useMemo(() => {
    const query = search.trim().toLowerCase();

    return employees.filter((employee) =>
      [
        employee.name,
        employee.employeeId,
        employee.email,
        employee.roleName,
        employee.department,
      ]
        .join(" ")
        .toLowerCase()
        .includes(query)
    );
  }, [employees, search]);

  const allEmployeeIds = new Set(
    employees.map((employee) => employee.employeeId)
  );
  const unavailableSelections = selectedIds
    .filter((employeeId) => !allEmployeeIds.has(employeeId))
    .filter((employeeId) =>
      employeeId.toLowerCase().includes(search.trim().toLowerCase())
    )
    .map((employeeId) => ({
      employeeId,
      name: `Employee ${employeeId}`,
      unavailable: true,
    }));

  const toggleEmployee = (employeeId, checked) => {
    const nextSelection = new Set(selectedIds);

    if (checked) {
      nextSelection.add(employeeId);
    } else {
      nextSelection.delete(employeeId);
    }

    onChange(Array.from(nextSelection));
  };

  const isDisabled = disabled || loading || Boolean(error);
  const employeeRows = [...unavailableSelections, ...visibleEmployees];

  return (
    <div className="settings-employee-picker">
      <div className="settings-employee-picker-controls">
        <input
          type="search"
          className="settings-input settings-employee-search"
          value={search}
          onChange={(event) => setSearch(event.target.value)}
          placeholder="Search by name, ID, email, role, or department"
          aria-label="Search active employees"
          disabled={isDisabled}
        />
        <button
          type="button"
          className="app-button-secondary settings-employee-clear"
          onClick={() => onChange([])}
          disabled={disabled || loading || selectedIds.length === 0}
        >
          Clear employee selection
        </button>
      </div>

      <p className="settings-employee-mode">
        {selectedIds.length > 0
          ? `${selectedIds.length} employee(s) selected. Notifications go only to selected active employees.`
          : "No employees selected. Notifications use the configured roles and Leave Management permission filtering."}
      </p>

      {loading && (
        <p className="settings-role-status" role="status">
          Loading active employees...
        </p>
      )}

      {error && (
        <SettingsBanner
          title="Employees not loaded"
          message={error}
          tone="error"
        />
      )}

      {!loading && !error && employeeRows.length === 0 && (
        <p className="settings-role-status">
          {employees.length === 0
            ? "No active employees are available."
            : "No employees match this search."}
        </p>
      )}

      {employeeRows.length > 0 && (
        <div
          className="settings-employee-list"
          role="group"
          aria-label="Employee results"
        >
          {employeeRows.map((employee) => (
            <label
              className="settings-employee-option"
              key={employee.employeeId}
            >
              <input
                type="checkbox"
                checked={selectedIds.includes(employee.employeeId)}
                onChange={(event) =>
                  toggleEmployee(employee.employeeId, event.target.checked)
                }
                disabled={isDisabled}
              />
              <span className="settings-employee-option-copy">
                <strong>
                  {employee.name || `Employee ${employee.employeeId}`}
                  <small>ID: {employee.employeeId}</small>
                </strong>
                <span>
                  {[employee.email, employee.roleName, employee.department]
                    .filter(Boolean)
                    .join(" · ") ||
                    (employee.unavailable
                      ? "Not in the current active employee list"
                      : "")}
                </span>
              </span>
            </label>
          ))}
        </div>
      )}
    </div>
  );
}

export default NotificationEmployeePicker;
