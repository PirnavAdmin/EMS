import React, { useId, useRef, useState } from "react";
import { FaCloudUploadAlt, FaFileCsv, FaTimes } from "react-icons/fa";

/**
 * Keyboard-accessible drag-and-drop FileUploader with extension & size validation.
 */
function FileUploader({
  accept = ".csv,text/csv",
  maxSizeBytes = 5 * 1024 * 1024,
  multiple = false,
  file = null,
  files = [],
  disabled = false,
  label = "Drop file here or browse",
  hint = "Supported format: CSV up to 5 MB",
  error = "",
  onFilesSelected,
  onClear,
}) {
  const inputId = useId();
  const inputRef = useRef(null);
  const [dragActive, setDragActive] = useState(false);
  const [validationError, setValidationError] = useState("");

  const activeList = file ? [file] : files;

  const validateAndEmit = (fileList) => {
    const incoming = Array.from(fileList || []);
    if (incoming.length === 0) return;

    const acceptRules = accept
      .split(",")
      .map((part) => part.trim().toLowerCase())
      .filter(Boolean);

    const rejected = incoming.find((f) => {
      if (maxSizeBytes && f.size > maxSizeBytes) return true;
      if (acceptRules.length === 0) return false;
      const lowerName = f.name.toLowerCase();
      const lowerType = String(f.type || "").toLowerCase();
      return !acceptRules.some((rule) =>
        rule.startsWith(".") ? lowerName.endsWith(rule) : lowerType === rule
      );
    });

    if (rejected) {
      if (maxSizeBytes && rejected.size > maxSizeBytes) {
        setValidationError(`"${rejected.name}" exceeds max file size.`);
      } else {
        setValidationError(`"${rejected.name}" is not an accepted file type (${accept}).`);
      }
      return;
    }

    setValidationError("");
    onFilesSelected?.(incoming);
  };

  const displayError = error || validationError;

  return (
    <div className="log-field">
      <div
        role="button"
        tabIndex={disabled ? -1 : 0}
        aria-disabled={disabled}
        aria-label={label}
        className={`log-uploader-zone ${dragActive ? "is-drag-active" : ""} ${disabled ? "is-disabled" : ""}`.trim()}
        onClick={() => {
          if (!disabled) inputRef.current?.click();
        }}
        onKeyDown={(e) => {
          if (!disabled && (e.key === "Enter" || e.key === " ")) {
            e.preventDefault();
            inputRef.current?.click();
          }
        }}
        onDragOver={(e) => {
          e.preventDefault();
          if (!disabled) setDragActive(true);
        }}
        onDragLeave={() => setDragActive(false)}
        onDrop={(e) => {
          e.preventDefault();
          setDragActive(false);
          if (!disabled) validateAndEmit(e.dataTransfer?.files);
        }}
      >
        <input
          ref={inputRef}
          id={inputId}
          type="file"
          accept={accept}
          multiple={multiple}
          disabled={disabled}
          className="log-sr-only"
          onChange={(e) => {
            validateAndEmit(e.target.files);
            e.target.value = "";
          }}
        />
        <FaCloudUploadAlt style={{ fontSize: "26px" }} className="log-muted" aria-hidden="true" />
        <div style={{ fontWeight: 700, fontSize: "13.5px" }}>{label}</div>
        <div className="log-field-hint">{hint}</div>
      </div>

      {displayError && (
        <div className="log-field-error" role="alert">
          {displayError}
        </div>
      )}

      {activeList.length > 0 && (
        <div style={{ display: "flex", flexDirection: "column", gap: "6px", marginTop: "6px" }}>
          {activeList.map((item) => (
            <div key={`${item.name}-${item.size}`} className="log-uploader-file-chip">
              <div style={{ display: "flex", alignItems: "center", gap: "8px", minWidth: 0 }}>
                <FaFileCsv aria-hidden="true" />
                <span style={{ fontWeight: 600, overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap" }}>
                  {item.name}
                </span>
                <span className="log-muted" style={{ fontSize: "12px" }}>
                  ({Math.max(1, Math.round(item.size / 1024))} KB)
                </span>
              </div>
              {typeof onClear === "function" && (
                <button
                  type="button"
                  className="log-btn log-btn-ghost log-btn-sm"
                  onClick={onClear}
                  aria-label={`Remove ${item.name}`}
                >
                  <FaTimes />
                </button>
              )}
            </div>
          ))}
        </div>
      )}
    </div>
  );
}

export default FileUploader;
