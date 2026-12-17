import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  FaBoxOpen,
  FaDownload,
  FaExclamationTriangle,
  FaLink,
  FaMobileAlt,
  FaPlusCircle,
  FaRedo,
  FaTicketAlt,
} from "react-icons/fa";
import {
  AppShell,
  DataTable,
  ErrorBoundary,
  FormDrawer,
  KpiCard,
  LogisticsModuleHeader,
  StatusPill,
  StepFlow,
  logisticsToast,
} from "../../Logistics/components/shared";
import { getLogisticsErrorMessage, logLogisticsApiError } from "../../Logistics/services/logisticsHttp";
import useLogisticsPermissions from "../../Logistics/hooks/useLogisticsPermissions";
import driverAppService from "../../services/logistics/driverAppService";

function exportExceptionsCsv(rows) {
  const headers = ["Exception No", "Trip", "Type", "Severity", "EMS Ticket", "Status", "Reported At", "Description"];
  const lines = [
    headers.join(","),
    ...rows.map((r) =>
      [
        r.exceptionNo,
        r.tripNumber,
        r.type,
        r.severity,
        r.emsTicketNumber || "UNLINKED",
        r.status,
        r.reportedAt,
        String(r.description || "").replace(/,/g, " "),
      ].join(",")
    ),
  ];
  const blob = new Blob([lines.join("\n")], { type: "text/csv;charset=utf-8;" });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = "logistics-exceptions-ems-tickets.csv";
  a.click();
  URL.revokeObjectURL(url);
}

/**
 * Step 3 of Driver Mobile App workflow (/logistics/ems-tickets, Module #1008).
 */
function EmsTicketsView() {
  const perms = useLogisticsPermissions(1008, "Driver Mobile App");

  const [exceptions, setExceptions] = useState([]);
  const [availableTickets, setAvailableTickets] = useState([]);
  const [isMockData, setIsMockData] = useState(false);

  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState("");
  const [busyId, setBusyId] = useState(null);
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("ALL");

  // Link existing EMS ticket modal
  const [linkTarget, setLinkTarget] = useState(null);
  const [initialTicketNo, setInitialTicketNo] = useState("");
  const [selectedTicketNo, setSelectedTicketNo] = useState("");
  const loadingRef = useRef(false);

  const loadData = useCallback(async () => {
    if (loadingRef.current) return;
    loadingRef.current = true;
    setLoading(true);
    setLoadError("");
    try {
      const res = await driverAppService.getExceptions();
      setExceptions(Array.isArray(res?.exceptions) ? res.exceptions : []);
      setAvailableTickets(Array.isArray(res?.availableTickets) ? res.availableTickets : []);
      setIsMockData(Boolean(res?.isMockData));
    } catch (err) {
      logLogisticsApiError("EmsTicketsPage.loadData", err);
      const msg = getLogisticsErrorMessage(err, "Failed to load Exceptions & EMS tickets.");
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
      openCount: exceptions.filter((e) => e.status === "OPEN").length,
      linkedCount: exceptions.filter((e) => e.status === "LINKED").length,
      damageShortage: exceptions.filter((e) => e.type === "DAMAGE" || e.type === "SHORTAGE").length,
      delayTemp: exceptions.filter((e) => e.type === "DELAY" || e.type === "TEMP_BREACH").length,
    }),
    [exceptions]
  );

  const filteredExceptions = useMemo(() => {
    const q = search.trim().toLowerCase();
    return exceptions.filter((row) => {
      if (statusFilter !== "ALL" && row.status !== statusFilter) return false;
      if (!q) return true;
      return [row.exceptionNo, row.tripNumber, row.type, row.emsTicketNumber, row.description]
        .join(" ")
        .toLowerCase()
        .includes(q);
    });
  }, [exceptions, search, statusFilter]);

  const handleCreateTicket = async (row) => {
    setBusyId(row.id);
    try {
      const res = await driverAppService.createTicket(row.id, row.description);
      const updated = res?.data;
      if (updated?.ticketIntegrationStatus === "Disabled" && updated?.ticketIntegrationMessage) {
        logisticsToast.warning(updated.ticketIntegrationMessage);
      } else {
        const createdNo = updated?.emsTicketNumber || "EMS Ticket";
        logisticsToast.success(`Created ${createdNo} for ${row.exceptionNo}.`);
      }
      await loadData();
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "EMS ticket adapter failed."));
    } finally {
      setBusyId(null);
    }
  };

  const handleLinkTicketSubmit = async (e) => {
    e.preventDefault();
    if (!linkTarget || !selectedTicketNo) return;
    setBusyId(linkTarget.id);
    try {
      await driverAppService.linkTicket(linkTarget.id, selectedTicketNo);
      logisticsToast.success(`Linked ${selectedTicketNo} to ${linkTarget.exceptionNo}.`);
      setLinkTarget(null);
      await loadData();
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Failed to link EMS ticket."));
    } finally {
      setBusyId(null);
    }
  };

  const columns = [
    {
      key: "exceptionNo",
      label: "Exception no.",
      sortable: true,
      render: (r) => (
        <div>
          <strong>{r.exceptionNo}</strong>
          <div className="log-muted" style={{ fontSize: "11px" }}>
            {r.reportedAt}
          </div>
        </div>
      ),
    },
    {
      key: "tripNumber",
      label: "Trip",
      sortable: true,
      render: (r) => (
        <div>
          <div style={{ fontWeight: 600 }}>{r.tripNumber}</div>
          <div className="log-muted" style={{ fontSize: "11.5px" }}>
            {r.description}
          </div>
        </div>
      ),
    },
    {
      key: "type",
      label: "Type",
      sortable: true,
      render: (r) => (
        <StatusPill
          status={r.severity === "CRITICAL" ? "CRITICAL" : "WARNING"}
          label={r.type.replace("_", " ")}
          size="sm"
          dot={false}
        />
      ),
    },
    {
      key: "emsTicketNumber",
      label: "EMS ticket",
      sortable: true,
      render: (r) =>
        r.emsTicketNumber ? (
          <StatusPill status="ACTIVE" tone="accent" label={r.emsTicketNumber} size="sm" dot={false} />
        ) : (
          <span className="log-muted">—</span>
        ),
    },
    {
      key: "status",
      label: "Status",
      sortable: true,
      render: (r) => (
        <StatusPill
          status={r.status === "LINKED" ? "VERIFIED" : "PENDING"}
          tone={r.status === "LINKED" ? "ok" : "warn"}
          label={r.status === "LINKED" ? "Linked" : "Open"}
          size="sm"
        />
      ),
    },
    ...(perms.canAdd || perms.canEdit
      ? [
          {
            key: "actions",
            label: "Actions",
            render: (r) =>
              r.status === "OPEN" ? (
                <div style={{ display: "flex", gap: "6px", flexWrap: "nowrap" }}>
                  {perms.canAdd && (
                    <button
                      type="button"
                      className="log-btn log-btn-primary log-btn-sm"
                      disabled={busyId === r.id}
                      onClick={() => handleCreateTicket(r)}
                    >
                      <FaPlusCircle aria-hidden="true" /> Create ticket
                    </button>
                  )}
                  {(perms.canEdit || perms.canAdd) && (
                    <button
                      type="button"
                      className="log-btn log-btn-sm"
                      disabled={busyId === r.id}
                      onClick={() => {
                        const defaultTicket = availableTickets[0]?.ticketNo || "";
                        setLinkTarget(r);
                        setInitialTicketNo(defaultTicket);
                        setSelectedTicketNo(defaultTicket);
                      }}
                    >
                      <FaLink aria-hidden="true" /> Link
                    </button>
                  )}
                </div>
              ) : (
                <span className="log-muted" style={{ fontSize: "12px" }}>Resolved / Linked</span>
              ),
          },
        ]
      : []),
  ];

  return (
    <AppShell>
      <LogisticsModuleHeader
        showHeader={false}
        moduleId={1008}
        moduleName="Driver Mobile App"
        defaultCategory="Tracking & Mobile"
        description="Track field delivery exceptions and escalate or link EMS support tickets through the integration adapter."
        icon={FaMobileAlt}
        badge={
          isMockData ? (
            <StatusPill status="OPEN" tone="accent" label="EMS Adapter Mock Active" size="sm" />
          ) : null
        }
      />

      <StepFlow flowId="driverApp" currentStepKey="ems-tickets" />

      {loadError && exceptions.length === 0 ? (
        <section className="log-card log-empty" role="alert">
          <div className="log-empty-icon" aria-hidden="true">
            <FaExclamationTriangle />
          </div>
          <h2 className="log-empty-title">Unable to load Exceptions</h2>
          <p className="log-empty-msg">{loadError}</p>
          <button type="button" className="log-btn log-btn-primary" onClick={loadData}>
            <FaRedo /> Retry
          </button>
        </section>
      ) : (
        <>
          <div className="log-kpi-grid" aria-label="Exception KPIs by status and type">
            <KpiCard
              label="Open exceptions"
              value={kpis.openCount}
              hint="Awaiting EMS ticket"
              icon={FaExclamationTriangle}
              tone={kpis.openCount > 0 ? "warn" : "ok"}
              loading={loading}
              active={statusFilter === "OPEN"}
              onClick={() => setStatusFilter((p) => (p === "OPEN" ? "ALL" : "OPEN"))}
            />
            <KpiCard
              label="Linked tickets"
              value={kpis.linkedCount}
              hint="Synced via EMS adapter"
              icon={FaTicketAlt}
              tone="ok"
              loading={loading}
              active={statusFilter === "LINKED"}
              onClick={() => setStatusFilter((p) => (p === "LINKED" ? "ALL" : "LINKED"))}
            />
            <KpiCard
              label="Damage / Shortage"
              value={kpis.damageShortage}
              hint="Cargo discrepancy claims"
              icon={FaBoxOpen}
              tone="bad"
              loading={loading}
            />
            <KpiCard
              label="Delay / Temp Breach"
              value={kpis.delayTemp}
              hint="SLA & cold-chain alerts"
              icon={FaExclamationTriangle}
              tone="accent"
              loading={loading}
            />
          </div>

          <section className="log-card" aria-label="Exceptions and EMS ticket table">
            <div className="log-card-header">
              <div>
                <h2 className="log-card-title">Exceptions &amp; EMS Tickets</h2>
                <p className="log-card-subtitle">
                  Create a new EMS ticket via the adapter or link an existing ticket on Open exceptions
                </p>
              </div>
              <div style={{ display: "flex", gap: "8px", flexWrap: "wrap" }}>
                <button type="button" className="log-btn log-btn-sm" onClick={loadData} disabled={loading}>
                  <FaRedo /> Refresh
                </button>
                {(perms.canExport || perms.canDownload) && (
                  <button
                    type="button"
                    className="log-btn log-btn-sm"
                    disabled={filteredExceptions.length === 0}
                    onClick={() => exportExceptionsCsv(filteredExceptions)}
                  >
                    <FaDownload /> Export
                  </button>
                )}
              </div>
            </div>

            <DataTable
              ariaLabel="Exceptions table"
              columns={columns}
              rows={filteredExceptions}
              loading={loading}
              error={loadError}
              onRetry={loadData}
              searchValue={search}
              onSearchChange={setSearch}
              searchPlaceholder="Search exception #, trip, ticket #..."
              filters={[
                {
                  key: "status",
                  label: "Exception status",
                  value: statusFilter,
                  onChange: setStatusFilter,
                  options: [
                    { value: "ALL", label: "All Status" },
                    { value: "OPEN", label: "Open" },
                    { value: "LINKED", label: "Linked" },
                  ],
                },
              ]}
              emptyState={{
                icon: FaTicketAlt,
                title: "No exceptions logged",
                message: "Trip shortages, delays, and cold-chain excursions appear here.",
              }}
            />
          </section>
        </>
      )}

      {/* Link Existing Ticket Picker Modal */}
      <FormDrawer
        open={Boolean(linkTarget)}
        size="sm"
        busy={Boolean(busyId)}
        isDirty={Boolean(linkTarget) && selectedTicketNo !== initialTicketNo}
        title={linkTarget ? `Link EMS Ticket · ${linkTarget.exceptionNo}` : "Link EMS Ticket"}
        subtitle="Choose an existing EMS support ticket to link to this exception."
        onClose={() => setLinkTarget(null)}
        footer={
          <>
            <button type="button" className="log-btn" onClick={() => setLinkTarget(null)}>
              Cancel
            </button>
            <button
              type="submit"
              form="link-ems-ticket-form"
              className="log-btn log-btn-primary"
              disabled={!selectedTicketNo || Boolean(busyId)}
            >
              Confirm Link
            </button>
          </>
        }
      >
        <form id="link-ems-ticket-form" onSubmit={handleLinkTicketSubmit} style={{ display: "flex", flexDirection: "column", gap: "12px" }}>
          <label className="log-field">
            <span className="log-field-label">Existing EMS Ticket</span>
            <select
              className="log-select"
              value={selectedTicketNo}
              onChange={(e) => setSelectedTicketNo(e.target.value)}
            >
              {availableTickets.map((t) => (
                <option key={t.ticketNo} value={t.ticketNo}>
                  {t.ticketNo} — {t.subject} ({t.priority})
                </option>
              ))}
            </select>
          </label>
        </form>
      </FormDrawer>
    </AppShell>
  );
}

function EmsTicketsPage() {
  return (
    <ErrorBoundary moduleName="Driver Mobile App">
      <EmsTicketsView />
    </ErrorBoundary>
  );
}

export default EmsTicketsPage;

