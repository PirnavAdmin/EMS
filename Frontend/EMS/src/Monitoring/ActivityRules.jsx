import React, { useCallback, useEffect, useState } from "react";
import { FaExclamationTriangle } from "react-icons/fa";

import { toastError, toastSuccess } from "../components/common/Toast/toastService";
import adminDeviceService from "../services/adminDeviceService";
import { getRequestErrorMessage } from "./idleFormat";

// Approved work folders + classification thresholds for the caller's company
// (part of the Applications tab). Validation is enforced by the backend.

const FIELDS = [
  ["idleThresholdSeconds", "No keyboard/mouse input for this long = not Active (seconds)", 60, 3600],
  ["workInputWindowSeconds", "File/build activity counts as work only with input within (seconds)", 60, 7200],
  ["fileFreshnessSeconds", "A file change counts as fresh for (seconds)", 30, 3600],
  ["buildFreshnessSeconds", "A build/debug start counts as fresh for (seconds)", 30, 3600],
  ["meetingMinPercent", "Meeting app microphone/audio must be active for at least (% of interval)", 10, 100],
  ["meetingAudioInputWindowSeconds", "Meeting audio without microphone counts only with input within (seconds)", 60, 7200],
];

function ActivityRules() {
  const [folders, setFolders] = useState(null);
  const [folderText, setFolderText] = useState("");
  const [settings, setSettings] = useState(null);
  const [form, setForm] = useState({});
  const [error, setError] = useState("");
  const [saving, setSaving] = useState("");

  const load = useCallback(async () => {
    try {
      const [f, s] = await Promise.all([
        adminDeviceService.getWorkFolders(),
        adminDeviceService.getClassificationSettings(),
      ]);

      setFolders(f);
      setFolderText((f?.folders || []).join("\n"));
      setSettings(s);
      setForm({
        ...s?.settings,
        buildProcessNames: (s?.settings?.buildProcessNames || []).join(", "),
      });
      setError("");
    } catch (requestError) {
      setError(getRequestErrorMessage(requestError, "Unable to load folders and rules."));
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(load, 0);

    return () => clearTimeout(timer);
  }, [load]);

  const run = async (key, action, message) => {
    setSaving(key);

    try {
      await action();
      toastSuccess(message);
      await load();
    } catch (requestError) {
      toastError(getRequestErrorMessage(requestError, "Could not save."));
    } finally {
      setSaving("");
    }
  };

  const saveFolders = () =>
    run(
      "folders",
      () => adminDeviceService.setWorkFolders(folderText.split(/\r?\n/).map((x) => x.trim()).filter(Boolean)),
      "Approved work folders saved."
    );

  const saveSettings = () => {
    const payload = { buildProcessNames: form.buildProcessNames || "" };

    FIELDS.forEach(([key]) => {
      payload[key] = Number(form[key]);
    });

    return run("settings", () => adminDeviceService.setClassificationSettings(payload), "Classification rules saved.");
  };

  const isPlatform = Boolean(settings?.scope?.isPlatformDefaults);

  return (
    <div className="dm-rules">
      {error && (
        <div className="dm-alert" role="alert">
          <FaExclamationTriangle aria-hidden="true" />
          <span>{error}</span>
        </div>
      )}

      <section className="dm-rules-card">
        <h4 className="dm-section-title">Approved work folders</h4>
        <p className="dm-muted">
          The agent counts file changes only inside these folders (one per line), as metadata:
          how many files changed and when. File names, paths and contents are never sent.
          Build output, .git and dependency folders are ignored.
          {folders && <> Currently using: <strong>{folders.source === "Company" ? "your company's folders" : "the platform default"}</strong>.</>}
        </p>
        <textarea
          className="emp-search-box dm-textarea"
          rows={4}
          value={folderText}
          aria-label="Approved work folders"
          onChange={(e) => setFolderText(e.target.value)}
          placeholder={"%USERPROFILE%\\source\\repos\nD:\\Projects"}
        />
        <div className="dm-modal-actions">
          {!isPlatform && folders?.source === "Company" && (
            <button type="button" className="emp-download-btn" disabled={saving !== ""} onClick={() => run("folders", adminDeviceService.resetWorkFolders, "Folders reset to the platform default.")}>
              Reset to default
            </button>
          )}
          <button type="button" className="emp-download-btn dm-primary" disabled={saving !== ""} onClick={saveFolders}>
            {saving === "folders" ? "Saving..." : "Save folders"}
          </button>
        </div>
      </section>

      <section className="dm-rules-card">
        <h4 className="dm-section-title">Classification rules</h4>
        <p className="dm-muted">
          Order: Meeting (microphone) → Active (keyboard/mouse) → Meeting (audio with recent input) →
          Work activity (build/debug start, or work-folder changes with an allowlisted development app)
          → Idle. An open application alone never counts as work.
          {settings && <> Currently using: <strong>{settings.source === "Company" ? "your company's rules" : "the platform default"}</strong>.</>}
        </p>
        <div className="dm-form dm-form--grid">
          {FIELDS.map(([key, label, min, max]) => (
            <label className="dm-field" key={key}>
              <span>{label}</span>
              <input
                className="emp-search-box"
                type="number"
                min={min}
                max={max}
                value={form[key] ?? ""}
                onChange={(e) => setForm((f) => ({ ...f, [key]: e.target.value }))}
              />
            </label>
          ))}
          <label className="dm-field dm-field--wide">
            <span>Build / debug tools (executables whose start is build evidence)</span>
            <input
              className="emp-search-box"
              value={form.buildProcessNames ?? ""}
              onChange={(e) => setForm((f) => ({ ...f, buildProcessNames: e.target.value }))}
            />
          </label>
        </div>
        <div className="dm-modal-actions">
          {!isPlatform && settings?.source === "Company" && (
            <button type="button" className="emp-download-btn" disabled={saving !== ""} onClick={() => run("settings", adminDeviceService.resetClassificationSettings, "Rules reset to the platform default.")}>
              Reset to default
            </button>
          )}
          <button type="button" className="emp-download-btn dm-primary" disabled={saving !== ""} onClick={saveSettings}>
            {saving === "settings" ? "Saving..." : "Save rules"}
          </button>
        </div>
      </section>
    </div>
  );
}

export default ActivityRules;
