import React, { useCallback, useEffect, useRef, useState } from "react";
import { FaExclamationTriangle, FaLock, FaPlus, FaRedo, FaTimes } from "react-icons/fa";

import { TableSkeleton } from "../components/Skeletons";
import { toastError, toastSuccess } from "../components/common/Toast/toastService";
import adminDeviceService from "../services/adminDeviceService";
import ActivityRules from "./ActivityRules";
import { getRequestErrorMessage } from "./idleFormat";

// Applications tab of Device Management: the allowlist the Activity Agent uses as
// work context. Company-level; changes reach agents without a rebuild.
// The backend enforces the permission, the company scope and all validation.

const CATEGORY_LABELS = {
  Development: "Development",
  AIAssistant: "AI assistant",
  Communication: "Communication",
  Other: "Other",
};

const METHOD_LABELS = {
  ForegroundWindow: "Foreground window",
  ForegroundHostedProcess: "Runs inside a foreground app",
  AudioSession: "Audio session (meetings)",
};

const SOURCE_LABELS = {
  Default: "Platform default",
  Customized: "Customized",
  Custom: "Added by company",
};

const EMPTY_FORM = {
  appKey: "",
  name: "",
  processNames: "",
  hostProcessNames: "",
  category: "Development",
  detectionMethod: "ForegroundWindow",
  signalFreshnessSeconds: 300,
  isEnabled: true,
};

const toForm = (item) => ({
  appKey: item.appKey,
  name: item.name,
  processNames: (item.processNames || []).join(", "),
  hostProcessNames: (item.hostProcessNames || []).join(", "),
  category: item.category,
  detectionMethod: item.detectionMethod,
  signalFreshnessSeconds: item.signalFreshnessSeconds,
  isEnabled: item.isEnabled,
});

function ActivityApps() {
  const [data, setData] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [accessDenied, setAccessDenied] = useState("");
  const [editor, setEditor] = useState(null); // { mode: "add" | "edit", form }
  const [saving, setSaving] = useState(false);
  const [busyKey, setBusyKey] = useState("");
  const requestRef = useRef(0);

  const load = useCallback(async () => {
    const requestId = ++requestRef.current;

    try {
      const result = await adminDeviceService.getActivityApps();

      if (requestId !== requestRef.current) {
        return;
      }

      setData(result);
      setError("");
      setAccessDenied("");
    } catch (requestError) {
      if (requestId !== requestRef.current || requestError?.code === "ERR_CANCELED") {
        return;
      }

      const message = getRequestErrorMessage(requestError, "Unable to load applications.");

      if (requestError?.response?.status === 403) {
        setAccessDenied(message);
      } else {
        setError(message);
      }
    } finally {
      if (requestId === requestRef.current) {
        setLoading(false);
      }
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(load, 0);

    return () => clearTimeout(timer);
  }, [load]);

  const refresh = () => {
    setLoading(true);
    load();
  };

  const toggle = async (item) => {
    setBusyKey(item.appKey);

    try {
      await adminDeviceService.setActivityAppStatus(item.appKey, !item.isEnabled);
      toastSuccess(`${item.name} ${item.isEnabled ? "disabled" : "enabled"}.`);
      await load();
    } catch (requestError) {
      toastError(getRequestErrorMessage(requestError, "Could not change the application."));
    } finally {
      setBusyKey("");
    }
  };

  const remove = async (item) => {
    const reset = item.configurationStatus === "Customized";
    const question = reset
      ? `Remove your company's changes to ${item.name} and use the platform default again?`
      : `Remove ${item.name} from your company's applications?`;

    if (!window.confirm(question)) {
      return;
    }

    setBusyKey(item.appKey);

    try {
      const result = await adminDeviceService.removeActivityApp(item.appKey);
      toastSuccess(result?.message || "Application removed.");
      await load();
    } catch (requestError) {
      toastError(getRequestErrorMessage(requestError, "Could not remove the application."));
    } finally {
      setBusyKey("");
    }
  };

  const save = async (event) => {
    event.preventDefault();

    if (!editor) {
      return;
    }

    const form = editor.form;
    const payload = {
      name: form.name,
      processNames: form.processNames,
      hostProcessNames: form.detectionMethod === "ForegroundHostedProcess" ? form.hostProcessNames : "",
      category: form.category,
      detectionMethod: form.detectionMethod,
      signalFreshnessSeconds: Number(form.signalFreshnessSeconds),
      isEnabled: form.isEnabled,
    };

    setSaving(true);

    try {
      if (editor.mode === "add") {
        await adminDeviceService.addActivityApp({ ...payload, appKey: form.appKey || undefined });
        toastSuccess(`${form.name} added.`);
      } else {
        await adminDeviceService.updateActivityApp(form.appKey, payload);
        toastSuccess(`${form.name} saved.`);
      }

      setEditor(null);
      await load();
    } catch (requestError) {
      toastError(getRequestErrorMessage(requestError, "Could not save the application."));
    } finally {
      setSaving(false);
    }
  };

  const setField = (field, value) =>
    setEditor((current) => (current ? { ...current, form: { ...current.form, [field]: value } } : current));

  if (accessDenied) {
    return (
      <div className="dm-access-denied" role="alert">
        <FaLock aria-hidden="true" />
        <h2>Access Denied</h2>
        <p>{accessDenied}</p>
      </div>
    );
  }

  const items = Array.isArray(data?.items) ? data.items : [];
  const categories = data?.categories || Object.keys(CATEGORY_LABELS);
  const methods = data?.detectionMethods || Object.keys(METHOD_LABELS);
  const platformDefaults = Boolean(data?.scope?.isPlatformDefaults);

  return (
    <>
      <p className="dm-muted">
        {platformDefaults
          ? "You are editing the platform defaults used by every company that has not changed them."
          : "Applications the Activity Agent may treat as work context for your company. Being on this list does not count as work by itself: keyboard/mouse, file or build activity is still required. Only the application's process name is used; window titles and content are never read."}
      </p>

      <div className="emp-toolbar dm-toolbar">
        <button
          className="emp-download-btn"
          type="button"
          onClick={() => setEditor({ mode: "add", form: { ...EMPTY_FORM } })}
        >
          <FaPlus /> Add Application
        </button>
        <button className="emp-download-btn" type="button" onClick={refresh} disabled={loading}>
          <FaRedo className={loading ? "dm-spin" : undefined} /> Refresh
        </button>
      </div>

      {error && (
        <div className="dm-alert" role="alert">
          <FaExclamationTriangle aria-hidden="true" />
          <span>{error}</span>
        </div>
      )}

      {loading && !data ? (
        <TableSkeleton rows={6} columns={7} />
      ) : (
        <div className="emp-table-container dm-table-container">
          <table className="emp-table super-admin-table--compact dm-table">
            <thead>
              <tr>
                <th>Application</th>
                <th>Process names</th>
                <th>Category</th>
                <th>Detection</th>
                <th>Signal freshness</th>
                <th>Status</th>
                <th>Configuration</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              {items.map((item) => (
                <tr key={item.appKey}>
                  <td>
                    {item.name}
                    <span className="dm-sub">{item.appKey}</span>
                  </td>
                  <td>
                    {(item.processNames || []).join(", ")}
                    {item.hostProcessNames?.length > 0 && (
                      <span className="dm-sub">inside {item.hostProcessNames.join(", ")}</span>
                    )}
                  </td>
                  <td>{CATEGORY_LABELS[item.category] || item.category}</td>
                  <td>{METHOD_LABELS[item.detectionMethod] || item.detectionMethod}</td>
                  <td>{Math.round(item.signalFreshnessSeconds / 60 * 10) / 10} min</td>
                  <td>
                    <span className={`super-admin-badge dm-badge ${item.isEnabled ? "active" : "inactive"}`}>
                      {item.isEnabled ? "Enabled" : "Disabled"}
                    </span>
                  </td>
                  <td>{SOURCE_LABELS[item.configurationStatus] || item.configurationStatus}</td>
                  <td>
                    <div className="dm-row-actions">
                      <button type="button" className="emp-download-btn" disabled={busyKey === item.appKey} onClick={() => setEditor({ mode: "edit", form: toForm(item) })}>
                        Edit
                      </button>
                      <button type="button" className="emp-download-btn" disabled={busyKey === item.appKey} onClick={() => toggle(item)}>
                        {item.isEnabled ? "Disable" : "Enable"}
                      </button>
                      {!platformDefaults && item.configurationStatus !== "Default" && (
                        <button type="button" className="emp-download-btn" disabled={busyKey === item.appKey} onClick={() => remove(item)}>
                          {item.configurationStatus === "Customized" ? "Reset" : "Remove"}
                        </button>
                      )}
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {data && <ActivityRules />}

      {editor && (
        <div className="emp-modal-overlay" role="presentation" onClick={() => !saving && setEditor(null)}>
          <form
            className="emp-modal-box dm-modal"
            role="dialog"
            aria-modal="true"
            aria-labelledby="dm-app-title"
            onClick={(event) => event.stopPropagation()}
            onSubmit={save}
          >
            <div className="super-admin-modal-title">
              <h3 id="dm-app-title">{editor.mode === "add" ? "Add Application" : `Edit ${editor.form.name}`}</h3>
              <button className="dm-close" type="button" aria-label="Close" onClick={() => setEditor(null)} disabled={saving}>
                <FaTimes />
              </button>
            </div>

            <div className="dm-form">
              <label className="dm-field">
                <span>Name</span>
                <input className="emp-search-box" required maxLength={100} value={editor.form.name} onChange={(e) => setField("name", e.target.value)} />
              </label>

              <label className="dm-field">
                <span>Process names (comma-separated, e.g. Code.exe)</span>
                <input className="emp-search-box" required value={editor.form.processNames} onChange={(e) => setField("processNames", e.target.value)} />
              </label>

              <label className="dm-field">
                <span>Category</span>
                <select className="emp-filter-select" value={editor.form.category} onChange={(e) => setField("category", e.target.value)}>
                  {categories.map((c) => <option key={c} value={c}>{CATEGORY_LABELS[c] || c}</option>)}
                </select>
              </label>

              <label className="dm-field">
                <span>Detection method</span>
                <select className="emp-filter-select" value={editor.form.detectionMethod} onChange={(e) => setField("detectionMethod", e.target.value)}>
                  {methods.map((m) => <option key={m} value={m}>{METHOD_LABELS[m] || m}</option>)}
                </select>
              </label>

              {editor.form.detectionMethod === "ForegroundHostedProcess" && (
                <label className="dm-field">
                  <span>Runs inside (foreground apps, e.g. WindowsTerminal.exe, Code.exe)</span>
                  <input className="emp-search-box" required value={editor.form.hostProcessNames} onChange={(e) => setField("hostProcessNames", e.target.value)} />
                </label>
              )}

              <label className="dm-field">
                <span>Signal freshness (seconds, 30-3600)</span>
                <input className="emp-search-box" type="number" min={30} max={3600} required value={editor.form.signalFreshnessSeconds} onChange={(e) => setField("signalFreshnessSeconds", e.target.value)} />
              </label>

              <label className="dm-check">
                <input type="checkbox" checked={editor.form.isEnabled} onChange={(e) => setField("isEnabled", e.target.checked)} />
                <span>Enabled</span>
              </label>
            </div>

            <div className="dm-modal-actions">
              <button type="button" className="emp-download-btn" onClick={() => setEditor(null)} disabled={saving}>Cancel</button>
              <button type="submit" className="emp-download-btn dm-primary" disabled={saving}>{saving ? "Saving..." : "Save"}</button>
            </div>
          </form>
        </div>
      )}
    </>
  );
}

export default ActivityApps;
