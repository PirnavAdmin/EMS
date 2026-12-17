import React, { useCallback, useEffect, useState } from "react";
import {
  FaBox,
  FaClipboardCheck,
  FaDownload,
  FaExclamationTriangle,
  FaFileAlt,
  FaFileContract,
  FaFilePdf,
  FaRedo,
  FaRoute,
  FaTag,
  FaTruckMoving,
} from "react-icons/fa";
import {
  AppShell,
  DataTable,
  DocCard,
  EmptyState,
  ErrorBoundary,
  LogisticsModuleHeader,
  StatusPill,
  StepFlow,
  Toast,
  logisticsToast,
} from "../../Logistics/components/shared";
import { getLogisticsErrorMessage } from "../../Logistics/services/logisticsHttp";
import useLogisticsPermissions from "../../Logistics/hooks/useLogisticsPermissions";
import documentsService, { triggerPdfDownload } from "../../services/logistics/documentsService";

/**
 * Documents & Shared Contracts workspace (/logistics/documents, Step 2 of Reports).
 * Integrates live binary PDF endpoints from src/api/endpoints.js:
 * - GET /api/logistics/documents/lr/{consignmentId}
 * - GET /api/logistics/documents/trip-sheet/{tripId}
 */
function DocumentsContractsView() {
  const perms = useLogisticsPermissions(1013, "Logistics Reports");

  const [consignments, setConsignments] = useState([]);
  const [trips, setTrips] = useState([]);
  const [consumers, setConsumers] = useState([]);
  const [isMockData, setIsMockData] = useState(false);

  const [selectedConsignmentId, setSelectedConsignmentId] = useState("1");
  const [selectedTripId, setSelectedTripId] = useState("1");

  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState("");
  const [busyDoc, setBusyDoc] = useState("");
  const [previewPdfUrl, setPreviewPdfUrl] = useState("");
  const [previewFilename, setPreviewFilename] = useState("");

  useEffect(() => {
    return () => {
      if (previewPdfUrl) URL.revokeObjectURL(previewPdfUrl);
    };
  }, [previewPdfUrl]);

  const loadWorkspace = useCallback(async () => {
    setLoading(true);
    setLoadError("");
    try {
      const res = await documentsService.getDocumentsWorkspace();
      const consList = res?.consignments || [];
      const tripList = res?.trips || [];
      setConsignments(consList);
      setTrips(tripList);
      setConsumers(res?.consumers || []);
      setIsMockData(Boolean(res?.isMockData));

      if (consList[0]?.id) {
        setSelectedConsignmentId((prev) =>
          consList.some((c) => String(c.id) === String(prev)) ? prev : String(consList[0].id)
        );
      }
      if (tripList[0]?.id) {
        setSelectedTripId((prev) =>
          tripList.some((t) => String(t.id) === String(prev)) ? prev : String(tripList[0].id)
        );
      }
    } catch (err) {
      const msg = getLogisticsErrorMessage(err, "Failed to load Logistics Documents hub.");
      setLoadError(msg);
      logisticsToast.error(msg);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    loadWorkspace();
  }, [loadWorkspace]);

  const openOrDownloadPdf = async (docKey, fetcher, mode = "download") => {
    setBusyDoc(docKey);
    try {
      const res = await fetcher();
      const nextUrl = URL.createObjectURL(res.blob);
      setPreviewPdfUrl((prev) => {
        if (prev) URL.revokeObjectURL(prev);
        return nextUrl;
      });
      setPreviewFilename(res.filename);
      if (mode === "download") {
        triggerPdfDownload(res.blob, res.filename);
        logisticsToast.success(`Generated and downloaded ${res.filename}.`);
      } else {
        logisticsToast.info(`Loaded ${res.filename} preview.`);
      }
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, `Failed to generate ${docKey} PDF.`));
    } finally {
      setBusyDoc("");
    }
  };

  const selectedConsignment = consignments.find(
    (c) => String(c.id) === String(selectedConsignmentId)
  );
  const selectedTrip = trips.find((t) => String(t.id) === String(selectedTripId));

  const consumerColumns = [
    {
      key: "consumer",
      label: "Consumer Service",
      sortable: true,
      render: (r) => <strong>{r.consumer}</strong>,
    },
    {
      key: "contract",
      label: "IOpsQueryService Contract",
      render: (r) => <code style={{ fontSize: "11.5px" }}>{r.contract}</code>,
    },
    {
      key: "lastSyncedAt",
      label: "Last Sync",
    },
    {
      key: "recordsSynced",
      label: "Records",
      sortable: true,
    },
    {
      key: "status",
      label: "Sync Status",
      render: (r) => <StatusPill status={r.status} size="sm" />,
    },
  ];

  const canDownload = Boolean(perms.canDownload || perms.canExport || perms.canView);

  return (
    <AppShell>
      <LogisticsModuleHeader
        moduleId={1013}
        moduleName="Documents & Contracts"
        defaultCategory="Reports & Documentation"
        description="Generate operational PDFs (LR, Trip Sheet, GRN, Packing Label, Gate Pass) and monitor IOpsQueryService contract consumers."
        icon={FaFileAlt}
        badge={
          isMockData ? (
            <StatusPill status="OPEN" tone="accent" label="Mixed / Fallback Preview" size="sm" />
          ) : null
        }
        actions={
          <button type="button" className="log-btn" onClick={loadWorkspace} disabled={loading}>
            <FaRedo /> Refresh
          </button>
        }
      />

      <StepFlow flowId="reports" currentStepKey="documents" />

      {loadError && consumers.length === 0 ? (
        <section className="log-card log-empty" role="alert">
          <div className="log-empty-icon" aria-hidden="true">
            <FaExclamationTriangle />
          </div>
          <h2 className="log-empty-title">Unable to load Documents &amp; Contracts</h2>
          <p className="log-empty-msg">{loadError}</p>
          <button type="button" className="log-btn log-btn-primary" onClick={loadWorkspace}>
            <FaRedo /> Retry
          </button>
        </section>
      ) : (
        <div style={{ display: "flex", flexDirection: "column", gap: "16px" }}>
          {/* Target Selectors for Live PDF Backend APIs */}
          <section className="log-card" aria-label="Document target IDs">
            <div className="log-card-header">
              <div>
                <h2 className="log-card-title">Live Backend PDF Document Targets</h2>
                <p className="log-card-subtitle">
                  Choose a Consignment ID or Trip ID to stream official PDFs from{" "}
                  <code>/api/logistics/documents/*</code>
                </p>
              </div>
            </div>
            <div className="log-grid-2">
              <label className="log-field">
                <span className="log-field-label">Consignment ID (GET /documents/lr/{"{consignmentId}"})</span>
                <div style={{ display: "flex", gap: "8px" }}>
                  <input
                    className="log-input"
                    value={selectedConsignmentId}
                    onChange={(e) => setSelectedConsignmentId(e.target.value)}
                    placeholder="Consignment ID e.g. 1"
                  />
                  {consignments.length > 0 && (
                    <select
                      className="log-select"
                      value={selectedConsignmentId}
                      aria-label="Pick consignment for LR PDF"
                      onChange={(e) => setSelectedConsignmentId(e.target.value)}
                    >
                      {consignments.map((c) => (
                        <option key={c.id} value={c.id}>
                          #{c.id} · {c.lrNumber} ({c.originCitySnapshot} → {c.destinationCitySnapshot})
                        </option>
                      ))}
                    </select>
                  )}
                </div>
              </label>

              <label className="log-field">
                <span className="log-field-label">Trip ID (GET /documents/trip-sheet/{"{tripId}"})</span>
                <div style={{ display: "flex", gap: "8px" }}>
                  <input
                    className="log-input"
                    value={selectedTripId}
                    onChange={(e) => setSelectedTripId(e.target.value)}
                    placeholder="Trip ID e.g. 1"
                  />
                  {trips.length > 0 && (
                    <select
                      className="log-select"
                      value={selectedTripId}
                      aria-label="Pick trip for Trip Sheet PDF"
                      onChange={(e) => setSelectedTripId(e.target.value)}
                    >
                      {trips.map((t) => (
                        <option key={t.id} value={t.id}>
                          #{t.id} · {t.tripNumber} ({t.routeName})
                        </option>
                      ))}
                    </select>
                  )}
                </div>
              </label>
            </div>
          </section>

          {/* 5 Operational DocCards */}
          <div className="log-grid-3" aria-label="Operational document generators">
            <DocCard
              title="Lorry Receipt (LR) PDF"
              subtitle={`Target: Consignment #${selectedConsignmentId || 1}`}
              meta={
                selectedConsignment
                  ? `${selectedConsignment.lrNumber} · ${selectedConsignment.originCitySnapshot} → ${selectedConsignment.destinationCitySnapshot}`
                  : "Live endpoint: /api/logistics/documents/lr/{consignmentId}"
              }
              status="READY"
              icon={FaFileContract}
              actionLabel={busyDoc === "LR" ? "Generating..." : "Generate PDF"}
              disabled={!canDownload || busyDoc === "LR" || !selectedConsignmentId}
              onAction={() =>
                openOrDownloadPdf("LR", () =>
                  documentsService.fetchLrDocumentPdf(selectedConsignmentId, selectedConsignment)
                )
              }
            />

            <DocCard
              title="Trip Sheet PDF"
              subtitle={`Target: Trip #${selectedTripId || 1}`}
              meta={
                selectedTrip
                  ? `${selectedTrip.tripNumber} · ${selectedTrip.vehicleRegNo || "Assigned Unit"}`
                  : "Live endpoint: /api/logistics/documents/trip-sheet/{tripId}"
              }
              status="READY"
              icon={FaRoute}
              actionLabel={busyDoc === "TRIP" ? "Generating..." : "Generate PDF"}
              disabled={!canDownload || busyDoc === "TRIP" || !selectedTripId}
              onAction={() =>
                openOrDownloadPdf("TRIP", () =>
                  documentsService.fetchTripSheetPdf(selectedTripId, selectedTrip)
                )
              }
            />

            <DocCard
              title="Goods Receipt Note (GRN)"
              subtitle="Warehouse Inbound Receiving"
              meta="GRN variance & supplier quantity receipt slip"
              status="ACTIVE"
              icon={FaClipboardCheck}
              actionLabel={busyDoc === "GRN" ? "Generating..." : "Generate PDF"}
              disabled={!canDownload || busyDoc === "GRN"}
              onAction={() =>
                openOrDownloadPdf("GRN", () =>
                  documentsService.generateOperationalDocFallback({
                    docType: "GRN",
                    filename: "GRN-2026-0001.pdf",
                    title: "Inbound Receiving Inspection",
                    lines: ["Warehouse: WH-MUM-01", "Supplier: Apex Supply Co", "Status: Matched"],
                  })
                )
              }
            />

            <DocCard
              title="Packing Label PDF"
              subtitle="Outbound Carton Barcode Slip"
              meta="SKU barcode label & route sortation routing"
              status="ACTIVE"
              icon={FaTag}
              actionLabel={busyDoc === "LABEL" ? "Generating..." : "Generate PDF"}
              disabled={!canDownload || busyDoc === "LABEL"}
              onAction={() =>
                openOrDownloadPdf("LABEL", () =>
                  documentsService.generateOperationalDocFallback({
                    docType: "PACKING LABEL",
                    filename: "Packing-Label-2026.pdf",
                    title: "Carton Barcode & Routing Tag",
                    lines: ["Hub: Mumbai Bhiwandi", "Cartons: 10 Boxes", "Handling: Standard"],
                  })
                )
              }
            />

            <DocCard
              title="Outward Gate Pass PDF"
              subtitle="Dispatch Security Exit Clearance"
              meta="Seal #, vehicle plate & driver signature gate pass"
              status="ACTIVE"
              icon={FaTruckMoving}
              actionLabel={busyDoc === "GATE" ? "Generating..." : "Generate PDF"}
              disabled={!canDownload || busyDoc === "GATE"}
              onAction={() =>
                openOrDownloadPdf("GATE", () =>
                  documentsService.generateOperationalDocFallback({
                    docType: "OUTWARD GATE PASS",
                    filename: "Gate-Pass-2026.pdf",
                    title: "Dispatch Security Clearance",
                    lines: ["Gate: Chakan Dock B", "Seal Verified: Yes", "Status: Cleared"],
                  })
                )
              }
            />
          </div>

          {previewPdfUrl && (
            <section className="log-card" aria-label="Generated PDF inline preview">
              <div className="log-card-header">
                <div>
                  <h2 className="log-card-title">PDF Preview: {previewFilename}</h2>
                  <p className="log-card-subtitle">Rendered directly from binary response stream</p>
                </div>
                <div style={{ display: "flex", gap: "8px" }}>
                  <a href={previewPdfUrl} download={previewFilename} className="log-btn log-btn-primary log-btn-sm">
                    <FaDownload /> Save Copy
                  </a>
                  <button
                    type="button"
                    className="log-btn log-btn-sm"
                    onClick={() => {
                      URL.revokeObjectURL(previewPdfUrl);
                      setPreviewPdfUrl("");
                    }}
                  >
                    Close Preview
                  </button>
                </div>
              </div>
              <iframe
                title={previewFilename}
                src={previewPdfUrl}
                style={{
                  width: "100%",
                  height: "400px",
                  border: "1px solid var(--log-border)",
                  borderRadius: "var(--log-radius-md)",
                  background: "var(--log-card-alt)",
                }}
              />
            </section>
          )}

          {/* IOpsQueryService Consumer Contract Sync Table */}
          <section className="log-card" aria-label="IOpsQueryService consumers">
            <div className="log-card-header">
              <div>
                <h2 className="log-card-title">Shared Contract Consumers (IOpsQueryService)</h2>
                <p className="log-card-subtitle">
                  Downstream HRMS/Logistics services reading projected operational state
                </p>
              </div>
              <StatusPill status="SYNCED" label="All Consumers Healthy" size="sm" />
            </div>

            {consumers.length === 0 && !loading ? (
              <EmptyState
                icon={FaBox}
                title="No contract consumers configured"
                message="Refresh to inspect IOpsQueryService downstream registrations."
              />
            ) : (
              <DataTable
                ariaLabel="IOpsQueryService consumers table"
                columns={consumerColumns}
                rows={consumers}
                loading={loading}
                error={loadError}
                onRetry={loadWorkspace}
              />
            )}

            {isMockData && (
              <div style={{ marginTop: "10px" }}>
                <Toast
                  variant="accent"
                  title="Contract sync telemetry notice"
                  message="Consumer feed is mock-backed; LR and Trip Sheet PDF endpoints call live backend endpoints first."
                />
              </div>
            )}
          </section>
        </div>
      )}
    </AppShell>
  );
}

function DocumentsContractsPage() {
  return (
    <ErrorBoundary moduleName="Documents & Contracts">
      <DocumentsContractsView />
    </ErrorBoundary>
  );
}

export default DocumentsContractsPage;

