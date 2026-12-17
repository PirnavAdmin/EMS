import React from "react";
import ConfirmActionModal from "./ConfirmActionModal";
import useModalBehavior from "../hooks/useModalBehavior";

/**
 * Shared centered modal shell for `.logistics-modal` dialogs:
 * provides scroll lock, Escape/backdrop close, focus restoration,
 * and unsaved-changes confirmation guard without duplicating modal boilerplate.
 */
function LogisticsModal({
  open = true,
  busy = false,
  isDirty = false,
  trackFormDirty = true,
  onClose,
  backdropClassName = "",
  modalClassName = "",
  modalStyle,
  discardTitle = "Discard unsaved changes?",
  discardMessage = "You have unsaved edits in this form. Closing now will discard them.",
  children,
}) {
  const {
    backdropProps,
    containerProps,
    requestClose,
    showDiscardConfirm,
    confirmDiscard,
    cancelDiscard,
  } = useModalBehavior({
    open,
    busy,
    isDirty,
    trackFormDirty,
    onClose,
  });

  if (!open) return null;

  return (
    <>
      <div
        className={`logistics-modal-backdrop ${backdropClassName}`.trim()}
        role="presentation"
        {...backdropProps}
      >
        <div
          {...containerProps}
          className={`logistics-modal ${modalClassName}`.trim()}
          style={modalStyle}
          role="dialog"
          aria-modal="true"
        >
          {typeof children === "function" ? children({ requestClose }) : children}
        </div>
      </div>

      <ConfirmActionModal
        open={showDiscardConfirm}
        title={discardTitle}
        message={discardMessage}
        confirmLabel="Discard Changes"
        loading={false}
        onConfirm={confirmDiscard}
        onCancel={cancelDiscard}
      />
    </>
  );
}

export default LogisticsModal;

