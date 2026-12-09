import React, { useEffect, useMemo, useState } from "react";
import { FaChevronDown, FaChevronRight, FaTimes, FaUsers } from "react-icons/fa";
import { toastSuccess, toastError } from "@/components/common/Toast/toastService";
import "./Departments.css";

import { extractCollection } from "../utils/collections";
import {
  createDepartment,
  deleteDepartment,
  getDepartments,
  updateDepartment,
} from "../services/departmentService";
import { getEmployees } from "../services/employeeService";

const EMPTY_DEPARTMENT_FORM = {
  name: "",
  head: "",
  building: "",
  status: "",
  parentDepartmentId: ""
};

const normalizeDepartmentName = (value) =>
String(value || "").
trim().
toLowerCase();

const getDepartmentRecordId = (department) => {
  const value =
  department?.id ??
  department?.departmentId ??
  department?.department_Id ??
  department?.departmentID ??
  department?.Department_Id ??
  null;

  if (value === null || value === undefined) {
    return null;
  }

  if (
  typeof value === "string" &&
  !value.trim())
  {
    return null;
  }

  return value;
};

const hasDepartmentIdentifier = (value) => {
  if (value === null || value === undefined) {
    return false;
  }

  if (
  typeof value === "string" &&
  !value.trim())
  {
    return false;
  }

  return true;
};

const buildDepartmentIdentifierFields = (
value) =>
{
  if (!hasDepartmentIdentifier(value)) {
    return {};
  }

  return {
    id: value,
    department_Id: value,
    departmentId: value
  };
};

function Departments() {

  const [departments, setDepartments] =
  useState([]);

  const [employees, setEmployees] =
  useState([]);

  const [selectedDept, setSelectedDept] =
  useState(null);

  const [showModal, setShowModal] =
  useState(false);

  const [editId, setEditId] =
  useState(null);

  const [activeMenu, setActiveMenu] =
  useState(null);

  const [saving, setSaving] =
  useState(false);

  const [errors, setErrors] =
  useState({});

  const [showDeleteModal, setShowDeleteModal] =
  useState(false);

  const [deptToDelete, setDeptToDelete] =
  useState(null);

  const [headSearch, setHeadSearch] =
  useState("");

  const [newDept, setNewDept] =
  useState(EMPTY_DEPARTMENT_FORM);

  const [modalMode, setModalMode] =
  useState("main");

  const [expandedParents, setExpandedParents] =
  useState({});

  //--------------------------------------------------
  // FETCH DEPARTMENTS
  //--------------------------------------------------

  const fetchDepartments = async () => {

    try {

      const res = await getDepartments();

      const cleaned = extractCollection(
        res.data
      ).map((dept) => ({
        ...buildDepartmentIdentifierFields(
          getDepartmentRecordId(dept)
        ),
        ...dept,
        id:
        getDepartmentRecordId(dept) ??
        dept?.id ??
        null,
        department_Id:
        dept?.department_Id ??
        getDepartmentRecordId(dept) ??
        null,
        departmentId:
        dept?.departmentId ??
        dept?.department_Id ??
        getDepartmentRecordId(dept) ??
        null,
        membersCount: Math.max(
          0,
          Number(dept.membersCount || 0)
        )
      }));

      setDepartments(cleaned);

    }

    catch {

      toastError(
        "Failed to load departments."
      );

    }

  };

  //--------------------------------------------------
  // FETCH EMPLOYEES
  //--------------------------------------------------

  const fetchEmployees = async () => {

    try {

      const res = await getEmployees({
        cacheTTL: 60 * 1000
      });

      const empData = extractCollection(
        res.data
      );

      setEmployees(empData);

    }

    catch {

      toastError(
        "Failed to load employees."
      );

    }

  };

  //--------------------------------------------------
  // EFFECTS
  //--------------------------------------------------

  useEffect(() => {

    fetchDepartments();
    fetchEmployees();

  }, []);

  useEffect(() => {

    const closeMenu = (event) => {
      const target =
      event?.target;

      if (
      !(
      target &&
      typeof target.closest === "function") ||

      !target.closest(
        ".dept-menu-wrapper"
      ))
      {

        setActiveMenu(null);

      }

    };

    window.addEventListener(
      "click",
      closeMenu
    );

    return () =>
    window.removeEventListener(
      "click",
      closeMenu
    );

  }, []);

  //--------------------------------------------------
  // EMPLOYEE OPTIONS
  //--------------------------------------------------

  const normalizedEmployees = useMemo(
    () =>
    employees.map((emp) => ({
      id:
      emp.employee_Id ||
      emp.employee_id ||
      emp.id,

      label:
      emp.name ||
      `${emp.firstName || ""} ${emp.lastName || ""}`.
      trim() ||
      "Employee",

      department:
      emp.department ||
      emp.dept ||
      "",

      departmentId:
      emp.departmentId ??
      emp.DepartmentId ??
      emp.deptId ??
      null
    })),
    [employees]
  );

  const employeeOptions = useMemo(
    () =>
    normalizedEmployees.map((emp) => ({
      id: emp.id,
      label: emp.label
    })),
    [normalizedEmployees]
  );

  //--------------------------------------------------
  // SELECTED DEPARTMENT MEMBERS
  //--------------------------------------------------

  const selectedDepartmentMembers =
  useMemo(() => {

    const activeDepartment =
    normalizeDepartmentName(
      selectedDept?.departmentName
    );

    if (!activeDepartment) {

      return [];

    }

    return normalizedEmployees.filter(
      (employee) =>
      normalizeDepartmentName(
        employee.department
      ) === activeDepartment
    );

  }, [
  selectedDept,
  normalizedEmployees]
  );

  const departmentHierarchy = useMemo(() => {
    const byId = new Map();
    departments.forEach((dept) => {
      const id = Number(dept?.id ?? getDepartmentRecordId(dept));
      if (Number.isFinite(id) && id > 0) {
        byId.set(id, dept);
      }
    });

    const childrenByParentId = new Map();
    const roots = [];

    departments.forEach((dept) => {
      const parentIdRaw = dept?.parentDepartmentId ?? dept?.ParentDepartmentId ?? null;
      const parentId = parentIdRaw !== null && parentIdRaw !== undefined && parentIdRaw !== ""
        ? Number(parentIdRaw)
        : null;

      if (parentId && byId.has(parentId)) {
        if (!childrenByParentId.has(parentId)) {
          childrenByParentId.set(parentId, []);
        }
        childrenByParentId.get(parentId).push(dept);
      } else {
        roots.push(dept);
      }
    });

    return { roots, childrenByParentId, byId };
  }, [departments]);

  const blockedParentIds = useMemo(() => {
    const blocked = new Set();
    if (!editId) {
      return blocked;
    }

    const editNumericId = Number(editId);
    if (!Number.isFinite(editNumericId)) {
      return blocked;
    }

    const stack = [editNumericId];
    while (stack.length > 0) {
      const currentId = stack.pop();
      if (blocked.has(currentId)) {
        continue;
      }
      blocked.add(currentId);
      const children = departmentHierarchy.childrenByParentId.get(currentId) || [];
      children.forEach((child) => {
        const childId = Number(child?.id ?? getDepartmentRecordId(child));
        if (Number.isFinite(childId)) {
          stack.push(childId);
        }
      });
    }

    return blocked;
  }, [departmentHierarchy.childrenByParentId, editId]);

  const mainDepartmentsList = useMemo(
    () =>
      departments.filter((dept) => {
        const parentIdRaw = dept?.parentDepartmentId ?? dept?.ParentDepartmentId ?? null;
        return parentIdRaw === null || parentIdRaw === undefined || parentIdRaw === "";
      }),
    [departments]
  );

  const editHasChildren = useMemo(() => {
    if (!editId) {
      return false;
    }
    const editNumericId = Number(editId);
    return Number.isFinite(editNumericId) &&
      (departmentHierarchy.childrenByParentId.get(editNumericId)?.length || 0) > 0;
  }, [departmentHierarchy.childrenByParentId, editId]);

  // Strictly two levels: only Main Departments (excluding self) can be chosen as parent.
  const parentDepartmentOptions = useMemo(
    () =>
      mainDepartmentsList.filter((dept) => {
        const id = Number(dept?.id ?? getDepartmentRecordId(dept));
        return Number.isFinite(id) && !blockedParentIds.has(id);
      }),
    [blockedParentIds, mainDepartmentsList]
  );

  const toggleParentExpand = (parentId) => {
    setExpandedParents((prev) => ({
      ...prev,
      [parentId]: !prev[parentId]
    }));
  };

  //--------------------------------------------------
  // VALIDATION
  //--------------------------------------------------

  const validateField = (
  name,
  draft = newDept) =>
  {

    const value = String(
      draft[name] ?? ""
    ).trim();

    //--------------------------------------
    // NAME
    //--------------------------------------

    if (name === "name") {

      if (!value)
      return "Department Name is required";

      if (value.length > 25) {

        return "Department Name cannot exceed 25 characters";

      }

      if (
      !/^(?=.*[A-Za-z])[A-Za-z\s-]+$/.test(
        value
      ))
      {

        return "Department Name must contain only alphabets and hyphen";

      }

      if (
      (value.match(/-/g) || []).length > 1)
      {

        return "Only 1 hyphen (-) is allowed";

      }

      return "";

    }

    //--------------------------------------
    // HEAD
    //--------------------------------------

    if (name === "head") {

      return "";

    }

    //--------------------------------------
    // BUILDING
    //--------------------------------------

    if (name === "building") {

      if (!value)
      return "Building is required";

      if (value.length > 25) {

        return "Building cannot exceed 25 characters";

      }

      if (
      !/^(?=.*[A-Za-z])[A-Za-z\s-]+$/.test(
        value
      ))
      {

        return "Building must contain only alphabets and hyphen";

      }

      if (
      (value.match(/-/g) || []).length > 1)
      {

        return "Only 1 hyphen (-) is allowed";

      }

      return "";

    }

    //--------------------------------------
    // STATUS
    //--------------------------------------

    if (name === "status") {

      return value ?
      "" :
      "Status is required";

    }

    return "";

  };

  //--------------------------------------------------
  // VALIDATE FORM
  //--------------------------------------------------

  const validateForm = (
  draft = newDept) =>
  {

    const nextErrors = {

      name: validateField(
        "name",
        draft
      ),

      head: "",

      building: validateField(
        "building",
        draft
      ),

      status: validateField(
        "status",
        draft
      )

    };

    const cleanedErrors =
    Object.fromEntries(
      Object.entries(nextErrors).filter(
        ([, value]) => value
      )
    );

    setErrors(cleanedErrors);

    return (
      Object.keys(cleanedErrors).
      length === 0);

  };

  //--------------------------------------------------
  // HANDLE CHANGE
  //--------------------------------------------------

  const handleChange = (event) => {

    const { name, value } =
    event.target;

    const draft = {

      ...newDept,

      [name]:
      name === "name" ||
      name === "building" ?
      value.replace(/^\s+/g, "") :
      value

    };

    setNewDept(draft);

    setErrors((prev) => {

      const nextErrors = {

        ...prev,

        [name]: validateField(
          name,
          draft
        )

      };

      return Object.fromEntries(
        Object.entries(nextErrors).filter(
          ([, error]) => error
        )
      );

    });

  };

  //--------------------------------------------------
  // OPEN MODAL
  //--------------------------------------------------

  const openCreateModal = (defaultParentId = "") => {

    setEditId(null);

    setErrors({});

    setHeadSearch("");

    const hasPresetParent = Boolean(defaultParentId);
    setModalMode(hasPresetParent ? "sub" : "main");

    setNewDept({
      ...EMPTY_DEPARTMENT_FORM,
      parentDepartmentId: hasPresetParent ? String(defaultParentId) : ""
    });

    setShowModal(true);

  };

  //--------------------------------------------------
  // CLOSE MODAL
  //--------------------------------------------------

  const closeModal = () => {

    if (saving) return;

    setShowModal(false);

    setEditId(null);

    setModalMode("main");

    setErrors({});

    setNewDept(
      EMPTY_DEPARTMENT_FORM
    );

  };

  //--------------------------------------------------
  // HANDLE SUBMIT
  //--------------------------------------------------

  const handleSubmit = async () => {

    const trimmed = {

      ...newDept,

      name: newDept.name.
      trim().
      replace(/\s+/g, " "),

      head: newDept.head.trim(),

      building: newDept.building.
      trim().
      replace(/\s+/g, " "),

      status: newDept.status.trim()

    };

    const trimmedDepartmentMembers =
    normalizedEmployees.filter(
      (employee) =>
      normalizeDepartmentName(
        employee.department
      ) ===
      normalizeDepartmentName(
        trimmed.name
      )
    );

    setNewDept(trimmed);

    if (!validateForm(trimmed))
    return;

    const resolvedParentId =
    trimmed.parentDepartmentId !== "" && trimmed.parentDepartmentId !== null && trimmed.parentDepartmentId !== undefined
      ? Number(trimmed.parentDepartmentId)
      : null;

    const payload = {

      departmentName: trimmed.name,

      departmentHead: trimmed.head,

      membersCount: trimmedDepartmentMembers.length,

      building: trimmed.building,

      status: trimmed.status,

      parentDepartmentId: Number.isFinite(resolvedParentId) ? resolvedParentId : null

    };

    try {

      setSaving(true);

      if (editId) {

        await updateDepartment(
          editId,
          {
            departmentName: trimmed.name,
            departmentHead: trimmed.head,
            membersCount: trimmedDepartmentMembers.length,
            building: trimmed.building,
            status: trimmed.status,
            parentDepartmentId: Number.isFinite(resolvedParentId) ? resolvedParentId : null,
            id: editId
          },
          {
            headers: {
              "Content-Type": "application/json"
            }
          }
        );

      } else

      {

        await createDepartment(
          payload,
          {
            headers: {
              "Content-Type":
              "application/json"
            }
          }
        );

      }

      toastSuccess(
        editId ?
        "Department updated successfully." :
        resolvedParentId ?
        "Sub-department added successfully." :
        "Department added successfully."
      );

      if (resolvedParentId) {
        setExpandedParents((prev) => ({
          ...prev,
          [resolvedParentId]: true
        }));
      }

      closeModal();

      await fetchDepartments();

    }

    catch (error) {

      toastError(
        error.response?.data?.
        message ||
        "Unable to save department."
      );

    } finally

    {

      setSaving(false);

    }

  };

  //--------------------------------------------------
  // EDIT
  //--------------------------------------------------

  const handleEdit = (dept) => {

    const resolvedDepartmentId =
    getDepartmentRecordId(dept);

    if (!resolvedDepartmentId) {
      toastError(
        "Unable to edit department."
      );
      setActiveMenu(null);
      return;
    }

    setEditId(resolvedDepartmentId);

    setErrors({});

    const resolvedParentIdValue =
      dept.parentDepartmentId ?? dept.ParentDepartmentId ?
      String(dept.parentDepartmentId ?? dept.ParentDepartmentId) :
      "";

    setModalMode(resolvedParentIdValue ? "sub" : "main");

    setNewDept({

      name:
      dept.departmentName || "",

      head:
      dept.departmentHead || "",

      building:
      dept.building || "",

      status:
      dept.status || "",

      parentDepartmentId: resolvedParentIdValue

    });

    setHeadSearch(
      dept.departmentHead || ""
    );

    setShowModal(true);

    setActiveMenu(null);

  };

  //--------------------------------------------------
  // DELETE
  //--------------------------------------------------

  const handleDeleteClick = (
  dept) =>
  {

    const resolvedDepartmentId =
    getDepartmentRecordId(dept);

    if (!resolvedDepartmentId) {
      toastError(
        "Unable to delete department."
      );
      setActiveMenu(null);
      return;
    }

    setDeptToDelete(dept);

    setShowDeleteModal(true);

    setActiveMenu(null);

  };

  const confirmDelete = async () => {

    if (!deptToDelete) return;

    const resolvedDepartmentId =
    getDepartmentRecordId(
      deptToDelete
    );

    if (!resolvedDepartmentId) {
      toastError(
        "Unable to delete department."
      );
      setShowDeleteModal(false);
      setDeptToDelete(null);
      return;
    }

    try {

      await deleteDepartment(
        resolvedDepartmentId,
        {
          params:
          buildDepartmentIdentifierFields(
            resolvedDepartmentId
          ),
          headers: {
            "Content-Type":
            "application/json"
          },
          data:
          buildDepartmentIdentifierFields(
            resolvedDepartmentId
          )
        }
      );

      toastSuccess(
        "Department deleted successfully."
      );

      setShowDeleteModal(false);

      setDeptToDelete(null);

      await fetchDepartments();

    }

    catch (error) {

      toastError(
        error?.response?.data?.
        message ||
        "Unable to delete department."
      );

    }

  };

  //--------------------------------------------------
  // UI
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

  return (

    <div className="dept-page">
{/* HEADER */}



      <div className="dept-header">



        <div>



          <h2>

            Departments

          </h2>



          <p>

            Manage company departments

          </p>



        </div>



        <button
          className="add-btn"
          onClick={() => openCreateModal("")}>
          

          + Add Department

        </button>

      </div>

      {/* GRID */}

      <div className="dept-grid">

        {departmentHierarchy.roots.map((dept, index) => {

          const numericDeptId = Number(getDepartmentRecordId(dept));
          const departmentCardId =
          getDepartmentRecordId(
            dept
          ) ||
          `${dept.departmentName || "department"}-${index}`;

          const subDepartments = Number.isFinite(numericDeptId)
            ? departmentHierarchy.childrenByParentId.get(numericDeptId) || []
            : [];
          const isExpanded = Boolean(expandedParents[departmentCardId]);

          const renderDepartmentCard = (cardDept, { isSubDepartment = false, parentName = "" } = {}) => {
            const cardId =
            getDepartmentRecordId(cardDept) ||
            `${cardDept.departmentName || "department"}-${isSubDepartment ? "sub" : "root"}`;

            const cardEmployees = normalizedEmployees.filter(
              (emp) =>
              normalizeDepartmentName(emp.department) ===
              normalizeDepartmentName(cardDept.departmentName)
            );

            return (
              <div
                className={`dept-card ${isSubDepartment ? "dept-subcard" : isExpanded ? "expanded" : ""}`}
                key={cardId}
                onClick={() => {
                  if (isSubDepartment) {
                    setSelectedDept(cardDept);
                  } else {
                    toggleParentExpand(departmentCardId);
                  }
                }}>

                <div className="dept-menu-wrapper">
                  <button
                    className="dept-menu-btn"
                    onClick={(event) => {
                      event.stopPropagation();
                      setActiveMenu(activeMenu === cardId ? null : cardId);
                    }}>
                    ⋮
                  </button>

                  {activeMenu === cardId &&
                  <div
                    className="dept-popup-menu"
                    onClick={(event) => event.stopPropagation()}>
                      {!isSubDepartment &&
                      <button
                        onClick={() => {
                          setActiveMenu(null);
                          openCreateModal(getDepartmentRecordId(cardDept));
                        }}>
                        + Add Sub Dept
                      </button>}
                      <button
                        onClick={() => {
                          setActiveMenu(null);
                          setSelectedDept(cardDept);
                        }}>
                        View Members
                      </button>
                      <button onClick={() => handleEdit(cardDept)}>
                        Edit
                      </button>
                      <button
                        className="delete"
                        onClick={() => handleDeleteClick(cardDept)}>
                        Delete
                      </button>
                    </div>}
                </div>

                <div className="dept-top">
                  <div className="dept-icon">
                    <FaUsers />
                  </div>
                  <span
                    className={
                    cardDept.status === "Active" ?
                    "dept-status active" :
                    "dept-status inactive"
                    }>
                    {cardDept.status}
                  </span>
                </div>

                <div className="dept-card-meta-row">
                  <span className={`dept-hierarchy-badge ${isSubDepartment ? "sub" : ""}`}>
                    {isSubDepartment ?
                    `Sub-Dept${parentName ? ` · ${parentName}` : ""}` :
                    "Main Department"}
                  </span>
                </div>

                <h3 title={cardDept.departmentName}>
                  {cardDept.departmentName}
                </h3>

                <p className="dept-head" title={cardDept.departmentHead}>
                  Head: {cardDept.departmentHead || "Unassigned"}
                </p>

                {!isSubDepartment &&
                <button
                  type="button"
                  className="dept-expand-btn"
                  aria-expanded={isExpanded}
                  onClick={(event) => {
                    event.stopPropagation();
                    toggleParentExpand(departmentCardId);
                  }}>
                  {isExpanded ? <FaChevronDown /> : <FaChevronRight />}
                  <span>
                    {subDepartments.length}{" "}
                    {subDepartments.length === 1 ? "Sub-Department" : "Sub-Departments"}
                  </span>
                </button>}

                <div className="dept-footer">
                  <button
                    type="button"
                    className="dept-footer-btn"
                    onClick={(event) => {
                      event.stopPropagation();
                      setSelectedDept(cardDept);
                    }}>
                    👥 {cardEmployees.length} members
                  </button>
                  <span>📍 {cardDept.building}</span>
                </div>
              </div>
            );
          };

          return (
            <React.Fragment key={departmentCardId}>
              {renderDepartmentCard(dept, { isSubDepartment: false })}

              {isExpanded &&
              <div className="dept-parent-container">
                <div className="dept-parent-container-header">
                  <div className="dept-parent-container-title">
                    <h4>{dept.departmentName} — Sub Departments</h4>
                    <span
                      className={
                      dept.status === "Active" ?
                      "dept-status active" :
                      "dept-status inactive"
                      }>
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
                      onClick={() => toggleParentExpand(departmentCardId)}>
                      <FaChevronDown /> Collapse
                    </button>
                    <button
                      type="button"
                      className="add-btn"
                      onClick={() => openCreateModal(getDepartmentRecordId(dept))}>
                      + Add Sub Department
                    </button>
                  </div>
                </div>

                {subDepartments.length > 0 ? (
                  <div className="dept-subgrid">
                    {subDepartments.map((subDept) =>
                      renderDepartmentCard(subDept, {
                        isSubDepartment: true,
                        parentName: dept.departmentName || ""
                      })
                    )}
                  </div>
                ) : (
                  <div className="dept-sub-empty">
                    <p>No sub-departments under {dept.departmentName} yet.</p>
                    <button
                      type="button"
                      className="add-btn"
                      onClick={() => openCreateModal(getDepartmentRecordId(dept))}>
                      + Add Sub Department
                    </button>
                  </div>
                )}
              </div>}
            </React.Fragment>
          );

        })}

      </div>



      {/* ADD / EDIT MODAL */}



      {showModal &&

      <div
        className="dept-modal-overlay"
        onClick={closeModal}>
        



          <div
          className="dept-modal-box"
          onClick={(event) =>
          event.stopPropagation()
          }>
          



            <div className="dept-modal-header">

              <h3>

                {editId
                  ? (newDept.parentDepartmentId ? "Edit Sub Department" : "Edit Department")
                  : (modalMode === "sub" ? "Add Sub Department" : "Add Department")}

              </h3>



              <button
              type="button"
              className="dept-modal-close"
              onClick={closeModal}
              aria-label="Close">
              

                ✕

              </button>

            </div>

            {/* PARENT DEPARTMENT (Shown preselected for Sub-Dept or Main-only optional selector on Edit) */}

            {(modalMode === "sub" || editId) && (
              <div className="dept-field-group">
                <label htmlFor="dept-parent-select">
                  Parent Department
                </label>

                <select
                  id="dept-parent-select"
                  name="parentDepartmentId"
                  value={newDept.parentDepartmentId}
                  onChange={handleChange}
                  disabled={(!editId && modalMode === "sub") || editHasChildren}>
                  {(!modalMode || modalMode === "main" || editId) && (
                    <option value="">None (Main Department)</option>
                  )}
                  {parentDepartmentOptions.map((parentOption) => {
                    const optId = String(getDepartmentRecordId(parentOption) ?? parentOption.id ?? "");
                    return (
                      <option key={optId} value={optId}>
                        {parentOption.departmentName}
                      </option>
                    );
                  })}
                </select>
              </div>
            )}

            {/* NAME */}



            <div className="dept-field-group">



              <label htmlFor="dept-name-input">

                {modalMode === "sub" || newDept.parentDepartmentId
                  ? "Sub Department Name"
                  : "Department Name"}

              </label>



              <input
              id="dept-name-input"
              name="name"
              value={newDept.name}
              onChange={handleChange}
              aria-invalid={Boolean(
                errors.name
              )}
              className={
              errors.name ?
              "field-error" :
              ""
              } />
            



              {errors.name &&
            <p className="dept-error">

                  {errors.name}

                </p>
            }



            </div>

            {/* HEAD */}



            <div className="dept-field-group">



              <label htmlFor="dept-head-select">

                Department Head

              </label>



              <input
              type="text"
              placeholder="Search by name, email, or ID..."
              className="dept-head-search"
              value={headSearch}
              onChange={(e) =>
              setHeadSearch(
                e.target.value
              )
              } />
            



              {newDept.head &&

            <div
              style={{
                marginTop: "10px",
                marginBottom:
                "10px",
                padding:
                "10px 12px",
                borderRadius:
                "10px",
                background:
                "var(--surface-info-soft)",
                border:
                "1px solid var(--theme-secondary)",
                color:
                "var(--text-primary)",
                fontSize:
                "14px",
                fontWeight:
                "600"
              }}>
              

                  Selected Head:

                  {" "}

                  {newDept.head}

                </div>

            }



              <div
              className={`dept-head-dropdown ${errors.head ?
              "field-error" :
              ""}`
              }>
              



                {employeeOptions.
              filter((employee) => {

                const search =
                headSearch.toLowerCase();

                return (

                  employee.label.
                  toLowerCase().
                  includes(
                    search
                  ) ||

                  String(
                    employee.id || ""
                  ).
                  toLowerCase().
                  includes(
                    search
                  ));

              }).

              map((employee) => {

                const isSelected =
                newDept.head ===
                employee.label;

                return (

                  <div
                    key={employee.id}
                    onClick={() => {

                      setNewDept(
                        (prev) => ({
                          ...prev,
                          head:
                          employee.label
                        })
                      );

                      setHeadSearch(
                        employee.label
                      );

                      setErrors(
                        (prev) => ({
                          ...prev,
                          head: ""
                        })
                      );

                    }}

                    style={{
                      padding:
                      "10px 12px",

                      borderRadius:
                      "8px",

                      cursor:
                      "pointer",

                      marginBottom:
                      "6px",

                      background:
                      isSelected ?
                      "var(--theme-primary)" :
                      "var(--bg-page)",

                      color:
                      isSelected ?
                      "var(--bg-page)" :
                      "var(--text-primary)",

                      border:
                      isSelected ?
                      "1px solid var(--theme-primary)" :
                      "1px solid transparent"
                    }}>
                    



                        <div
                      style={{
                        fontSize:
                        "14px",

                        fontWeight:
                        "500"
                      }}>
                      

                          {
                      employee.label
                      }

                        </div>



                        <div
                      style={{
                        fontSize:
                        "12px",

                        opacity:
                        0.8,

                        marginTop:
                        "2px"
                      }}>
                      

                          Employee ID:

                          {" "}

                          {employee.id ||
                      "N/A"}

                        </div>



                      </div>);

              })}



              </div>



              {errors.head &&
            <p className="dept-error">

                  {errors.head}

                </p>
            }



            </div>



            {/* BUILDING */}



            <div className="dept-field-group">



              <label htmlFor="dept-building-input">

                Building

              </label>



              <input
              id="dept-building-input"
              name="building"
              value={
              newDept.building
              }
              onChange={
              handleChange
              }
              aria-invalid={Boolean(
                errors.building
              )}
              className={
              errors.building ?
              "field-error" :
              ""
              } />
            



              {errors.building &&
            <p className="dept-error">

                  {
              errors.building
              }

                </p>
            }



            </div>



            {/* STATUS */}



            <div className="dept-field-group">



              <label htmlFor="dept-status-select">

                Status

              </label>



              <select
              id="dept-status-select"
              name="status"
              value={newDept.status}
              onChange={
              handleChange
              }
              aria-invalid={Boolean(
                errors.status
              )}
              className={
              errors.status ?
              "field-error" :
              ""
              }>
              



                <option value="">

                  Select Status

                </option>



                <option value="Active">

                  Active

                </option>



                <option value="Inactive">

                  Inactive

                </option>



              </select>



              {errors.status &&
            <p className="dept-error">

                  {errors.status}

                </p>
            }



            </div>



            {/* BUTTONS */}



            <div className="dept-modal-btns">



              <button
              onClick={
              closeModal
              }
              disabled={saving}>
              

                Cancel

              </button>



              <button
              className="dept-save-btn"
              onClick={
              handleSubmit
              }
              disabled={saving}>
              



                {saving ?
              editId ?
              "Updating..." :
              "Saving..." :
              editId ?
              "Update" :
              "Save"}



              </button>



            </div>



          </div>



        </div>

      }



      {/* DELETE MODAL */}



      {showDeleteModal &&

      <div className="delete-overlay">



          <div className="delete-modal">



            <h3>

              Confirm Delete

            </h3>



            <p>



              Are you sure you want to delete{" "}



              <strong>

                {deptToDelete?.
              departmentName ||
              "this department"}

              </strong>



              ?



            </p>



            <div className="delete-actions">



              <button
              className="cancel-btn"
              onClick={() =>
              setShowDeleteModal(
                false
              )
              }>
              

                Cancel

              </button>



              <button
              className="confirm-delete-btn"
              onClick={
              confirmDelete
              }>
              

                Delete

              </button>



            </div>



          </div>



        </div>

      }



      {/* MEMBERS MODAL */}



      {selectedDept &&

      <div
        className="dept-members-overlay"
        onClick={() =>
        setSelectedDept(null)
        }>
        



          <div
          className="dept-members-modal"
          onClick={(event) =>
          event.stopPropagation()
          }>
          



            <div className="dept-members-modal-header">



              <div>



                <h3>

                  {
                selectedDept.departmentName
                }

                </h3>



                <p>

                  {
                selectedDepartmentMembers.length
                }{" "}

                  assigned members

                </p>



              </div>



              <button
              type="button"
              className="dept-members-close"
              onClick={() =>
              setSelectedDept(
                null
              )
              }
              aria-label="Close department members">
              
                <FaTimes aria-hidden="true" />
              </button>


            </div>



            <div className="dept-members-list">



              {selectedDepartmentMembers.length >
            0 ?

            selectedDepartmentMembers.map(
              (member) =>

              <div
                className="dept-member-row"
                key={
                member.id ||
                member.label
                }>
                



                      <span className="dept-member-avatar">



                        {member.label.
                  substring(0, 2).
                  toUpperCase()}



                      </span>



                      <div>



                        <strong>

                          {
                    member.label
                    }

                        </strong>



                        <p>

                          {member.id ||
                    "No employee code"}

                        </p>



                      </div>



                    </div>

            ) :

            <p className="dept-members-empty-state">



                  No employees are assigned

                  to this department yet.



                </p>

            }



            </div>



          </div>



        </div>

      }



    </div>);

}

export default Departments;
