import React from "react";
import { RotateCcw, Search } from "lucide-react";

const REGISTRATION_STATUS_OPTIONS = [
  "All",
  "Registered",
  "Not Registered",
  "Needs Re-registration",
];

function FaceIdentityFilters({
  filters,
  departments = [],
  onFilterChange,
  onClearFilters,
  disabled = false,
}) {
  const hasActiveFilters = Boolean(
    filters.employeeId ||
      filters.employeeName ||
      filters.department ||
      (filters.status && filters.status !== "All")
  );

  return (
    <section className="fi-filters-card" aria-label="Face identity search and filters">
      <div className="fi-filters-grid">
        <div className="fi-filter-field">
          <label htmlFor="fi-search-emp-id">Employee ID</label>
          <div className="fi-input-wrap">
            <Search className="fi-input-icon" size={15} aria-hidden="true" />
            <input
              id="fi-search-emp-id"
              type="text"
              className="fi-input has-icon"
              placeholder="Search Employee ID..."
              value={filters.employeeId}
              onChange={(e) => onFilterChange("employeeId", e.target.value)}
            />
          </div>
        </div>

        <div className="fi-filter-field">
          <label htmlFor="fi-search-emp-name">Employee Name</label>
          <div className="fi-input-wrap">
            <Search className="fi-input-icon" size={15} aria-hidden="true" />
            <input
              id="fi-search-emp-name"
              type="text"
              className="fi-input has-icon"
              placeholder="Search Employee Name..."
              value={filters.employeeName}
              onChange={(e) => onFilterChange("employeeName", e.target.value)}
            />
          </div>
        </div>

        <div className="fi-filter-field">
          <label htmlFor="fi-filter-department">Department</label>
          <select
            id="fi-filter-department"
            className="fi-select"
            value={filters.department}
            onChange={(e) => onFilterChange("department", e.target.value)}
            disabled={disabled}
          >
            <option value="">All Departments</option>
            {departments.map((dept) => (
              <option key={dept} value={dept}>
                {dept}
              </option>
            ))}
          </select>
        </div>

        <div className="fi-filter-field">
          <label htmlFor="fi-filter-status">Registration Status</label>
          <select
            id="fi-filter-status"
            className="fi-select"
            value={filters.status}
            onChange={(e) => onFilterChange("status", e.target.value)}
            disabled={disabled}
          >
            {REGISTRATION_STATUS_OPTIONS.map((statusOption) => (
              <option key={statusOption} value={statusOption}>
                {statusOption}
              </option>
            ))}
          </select>
        </div>

        <div>
          <button
            type="button"
            className="fi-btn"
            onClick={onClearFilters}
            disabled={disabled || !hasActiveFilters}
          >
            <RotateCcw size={15} aria-hidden="true" />
            Clear Filters
          </button>
        </div>
      </div>
    </section>
  );
}

export default FaceIdentityFilters;
