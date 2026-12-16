import React, { useRef, useState } from "react";
import { Link } from "react-router-dom";
import {
  FaArrowLeft,
  FaCamera,
  FaCheckCircle,
  FaClipboardCheck,
  FaCloudUploadAlt,
  FaMapMarkerAlt,
  FaTruck,
  FaWifi,
} from "react-icons/fa";
import { SignaturePad, StatusPill, logisticsToast } from "../../../Logistics/components/shared";
import driverAppService from "../../../services/logistics/driverAppService";

const INSPECTION_ITEMS = [
  { key: "tyres", label: "Tyres & pressure" },
  { key: "lights", label: "Lights & indicators" },
  { key: "brakes", label: "Brakes & air lines" },
  { key: "documents", label: "Documents & eWay bill" },
];

/**
 * Interactive 274px Driver Mobile App preview running inside a phone frame.
 * Implements all 5 driver steps (My trips -> Inspection -> Stop arrival -> POD -> Result)
 * with Online/Offline toggle pushing offline POD submissions directly to the offline queue.
 */
function DriverPhonePreview({ trips = [], onPodSubmitted, previewMode = false }) {
  const [stage, setStage] = useState("TRIPS"); // TRIPS | INSPECTION | ARRIVAL | POD | RESULT
  const [offlineMode, setOfflineMode] = useState(false);
  const [activeTrip, setActiveTrip] = useState(null);

  // Stage 2: Pre-trip checklist
  const [checks, setChecks] = useState({
    tyres: false,
    lights: false,
    brakes: false,
    documents: false,
  });

  // Stage 3: Stop arrival
  const [arrivedAt, setArrivedAt] = useState("");

  // Stage 4: POD capture
  const [signatureData, setSignatureData] = useState("");
  const [photoName, setPhotoName] = useState("");
  const photoInputRef = useRef(null);
  const [otp, setOtp] = useState("");
  const [itemQtys, setItemQtys] = useState({});
  const [submitting, setSubmitting] = useState(false);

  // Stage 5: Result
  const [submissionResult, setSubmissionResult] = useState(null);

  const allInspectionChecked = INSPECTION_ITEMS.every((item) => Boolean(checks[item.key]));
  const hasAnyProof =
    Boolean(signatureData) || Boolean(photoName) || /^\d{4}$/.test(otp.trim());

  const openTrip = (trip) => {
    setActiveTrip(trip);
    setChecks({ tyres: false, lights: false, brakes: false, documents: false });
    setArrivedAt("");
    setSignatureData("");
    setPhotoName("");
    setOtp("");
    const initialQtys = {};
    (trip.items || []).forEach((it) => {
      initialQtys[it.id] = Number(it.deliveredQty ?? it.orderedQty ?? 0);
    });
    setItemQtys(initialQtys);
    setSubmissionResult(null);
    setStage("INSPECTION");

    if (!previewMode && Number.isFinite(Number(trip.id))) {
      driverAppService
        .getDriverMobileTripById(trip.id)
        .then((res) => {
          if (res?.item?.id) setActiveTrip(res.item);
        })
        .catch(() => {});
    }
  };

  const handleStartTrip = async () => {
    if (!activeTrip || !allInspectionChecked) return;
    if (!previewMode && !offlineMode && Number.isFinite(Number(activeTrip.id))) {
      try {
        await driverAppService.submitPreTripInspection(activeTrip.id, {
          tiresOk: checks.tyres,
          lightsOk: checks.lights,
          brakesOk: checks.brakes,
          documentsOk: checks.documents,
        });
        await driverAppService.startDriverTrip(activeTrip.id);
      } catch {
        // Allow simulator preview to proceed even if backend state rejects duplicate start
      }
    }
    setStage("ARRIVAL");
  };

  const handleMarkArrival = async () => {
    const now = new Date();
    setArrivedAt(now.toTimeString().slice(0, 5));
    const stopId = activeTrip?.activeStop?.id || activeTrip?.stops?.[0]?.id;
    if (!previewMode && !offlineMode && Number.isFinite(Number(activeTrip?.id)) && stopId) {
      try {
        await driverAppService.markStopArrival(activeTrip.id, stopId, now.toISOString());
      } catch {
        // Simulator continues gracefully
      }
    }
  };

  const handleSubmitPod = async (e) => {
    e.preventDefault();
    if (!activeTrip || !hasAnyProof) return;

    const proofTypes = [];
    if (signatureData) proofTypes.push("Signature");
    if (photoName) proofTypes.push("Photo");
    if (/^\d{4}$/.test(otp.trim())) proofTypes.push("OTP");

    const itemsList = activeTrip.items || [];
    const totalItems = itemsList.reduce((sum, i) => sum + Number(i.orderedQty || 0), 0);
    const deliveredItems = itemsList.reduce(
      (sum, i) => sum + Number(itemQtys[i.id] ?? i.orderedQty ?? 0),
      0
    );

    setSubmitting(true);
    try {
      const res = previewMode
        ? { idempotencyKey: `PREVIEW-${Date.now()}` }
        : await driverAppService.submitDriverPod({
            tripId: activeTrip.id,
            consignmentId: activeTrip.consignments?.[0]?.consignmentId || 1,
            tripNumber: activeTrip.tripNumber,
            stopName: activeTrip.activeStop?.name || activeTrip.routeName,
            consignee: activeTrip.activeStop?.consignee || "Consignee",
            proofTypes,
            deliveredItems,
            totalItems,
            otp: otp.trim(),
            offline: offlineMode,
          });
      setSubmissionResult({
        syncedOnline: !offlineMode,
        idempotencyKey: res.idempotencyKey,
        deliveredItems,
        totalItems,
      });
      setStage("RESULT");
      if (offlineMode) {
        logisticsToast.warning("Saved offline, will sync later.");
      } else {
        logisticsToast.success("POD uploaded.");
      }
      onPodSubmitted?.();
    } catch {
      logisticsToast.error("Unable to save POD from mobile preview.");
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="log-phone-stage" style={{ padding: 0 }}>
      <div className="log-phone-frame is-compact" aria-label="Driver mobile app simulator">
        {/* Top Phone Status Bar with Online / Offline Toggle */}
        <div className="log-phone-statusbar">
          <span style={{ display: "inline-flex", alignItems: "center", gap: "5px" }}>
            <FaTruck aria-hidden="true" />
            <span>Driver App</span>
          </span>
          <button
            type="button"
            className="log-btn log-btn-sm"
            style={{ padding: "3px 8px", fontSize: "11px" }}
            aria-pressed={offlineMode}
            onClick={() => setOfflineMode((prev) => !prev)}
            title="Toggle simulated device network connectivity"
          >
            <FaWifi aria-hidden="true" />
            {offlineMode ? "Offline" : "Online"}
          </button>
        </div>

        <div className="log-phone-screen">
          {previewMode && (
            <div className="log-muted" role="status" style={{ fontSize: "10.5px", fontWeight: 600 }}>
              Preview mode: sample trips
            </div>
          )}
          {offlineMode && (
            <div
              role="status"
              style={{
                padding: "6px 9px",
                borderRadius: "var(--log-radius-sm)",
                border: "1px solid var(--log-warn-border)",
                background: "var(--log-warn-soft)",
                color: "var(--log-warn)",
                fontSize: "11.5px",
                fontWeight: 700,
              }}
            >
              Offline mode active — PODs will queue locally with an idempotency key.
            </div>
          )}

          {/* Stage 1: My Trips */}
          {stage === "TRIPS" && (
            <>
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                <strong style={{ fontSize: "13px" }}>1. My trips</strong>
                <StatusPill status="OPEN" tone="accent" label={`${trips.length} Active`} size="sm" dot={false} />
              </div>

              {trips.map((trip) => (
                <div
                  key={trip.id}
                  className="log-section-box"
                  style={{ padding: "10px", gap: "6px" }}
                >
                  <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                    <strong style={{ fontSize: "12.5px" }}>{trip.tripNumber}</strong>
                    <StatusPill status="INFO" tone="muted" label={`${trip.weightKg} kg`} size="sm" dot={false} />
                  </div>
                  <div style={{ fontSize: "12px", fontWeight: 600 }}>{trip.routeName}</div>
                  <div className="log-muted" style={{ fontSize: "11px" }}>
                    {trip.stopsCount} stops · Next: {trip.activeStop?.name}
                  </div>
                  <button
                    type="button"
                    className="log-btn log-btn-primary log-btn-sm"
                    style={{ width: "100%", marginTop: "2px" }}
                    onClick={() => openTrip(trip)}
                  >
                    Open trip
                  </button>
                </div>
              ))}
            </>
          )}

          {/* Stage 2: Pre-Trip Inspection */}
          {stage === "INSPECTION" && activeTrip && (
            <>
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                <button
                  type="button"
                  className="log-btn log-btn-ghost log-btn-sm"
                  onClick={() => setStage("TRIPS")}
                >
                  <FaArrowLeft aria-hidden="true" /> Trips
                </button>
                <strong style={{ fontSize: "12px" }}>{activeTrip.tripNumber}</strong>
              </div>

              <strong style={{ fontSize: "13px", display: "flex", alignItems: "center", gap: "6px" }}>
                <FaClipboardCheck aria-hidden="true" /> 2. Pre-trip inspection
              </strong>

              <div style={{ display: "flex", flexDirection: "column", gap: "7px" }}>
                {INSPECTION_ITEMS.map((item) => (
                  <label key={item.key} className="log-driver-checklist-row">
                    <input
                      type="checkbox"
                      checked={Boolean(checks[item.key])}
                      onChange={(e) =>
                        setChecks((prev) => ({ ...prev, [item.key]: e.target.checked }))
                      }
                    />
                    <span>{item.label}</span>
                  </label>
                ))}
              </div>

              <button
                type="button"
                className="log-btn log-btn-primary log-btn-sm"
                disabled={!allInspectionChecked}
                title={
                  !allInspectionChecked
                    ? "Check every inspection item to start trip"
                    : "Start trip"
                }
                style={{ width: "100%", marginTop: "auto" }}
                onClick={handleStartTrip}
              >
                Start trip
              </button>
            </>
          )}

          {/* Stage 3: Stop Arrival */}
          {stage === "ARRIVAL" && activeTrip && (
            <>
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                <button
                  type="button"
                  className="log-btn log-btn-ghost log-btn-sm"
                  onClick={() => setStage("INSPECTION")}
                >
                  <FaArrowLeft aria-hidden="true" /> Back
                </button>
                <strong style={{ fontSize: "12px" }}>{activeTrip.tripNumber}</strong>
              </div>

              <strong style={{ fontSize: "13px", display: "flex", alignItems: "center", gap: "6px" }}>
                <FaMapMarkerAlt aria-hidden="true" /> 3. Stop arrival
              </strong>

              <div className="log-section-box" style={{ padding: "10px", gap: "6px" }}>
                <div style={{ fontSize: "12.5px", fontWeight: 700 }}>
                  {activeTrip.activeStop?.name}
                </div>
                <div className="log-muted" style={{ fontSize: "11.5px" }}>
                  ETA: {activeTrip.activeStop?.eta}
                </div>
                <div className="log-muted" style={{ fontSize: "11.5px" }}>
                  Consignee: {activeTrip.activeStop?.consignee}
                </div>

                {arrivedAt ? (
                  <StatusPill
                    status="DELIVERED"
                    tone="ok"
                    label={`Arrived at ${arrivedAt}`}
                    size="sm"
                  />
                ) : (
                  <button
                    type="button"
                    className="log-btn log-btn-sm"
                    style={{ width: "100%", marginTop: "4px" }}
                    onClick={handleMarkArrival}
                  >
                    Mark arrival
                  </button>
                )}
              </div>

              <button
                type="button"
                className="log-btn log-btn-primary log-btn-sm"
                disabled={!arrivedAt}
                style={{ width: "100%", marginTop: "auto" }}
                onClick={() => setStage("POD")}
              >
                Capture POD
              </button>
            </>
          )}

          {/* Stage 4: Proof of Delivery */}
          {stage === "POD" && activeTrip && (
            <form
              onSubmit={handleSubmitPod}
              style={{ display: "flex", flexDirection: "column", gap: "8px" }}
            >
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                <button
                  type="button"
                  className="log-btn log-btn-ghost log-btn-sm"
                  onClick={() => setStage("ARRIVAL")}
                >
                  <FaArrowLeft aria-hidden="true" /> Back
                </button>
                <strong style={{ fontSize: "12px" }}>4. Proof of delivery</strong>
              </div>

              <SignaturePad
                label="Signature"
                value={signatureData}
                onChange={setSignatureData}
              />

              <div className="log-section-box" style={{ padding: "8px", gap: "6px" }}>
                <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                  <span className="log-field-label">Photo proof</span>
                  {photoName && <StatusPill status="OK" label="Attached" size="sm" />}
                </div>
                <button
                  type="button"
                  className="log-btn log-btn-sm"
                  onClick={() => photoInputRef.current?.click()}
                >
                  <FaCamera aria-hidden="true" />
                  <span>{photoName ? photoName : "Attach photo"}</span>
                </button>
                <input
                  ref={photoInputRef}
                  type="file"
                  accept="image/*"
                  aria-label="Upload delivery photo proof"
                  style={{ display: "none" }}
                  onChange={(e) => {
                    const file = e.target.files?.[0];
                    if (file) setPhotoName(file.name);
                  }}
                />
              </div>

              <label className="log-field">
                <span className="log-field-label">OTP (4 digits)</span>
                <input
                  type="text"
                  inputMode="numeric"
                  maxLength={4}
                  className="log-input"
                  value={otp}
                  placeholder="e.g. 4821"
                  onChange={(e) => setOtp(e.target.value.replace(/\D/g, "").slice(0, 4))}
                />
              </label>

              <div className="log-section-box" style={{ padding: "8px", gap: "6px" }}>
                <span className="log-field-label">Items delivered (partial allowed)</span>
                {(activeTrip.items || []).map((item) => (
                  <div
                    key={item.id}
                    style={{
                      display: "flex",
                      justifyContent: "space-between",
                      alignItems: "center",
                      gap: "6px",
                      fontSize: "11.5px",
                    }}
                  >
                    <span style={{ flex: 1, minWidth: 0 }}>
                      {item.name} ({item.orderedQty})
                    </span>
                    <input
                      type="number"
                      min={0}
                      max={item.orderedQty}
                      aria-label={`Delivered quantity for ${item.name}`}
                      className="log-input"
                      style={{ width: "58px", minHeight: "30px", padding: "3px 6px" }}
                      value={itemQtys[item.id] ?? item.orderedQty}
                      onChange={(e) => {
                        const raw = Number(e.target.value);
                        const clamped = Math.max(0, Math.min(item.orderedQty, Number.isFinite(raw) ? raw : 0));
                        setItemQtys((prev) => ({ ...prev, [item.id]: clamped }));
                      }}
                    />
                  </div>
                ))}
              </div>

              {!hasAnyProof && (
                <div className="log-muted" style={{ fontSize: "11px" }}>
                  Provide Signature, Photo, or 4-digit OTP to submit.
                </div>
              )}

              <button
                type="submit"
                className="log-btn log-btn-primary log-btn-sm"
                disabled={!hasAnyProof || submitting}
                style={{ width: "100%" }}
              >
                <FaCloudUploadAlt aria-hidden="true" />
                {submitting ? "Submitting..." : offlineMode ? "Save Offline" : "Submit POD"}
              </button>
            </form>
          )}

          {/* Stage 5: Result */}
          {stage === "RESULT" && submissionResult && (
            <div style={{ display: "flex", flexDirection: "column", gap: "10px", marginTop: "6px" }}>
              <div
                className="log-section-box"
                style={{
                  padding: "14px",
                  alignItems: "center",
                  textAlign: "center",
                  gap: "8px",
                }}
              >
                <StatusPill
                  status={submissionResult.syncedOnline ? "DELIVERED" : "QUEUED"}
                  tone={submissionResult.syncedOnline ? "ok" : "warn"}
                  label={
                    submissionResult.syncedOnline
                      ? "POD uploaded"
                      : "Saved offline, will sync later"
                  }
                />
                <div style={{ fontSize: "12.5px", fontWeight: 700 }}>
                  {activeTrip?.tripNumber}
                </div>
                <div className="log-muted" style={{ fontSize: "11.5px" }}>
                  Items: {submissionResult.deliveredItems} / {submissionResult.totalItems}
                </div>
                <code style={{ fontSize: "10.5px", wordBreak: "break-all" }}>
                  {submissionResult.idempotencyKey}
                </code>
              </div>

              <Link
                to="/logistics/pod-sync"
                className="log-btn log-btn-primary log-btn-sm"
                style={{ width: "100%" }}
              >
                View in POD &amp; Offline Sync
              </Link>
              <button
                type="button"
                className="log-btn log-btn-sm"
                style={{ width: "100%" }}
                onClick={() => {
                  setStage("TRIPS");
                  setActiveTrip(null);
                  setSubmissionResult(null);
                }}
              >
                Back to My trips
              </button>
            </div>
          )}
        </div>

        {/* Bottom Phone Indicator Bar */}
        <div className="log-phone-nav" aria-label="Phone navigation indicator">
          <button
            type="button"
            className={`log-phone-nav-btn ${stage === "TRIPS" ? "is-active" : ""}`}
            onClick={() => setStage("TRIPS")}
          >
            <FaTruck aria-hidden="true" />
            <span>Trips</span>
          </button>
          <button
            type="button"
            className={`log-phone-nav-btn ${stage === "INSPECTION" || stage === "ARRIVAL" ? "is-active" : ""}`}
            disabled={!activeTrip}
            onClick={() => activeTrip && setStage("INSPECTION")}
          >
            <FaClipboardCheck aria-hidden="true" />
            <span>Inspect</span>
          </button>
          <button
            type="button"
            className={`log-phone-nav-btn ${stage === "POD" || stage === "RESULT" ? "is-active" : ""}`}
            disabled={!activeTrip}
            onClick={() => activeTrip && arrivedAt && setStage("POD")}
          >
            <FaCheckCircle aria-hidden="true" />
            <span>POD</span>
          </button>
        </div>
      </div>
    </div>
  );
}

export default DriverPhonePreview;
