import React, { useCallback, useEffect, useState } from "react";
import { Activity, CircleAlert, LoaderCircle, RefreshCw } from "lucide-react";

import activityAgentService from "../services/activityAgentService";
import {
  daysAgoIso,
  formatDay,
  formatDuration,
  formatTimestamp,
  getRequestErrorMessage,
  toIsoDate,
} from "./idleFormat";

// The employee's own activity for the last 7 days (their own data only; the
// backend takes the employee from the JWT). Counted only inside valid attendance.
const CATEGORIES = [
  ["activeSeconds", "Active"],
  ["workSeconds", "Work"],
  ["meetingSeconds", "Meeting"],
  ["idleSeconds", "Idle"],
  ["offlineSeconds", "Offline"],
];

function MyIdleActivity() {
  const [state, setState] = useState({ loading: true, error: "", data: null });

  const load = useCallback(async () => {
    try {
      const data = await activityAgentService.getMyActivity({
        fromDate: daysAgoIso(6),
        toDate: toIsoDate(Date.now()),
      });

      setState({ loading: false, error: "", data });
    } catch (error) {
      if (error?.code === "ERR_CANCELED") {
        return;
      }

      setState({
        loading: false,
        error: getRequestErrorMessage(error, "Unable to load your activity."),
        data: null,
      });
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(load, 0);

    return () => clearTimeout(timer);
  }, [load]);

  const items = Array.isArray(state.data?.items) ? state.data.items : [];
  const summary = state.data?.summary;
  const device = state.data?.device;

  return (
    <article className="aa-card aa-card--full">
      <div className="aa-card-head">
        <h4 className="aa-card-title">
          <Activity size={18} aria-hidden="true" />
          My Activity (last 7 days)
        </h4>

        <button
          type="button"
          className="aa-action aa-action--secondary"
          onClick={() => {
            setState((current) => ({ ...current, loading: true, error: "" }));
            load();
          }}
          disabled={state.loading}
        >
          {state.loading
            ? <LoaderCircle size={16} className="aa-spin" aria-hidden="true" />
            : <RefreshCw size={16} aria-hidden="true" />}
          Refresh
        </button>
      </div>

      {state.error && (
        <div className="aa-alert aa-alert--error" role="alert">
          <CircleAlert size={18} aria-hidden="true" />
          <div><span>{state.error}</span></div>
        </div>
      )}

      {summary && (
        <p className="aa-text">
          {CATEGORIES.map(([field, label], index) => (
            <React.Fragment key={field}>
              {index > 0 && " · "}
              {label} <strong>{formatDuration(summary[field])}</strong>
            </React.Fragment>
          ))}
        </p>
      )}

      {device && (
        <p className="aa-small">
          Device: <strong>{device.deviceName}</strong> ({device.status}) · last contact {formatTimestamp(device.lastHeartbeat)}
        </p>
      )}

      <p className="aa-small">
        Time is recorded only between your check-in and checkout. Work = build/debug or file changes
        in approved work folders with a development tool, with recent keyboard/mouse use. Meeting =
        microphone (or call audio with recent input) in Microsoft Teams. Offline = checked in but the
        agent was not connected. Only this metadata is collected — never keystrokes, screen contents,
        file contents, messages or audio.
      </p>

      {!state.loading && !state.error && items.length === 0 && (
        <p className="aa-small">
          No activity recorded yet. Time appears here once you are checked in and the agent is connected.
        </p>
      )}

      {items.length > 0 && (
        <div className="aa-table-wrap">
          <table className="aa-table aa-table--wide">
            <thead>
              <tr>
                <th>Date (UTC)</th>
                <th>Check-in</th>
                <th>Checkout</th>
                {CATEGORIES.map(([field, label]) => <th key={field}>{label}</th>)}
              </tr>
            </thead>
            <tbody>
              {items.map((row) => (
                <tr key={row.date}>
                  <td>{formatDay(row.date)}</td>
                  <td>{formatTimestamp(row.checkIn)}</td>
                  <td>{row.checkOut ? formatTimestamp(row.checkOut) : "—"}</td>
                  {CATEGORIES.map(([field]) => <td key={field}>{formatDuration(row[field])}</td>)}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </article>
  );
}

export default MyIdleActivity;
