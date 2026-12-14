import React, { useState } from "react";
import { FaChevronDown, FaChevronRight } from "react-icons/fa";
import { getFaceIdentityGroupSummary } from "../../utils/faceIdentityPermissions";

function FaceIdentityPermissionRows({
  childrenRows = [],
  actions = [],
  isBusy = false,
  onPermissionChange,
  onGroupPermissionChange,
  resolveModuleId,
}) {
  const [expanded, setExpanded] = useState(false);

  if (!Array.isArray(childrenRows) || childrenRows.length === 0) {
    return null;
  }

  const summary = getFaceIdentityGroupSummary(childrenRows);
  const childModuleIds = childrenRows
    .map(({ permission }) => resolveModuleId(permission))
    .filter(Boolean);

  const groupCheckValue = {
    canView: summary.allCanView,
    canAdd: summary.allCanAdd,
    canEdit: summary.allCanEdit,
    canDelete: summary.allCanDelete,
  };

  return (
    <>
      <tr className="permission-group-row">
        <td className="permission-module-col">
          <button
            type="button"
            className="permission-group-toggle-btn"
            onClick={() => setExpanded((prev) => !prev)}
            aria-expanded={expanded}
            aria-label={expanded ? "Collapse Face Identity permissions" : "Expand Face Identity permissions"}
          >
            <span className="permission-group-chevron" aria-hidden="true">
              {expanded ? <FaChevronDown size={11} /> : <FaChevronRight size={11} />}
            </span>
            <span className="permission-group-title">Face Identity</span>
            <span className="permission-group-count">
              {summary.enabledCount}/{childrenRows.length}
            </span>
          </button>
        </td>
        {actions.map((action) => (
          <td key={action.key} className="permission-action-col">
            <input
              type="checkbox"
              className="permission-checkbox"
              checked={Boolean(groupCheckValue[action.key])}
              disabled={isBusy}
              onChange={(event) =>
                onGroupPermissionChange(childModuleIds, action.key, event.target.checked)
              }
              aria-label={`Face Identity ${action.label}`}
            />
          </td>
        ))}
        <td className="permission-access-col">
          <label
            className={`permission-switch ${summary.allCanAccess ? "active" : ""}`}
          >
            <input
              type="checkbox"
              checked={Boolean(summary.allCanAccess)}
              disabled={isBusy}
              onChange={(event) =>
                onGroupPermissionChange(childModuleIds, "canAccess", event.target.checked)
              }
              aria-label="Face Identity Full Access"
            />
            <span className="permission-slider" aria-hidden="true" />
          </label>
        </td>
      </tr>

      {expanded &&
        childrenRows.map(({ permission, meta }, subIndex) => {
          const moduleKey = resolveModuleId(permission) || permission.moduleName || subIndex;

          return (
            <tr key={moduleKey} className="permission-sub-row">
              <td className="permission-module-col permission-sub-module-cell">
                <span className="permission-sub-branch" aria-hidden="true">
                  └
                </span>
                <span>{meta.label}</span>
              </td>
              {actions.map((action) => (
                <td key={action.key} className="permission-action-col">
                  <input
                    type="checkbox"
                    className="permission-checkbox"
                    checked={Boolean(permission[action.key])}
                    disabled={isBusy}
                    onChange={(event) =>
                      onPermissionChange(
                        resolveModuleId(permission),
                        action.key,
                        event.target.checked
                      )
                    }
                    aria-label={`${meta.label} ${action.label}`}
                  />
                </td>
              ))}
              <td className="permission-access-col">
                <label
                  className={`permission-switch ${permission.canAccess === true ? "active" : ""}`}
                >
                  <input
                    type="checkbox"
                    checked={Boolean(permission.canAccess)}
                    disabled={isBusy}
                    onChange={(event) =>
                      onPermissionChange(
                        resolveModuleId(permission),
                        "canAccess",
                        event.target.checked
                      )
                    }
                    aria-label={`${meta.label} Full Access`}
                  />
                  <span className="permission-slider" aria-hidden="true" />
                </label>
              </td>
            </tr>
          );
        })}
    </>
  );
}

export default FaceIdentityPermissionRows;
