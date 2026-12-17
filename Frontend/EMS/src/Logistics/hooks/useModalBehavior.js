import { useCallback, useEffect, useId, useRef, useState } from "react";

const modalStack = [];
let bodyLockCount = 0;
let previousBodyOverflow = "";

function acquireBodyScrollLock() {
  if (typeof document === "undefined") return;
  if (bodyLockCount === 0) {
    previousBodyOverflow = document.body.style.overflow;
    document.body.style.overflow = "hidden";
  }
  bodyLockCount += 1;
}

function releaseBodyScrollLock() {
  if (typeof document === "undefined") return;
  bodyLockCount = Math.max(0, bodyLockCount - 1);
  if (bodyLockCount === 0) {
    document.body.style.overflow = previousBodyOverflow || "";
    previousBodyOverflow = "";
  }
}

/**
 * Shared accessible modal behavior hook for Logistics centered modals:
 * - Prevents background page scroll while open (reference-counted for nested dialogs)
 * - Escape key handling scoped to the topmost open modal
 * - Safe backdrop click (requires mousedown + click on backdrop)
 * - Focus save & restore
 * - Unsaved changes confirmation guard (explicit `isDirty` or DOM form input tracking)
 */
export function useModalBehavior({
  open,
  busy = false,
  isDirty = false,
  trackFormDirty = true,
  onClose,
}) {
  const modalId = useId();
  const containerRef = useRef(null);
  const previousFocusRef = useRef(null);
  const backdropMouseDownRef = useRef(false);
  const sessionCounterRef = useRef(0);
  const [activeSessionId, setActiveSessionId] = useState(0);
  const [dirtySessionId, setDirtySessionId] = useState(-1);
  const [discardSessionId, setDiscardSessionId] = useState(-1);

  const hasDomChanges = Boolean(open && dirtySessionId === activeSessionId);
  const showDiscardConfirm = Boolean(open && discardSessionId === activeSessionId);
  const effectiveDirty = Boolean(isDirty || (trackFormDirty && hasDomChanges));

  const requestClose = useCallback(() => {
    if (busy) return;
    if (effectiveDirty) {
      setDiscardSessionId(sessionCounterRef.current);
      return;
    }
    setDirtySessionId(-1);
    setDiscardSessionId(-1);
    onClose?.();
  }, [busy, effectiveDirty, onClose]);

  const confirmDiscard = useCallback(() => {
    setDiscardSessionId(-1);
    setDirtySessionId(-1);
    onClose?.();
  }, [onClose]);

  const cancelDiscard = useCallback(() => {
    setDiscardSessionId(-1);
  }, []);

  useEffect(() => {
    if (!open) return undefined;

    sessionCounterRef.current += 1;
    const currentSession = sessionCounterRef.current;
    const sessionTimer = window.setTimeout(() => {
      setActiveSessionId(currentSession);
    }, 0);

    previousFocusRef.current = document.activeElement;
    modalStack.push(modalId);
    acquireBodyScrollLock();

    const focusTimer = window.setTimeout(() => {
      if (containerRef.current && !containerRef.current.contains(document.activeElement)) {
        containerRef.current.focus();
      }
    }, 10);

    const handleKeyDown = (event) => {
      if (event.key !== "Escape") return;
      if (modalStack[modalStack.length - 1] !== modalId) return;
      if (showDiscardConfirm) {
        event.stopPropagation();
        setDiscardSessionId(-1);
        return;
      }
      if (!busy) {
        event.stopPropagation();
        requestClose();
      }
    };

    window.addEventListener("keydown", handleKeyDown);
    return () => {
      window.clearTimeout(sessionTimer);
      window.clearTimeout(focusTimer);
      window.removeEventListener("keydown", handleKeyDown);
      const stackIdx = modalStack.lastIndexOf(modalId);
      if (stackIdx !== -1) {
        modalStack.splice(stackIdx, 1);
      }
      releaseBodyScrollLock();
      if (previousFocusRef.current && typeof previousFocusRef.current.focus === "function") {
        previousFocusRef.current.focus();
      }
    };
  }, [busy, modalId, open, requestClose, showDiscardConfirm]);

  const markDirtyFromEvent = useCallback(
    (event) => {
      if (!trackFormDirty || hasDomChanges) return;
      const target = event?.target;
      if (!target) return;
      const tag = String(target.tagName || "").toUpperCase();
      if (tag === "INPUT" || tag === "SELECT" || tag === "TEXTAREA") {
        setDirtySessionId(activeSessionId);
      }
    },
    [activeSessionId, hasDomChanges, trackFormDirty]
  );

  const backdropProps = {
    onMouseDown: (e) => {
      backdropMouseDownRef.current = e.target === e.currentTarget;
    },
    onClick: (e) => {
      const startedOnBackdrop = backdropMouseDownRef.current;
      backdropMouseDownRef.current = false;
      if (startedOnBackdrop && e.target === e.currentTarget && !busy) {
        requestClose();
      }
    },
  };

  const containerProps = {
    ref: containerRef,
    tabIndex: -1,
    onInputCapture: markDirtyFromEvent,
    onChangeCapture: markDirtyFromEvent,
  };

  return {
    containerRef,
    backdropProps,
    containerProps,
    isDirty: effectiveDirty,
    requestClose,
    showDiscardConfirm,
    confirmDiscard,
    cancelDiscard,
    resetDirty: () => setDirtySessionId(-1),
  };
}

export default useModalBehavior;
