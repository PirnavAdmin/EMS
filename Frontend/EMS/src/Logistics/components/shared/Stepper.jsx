import React from "react";
import { FaCheck, FaExclamation } from "react-icons/fa";

/**
 * Shared Stepper component for multi-step workflows (CSV import wizard, inspections, etc.).
 */
function Stepper({
  steps = [],
  activeStepKey,
  onStepClick,
  orientation = "horizontal",
}) {
  const activeIdx = steps.findIndex((s) => s.key === activeStepKey);

  return (
    <ol
      className={`log-stepper ${orientation === "vertical" ? "is-vertical" : ""}`.trim()}
      aria-label="Workflow steps"
      style={{ listStyle: "none", margin: 0 }}
    >
      {steps.map((step, index) => {
        const inferredStatus =
          step.status ||
          (step.key === activeStepKey
            ? "current"
            : activeIdx > index
              ? "completed"
              : "pending");
        const interactive = typeof onStepClick === "function" && step.disabled !== true;
        const Tag = interactive ? "button" : "div";

        return (
          <li key={step.key} style={{ flex: "1 1 160px", display: "flex" }}>
            <Tag
              type={interactive ? "button" : undefined}
              className={`log-step-item is-${inferredStatus}`}
              onClick={interactive ? () => onStepClick(step.key) : undefined}
              aria-current={inferredStatus === "current" ? "step" : undefined}
              style={{ width: "100%" }}
            >
              <span className="log-step-index" aria-hidden="true">
                {inferredStatus === "completed" ? (
                  <FaCheck />
                ) : inferredStatus === "error" ? (
                  <FaExclamation />
                ) : (
                  index + 1
                )}
              </span>
              <span style={{ minWidth: 0 }}>
                <span className="log-step-label" style={{ display: "block" }}>
                  {step.label}
                </span>
                {step.description && (
                  <span className="log-step-desc" style={{ display: "block" }}>
                    {step.description}
                  </span>
                )}
              </span>
            </Tag>
          </li>
        );
      })}
    </ol>
  );
}

export default Stepper;
