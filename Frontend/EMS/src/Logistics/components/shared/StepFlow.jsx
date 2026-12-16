import React, { useCallback, useState } from "react";
import { useNavigate } from "react-router-dom";
import { FaArrowRight, FaCheck, FaLock, FaRedo } from "react-icons/fa";
import { usePermissionScope } from "../../../context/usePermissionScope";
import { useTenantFeatures } from "../../../context/TenantFeatureContext";
import { isSuperAdmin, modulePermissionMatches } from "../../../utils/authorization";
import {
  LOGISTICS_STEP_FLOWS,
  markWorkflowStepDone,
  readStepFlowState,
  resetWorkflowProgress,
} from "./stepFlowConfig";

/**
 * Multi-step workflow header + bottom action bar connecting distinct Logistics routes.
 * Reads permissions from the shared permission scope provider and handles loading safely.
 */
function StepFlow({
  flowId = "booking",
  currentStepKey,
  externalCompletedMap = {},
  onCompleteStep,
  onReset,
  onFinish,
}) {
  const navigate = useNavigate();
  const {
    allowedModules: rawAllowedModules = [],
    loadingPermissions = false,
    isReady = true,
    authenticatedRole,
  } = usePermissionScope();
  const { isLogisticsEnabled, loadingTenantFeatures = false } = useTenantFeatures();
  const flow = LOGISTICS_STEP_FLOWS[flowId];
  const [storedState, setStoredState] = useState(() => readStepFlowState());

  const superAdmin = isSuperAdmin(authenticatedRole);
  const permissionsLoading =
    !superAdmin && (Boolean(loadingPermissions) || Boolean(loadingTenantFeatures) || !isReady);

  const hasStepPermission = useCallback(
    (step) => {
      if (superAdmin || permissionsLoading) {
        return true;
      }

      if (!isLogisticsEnabled) {
        return false;
      }

      const candidateIds = Array.isArray(step?.moduleIds) ? step.moduleIds.map(Number) : [];
      const candidateNames = Array.isArray(step?.moduleNames) ? step.moduleNames.filter(Boolean) : [];
      if (candidateIds.length === 0 && candidateNames.length === 0) {
        return true;
      }

      const allowedModules = Array.isArray(rawAllowedModules) ? rawAllowedModules : [];
      return allowedModules.some((permission) => {
        const idMatch = candidateIds.includes(
          Number(permission?.moduleId ?? permission?.ModuleId ?? 0)
        );
        const permModuleName = permission?.moduleName ?? permission?.ModuleName ?? "";
        const nameMatch = candidateNames.some((name) =>
          modulePermissionMatches(permModuleName, name)
        );
        if (!idMatch && !nameMatch) {
          return false;
        }
        return Boolean(permission?.canAccess || permission?.canView);
      });
    },
    [isLogisticsEnabled, permissionsLoading, rawAllowedModules, superAdmin]
  );

  if (!flow) return null;

  const steps = flow.steps || [];
  const activeIdx = Math.max(
    0,
    steps.findIndex((s) => s.key === currentStepKey)
  );
  const completedForFlow = {
    ...(storedState.completedSteps?.[flowId] || {}),
    ...externalCompletedMap,
  };

  const isStepDone = (step) => Boolean(completedForFlow[step.key]);

  const isStepLocked = (index) => {
    const step = steps[index];
    if (!hasStepPermission(step)) {
      return true;
    }
    if (!flow.sequential || index === 0) return false;
    return !steps.slice(0, index).every((prevStep) => isStepDone(prevStep));
  };

  const getLockReason = (step) => {
    if (!hasStepPermission(step)) {
      return `Permission required to open ${step.label}.`;
    }
    return step.lockReason || "Complete previous step to unlock";
  };

  const nextStep = steps[activeIdx + 1] || null;
  const nextLocked = nextStep ? isStepLocked(activeIdx + 1) : false;

  const handleReset = () => {
    const next = resetWorkflowProgress(flowId);
    setStoredState(next);
    onReset?.();
    if (steps[0]?.to && steps[0].key !== currentStepKey && hasStepPermission(steps[0])) {
      navigate(steps[0].to);
    }
  };

  const handleContinue = async () => {
    const currentStep = steps[activeIdx];
    if (!currentStep || permissionsLoading) return;

    if (typeof onCompleteStep === "function") {
      const allowed = await onCompleteStep(currentStep);
      if (allowed === false) return;
    }

    const updated = markWorkflowStepDone(flowId, currentStep.key, true);
    setStoredState(updated);

    if (nextStep && hasStepPermission(nextStep)) {
      navigate(nextStep.to);
    } else {
      onFinish?.(currentStep);
    }
  };

  return (
    <section className="log-stepflow-card" aria-label="Workflow steps" aria-busy={permissionsLoading}>
      <div className="log-stepflow-track">
        {steps.map((step, index) => {
          const active = step.key === currentStepKey;
          const done = isStepDone(step);
          const locked = isStepLocked(index);
          const disabled = locked || permissionsLoading;

          return (
            <React.Fragment key={step.key}>
              {index > 0 && (
                <span
                  className={`log-stepflow-connector ${isStepDone(steps[index - 1]) ? "is-done" : ""}`.trim()}
                  aria-hidden="true"
                />
              )}

              <button
                type="button"
                disabled={disabled}
                aria-disabled={disabled}
                aria-current={active ? "step" : undefined}
                title={locked ? getLockReason(step) : step.label}
                className={`log-stepflow-node ${active ? "is-active" : ""} ${done ? "is-done" : ""} ${locked ? "is-locked" : ""}`.trim()}
                onClick={() => {
                  if (!disabled && step.to) {
                    navigate(step.to);
                  }
                }}
              >
                <span className="log-stepflow-badge" aria-hidden="true">
                  {locked ? <FaLock /> : done ? <FaCheck /> : index + 1}
                </span>
                <span>
                  {index + 1}. {step.label}
                </span>
              </button>
            </React.Fragment>
          );
        })}
      </div>

      <div className="log-stepflow-footer">
        <span className="log-muted" style={{ fontSize: "12.5px", fontWeight: 600 }}>
          {permissionsLoading ? "Checking permissions…" : `Step ${activeIdx + 1} of ${steps.length}`}
        </span>

        <div style={{ display: "flex", flexWrap: "wrap", gap: "8px" }}>
          <button type="button" className="log-btn log-btn-sm" onClick={handleReset} disabled={permissionsLoading}>
            <FaRedo /> Reset
          </button>

          <button
            type="button"
            className="log-btn log-btn-primary log-btn-sm"
            disabled={permissionsLoading || (flow.sequential && nextLocked && !isStepDone(steps[activeIdx]))}
            title={
              permissionsLoading
                ? "Waiting for permissions to finish loading"
                : flow.sequential && nextLocked && !isStepDone(steps[activeIdx])
                  ? getLockReason(nextStep)
                  : undefined
            }
            onClick={handleContinue}
          >
            {nextStep ? (
              <>
                <span>Complete &amp; continue to {nextStep.label}</span>
                <FaArrowRight aria-hidden="true" />
              </>
            ) : (
              <>
                <FaCheck aria-hidden="true" />
                <span>Finish</span>
              </>
            )}
          </button>
        </div>
      </div>
    </section>
  );
}

export default StepFlow;
