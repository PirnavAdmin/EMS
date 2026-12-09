import React, { useEffect, useMemo, useState } from "react";
import { TriangleAlert, X } from "lucide-react";
import { FaCloudUploadAlt } from "react-icons/fa";
import "./EmployeeList.css";
import { useNavigate } from "react-router-dom";
import { API_ENDPOINTS } from "../api/endpoints";
import BulkUploadModal from "./BulkUploadModal";
import AppDatePicker from "../components/AppDatePicker";
import AppPagination from "../components/AppPagination";
import TruncatedText from "../components/TruncatedText";
import SalaryStructureCard from "../components/SalaryStructureCard";
import { TableSkeleton } from "../components/Skeletons";
import useSalaryStructure from "../hooks/useSalaryStructure";
import { extractCollection } from "../utils/collections";
import { formatDate, toIsoDateString } from "../utils/date";
import {
  formatCurrency as formatAppCurrency,
  formatEmployeeCode } from
"../utils/formatters";
import {
  SALARY_MIN,
  buildSalaryBreakupPayload } from
"../utils/salaryStructure";
import { toastSuccess, toastError } from "../components/common/Toast/toastService";
import {
  createEmployee,
  deleteEmployee,
  getEmployees,
  updateEmployee,
} from "../services/employeeService";
import { downloadFullMaster } from "../services/employeeService";
import { getDepartments } from "../services/departmentService";
import { getRoles } from "../services/roleService";

const initialEmployeeForm = {
  id: "",
  originalId: "",
  name: "",
  email: "",
  dept: "",
  roleId: "",
  status: "",
  joined: ""
};

const EXCEL_MIME_TYPE =
"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

const PAGE_SIZE_OPTIONS = [10, 20, 50, 100];
const GENERIC_SAVE_ERROR = "Something went wrong. Please try again.";
const EMPLOYEE_LIMIT_MESSAGE = "User limit reached. Please upgrade your plan.";

const getSafeBackendMessage = (message, fallback = GENERIC_SAVE_ERROR) => {
  const normalized = String(message || "").trim();

  return normalized &&
    normalized.length <= 320 &&
    !/\b(stack trace|developerexceptionpagemiddleware|authorization:|bearer\s+|system\.[a-z]+exception|at\s+.+:\s*line\s+\d+)\b/i.test(normalized)
    ? normalized
    : fallback;
};

const ACTIVE_STATUS_VALUES = new Set(["active", "true", "1"]);
const INACTIVE_STATUS_VALUES = new Set(["inactive", "false", "0"]);

const normalizeStatus = (status) =>
String(status ?? "").trim().toLowerCase();

const getFirstNonEmptyValue = (...values) =>
values.find(
  (value) => value !== undefined && value !== null && String(value).trim() !== ""
);

const getEmployeeStatusValue = (employee) =>
getFirstNonEmptyValue(
  employee.status,
  employee.Status,
  employee.isActive,
  employee.IsActive,
  employee.active,
  employee.Active,
  employee.employeeStatus,
  employee.EmployeeStatus
) ?? "";

const getDisplayEmployeeStatus = (status) => {
  const normalizedStatus = normalizeStatus(status);

  if (!normalizedStatus) {
    return "";
  }

  if (ACTIVE_STATUS_VALUES.has(normalizedStatus)) {
    return "Active";
  }

  if (INACTIVE_STATUS_VALUES.has(normalizedStatus)) {
    return "InActive";
  }

  return String(status).trim();
};

const matchesEmployeeStatus = (employeeStatus, selectedStatus) => {
  const normalizedEmployeeStatus = normalizeStatus(employeeStatus);
  const normalizedSelectedStatus = normalizeStatus(selectedStatus);

  if (!normalizedSelectedStatus || normalizedSelectedStatus === "all") {
    return true;
  }

  if (
  normalizedSelectedStatus === "active" &&
  ACTIVE_STATUS_VALUES.has(normalizedEmployeeStatus))
  {
    return true;
  }

  if (
  normalizedSelectedStatus === "inactive" &&
  INACTIVE_STATUS_VALUES.has(normalizedEmployeeStatus))
  {
    return true;
  }

  return normalizedEmployeeStatus === normalizedSelectedStatus;
};

const normalizeRoleOptions = (response) =>
extractCollection(response).map((role) => {
  const rawActiveStatus =
  role.isActive ??
  role.IsActive ??
  role.active ??
  role.status;
  const isInactive =
  rawActiveStatus === false ||
  String(rawActiveStatus || "").trim().toLowerCase() === "inactive";

  return {
    roleId: role.roleId ?? role.id ?? role.role_Id ?? "",
    roleName: role.roleName ?? role.name ?? role.role ?? "",
    departmentId: role.departmentId ?? role.DepartmentId ?? null,
    departmentName: role.departmentName ?? role.DepartmentName ?? "",
    suiteType: role.suiteType ?? role.SuiteType ?? "HRMS",
    status: isInactive ? "Inactive" : "Active"
  };
});

const normalizeDepartmentOptions = (response) =>
extractCollection(response).map((dept) => ({
  id: dept.id ?? dept.departmentId ?? dept.department_Id ?? dept.departmentName,
  departmentName: dept.departmentName ?? dept.name ?? dept.department ?? ""
}));

const normalizeEmployeeList = (response, roleOptions) =>
extractCollection(response).map((emp) => {
  const fullName = `${emp.firstName ?? ""} ${emp.lastName ?? ""}`.trim();
  const matchedRole =
  roleOptions.find(
    (role) => String(role.roleId) === String(emp.roleId ?? emp.role_Id ?? "")
  ) ||
  roleOptions.find(
    (role) =>
    String(role.roleName).toLowerCase() ===
    String(emp.roleName ?? emp.role ?? "").toLowerCase()
  );

  const rawCtc =
  emp.ctc === null || emp.ctc === undefined || emp.ctc === "" ?
  "" :
  String(emp.ctc);
  const joinedValue = emp.joiningDate ?
  String(emp.joiningDate).split("T")[0] :
  "";

  return {
    id: formatEmployeeCode(emp.employee_id ?? emp.employee_Id ?? emp.employeeId ?? "-"),
    name: emp.name || fullName || "-",
    email: emp.email ?? "-",
    dept: emp.department ?? emp.dept ?? "-",
    ctcRaw: rawCtc,
    ctc: formatAppCurrency(rawCtc, { fallback: "-", showZero: true }),
    role: matchedRole?.roleName || emp.roleName || emp.role || "-",
    roleId: matchedRole?.roleId || emp.roleId || emp.role_Id || "",
    status: getDisplayEmployeeStatus(getEmployeeStatusValue(emp)) || "-",
    joinedValue,
    joined: formatDate(joinedValue),
    salarySource: emp
  };
});

function EmployeeList() {
  const navigate = useNavigate();

  const [empList, setEmpList] = useState([]);
  const [empSearch, setEmpSearch] = useState("");
  const [departmentFilter, setDepartmentFilter] = useState("All");
  const [selectedRole, setSelectedRole] = useState("");
  const [statusFilter, setStatusFilter] = useState("All");
  const [sortBy, setSortBy] = useState("latest-desc");

  const [empShowModal, setEmpShowModal] = useState(false);
  const [showDeptModal, setShowDeptModal] = useState(false);
  const [showRoleModal, setShowRoleModal] = useState(false);
  const [showDeletePopup, setShowDeletePopup] = useState(false);
  const [showBulkUploadModal, setShowBulkUploadModal] = useState(false);
  const [employeeToDelete, setEmployeeToDelete] = useState(null);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [isDownloading, setIsDownloading] = useState(false);
  const [pageSize, setPageSize] = useState(10);

  const [departments, setDepartments] = useState([]);
  const [roles, setRoles] = useState([]);
  const [newDept, setNewDept] = useState("");
  const [newRole, setNewRole] = useState("");
  const [errors, setErrors] = useState({});
  const [employeeLimitWarning, setEmployeeLimitWarning] = useState("");
  const [currentPage, setCurrentPage] = useState(1);
  const [loading, setLoading] = useState(true);
  const EMPLOYEES_PER_PAGE = 30;
  const [empForm, setEmpForm] = useState(initialEmployeeForm);
  const {
    ctcValue: employeeCtcValue,
    salaryBreakup,
    manualSalaryFields,
    salaryErrors,
    isSalaryValid: isEmployeeSalaryValid,
    isSyncingSalary: isEmployeeSalarySyncing,
    handleCtcChange: handleEmployeeCtcChange,
    handleBreakupFieldChange: handleEmployeeBreakupFieldChange,
    resetSalaryStructure: resetEmployeeSalaryStructure
  } = useSalaryStructure({
    initialCtc: SALARY_MIN,
    calculateEndpoint: API_ENDPOINTS.offerLetters.calculateBreakup
  });

  const isEditMode = Boolean(empForm.originalId);

  const downloadEmployeeExcelFile = async ({
    filename,
    successMessage,
    errorMessage,
    setLoadingState
  }) => {
    try {
      setLoadingState(true);

      const response = await downloadFullMaster();

      const blob = new Blob([response.data], {
        type: EXCEL_MIME_TYPE
      });

      const downloadUrl = window.URL.createObjectURL(blob);
      const link = document.createElement("a");

      link.href = downloadUrl;
      link.download = filename;

      document.body.appendChild(link);
      link.click();
      document.body.removeChild(link);
      window.URL.revokeObjectURL(downloadUrl);

      toastSuccess(successMessage);
    } catch (error) {

      toastError(errorMessage);
    } finally {
      setLoadingState(false);
    }
  };

  const handleDownloadExcel = () =>
  downloadEmployeeExcelFile({
    filename: "employee-full-master.xlsx",
    successMessage: "Download completed successfully.",
    errorMessage: "Failed to download Employee Excel.",
    setLoadingState: setIsDownloading
  });

  useEffect(() => {
    const loadData = async () => {
      try {
        setLoading(true);

        const [roleRes, empRes, deptRes] = await Promise.all([
        getRoles(),
        getEmployees({
          cacheTTL: 60 * 1000
        }),
        getDepartments()]
        );

        const roleOptions = normalizeRoleOptions(roleRes);
        const departmentOptions = normalizeDepartmentOptions(deptRes);

        setRoles(roleOptions);
        setDepartments(departmentOptions);
        setEmpList(normalizeEmployeeList(empRes, roleOptions));
      } catch (err) {

        toastError("Unable to load employees.");
      } finally {
        setLoading(false);
      }
    };

    loadData();
  }, []);

  useEffect(() => {
    setCurrentPage(1);
  }, [
  empSearch,
  departmentFilter,
  selectedRole,
  statusFilter,
  sortBy]
  );

  useEffect(() => {
    if (!isEmployeeSalaryValid && !errors.ctc) {
      return;
    }

    if (isEmployeeSalaryValid && errors.ctc) {
      setErrors((prev) => ({
        ...prev,
        ctc: ""
      }));
    }
  }, [errors.ctc, isEmployeeSalaryValid]);

  const fetchEmployees = async (roleOptions = roles, forceRefresh = false) => {
    try {
      const res = await getEmployees({
        dedupe: !forceRefresh,
        cacheTTL: forceRefresh ? 0 : 60 * 1000
      });
      setEmpList(normalizeEmployeeList(res, roleOptions));
      return true;
    } catch (err) {

      toastError("Unable to refresh employees.");
      return false;
    }
  };

  const getRolesForDepartmentName = (departmentName) => {
    const activeRoles = roles.filter((role) => role.status !== "Inactive");
    const selectedDeptName = String(departmentName || "").trim().toLowerCase();

    if (!selectedDeptName) {
      return activeRoles;
    }

    const deptById = new Map(
      departments
        .filter((d) => d?.id !== undefined && d?.id !== null && d?.id !== "")
        .map((d) => [String(d.id), d])
    );

    const matchingDepts = departments.filter(
      (dept) => String(dept.departmentName || "").trim().toLowerCase() === selectedDeptName
    );
    const allowedDeptIds = new Set();
    matchingDepts.forEach((dept) => {
      let cursor = dept;
      const visited = new Set();
      while (cursor && cursor.id !== undefined && cursor.id !== null && !visited.has(String(cursor.id))) {
        visited.add(String(cursor.id));
        allowedDeptIds.add(String(cursor.id));
        const parentId = cursor.parentDepartmentId ?? cursor.ParentDepartmentId ?? null;
        cursor = parentId !== null && parentId !== undefined ? deptById.get(String(parentId)) || null : null;
      }
    });

    return activeRoles.filter((role) => {
      const suite = String(role.suiteType || "").trim().toLowerCase();
      if (suite === "shared") {
        return true;
      }

      if (role.departmentId === null || role.departmentId === undefined || role.departmentId === "") {
        return true;
      }

      if (allowedDeptIds.size > 0 && allowedDeptIds.has(String(role.departmentId))) {
        return true;
      }

      return String(role.departmentName || "").trim().toLowerCase() === selectedDeptName;
    });
  };

  const handleEmpChange = (event) => {
    const { name, value } = event.target;

    setEmpForm((prev) => {
      const nextFieldValue =
        name === "id"
          ? value.toUpperCase().replace(/[^A-Z0-9]/g, "").slice(0, 7)
          : name === "name"
            ? value.replace(/[^A-Za-z\s]/g, "").slice(0, 40)
            : name === "email"
              ? value.toLowerCase().slice(0, 40)
              : value;

      const nextState = {
        ...prev,
        [name]: nextFieldValue,
      };

      if (name === "dept" && prev.roleId) {
        const allowedForDept = getRolesForDepartmentName(nextFieldValue);
        const stillValid = allowedForDept.some(
          (role) => String(role.roleId) === String(prev.roleId)
        );
        if (!stillValid) {
          nextState.roleId = "";
        }
      }

      return nextState;
    });

    setErrors((prev) => ({
      ...prev,
      [name]: "",
      ...(name === "dept" ? { roleId: "" } : {}),
    }));
    setEmployeeLimitWarning("");
  };

  const resetEmployeeForm = () => {
    setEmpForm(initialEmployeeForm);
    setErrors({});
    setEmployeeLimitWarning("");
    resetEmployeeSalaryStructure({ ctcAnnual: SALARY_MIN });
  };

  const openAddEmployeeModal = () => {
    resetEmployeeForm();
    setEmpShowModal(true);
  };

  const openEditEmployeeModal = (emp) => {
    setErrors({});
    setEmployeeLimitWarning("");
    setEmpForm({
      id: formatEmployeeCode(emp.id),
      originalId: formatEmployeeCode(emp.id),
      name: emp.name === "-" ? "" : emp.name,
      email: emp.email === "-" ? "" : emp.email,
      dept: emp.dept === "-" ? "" : emp.dept,
      roleId: emp.roleId,
      status: emp.status === "-" ? "" : emp.status,
      joined: emp.joinedValue
    });
    resetEmployeeSalaryStructure({
      ctcAnnual: Number(emp.ctcRaw || SALARY_MIN),
      source: emp.salarySource
    });
    setEmpShowModal(true);
  };

  const validateEmployee = () => {
    const nextErrors = {};

    // =========================
    // EMPLOYEE ID VALIDATION
    // =========================
    const employeeId = empForm.id.trim().toUpperCase();

    if (!employeeId) {
      nextErrors.id = "Employee ID is required";
    } else {
      // 1 or 2 alphabets + exactly 5 digits
      // Examples:
      // P12345
      // EM12345

      const employeeIdRegex = /^[A-Z]{1}[0-9]{3}$/;

      if (!employeeIdRegex.test(employeeId)) {
        nextErrors.id =
        "Employee ID must contain 1 alphabet followed by exactly 3 numbers";
      } else if (!isEditMode) {
        const idExists = empList.some(
          (emp) =>
          String(emp.id).toLowerCase() === employeeId.toLowerCase()
        );

        if (idExists) {
          nextErrors.id = "Employee ID already exists.";
        }
      }
    }

    // =========================
    // NAME VALIDATION
    // =========================
    const employeeName = empForm.name.trim();

    if (!employeeName) {
      nextErrors.name = "Employee name is required";
    } else {
      // only alphabets + spaces
      const nameRegex = /^[A-Za-z\s]+$/;

      if (!nameRegex.test(employeeName)) {
        nextErrors.name =
        "Name should contain only alphabets";
      } else if (employeeName.length > 40) {
        nextErrors.name =
        "Name should not exceed 40 characters";
      }
    }

    // =========================
    // EMAIL VALIDATION
    // =========================

    // =========================
    // EMAIL VALIDATION
    // =========================
    const email = empForm.email.trim().toLowerCase();

    if (!email) {
      nextErrors.email = "Email is required";
    } else if (!isEditMode) {
      const emailExists = empList.some(
        (emp) => String(emp.email).toLowerCase() === email
      );

      if (emailExists) {
        nextErrors.email = "Email already exists.";
      }
    }

    // =========================
    // OTHER VALIDATIONS
    // =========================

    if (!empForm.dept) {
      nextErrors.dept = "Department is required";
    }

    if (!empForm.roleId) {
      nextErrors.roleId = "Role is required";
    }

    if (!empForm.status) {
      nextErrors.status = "Status is required";
    }

    if (!empForm.joined) {
      nextErrors.joined = "Joining date is required";
    }

    if (!isEmployeeSalaryValid) {
      nextErrors.ctc =
      "Please review the salary structure.";
    }

    setErrors(nextErrors);

    return Object.keys(nextErrors).length === 0;
  };

  const handleEmployeeSubmit = async () => {
    if (!validateEmployee()) return;

    setEmployeeLimitWarning("");
    setIsSubmitting(true);

    try {
      const selectedRole = roles.find(
        (role) => String(role.roleId) === String(empForm.roleId)
      );
      const salaryStructure = buildSalaryBreakupPayload(
        employeeCtcValue,
        salaryBreakup,
        manualSalaryFields
      );

      const payload = {
        employee_Id: empForm.id.trim(),
        name: empForm.name.trim(),
        email: empForm.email.trim(),
        department: empForm.dept,
        roleId: selectedRole?.roleId ? Number(selectedRole.roleId) : undefined,
        roleName: selectedRole?.roleName || "",
        status: empForm.status,
        joiningDate: toIsoDateString(empForm.joined),
        ctc: employeeCtcValue,
        basic: salaryStructure.basic,
        hra: salaryStructure.hra,
        conveyance: salaryStructure.conveyance,
        medicalAllowance: salaryStructure.medicalAllowance,
        otherAllowance: salaryStructure.otherAllowance,
        totalCtc: salaryStructure.totalCtc,
        manualOverrideFields: salaryStructure.manualOverrideFields,
        salaryStructure
      };

      if (isEditMode) {
        await updateEmployee(empForm.id, payload, {
          headers: { "Content-Type": "application/json" }
        });
      } else {
        await createEmployee(payload, {
          headers: { "Content-Type": "application/json" }
        });
      }

      toastSuccess(isEditMode ? "Employee updated successfully." : "Employee added successfully.");
      setEmpShowModal(false);
      resetEmployeeForm();
      await fetchEmployees(roles, true);
    } catch (err) {
      const responseData = err.response?.data;
      const responseStatus = err.response?.status;
      const errorCode = String(
        responseData?.errorCode ||
        responseData?.ErrorCode ||
        responseData?.error_code ||
        responseData?.code ||
        ""
      ).toUpperCase();
      const backendMessage =
        responseData?.message ||
        responseData?.error ||
        (typeof responseData === "string" ? responseData : "") ||
        err.message ||
        "Failed to save employee.";
      // Temporary fallback for the current backend response. Remove once all
      // employee-limit responses return EMPLOYEE_LIMIT_REACHED.
      const rawResponseText =
        typeof responseData === "string" ? responseData : JSON.stringify(responseData ?? "");
      const hasLegacyLimitMessage = rawResponseText.includes("Subscription limit reached");
      const hasEmployeeLimitError =
        (responseStatus === 403 && errorCode === "EMPLOYEE_LIMIT_REACHED") ||
        hasLegacyLimitMessage;

      if (errorCode === "DUPLICATE_EMPLOYEE_ID") {
        toastError("Employee ID already exists.");
      } else if (hasEmployeeLimitError) {
        setEmployeeLimitWarning(EMPLOYEE_LIMIT_MESSAGE);
      } else {
        toastError(backendMessage);
      }
    } finally {
      setIsSubmitting(false);
    }
  };

  const confirmDeleteEmployee = async () => {
    if (!employeeToDelete) return;

    try {
      await deleteEmployee(employeeToDelete);
      setShowDeletePopup(false);
      setEmployeeToDelete(null);
      toastSuccess("Employee deleted successfully.");
      await fetchEmployees(roles, true);
    } catch (err) {

      toastError("Delete failed.");
    }
  };

  const handleAddDept = () => {
    if (!newDept.trim()) return;

    if (!departments.some((dept) => dept.departmentName === newDept.trim())) {
      setDepartments((prev) => [
      ...prev,
      { id: newDept.trim(), departmentName: newDept.trim() }]
      );
    }

    setNewDept("");
  };

  const handleDeleteDept = (dept) => {
    const used = empList.some((emp) => emp.dept === dept);

    if (used) {
      toastError("Department already assigned to an employee.");
      return;
    }

    setDepartments((prev) => prev.filter((item) => item.departmentName !== dept));
  };

  const handleAddRole = () => {
    if (!newRole.trim()) return;

    if (!roles.some((role) => role.roleName === newRole.trim())) {
      setRoles((prev) => [
      ...prev,
      { roleId: Date.now(), roleName: newRole.trim() }]
      );
    }

    setNewRole("");
  };

  const handleDeleteRole = (roleName) => {
    const used = empList.some((emp) => emp.role === roleName);

    if (used) {
      toastError("Role already assigned to an employee.");
      return;
    }

    setRoles((prev) => prev.filter((role) => role.roleName !== roleName));
  };

  const departmentOptions = useMemo(() => {
    const values = departments.
    map((dept) => dept.departmentName).
    filter(Boolean);

    return [...new Set(values)];
  }, [departments]);

  const statusOptions = [
  "Active",
  "Inactive",
  "Probation",
  "Ready to Accept Offer",
  "Rejected Offer"];

  const roleOptions = useMemo(() => {
    const values = roles.
    filter((role) => role.status !== "Inactive").
    map((role) => role.roleName).
    filter(Boolean);

    return [...new Set(values)];
  }, [roles]);

  const modalRoleOptions = useMemo(
    () => getRolesForDepartmentName(empForm.dept),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [departments, empForm.dept, roles]
  );

  const filteredEmployees = useMemo(() => {
    const searchText = empSearch.trim().toLowerCase();

    const results = empList.filter((emp) => {
      const matchesSearch =
      !searchText ||
      [emp.name, emp.email, emp.id].some((value) =>
      String(value || "").toLowerCase().includes(searchText)
      );
      const matchesDepartment =
      departmentFilter === "All" || emp.dept === departmentFilter;
      const matchesRole =
      !selectedRole || emp.role === selectedRole;
      const matchesStatus = matchesEmployeeStatus(emp.status, statusFilter);

      return (
        matchesSearch &&
        matchesDepartment &&
        matchesRole &&
        matchesStatus);

    });

    return [...results].sort((first, second) => {
      if (sortBy === "latest-desc") {
        return (
          new Date(second.joinedValue) -
          new Date(first.joinedValue));

      }

      if (sortBy === "oldest-asc") {
        return (
          new Date(first.joinedValue) -
          new Date(second.joinedValue));

      }

      if (sortBy === "name-asc") {
        return first.name.localeCompare(second.name);
      }

      if (sortBy === "ctc-desc") {
        return Number(second.ctcRaw || 0) - Number(first.ctcRaw || 0);
      }

      return 0;
    });
  }, [departmentFilter, empList, empSearch, selectedRole, sortBy, statusFilter]);

  const emptyStateMessage = useMemo(() => {
    const hasSearch = empSearch.trim().length > 0;
    const hasFilters =
    departmentFilter !== "All" ||
    Boolean(selectedRole) ||
    statusFilter !== "All";

    if (hasSearch && hasFilters) {
      return "No employees match the current search and filters.";
    }

    if (hasSearch) {
      return "No employees found for this search.";
    }

    if (hasFilters) {
      return "No employees match the selected filters.";
    }

    return "No employees available.";
  }, [departmentFilter, empSearch, selectedRole, statusFilter]);

  const totalPages = Math.max(1, Math.ceil(filteredEmployees.length / pageSize));

  useEffect(() => {
    if (currentPage > totalPages) {
      setCurrentPage(1);
    }
  }, [currentPage, totalPages]);

  const safeCurrentPage =
  currentPage > totalPages ? 1 : Math.max(currentPage, 1);
  const indexOfLastEmployee = safeCurrentPage * pageSize;
  const indexOfFirstEmployee =
  filteredEmployees.length === 0 ? 0 : indexOfLastEmployee - pageSize;
  const currentEmployees = filteredEmployees.slice(
    indexOfFirstEmployee,
    indexOfLastEmployee
  );
  const visibleStart = filteredEmployees.length === 0 ? 0 : indexOfFirstEmployee + 1;
  const visibleEnd =
  filteredEmployees.length === 0 ?
  0 :
  Math.min(indexOfLastEmployee, filteredEmployees.length);

  if (loading) {
    return (
      <div className="emp-page-unique">

        <div className="emp-header-unique">

          <div>

            <div
              className="ui-skeleton"
              style={{ width: "180px", height: "28px", marginBottom: "10px" }} />
            

            <div
              className="ui-skeleton"
              style={{ width: "260px", height: "14px" }} />
            

          </div>



          <div className="emp-header-actions">

            <div
              className="ui-skeleton"
              style={{ width: "138px", height: "42px", borderRadius: "12px" }} />
            

            <div
              className="ui-skeleton"
              style={{ width: "128px", height: "42px", borderRadius: "12px" }} />
            

          </div>

        </div>



        <div className="emp-toolbar">

          <div
            className="ui-skeleton"
            style={{ flex: "1 1 280px", height: "44px", borderRadius: "14px" }} />
          



          <div className="emp-filter-group">

            <div
              className="ui-skeleton"
              style={{ width: "180px", height: "44px", borderRadius: "12px" }} />
            

            <div
              className="ui-skeleton"
              style={{ width: "160px", height: "44px", borderRadius: "12px" }} />
            

            <div
              className="ui-skeleton"
              style={{ width: "180px", height: "44px", borderRadius: "12px" }} />
            

          </div>

        </div>



        <TableSkeleton
          rows={10}
          columns={[
          { width: "minmax(230px, 1.4fr)", type: "avatar", headerWidth: "64%" },
          { width: "120px", headerWidth: "58%" },
          { width: "220px", headerWidth: "72%" },
          { width: "150px", headerWidth: "70%" },
          { width: "130px", type: "status", headerWidth: "56%" },
          { width: "120px", headerWidth: "50%" },
          { width: "170px", headerWidth: "60%" },
          { width: "110px", headerWidth: "54%" },
          { width: "165px", type: "actions", headerWidth: "52%" }]
          } />
        

      </div>);

  }

  return (
    <div className="emp-page-unique">
      <div className="emp-header-unique">
        <div>

          <h2>Employees</h2>

          <p>

            Showing {visibleStart}–{visibleEnd} of {filteredEmployees.length} employees

          </p>

        </div>



        <div className="emp-header-actions">

          <button
            className="emp-download-btn"
            disabled={isDownloading}
            onClick={handleDownloadExcel}>
            

            {isDownloading ? "Downloading..." : "Download Excel"}

          </button>



          <button
            className="emp-bulk-upload-btn"
            onClick={() => setShowBulkUploadModal(true)}>
            

            <FaCloudUploadAlt />

            Bulk Upload

          </button>



          <button className="emp-add-btn" onClick={openAddEmployeeModal}>

            + Add Employee

          </button>

        </div>

      </div>



      <div className="emp-toolbar">

        <input
          className="emp-search-box"
          type="text"
          placeholder="Search by name, email, or ID..."
          value={empSearch}
          onChange={(event) => setEmpSearch(event.target.value)} />
        



        <div className="emp-filter-group">

          <select
            className="emp-filter-select"
            value={departmentFilter}
            onChange={(event) => setDepartmentFilter(event.target.value)}>
            

            <option value="All">All Departments</option>

            {departmentOptions.map((dept) =>
            <option key={dept} value={dept}>

                {dept}

              </option>
            )}

          </select>



          <select
            className="emp-filter-select"
            value={selectedRole}
            onChange={(event) => setSelectedRole(event.target.value)}
            disabled={roleOptions.length === 0}>
            

            <option value="">

              {roleOptions.length === 0 ? "No roles available." : "All Roles"}

            </option>



            {roleOptions.map((role) =>
            <option key={role} value={role}>

                {role}

              </option>
            )}

          </select>



          <select
            className="emp-filter-select"
            value={statusFilter}
            onChange={(event) => setStatusFilter(event.target.value)}>
            

            <option value="All">All Statuses</option>



            {statusOptions.map((status) =>
            <option key={status} value={status}>

                {status}

              </option>
            )}

          </select>







          <select
            className="emp-filter-select"
            value={sortBy}
            onChange={(event) => setSortBy(event.target.value)}>
            

            <option value="latest-desc">

              Sort: New Joining Date

            </option>



            <option value="oldest-asc">

              Sort: Old Joining Date

            </option>



            <option value="ctc-desc">

              Sort: Highest CTC

            </option>



            <option value="name-asc">

              Sort: Name

            </option>

          </select>

        </div>

      </div>



      <div className="emp-table-wrapper">
        {/* <div className="emp-scroll-hint">

          ← Scroll horizontally to view more employee details →

        </div> */}


        <div className="emp-table-container">

          <table className="emp-table">

            <colgroup>

              <col style={{ width: "260px" }} />

              <col style={{ width: "160px" }} />

              <col style={{ width: "300px" }} />

              <col style={{ width: "140px" }} />

              <col style={{ width: "140px" }} />

              <col style={{ width: "180px" }} />

              <col style={{ width: "120px" }} />

              <col style={{ width: "150px" }} />

              <col style={{ width: "220px" }} />

            </colgroup>

            <thead>

              <tr>

                <th scope="col" className="emp-name-col">Employee Name</th>

                <th scope="col" className="emp-id-col emp-col-center">Employee ID</th>

                <th scope="col" className="emp-email-col emp-col-center">Email</th>

                <th scope="col" className="emp-dept-col emp-col-center">Department</th>

                <th scope="col" className="emp-ctc-col emp-col-center">CTC</th>

                <th scope="col" className="emp-role-col emp-col-center">Role</th>

                <th scope="col" className="emp-status-col emp-col-center">Status</th>

                <th scope="col" className="emp-joined-col emp-col-center">Joined</th>

                <th scope="col" className="emp-action-col emp-col-center">

                  Action

                </th>

              </tr>

            </thead>

            <tbody>

              {currentEmployees.length === 0 ?
              <tr>

                  <td colSpan="9" className="emp-empty-state app-table-empty-cell">

                    {emptyStateMessage}

                  </td>

                </tr> :

              currentEmployees.map((emp) =>
              <tr
                key={emp.id}
                className="emp-row-click"
                onClick={() => navigate(`/add-employee/${emp.id}`)}>
                

                    <td className="emp-name-col emp-cell emp-cell--truncate">

                      <TruncatedText
                    as="div"
                    className="emp-name"
                    value={emp.name}
                    onClick={(event) => {
                      event.stopPropagation();
                      navigate(`/add-employee/${emp.id}`);
                    }}>
                    

                        {emp.name}

                      </TruncatedText>

                    </td>



                    <td className="emp-id-col emp-cell emp-cell--center emp-cell--truncate">

                      <TruncatedText as="div" className="emp-id-code" value={emp.id} />

                    </td>



                    <td className="emp-email-col emp-cell emp-cell--center emp-cell--truncate">

                      <TruncatedText className="emp-cell-truncate" value={emp.email} />

                    </td>



                    <td className="emp-dept-col emp-cell emp-cell--center emp-cell--truncate">{emp.dept}</td>

                    <td className="emp-ctc-col emp-cell emp-cell--center emp-cell--truncate">{emp.ctc}</td>

                    <td className="emp-role-col emp-cell emp-cell--center emp-cell--truncate">{emp.role}</td>

                    <td className="emp-status-col emp-cell emp-cell--center emp-cell--truncate">{emp.status}</td>

                    <td className="emp-joined-col emp-cell emp-cell--center emp-cell--truncate">{emp.joined}</td>



                    <td className="emp-action-col">

                      <div className="emp-action-buttons">

                        <button
                      className="app-action-button emp-action-btn emp-action-btn--edit"
                      onClick={(event) => {
                        event.stopPropagation();
                        openEditEmployeeModal(emp);
                      }}>
                      

                          Edit

                        </button>



                        <button
                      className="app-action-button emp-action-btn emp-action-btn--delete"
                      onClick={(event) => {
                        event.stopPropagation();
                        setEmployeeToDelete(emp.id);
                        setShowDeletePopup(true);
                      }}>
                      

                          Delete

                        </button>

                      </div>

                    </td>

                  </tr>
              )
              }

            </tbody>

          </table>

        </div>

        <AppPagination
          totalItems={filteredEmployees.length}
          currentPage={safeCurrentPage}
          pageSize={pageSize}
          onPageChange={setCurrentPage}
          onPageSizeChange={(nextPageSize) => {
            setPageSize(nextPageSize);
            setCurrentPage(1);
          }}
          pageSizeOptions={PAGE_SIZE_OPTIONS}
          itemLabel="employees" />
        

      </div>



      {empShowModal &&
      <div className="emp-modal-overlay">

          <div className="emp-modal-box salary-modal">

            <div className="emp-modal-header">

              <div>

                <h3>{isEditMode ? "Edit Employee" : "Add Employee"}</h3>



                <p className="emp-modal-description">

                  Maintain employee details and set the annual salary structure in

                  one clean workspace.

                </p>

              </div>



              <button
              type="button"
              className="emp-modal-close-icon"
              onClick={() => setEmpShowModal(false)}
              disabled={isSubmitting}>
              

                <X size={22} />

              </button>

            </div>



            {employeeLimitWarning &&
            <div className="emp-inline-warning" role="alert">
                <TriangleAlert size={17} aria-hidden="true" />
                <span>{employeeLimitWarning}</span>
              </div>
            }

            <div className="emp-modal-form-grid">
              <div className="emp-field-group">

                <label htmlFor="employee-id-input">Employee ID</label>

                <input
                id="employee-id-input"
                name="id"
                value={empForm.id}
                onChange={handleEmpChange}
                placeholder="Ex: P401"
                disabled={isSubmitting || isEditMode} />
              

                {errors.id && <p className="form-error">{errors.id}</p>}

              </div>



              <div className="emp-field-group">

                <label htmlFor="employee-name-input">Name</label>

                <input
                id="employee-name-input"
                name="name"
                value={empForm.name}
                onChange={handleEmpChange}
                placeholder="Enter employee name"
                disabled={isSubmitting} />
              

                {errors.name && <p className="form-error">{errors.name}</p>}

              </div>



              <div className="emp-field-group">

                <label htmlFor="employee-email-input">Email</label>

                <input
                id="employee-email-input"
                name="email"
                value={empForm.email}
                onChange={handleEmpChange}
                placeholder="Enter employee email"
                disabled={isSubmitting} />
              

                {errors.email && <p className="form-error">{errors.email}</p>}

              </div>



              <div className="emp-field-group">

                <label htmlFor="employee-department-select">Department</label>

                <select
                id="employee-department-select"
                name="dept"
                value={empForm.dept}
                onChange={handleEmpChange}
                disabled={isSubmitting}>
                

                  <option value="">Select Department</option>

                  {departments.map((dept) =>
                <option key={dept.id} value={dept.departmentName}>

                      {dept.departmentName}

                    </option>
                )}

                </select>

                {errors.dept && <p className="form-error">{errors.dept}</p>}

              </div>



              <div className="emp-field-group emp-salary-field-group emp-modal-span-2">

                <label>Salary Structure</label>

                <SalaryStructureCard
                idPrefix="employee-salary"
                ctcValue={employeeCtcValue}
                salaryBreakup={salaryBreakup}
                manualSalaryFields={manualSalaryFields}
                salaryErrors={salaryErrors}
                isSyncingSalary={isEmployeeSalarySyncing}
                disabled={isSubmitting}
                onCtcChange={handleEmployeeCtcChange}
                onBreakupFieldChange={handleEmployeeBreakupFieldChange}
                onResetBreakup={() =>
                resetEmployeeSalaryStructure({ ctcAnnual: employeeCtcValue })
                }
                helperText="Use the shared salary component so CTC, breakup totals, and formatting stay consistent everywhere."
                variant="detailed" />
              

                {errors.ctc && <p className="form-error">{errors.ctc}</p>}

              </div>



              <div className="emp-field-group">

                <label htmlFor="employee-role-select">Role</label>

                <select
                id="employee-role-select"
                name="roleId"
                value={empForm.roleId}
                onChange={handleEmpChange}
                disabled={isSubmitting}>
                

                  <option value="">Select Role</option>

                  {modalRoleOptions.length > 0 ?
                modalRoleOptions.map((role) =>
                <option key={role.roleId} value={role.roleId}>

                        {role.roleName}

                      </option>
                ) :

                <option disabled>
                  {empForm.dept ? "No roles available for this department" : "No roles available"}
                </option>
                }

                </select>

                {errors.roleId && <p className="form-error">{errors.roleId}</p>}

              </div>



              <div className="emp-field-group">

                <label htmlFor="employee-status-select">Status</label>

                <select
                id="employee-status-select"
                name="status"
                value={empForm.status}
                onChange={handleEmpChange}
                disabled={isSubmitting}>
                

                  <option value="">Select Status</option>

                  <option>Ready to Accept Offer</option>

                  <option>Rejected Offer</option>

                  <option>Active</option>

                  <option>Probation</option>

                  <option>InActive</option>

                </select>

                {errors.status && <p className="form-error">{errors.status}</p>}

              </div>



              <div className="emp-field-group emp-modal-span-2">

                <label htmlFor="employee-joined-input">Joining Date</label>

                <AppDatePicker
                id="employee-joined-input"
                name="joined"
                value={empForm.joined}
                onChange={handleEmpChange}
                disabled={isSubmitting}
                ariaInvalid={Boolean(errors.joined)}
                ariaDescribedBy={errors.joined ? "employee-joined-error" : undefined} />
              

                {empForm.joined &&
              <p className="emp-field-helper">

                    Displayed as: {formatDate(empForm.joined)}

                  </p>
              }

                {errors.joined &&
              <p id="employee-joined-error" className="form-error">

                    {errors.joined}

                  </p>
              }

              </div>

            </div>



            <div className="emp-modal-btns">

              <button
              className="emp-close-btn"
              onClick={() => setEmpShowModal(false)}
              disabled={isSubmitting}>
              

                Close

              </button>

              <button
              className="emp-save-btn"

              onClick={handleEmployeeSubmit}
              disabled={isSubmitting}>
              

                {isSubmitting ?
              isEditMode ?
              "Updating..." :
              "Saving..." :
              isEditMode ?
              "Update" :
              "Save"}

              </button>

            </div>

          </div>

        </div>
      }



      {showDeptModal &&
      <div className="emp-modal-overlay">

          <div className="emp-modal-box small">

            <h3>Manage Departments</h3>



            <div className="master-add">

              <input
              value={newDept}
              onChange={(event) => setNewDept(event.target.value)}
              placeholder="New Department" />
            

              <button className="emp-save-btn" onClick={handleAddDept}>

                Add

              </button>

            </div>



            {departments.map((dept) =>
          <div className="master-item" key={dept.id}>

                {dept.departmentName}

                <button onClick={() => handleDeleteDept(dept.departmentName)}>x</button>

              </div>
          )}



            <div className="emp-modal-btns">

              <button className="emp-close-btn" onClick={() => setShowDeptModal(false)}>

                Close

              </button>

            </div>

          </div>

        </div>
      }



      {showRoleModal &&
      <div className="emp-modal-overlay">

          <div className="emp-modal-box small">

            <h3>Manage Roles</h3>



            <div className="master-add">

              <input
              value={newRole}
              onChange={(event) => setNewRole(event.target.value)}
              placeholder="New Role" />
            

              <button className="emp-save-btn" onClick={handleAddRole}>

                Add

              </button>

            </div>



            {roles.map((role) =>
          <div className="master-item" key={role.roleId}>

                {role.roleName}

                <button onClick={() => handleDeleteRole(role.roleName)}>x</button>

              </div>
          )}



            <div className="emp-modal-btns">

              <button className="emp-close-btn" onClick={() => setShowRoleModal(false)}>

                Close

              </button>

            </div>

          </div>

        </div>
      }



      {showDeletePopup &&
      <div className="emp-delete-overlay">

          <div className="emp-delete-modal">

            <h3>Confirm Delete</h3>



            <p style={{ marginBottom: "35px" }}>

              Are you sure you want to delete this employee?

            </p>



            <div className="emp-delete-actions">

              <button
              className="emp-delete-cancel-btn"
              onClick={() => {
                setShowDeletePopup(false);
                setEmployeeToDelete(null);
              }}>
              

                Cancel

              </button>



              <button className="emp-delete-btn" onClick={confirmDeleteEmployee}>

                Yes, Delete

              </button>

            </div>

          </div>

        </div>
      }



      <BulkUploadModal
        open={showBulkUploadModal}
        onClose={() => setShowBulkUploadModal(false)}
        onUploaded={async () => {
          const refreshed = await fetchEmployees(roles, true);

          if (refreshed) {
            setCurrentPage(1);
          }

          return refreshed;
        }} />
      

    </div>);

}

export default EmployeeList;
