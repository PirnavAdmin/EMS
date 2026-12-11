import React from "react";
import FaceRegistration from "../Attendance/FaceRegistration";

function FaceReRegistrationModal({
  employee,
  isReRegistration = true,
  reason = "",
  onSuccess,
  onClose,
}) {
  if (!employee?.employeeId) {
    return null;
  }

  return (
    <FaceRegistration
      isReRegistration={isReRegistration}
      targetEmployee={{
        employeeId: employee.employeeId,
        employeeName: employee.employeeName,
      }}
      reason={
        reason ||
        (isReRegistration
          ? "Re-registered via Face Identity Management"
          : "Registered via Face Identity Management")
      }
      onSuccess={onSuccess}
      onCancel={onClose}
    />
  );
}

export default FaceReRegistrationModal;
