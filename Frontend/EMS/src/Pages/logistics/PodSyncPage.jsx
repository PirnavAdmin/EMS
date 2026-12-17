import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  FaCheckCircle,
  FaCloudUploadAlt,
  FaDownload,
  FaExclamationTriangle,
  FaMobileAlt,
  FaRedo,
  FaSyncAlt,
  FaTruckLoading,
} from "react-icons/fa";
import {
  AppShell,
  DataTable,
  ErrorBoundary,
  KpiCard,
  LogisticsModuleHeader,
  StatusPill,
  StepFlow,
  Toast,
  logisticsToast,
} from "../../Logistics/components/shared";
import { getLogisticsErrorMessage, logLogisticsApiError } from "../../Logistics/services/logisticsHttp";
import useLogisticsPermissions from "../../Logistics/hooks/useLogisticsPermissions";
import driverAppService from "../../services/logistics/driverAppService";

function exportPodsCsv(pods) {
  const headers = ["Trip", "Stop", "Consignee", "Proof Types", "Items Delivered", "Total Items", "Status", "Idempotency Key"];
  const lines = [
    headers.join(","),
    ...pods.map((p) =>
      [
        p.tripNumber,
        p.stopName,
        p.consignee,
        (p.proofTypes || []).join(" + "),
        p.deliveredItems,
        p.totalItems,
        p.status,
        p.idempotencyKey,
      ].join(",")
    ),
  ];
  const blob = new Blob([lines.join("\n")], { type: "text/csv;charset=utf-8;" });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = "logistics-pods-sync.csv";
  a.click();
  URL.revokeObjectURL(url);
}

/**
 * Step 2 of Driver Mobile App workflow (/logistics/pod-sync, Module #1008).
 */
function PodSyncView() {
  const perms = useLogisticsPermissions(1008, "Driver Mobile App");

  const [pods, setPods] = useState([]);
  const [queue, setQueue] = useState([]);
  const [isMockData, setIsMockData] = useState(false);

  const [loading, setLoading] = useState(true);
  const [syncing, setSyncing] = useState(false);
  const [loadError, setLoadError] = useState("");
  const loadingRef = useRef(false);

  const loadData = useCallback(async () => {
    if (loadingRef.current) return;
    loadingRef.current = true;
    setLoading(true);
    setLoadError("");
    try {
      const [podRes, queueRes] = await Promise.all([
        driverAppService.getPods(),
        driverAppService.getOfflineQueue(),
      ]);
      setPods(Array.isArray(podRes?.pods) ? podRes.pods : []);
      setQueue(Array.isArray(queueRes?.queue) ? queueRes.queue : []);
      setIsMockData(Boolean(podRes?.isMockData || queueRes?.isMockData));
    } catch (err) {
      logLogisticsApiError("PodSyncPage.loadData", err);
      const msg = getLogisticsErrorMessage(err, "Failed to load POD records and offline sync queue.");
      setLoadError(msg);
      logisticsToast.error(msg);
    } finally {
      loadingRef.current = false;
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    loadData();
  }, [loadData]);

  const kpis = useMemo(
    () => ({
      deliveredToday: pods.filter((p) => p.status === "DELIVERED").length,
      partialCount: pods.filter((p) => p.status === "PARTIAL_DELIVERY").length,
      queuedOffline: queue.filter((q) => q.status === "QUEUED").length,
      syncFailures: queue.filter((q) => q.status === "FAILED").length,
    }),
    [pods, queue]
  );

  const handleSync = async (queueItemId = null) => {
    setSyncing(true);
    try {
      const res = await driverAppService.syncQueue(queueItemId);
      const count = res?.syncedCount || 0;
      const dedup = res?.deduplicatedCount || 0;
      if (count === 0) {
        logisticsToast.info("All offline items are already synced.");
      } else {
        logisticsToast.success(
          dedup > 0
            ? `Synced ${count} item(s) (${dedup} duplicate key deduplicated).`
            : `Idempotently synced ${count} queued POD item(s).`
        );
      }
      await loadData();
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Offline sync failed."));
    } finally {
      setSyncing(false);
    }
  };

  const podColumns = [
    {
      key: "tripNumber",
      label: "Trip",
      sortable: true,
      render: (r) => (
        <div>
          <strong>{r.tripNumber}</strong>
          <div className="log-muted" style={{ fontSize: "11px" }}>
            {r.capturedAt}
          </div>
        </div>
      ),
    },
    {
      key: "stopName",
      label: "Stop",
      sortable: true,
      render: (r) => (
        <div>
          <div>{r.stopName}</div>
          <div className="log-muted" style={{ fontSize: "11.5px" }}>
            {r.consignee}
          </div>
        </div>
      ),
    },
    {
      key: "proofTypes",
      label: "Proof types",
      render: (r) => (
        <div style={{ display: "flex", flexWrap: "wrap", gap: "4px" }}>
          {(r.proofTypes || []).map((type) => (
            <StatusPill key={type} status="ACTIVE" tone="accent" label={type} size="sm" dot={false} />
          ))}
        </div>
      ),
    },
    {
      key: "deliveredItems",
      label: "Items (del / tot)",
      sortable: true,
      render: (r) => (
        <strong>
          {r.deliveredItems} / {r.totalItems}
        </strong>
      ),
    },
    {
      key: "status",
      label: "Status",
      sortable: true,
      render: (r) => (
        <StatusPill
          status={r.status}
          label={r.status === "PARTIAL_DELIVERY" ? "Partial" : "Delivered"}
          size="sm"
        />
      ),
    },
  ];

  const queueColumns = [
    {
      key: "idempotencyKey",
      label: "Idempotency key",
      render: (r) => (
        <div>
          <code style={{ fontSize: "11px" }}>{r.idempotencyKey}</code>
          {r.lastError && (
            <div className="log-text-bad" style={{ fontSize: "11px", marginTop: "2px" }}>
              {r.lastError}
            </div>
          )}
        </div>
      ),
    },
    {
      key: "tripNumber",
      label: "Trip",
      sortable: true,
    },
    {
      key: "proofSummary",
      label: "Proof",
    },
    {
      key: "status",
      label: "Status",
      sortable: true,
      render: (r) => <StatusPill status={r.status} size="sm" />,
    },
    ...(perms.canEdit
      ? [
          {
            key: "actions",
            label: "Action",
            render: (r) =>
              r.status === "FAILED" || r.status === "QUEUED" ? (
                <button
                  type="button"
                  className="log-btn log-btn-sm"
                  disabled={syncing}
                  onClick={() => handleSync(r.id)}
                >
                  <FaRedo aria-hidden="true" /> {r.status === "FAILED" ? "Retry" : "Sync"}
                </button>
              ) : (
                <span className="log-muted" style={{ fontSize: "11.5px" }}>Synced</span>
              ),
          },
        ]
      : []),
  ];

  const pendingQueueCount = kpis.queuedOffline + kpis.syncFailures;

  return (
    <AppShell>
      <LogisticsModuleHeader
        showHeader={false}
        moduleId={1008}
        moduleName="Driver Mobile App"
        defaultCategory="Tracking & Mobile"
        description="Verify captured delivery proofs and idempotently synchronize queued offline POD payloads."
        icon={FaMobileAlt}
        badge={
          isMockData ? (
            <StatusPill status="OPEN" tone="accent" label="Idempotent Queue Preview" size="sm" />
          ) : null
        }
      />

      <StepFlow flowId="driverApp" currentStepKey="pod-sync" />

      {loadError && pods.length === 0 && queue.length === 0 ? (
        <section className="log-card log-empty" role="alert">
          <div className="log-empty-icon" aria-hidden="true">
            <FaExclamationTriangle />
          </div>
          <h2 className="log-empty-title">Unable to load POD &amp; Sync Queue</h2>
          <p className="log-empty-msg">{loadError}</p>
          <button type="button" className="log-btn log-btn-primary" onClick={loadData}>
            <FaRedo /> Retry
          </button>
        </section>
      ) : (
        <>
          <div className="log-kpi-grid" aria-label="POD and sync KPIs">
            <KpiCard
              label="Delivered today"
              value={kpis.deliveredToday}
              hint="Complete POD confirmations"
              icon={FaCheckCircle}
              tone="ok"
              loading={loading}
            />
            <KpiCard
              label="Partial"
              value={kpis.partialCount}
              hint="Partial quantity deliveries"
              icon={FaTruckLoading}
              tone="warn"
              loading={loading}
            />
            <KpiCard
              label="Queued offline"
              value={kpis.queuedOffline}
              hint="Pending connectivity upload"
              icon={FaCloudUploadAlt}
              tone="accent"
              loading={loading}
            />
            <KpiCard
              label="Sync failures"
              value={kpis.syncFailures}
              hint="Awaiting idempotent retry"
              icon={FaExclamationTriangle}
              tone={kpis.syncFailures > 0 ? "bad" : "ok"}
              loading={loading}
            />
          </div>

          <div className="log-pod-sync-grid">
            <section className="log-card" aria-label="Captured POD records">
              <div className="log-card-header">
                <div>
                  <h2 className="log-card-title">Proof of Delivery (POD)</h2>
                  <p className="log-card-subtitle">Verified online submissions and synced offline receipts</p>
                </div>
                {(perms.canExport || perms.canDownload) && (
                  <button
                    type="button"
                    className="log-btn log-btn-sm"
                    disabled={pods.length === 0}
                    onClick={() => exportPodsCsv(pods)}
                  >
                    <FaDownload /> Export
                  </button>
                )}
              </div>

              <DataTable
                ariaLabel="POD table"
                columns={podColumns}
                rows={pods}
                loading={loading}
                error={loadError}
                onRetry={loadData}
                defaultPageSize={6}
                emptyState={{
                  icon: FaCheckCircle,
                  title: "No POD records captured",
                  message: "Submit a POD from Step 1 (Driver mobile app) or sync queued items.",
                }}
              />
            </section>

            <section className="log-card" aria-label="Offline POD queue">
              <div className="log-card-header">
                <div>
                  <h2 className="log-card-title">Offline Sync Queue</h2>
                  <p className="log-card-subtitle">
                    Idempotency-key guarded replay prevents duplicate POD inserts
                  </p>
                </div>
                {perms.canEdit && (
                  <button
                    type="button"
                    className="log-btn log-btn-primary log-btn-sm"
                    disabled={syncing || pendingQueueCount === 0}
                    onClick={() => handleSync(null)}
                  >
                    <FaSyncAlt aria-hidden="true" />
                    {syncing ? "Syncing..." : `Sync now (${pendingQueueCount})`}
                  </button>
                )}
              </div>

              <DataTable
                ariaLabel="Offline sync queue table"
                columns={queueColumns}
                rows={queue}
                loading={loading}
                error={loadError}
                onRetry={loadData}
                defaultPageSize={6}
                emptyState={{
                  icon: FaCloudUploadAlt,
                  title: "Offline queue is empty",
                  message: "Toggle Offline inside Step 1's phone preview to queue an offline POD.",
                }}
              />
            </section>
          </div>
        </>
      )}
    </AppShell>
  );
}

function PodSyncPage() {
  return (
    <ErrorBoundary moduleName="Driver Mobile App">
      <PodSyncView />
    </ErrorBoundary>
  );
}

export default PodSyncPage;

