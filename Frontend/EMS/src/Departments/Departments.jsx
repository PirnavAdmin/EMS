import React, { useCallback, useEffect, useMemo, useState } from "react";
import { FaChevronDown, FaChevronRight, FaTimes, FaUsers } from "react-icons/fa";
import { toastSuccess, toastError } from "@/components/common/Toast/toastService";
import "./Departments.css";

import { extractCollection } from "../utils/collections";
import {
  createDepartment,
  deleteDepartment,
  getDepartmentChildren,
  getDepartmentRoots,
  updateDepartment,
} from "../services/departmentService";
import { getEmployees } from "../services/employeeService";

const EMPTY_DEPARTMENT_FORM = {
  name: "",
  head: "",
  building: "",
  status: "",
};

const normalizeDepartmentName = (value) =>
  String(value || "").trim().toLowerCase();

const getDepartmentNumericId = (department) => {
  const raw = department?.id ?? department?.Id ?? null;
  if (raw === null || raw === undefined || raw === "") {
    return null;
  }
  const num = Number(raw);
  return Number.isFinite(num) && num > 0 ? num : null;
};

const generateDepartmentCode = () => {
  if (globalThis?.crypto && typeof globalThis.crypto.randomUUID === "function") {
    return `DEPT-${globalThis.crypto.randomUUID().replace(/-/g, "").slice(0, 8).toUpperCase()}`;
  }
  return `DEPT-${Date.now().toString(36).toUpperCase()}`;
};

const validateDepartmentField = (name, draft) => {
  const value = String(draft?.[name] ?? "").trim();

  if (name === "name") {
    if (!value) return "Department Name is required";
    if (value.length > 25) return "Department Name cannot exceed 25 characters";
    if (!/^(?=.*[A-Za-z])[A-Za-z\s-]+$/.test(value)) {
      return "Department Name must contain only alphabets and hyphen";
    }
    if ((value.match(/-/g) || []).length > 1) return "Only 1 hyphen (-) is allowed";
    return "";
  }

  if (name === "head") {
    return "";
  }

  if (name === "building") {
    if (!value) return "Building is required";
    if (value.length > 25) return "Building cannot exceed 25 characters";
    if (!/^(?=.*[A-Za-z])[A-Za-z\s-]+$/.test(value)) {
      return "Building must contain only alphabets and hyphen";
    }
    if ((value.match(/-/g) || []).length > 1) return "Only 1 hyphen (-) is allowed";
    return "";
  }

  if (name === "status") {
    return value ? "" : "Status is required";
  }

  return "";
};

const buildFormErrors = (draft) => {
  const raw = {
    name: validateDepartmentField("name", draft),
    head: "",
    building: validateDepartmentField("building", draft),
    status: validateDepartmentField("status", draft),
  };

  return Object.fromEntries(Object.entries(raw).filter(([, err]) => err));
};

function DepartmentFormFields({
  idPrefix,
  nameLabel,
  form,
  errors,
  headSearch,
  onHeadSearchChange,
  employeeOptions,
  onChange,
  onSelectHead,
}) {
  const filteredEmployees = useMemo(() => {
    const search = headSearch.toLowerCase();
    return employeeOptions.filter(
      (employee) =>
        employee.label.toLowerCase().includes(search) ||
        String(employee.id || "").toLowerCase().includes(search)
    );
  }, [employeeOptions, headSearch]);

  return (
    <>
      <div className="dept-field-group">
        <label htmlFor={`${idPrefix}-name-input`}>{nameLabel}</label>
        <input
          id={`${idPrefix}-name-input`}
          name="name"
          value={form.name}
          onChange={onChange}
          aria-invalid={Boolean(errors.name)}
          className={errors.name ? "field-error" : ""}
        />
        {errors.name && <p className="dept-error">{errors.name}</p>}
      </div>

      <div className="dept-field-group">
        <label htmlFor={`${idPrefix}-head-search`}>Department Head</label>
        <input
          id={`${idPrefix}-head-search`}
          type="text"
          placeholder="Search by name, email, or ID..."
          className="dept-head-search"
          value={headSearch}
          onChange={(e) => onHeadSearchChange(e.target.value)}
        />

        {form.head && (
          <div
            style={{
              marginTop: "10px",
              marginBottom: "10px",
              padding: "10px 12px",
              borderRadius: "10px",
              background: "var(--surface-info-soft)",
              border: "1px solid var(--theme-secondary)",
              color: "var(--text-primary)",
              fontSize: "14px",
              fontWeight: "600",
            }}
          >
            Selected Head: {form.head}
          </div>
        )}

        <div className={`dept-head-dropdown ${errors.head ? "field-error" : ""}`}>
          {filteredEmployees.map((employee) => {
            const isSelected = form.head === employee.label;
            return (
              <div
                key={employee.id}
                onClick={() => onSelectHead(employee.label)}
                style={{
                  padding: "10px 12px",
                  borderRadius: "8px",
                  cursor: "pointer",
                  marginBottom: "6px",
                  background: isSelected ? "var(--theme-primary)" : "var(--bg-page)",
                  color: isSelected ? "var(--bg-page)" : "var(--text-primary)",
                  border: isSelected
                    ? "1px solid var(--theme-primary)"
                    : "1px solid transparent",
                }}
              >
                <div style={{ fontSize: "14px", fontWeight: "500" }}>
                  {employee.label}
                </div>
                <div style={{ fontSize: "12px", opacity: 0.8, marginTop: "2px" }}>
                  Employee ID: {employee.id || "N/A"}
                </div>
              </div>
            );
          })}
        </div>
        {errors.head && <p className="dept-error">{errors.head}</p>}
      </div>

      <div className="dept-field-group">
        <label htmlFor={`${idPrefix}-building-input`}>Building</label>
        <input
          id={`${idPrefix}-building-input`}
          name="building"
          value={form.building}
          onChange={onChange}
          aria-invalid={Boolean(errors.building)}
          className={errors.building ? "field-error" : ""}
        />
        {errors.building && <p className="dept-error">{errors.building}</p>}
      </div>

      <div className="dept-field-group">
        <label htmlFor={`${idPrefix}-status-select`}>Status</label>
        <select
          id={`${idPrefix}-status-select`}
          name="status"
          value={form.status}
          onChange={onChange}
          aria-invalid={Boolean(errors.status)}
          className={errors.status ? "field-error" : ""}
        >
          <option value="">Select Status</option>
          <option value="Active">Active</option>
          <option value="Inactive">Inactive</option>
        </select>
        {errors.status && <p className="dept-error">{errors.status}</p>}
      </div>
    </>
  );
}

function Departments() {
  const [mainDepartments, setMainDepartments] = useState([]);
  const [expandedParentId, setExpandedParentId] = useState(null);
  const [subDepartments, setSubDepartments] = useState([]);
  const [loadingChildren, setLoadingChildren] = useState(false);

  const [employees, setEmployees] = useState([]);
  const [selectedDept, setSelectedDept] = useState(null);
  const [activeMenu, setActiveMenu] = useState(null);

  // Form A: Main Department Modal State
  const [showMainModal, setShowMainModal] = useState(false);
  const [editMainDept, setEditMainDept] = useState(null);
  const [mainForm, setMainForm] = useState(EMPTY_DEPARTMENT_FORM);
  const [mainErrors, setMainErrors] = useState({});
  const [mainHeadSearch, setMainHeadSearch] = useState("");
  const [savingMain, setSavingMain] = useState(false);

  // Form B: Sub Department Modal State (strictly separate form/modal)
  const [showSubModal, setShowSubModal] = useState(false);
  const [subParentDept, setSubParentDept] = useState(null);
  const [editSubDept, setEditSubDept] = useState(null);
  const [subForm, setSubForm] = useState(EMPTY_DEPARTMENT_FORM);
  const [subErrors, setSubErrors] = useState({});
  const [subHeadSearch, setSubHeadSearch] = useState("");
  const [savingSub, setSavingSub] = useState(false);

  // Delete Modal State
  const [showDeleteModal, setShowDeleteModal] = useState(false);
  const [deptToDelete, setDeptToDelete] = useState(null);

  //--------------------------------------------------
  // FETCH MAIN DEPARTMENTS (ParentDepartmentId IS NULL)
  //--------------------------------------------------

  const fetchMainDepartments = useCallback(async () => {
    try {
      const res = await getDepartmentRoots({ cacheTTL: 0 });
      const cleaned = extractCollection(res.data)
        .filter((dept) => {
          const parentRaw = dept?.parentDepartmentId ?? dept?.ParentDepartmentId ?? null;
          return parentRaw === null || parentRaw === undefined || parentRaw === "";
        })
        .map((dept) => ({
          ...dept,
          id: getDepartmentNumericId(dept),
          department_Id: dept?.department_Id ?? dept?.Department_Id ?? null,
          subDepartmentCount: Math.max(
            0,
            Number(dept?.subDepartmentCount ?? dept?.SubDepartmentCount ?? 0)
          ),
          membersCount: Math.max(0, Number(dept?.membersCount ?? 0)),
        }));

      setMainDepartments(cleaned);
    } catch {
      toastError("Failed to load departments.");
    }
  }, []);

  const fetchChildrenForParent = useCallback(async (parentId) => {
    const numericParentId = Number(parentId);
    if (!Number.isFinite(numericParentId) || numericParentId <= 0) {
      setSubDepartments([]);
      return [];
    }

    setLoadingChildren(true);
    try {
      const res = await getDepartmentChildren(numericParentId, { cacheTTL: 0 });
      const children = extractCollection(res.data).map((dept) => ({
        ...dept,
        id: getDepartmentNumericId(dept),
        department_Id: dept?.department_Id ?? dept?.Department_Id ?? null,
        parentDepartmentId:
          Number(dept?.parentDepartmentId ?? dept?.ParentDepartmentId ?? numericParentId),
        membersCount: Math.max(0, Number(dept?.membersCount ?? 0)),
      }));

      setSubDepartments(children);
      setMainDepartments((prev) =>
        prev.map((parent) =>
          parent.id === numericParentId
            ? { ...parent, subDepartmentCount: children.length }
            : parent
        )
      );
      return children;
    } catch {
      setSubDepartments([]);
      toastError("Failed to load sub-departments.");
      return [];
    } finally {
      setLoadingChildren(false);
    }
  }, []);

  const fetchEmployees = useCallback(async () => {
    try {
      const res = await getEmployees({ cacheTTL: 60 * 1000 });
      const empData = extractCollection(res.data);
      setEmployees(empData);
    } catch {
      toastError("Failed to load employees.");
    }
  }, []);

  useEffect(() => {
    void fetchMainDepartments();
    void fetchEmployees();
  }, [fetchMainDepartments, fetchEmployees]);

  useEffect(() => {
    const closeMenu = (event) => {
      const target = event?.target;
      if (
        !(target && typeof target.closest === "function") ||
        !target.closest(".dept-menu-wrapper")
      ) {
        setActiveMenu(null);
      }
    };

    window.addEventListener("click", closeMenu);
    return () => window.removeEventListener("click", closeMenu);
  }, []);

  const normalizedEmployees = useMemo(
    () =>
      employees.map((emp) => ({
        id: emp.employee_Id || emp.employee_id || emp.id,
        label:
          emp.name ||
          `${emp.firstName || ""} ${emp.lastName || ""}`.trim() ||
          "Employee",
        department: emp.department || emp.dept || "",
        department_Id: emp.department_Id || emp.departmentId || null,
      })),
    [employees]
  );

  const employeeOptions = useMemo(
    () => normalizedEmployees.map((emp) => ({ id: emp.id, label: emp.label })),
    [normalizedEmployees]
  );

  const getMembersForDepartment = useCallback(
    (dept) => {
      const activeDepartment = normalizeDepartmentName(dept?.departmentName);
      if (!activeDepartment) {
        return [];
      }

      const deptCode = String(dept?.department_Id || "").trim();
      return normalizedEmployees.filter((employee) => {
        if (deptCode && employee.department_Id && employee.department_Id === deptCode) {
          return true;
        }
        return normalizeDepartmentName(employee.department) === activeDepartment;
      });
    },
    [normalizedEmployees]
  );

  const selectedDepartmentMembers = useMemo(
    () => (selectedDept ? getMembersForDepartment(selectedDept) : []),
    [getMembersForDepartment, selectedDept]
  );

  //--------------------------------------------------
  // EXPAND / COLLAPSE MAIN DEPARTMENT
  //--------------------------------------------------

  const handleToggleExpandParent = async (dept) => {
    const parentId = getDepartmentNumericId(dept);
    if (!parentId) {
      return;
    }

    if (expandedParentId === parentId) {
      setExpandedParentId(null);
      setSubDepartments([]);
      return;
    }

    setExpandedParentId(parentId);
    setSubDepartments([]);
    await fetchChildrenForParent(parentId);
  };

  //--------------------------------------------------
  // FORM A: ADD / EDIT MAIN DEPARTMENT
  //--------------------------------------------------

  const openAddMainModal = () => {
    setEditMainDept(null);
    setMainErrors({});
    setMainHeadSearch("");
    setMainForm(EMPTY_DEPARTMENT_FORM);
    setShowMainModal(true);
  };

  const openEditMainModal = (dept) => {
    const id = getDepartmentNumericId(dept);
    if (!id) {
      toastError("Unable to edit department.");
      setActiveMenu(null);
      return;
    }

    setEditMainDept(dept);
    setMainErrors({});
    setMainForm({
      name: dept.departmentName || "",
      head: dept.departmentHead || "",
      building: dept.building || "",
      status: dept.status || "",
    });
    setMainHeadSearch(dept.departmentHead || "");
    setShowMainModal(true);
    setActiveMenu(null);
  };

  const closeMainModal = () => {
    if (savingMain) return;
    setShowMainModal(false);
    setEditMainDept(null);
    setMainErrors({});
    setMainForm(EMPTY_DEPARTMENT_FORM);
  };

  const handleMainFormChange = (event) => {
    const { name, value } = event.target;
    const draft = {
      ...mainForm,
      [name]: name === "name" || name === "building" ? value.replace(/^\s+/g, "") : value,
    };
    setMainForm(draft);
    setMainErrors((prev) => {
      const next = { ...prev, [name]: validateDepartmentField(name, draft) };
      return Object.fromEntries(Object.entries(next).filter(([, err]) => err));
    });
  };

  const handleMainDeptSubmit = async () => {
    const trimmed = {
      name: mainForm.name.trim().replace(/\s+/g, " "),
      head: mainForm.head.trim(),
      building: mainForm.building.trim().replace(/\s+/g, " "),
      status: mainForm.status.trim(),
    };
    setMainForm(trimmed);

    const validationErrors = buildFormErrors(trimmed);
    setMainErrors(validationErrors);
    if (Object.keys(validationErrors).length > 0) {
      return;
    }

    const editId = getDepartmentNumericId(editMainDept);
    const matchingMembersCount = normalizedEmployees.filter(
      (employee) => normalizeDepartmentName(employee.department) === normalizeDepartmentName(trimmed.name)
    ).length;

    const payload = {
      ...(editId ? { id: editId } : {}),
      department_Id: editMainDept?.department_Id || generateDepartmentCode(),
      departmentName: trimmed.name,
      departmentHead: trimmed.head,
      membersCount: matchingMembersCount,
      building: trimmed.building,
      status: trimmed.status,
      parentDepartmentId: null,
    };

    try {
      setSavingMain(true);
      if (editId) {
        await updateDepartment(editId, payload, {
          headers: { "Content-Type": "application/json" },
        });
        toastSuccess("Department updated successfully.");
      } else {
        await createDepartment(payload, {
          headers: { "Content-Type": "application/json" },
        });
        toastSuccess("Main department added successfully.");
      }

      closeMainModal();
      await fetchMainDepartments();
      if (editId && expandedParentId === editId) {
        await fetchChildrenForParent(editId);
      }
    } catch (error) {
      toastError(error.response?.data?.message || "Unable to save department.");
    } finally {
      setSavingMain(false);
    }
  };

  //--------------------------------------------------
  // FORM B: ADD / EDIT SUB DEPARTMENT (Separate Modal)
  //--------------------------------------------------

  const openAddSubModal = (parentDept) => {
    const parentId = getDepartmentNumericId(parentDept);
    if (!parentId) {
      toastError("Invalid parent department.");
      return;
    }

    setEditSubDept(null);
    setSubParentDept(parentDept);
    setSubErrors({});
    setSubHeadSearch("");
    setSubForm(EMPTY_DEPARTMENT_FORM);
    setShowSubModal(true);
    setActiveMenu(null);
  };

  const openEditSubModal = (subDept, parentDept) => {
    const subId = getDepartmentNumericId(subDept);
    const parentId = getDepartmentNumericId(parentDept);
    if (!subId || !parentId) {
      toastError("Unable to edit sub-department.");
      setActiveMenu(null);
      return;
    }

    setEditSubDept(subDept);
    setSubParentDept(parentDept);
    setSubErrors({});
    setSubForm({
      name: subDept.departmentName || "",
      head: subDept.departmentHead || "",
      building: subDept.building || "",
      status: subDept.status || "",
    });
    setSubHeadSearch(subDept.departmentHead || "");
    setShowSubModal(true);
    setActiveMenu(null);
  };

  const closeSubModal = () => {
    if (savingSub) return;
    setShowSubModal(false);
    setEditSubDept(null);
    setSubParentDept(null);
    setSubErrors({});
    setSubForm(EMPTY_DEPARTMENT_FORM);
  };

  const handleSubFormChange = (event) => {
    const { name, value } = event.target;
    const draft = {
      ...subForm,
      [name]: name === "name" || name === "building" ? value.replace(/^\s+/g, "") : value,
    };
    setSubForm(draft);
    setSubErrors((prev) => {
      const next = { ...prev, [name]: validateDepartmentField(name, draft) };
      return Object.fromEntries(Object.entries(next).filter(([, err]) => err));
    });
  };

  const handleSubDeptSubmit = async () => {
    const parentId = getDepartmentNumericId(subParentDept);
    if (!parentId) {
      toastError("Parent department is required.");
      return;
    }

    const trimmed = {
      name: subForm.name.trim().replace(/\s+/g, " "),
      head: subForm.head.trim(),
      building: subForm.building.trim().replace(/\s+/g, " "),
      status: subForm.status.trim(),
    };
    setSubForm(trimmed);

    const validationErrors = buildFormErrors(trimmed);
    setSubErrors(validationErrors);
    if (Object.keys(validationErrors).length > 0) {
      return;
    }

    const editId = getDepartmentNumericId(editSubDept);
    const matchingMembersCount = normalizedEmployees.filter(
      (employee) => normalizeDepartmentName(employee.department) === normalizeDepartmentName(trimmed.name)
    ).length;

    const payload = {
      ...(editId ? { id: editId } : {}),
      department_Id: editSubDept?.department_Id || generateDepartmentCode(),
      departmentName: trimmed.name,
      departmentHead: trimmed.head,
      membersCount: matchingMembersCount,
      building: trimmed.building,
      status: trimmed.status,
      parentDepartmentId: parentId,
    };

    try {
      setSavingSub(true);
      if (editId) {
        await updateDepartment(editId, payload, {
          headers: { "Content-Type": "application/json" },
        });
        toastSuccess("Sub-department updated successfully.");
      } else {
        await createDepartment(payload, {
          headers: { "Content-Type": "application/json" },
        });
        toastSuccess("Sub-department added successfully.");
      }

      closeSubModal();
      setExpandedParentId(parentId);
      await fetchChildrenForParent(parentId);
      await fetchMainDepartments();
    } catch (error) {
      toastError(error.response?.data?.message || "Unable to save sub-department.");
    } finally {
      setSavingSub(false);
    }
  };

  //--------------------------------------------------
  // DELETE
  //--------------------------------------------------

  const handleDeleteClick = (dept) => {
    const id = getDepartmentNumericId(dept);
    if (!id) {
      toastError("Unable to delete department.");
      setActiveMenu(null);
      return;
    }

    setDeptToDelete(dept);
    setShowDeleteModal(true);
    setActiveMenu(null);
  };

  const confirmDelete = async () => {
    if (!deptToDelete) return;
    const id = getDepartmentNumericId(deptToDelete);
    if (!id) {
      toastError("Unable to delete department.");
      setShowDeleteModal(false);
      setDeptToDelete(null);
      return;
    }

    const deletedParentId =
      Number(deptToDelete?.parentDepartmentId ?? deptToDelete?.ParentDepartmentId ?? 0) || null;

    try {
      await deleteDepartment(id, {
        headers: { "Content-Type": "application/json" },
      });

      toastSuccess("Department deleted successfully.");
      setShowDeleteModal(false);
      setDeptToDelete(null);

      if (deletedParentId && expandedParentId === deletedParentId) {
        await fetchChildrenForParent(deletedParentId);
      } else if (expandedParentId === id) {
        setExpandedParentId(null);
        setSubDepartments([]);
      }

      await fetchMainDepartments();
    } catch (error) {
      toastError(error?.response?.data?.message || "Unable to delete department.");
    }
  };

  //--------------------------------------------------
  // ESCAPE HANDLER FOR MEMBERS MODAL
  //--------------------------------------------------

  useEffect(() => {
    if (!selectedDept) {
      return undefined;
    }

    const previousOverflow = document.body.style.overflow;
    document.body.style.overflow = "hidden";

    const handleEscape = (event) => {
      if (event.key === "Escape") {
        setSelectedDept(null);
      }
    };

    window.addEventListener("keydown", handleEscape);
    return () => {
      window.removeEventListener("keydown", handleEscape);
      document.body.style.overflow = previousOverflow;
    };
  }, [selectedDept]);

  //--------------------------------------------------
  // UI RENDERING
  //--------------------------------------------------

  return (
    <div className="dept-page">
      {/* HEADER */}
      <div className="dept-header">
        <div>
          <h2>Departments</h2>
          <p>Manage company departments</p>
        </div>

        <button className="add-btn" onClick={openAddMainModal}>
          + Add Department
        </button>
      </div>

      {/* MAIN DEPARTMENTS GRID (ONLY ParentDepartmentId IS NULL) */}
      <div className="dept-grid">
        {mainDepartments.map((dept, index) => {
          const parentId = getDepartmentNumericId(dept);
          const cardKey = parentId || `${dept.departmentName || "department"}-${index}`;
          const isExpanded = Boolean(parentId && expandedParentId === parentId);
          const directEmployees = getMembersForDepartment(dept);
          const subCount = isExpanded
            ? subDepartments.length
            : Number(dept.subDepartmentCount || 0);

          return (
            <React.Fragment key={cardKey}>
              <div
                className={`dept-card ${isExpanded ? "expanded" : ""}`}
                onClick={() => handleToggleExpandParent(dept)}
              >
                <div className="dept-menu-wrapper">
                  <button
                    className="dept-menu-btn"
                    onClick={(event) => {
                      event.stopPropagation();
                      setActiveMenu(activeMenu === cardKey ? null : cardKey);
                    }}
                  >
                    ⋮
                  </button>

                  {activeMenu === cardKey && (
                    <div
                      className="dept-popup-menu"
                      onClick={(event) => event.stopPropagation()}
                    >
                      <button
                        onClick={() => {
                          setExpandedParentId(parentId);
                          void fetchChildrenForParent(parentId);
                          openAddSubModal(dept);
                        }}
                      >
                        + Add Sub Dept
                      </button>
                      <button
                        onClick={() => {
                          setActiveMenu(null);
                          setSelectedDept(dept);
                        }}
                      >
                        View Members
                      </button>
                      <button onClick={() => openEditMainModal(dept)}>Edit</button>
                      <button
                        className="delete"
                        onClick={() => handleDeleteClick(dept)}
                      >
                        Delete
                      </button>
                    </div>
                  )}
                </div>

                <div className="dept-top">
                  <div className="dept-icon">
                    <FaUsers />
                  </div>
                  <span
                    className={
                      dept.status === "Active"
                        ? "dept-status active"
                        : "dept-status inactive"
                    }
                  >
                    {dept.status}
                  </span>
                </div>

                <div className="dept-card-meta-row">
                  <span className="dept-hierarchy-badge">Main Department</span>
                </div>

                <h3 title={dept.departmentName}>{dept.departmentName}</h3>

                <p className="dept-head" title={dept.departmentHead}>
                  Head: {dept.departmentHead || "Unassigned"}
                </p>

                <button
                  type="button"
                  className="dept-expand-btn"
                  aria-expanded={isExpanded}
                  onClick={(event) => {
                    event.stopPropagation();
                    void handleToggleExpandParent(dept);
                  }}
                >
                  {isExpanded ? <FaChevronDown /> : <FaChevronRight />}
                  <span>
                    {subCount} {subCount === 1 ? "Sub-Department" : "Sub-Departments"}
                  </span>
                </button>

                <div className="dept-footer">
                  <button
                    type="button"
                    className="dept-footer-btn"
                    onClick={(event) => {
                      event.stopPropagation();
                      setSelectedDept(dept);
                    }}
                  >
                    👥 {directEmployees.length} members
                  </button>
                  <span>📍 {dept.building}</span>
                </div>
              </div>

              {isExpanded && (
                <div className="dept-parent-container">
                  <div className="dept-parent-container-header">
                    <div className="dept-parent-container-title">
                      <h4>{dept.departmentName}</h4>
                      <span
                        className={
                          dept.status === "Active"
                            ? "dept-status active"
                            : "dept-status inactive"
                        }
                      >
                        {dept.status}
                      </span>
                      {dept.departmentHead ? (
                        <span className="dept-parent-container-head">
                          Head: {dept.departmentHead}
                        </span>
                      ) : null}
                    </div>

                    <div className="dept-parent-container-actions">
                      <button
                        type="button"
                        className="dept-collapse-btn"
                        onClick={() => handleToggleExpandParent(dept)}
                      >
                        <FaChevronDown /> Collapse
                      </button>
                      <button
                        type="button"
                        className="add-btn"
                        onClick={() => openAddSubModal(dept)}
                      >
                        + Add Sub Department
                      </button>
                    </div>
                  </div>

                  {loadingChildren ? (
                    <div className="dept-sub-empty">
                      <p>Loading sub-departments...</p>
                    </div>
                  ) : subDepartments.length > 0 ? (
                    <div className="dept-subgrid">
                      {subDepartments.map((subDept, subIndex) => {
                        const subId = getDepartmentNumericId(subDept);
                        const subCardKey =
                          subId || `${subDept.departmentName || "sub"}-${subIndex}`;
                        const subEmployees = getMembersForDepartment(subDept);

                        return (
                          <div
                            className="dept-card dept-subcard"
                            key={subCardKey}
                            onClick={() => setSelectedDept(subDept)}
                          >
                            <div className="dept-menu-wrapper">
                              <button
                                className="dept-menu-btn"
                                onClick={(event) => {
                                  event.stopPropagation();
                                  setActiveMenu(
                                    activeMenu === subCardKey ? null : subCardKey
                                  );
                                }}
                              >
                                ⋮
                              </button>

                              {activeMenu === subCardKey && (
                                <div
                                  className="dept-popup-menu"
                                  onClick={(event) => event.stopPropagation()}
                                >
                                  <button
                                    onClick={() => {
                                      setActiveMenu(null);
                                      setSelectedDept(subDept);
                                    }}
                                  >
                                    View Members
                                  </button>
                                  <button
                                    onClick={() => openEditSubModal(subDept, dept)}
                                  >
                                    Edit
                                  </button>
                                  <button
                                    className="delete"
                                    onClick={() => handleDeleteClick(subDept)}
                                  >
                                    Delete
                                  </button>
                                </div>
                              )}
                            </div>

                            <div className="dept-top">
                              <div className="dept-icon">
                                <FaUsers />
                              </div>
                              <span
                                className={
                                  subDept.status === "Active"
                                    ? "dept-status active"
                                    : "dept-status inactive"
                                }
                              >
                                {subDept.status}
                              </span>
                            </div>

                            <div className="dept-card-meta-row">
                              <span className="dept-hierarchy-badge sub">
                                Sub-Department · {dept.departmentName}
                              </span>
                            </div>

                            <h3 title={subDept.departmentName}>
                              {subDept.departmentName}
                            </h3>

                            <p className="dept-head" title={subDept.departmentHead}>
                              Head: {subDept.departmentHead || "Unassigned"}
                            </p>

                            <div className="dept-footer">
                              <button
                                type="button"
                                className="dept-footer-btn"
                                onClick={(event) => {
                                  event.stopPropagation();
                                  setSelectedDept(subDept);
                                }}
                              >
                                👥 {subEmployees.length} members
                              </button>
                              <span>📍 {subDept.building}</span>
                            </div>
                          </div>
                        );
                      })}
                    </div>
                  ) : (
                    <div className="dept-sub-empty">
                      <p>No sub-departments under {dept.departmentName} yet.</p>
                      <button
                        type="button"
                        className="add-btn"
                        onClick={() => openAddSubModal(dept)}
                      >
                        + Add Sub Department
                      </button>
                    </div>
                  )}
                </div>
              )}
            </React.Fragment>
          );
        })}
      </div>

      {/* FORM A: ADD / EDIT MAIN DEPARTMENT MODAL */}
      {showMainModal && (
        <div className="dept-modal-overlay" onClick={closeMainModal}>
          <div
            className="dept-modal-box"
            onClick={(event) => event.stopPropagation()}
          >
            <div className="dept-modal-header">
              <h3>{editMainDept ? "Edit Department" : "Add Department"}</h3>
              <button
                type="button"
                className="dept-modal-close"
                onClick={closeMainModal}
                aria-label="Close"
              >
                ✕
              </button>
            </div>

            <DepartmentFormFields
              idPrefix="main-dept"
              nameLabel="Department Name"
              form={mainForm}
              errors={mainErrors}
              headSearch={mainHeadSearch}
              onHeadSearchChange={setMainHeadSearch}
              employeeOptions={employeeOptions}
              onChange={handleMainFormChange}
              onSelectHead={(headLabel) => {
                setMainForm((prev) => ({ ...prev, head: headLabel }));
                setMainHeadSearch(headLabel);
                setMainErrors((prev) => ({ ...prev, head: "" }));
              }}
            />

            <div className="dept-modal-btns">
              <button onClick={closeMainModal} disabled={savingMain}>
                Cancel
              </button>
              <button
                className="dept-save-btn"
                onClick={handleMainDeptSubmit}
                disabled={savingMain}
              >
                {savingMain
                  ? editMainDept
                    ? "Updating..."
                    : "Saving..."
                  : editMainDept
                    ? "Update"
                    : "Save"}
              </button>
            </div>
          </div>
        </div>
      )}

      {/* FORM B: ADD / EDIT SUB DEPARTMENT MODAL (Strictly Separate) */}
      {showSubModal && subParentDept && (
        <div className="dept-modal-overlay" onClick={closeSubModal}>
          <div
            className="dept-modal-box"
            onClick={(event) => event.stopPropagation()}
          >
            <div className="dept-modal-header">
              <h3>{editSubDept ? "Edit Sub Department" : "Add Sub Department"}</h3>
              <button
                type="button"
                className="dept-modal-close"
                onClick={closeSubModal}
                aria-label="Close"
              >
                ✕
              </button>
            </div>

            <div className="dept-parent-readonly-banner">
              Parent Department: <span>{subParentDept.departmentName}</span>
            </div>

            <DepartmentFormFields
              idPrefix="sub-dept"
              nameLabel="Sub Department Name"
              form={subForm}
              errors={subErrors}
              headSearch={subHeadSearch}
              onHeadSearchChange={setSubHeadSearch}
              employeeOptions={employeeOptions}
              onChange={handleSubFormChange}
              onSelectHead={(headLabel) => {
                setSubForm((prev) => ({ ...prev, head: headLabel }));
                setSubHeadSearch(headLabel);
                setSubErrors((prev) => ({ ...prev, head: "" }));
              }}
            />

            <div className="dept-modal-btns">
              <button onClick={closeSubModal} disabled={savingSub}>
                Cancel
              </button>
              <button
                className="dept-save-btn"
                onClick={handleSubDeptSubmit}
                disabled={savingSub}
              >
                {savingSub
                  ? editSubDept
                    ? "Updating..."
                    : "Saving..."
                  : editSubDept
                    ? "Update"
                    : "Save"}
              </button>
            </div>
          </div>
        </div>
      )}

      {/* DELETE MODAL */}
      {showDeleteModal && (
        <div className="delete-overlay">
          <div className="delete-modal">
            <h3>Confirm Delete</h3>
            <p>
              Are you sure you want to delete{" "}
              <strong>{deptToDelete?.departmentName || "this department"}</strong>?
            </p>
            <div className="delete-actions">
              <button
                className="cancel-btn"
                onClick={() => setShowDeleteModal(false)}
              >
                Cancel
              </button>
              <button className="confirm-delete-btn" onClick={confirmDelete}>
                Delete
              </button>
            </div>
          </div>
        </div>
      )}

      {/* MEMBERS MODAL */}
      {selectedDept && (
        <div
          className="dept-members-overlay"
          onClick={() => setSelectedDept(null)}
        >
          <div
            className="dept-members-modal"
            onClick={(event) => event.stopPropagation()}
          >
            <div className="dept-members-modal-header">
              <div>
                <h3>{selectedDept.departmentName}</h3>
                <p>{selectedDepartmentMembers.length} assigned members</p>
              </div>
              <button
                type="button"
                className="dept-members-close"
                onClick={() => setSelectedDept(null)}
                aria-label="Close department members"
              >
                <FaTimes aria-hidden="true" />
              </button>
            </div>

            <div className="dept-members-list">
              {selectedDepartmentMembers.length > 0 ? (
                selectedDepartmentMembers.map((member) => (
                  <div
                    className="dept-member-row"
                    key={member.id || member.label}
                  >
                    <span className="dept-member-avatar">
                      {member.label.substring(0, 2).toUpperCase()}
                    </span>
                    <div>
                      <strong>{member.label}</strong>
                      <p>{member.id || "No employee code"}</p>
                    </div>
                  </div>
                ))
              ) : (
                <p className="dept-members-empty-state">
                  No employees are assigned to this department yet.
                </p>
              )}
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

export default Departments;
