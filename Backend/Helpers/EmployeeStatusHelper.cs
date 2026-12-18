using EmployeeManagementSystem.Models;
using System;

namespace EmployeeManagementSystem.Helpers
{
    /// <summary>
    /// Centralizes employee status normalization and InactiveDate lifecycle transitions.
    /// </summary>
    public static class EmployeeStatusHelper
    {
        public static bool IsInactiveStatus(string? status)
        {
            return string.Equals(status?.Trim(), "Inactive", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Updates <see cref="Employee.Status"/> and manages <see cref="Employee.InactiveDate"/>:
        /// - Transitioning into Inactive sets InactiveDate to backend UTC now.
        /// - Repeated deactivation preserves the existing InactiveDate (or null for legacy records).
        /// - Reactivating / transitioning to any non-Inactive status clears InactiveDate.
        /// </summary>
        public static void ApplyStatus(Employee employee, string? newStatus, DateTime? currentUtcNow = null)
        {
            if (employee == null)
                throw new ArgumentNullException(nameof(employee));

            bool wasInactive = IsInactiveStatus(employee.Status);
            string normalizedStatus = string.IsNullOrWhiteSpace(newStatus)
                ? string.Empty
                : newStatus.Trim();
            bool isNowInactive = IsInactiveStatus(normalizedStatus);

            employee.Status = normalizedStatus;

            if (!wasInactive && isNowInactive)
            {
                employee.InactiveDate = currentUtcNow ?? DateTime.UtcNow;
            }
            else if (wasInactive && isNowInactive)
            {
                // Repeated deactivation must not overwrite the original InactiveDate
                // or fabricate a date for legacy inactive records.
            }
            else
            {
                // Active or any non-Inactive status does not have a current inactive date.
                employee.InactiveDate = null;
            }
        }

        public static DateTime? GetEffectiveInactiveDate(Employee employee)
        {
            if (employee == null)
                return null;

            return IsInactiveStatus(employee.Status) ? employee.InactiveDate : null;
        }
    }
}
