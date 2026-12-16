import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import {
  FaDownload,
  FaExclamationTriangle,
  FaEye,
  FaFileContract,
  FaFilePdf,
  FaPlus,
  FaRedo,
} from "react-icons/fa";
import {
  AppShell,
  DataTable,
  EmptyState,
  ErrorBoundary,
  FormDrawer,
  KpiCard,
  LogisticsModuleHeader,
  SplitLayout,
  StatusPill,
  StepFlow,
  Toast,
  logisticsToast,
} from "../../Logistics/components/shared";
import { getLogisticsErrorMessage } from "../../Logistics/services/logisticsHttp";
import useLogisticsPermissions from "../../Logistics/hooks/useLogisticsPermissions";
import bookingService from "../../services/logistics/bookingService";
import consignmentService from "../../services/logistics/consignmentService";
import documentsService, { triggerPdfDownload } from "../../services/logistics/documentsService";

/**
 * Screen 2 of Booking Management Workflow (/logistics/consignments, Module #1004 / #1005).
 * Integrates:
 * - GET /api/logistics/consignments?page=1&pageSize=20&search=&status=
 * - POST /api/logistics/consignments ({ bookingId })
 * - GET /api/logistics/consignments/{id}
 * - GET /api/logistics/consignments/{id}/lr-pdf (binary PDF preview + download)
 */
function ConsignmentsView() {
  // Accept permissions granted on Booking Management (1005) or Consignments (1004)
  const bookingPerms = useLogisticsPermissions(1005, "Booking Management");
  const shipmentPerms = useLogisticsPermissions(1004, "Consignments & LR");
  const perms = useMemo(
    () => ({
      canAdd: Boolean(bookingPerms.canAdd || shipmentPerms.canAdd),
      canEdit: Boolean(bookingPerms.canEdit || shipmentPerms.canEdit),
      canExport: Boolean(bookingPerms.canExport || shipmentPerms.canExport),
      canDownload: Boolean(
        bookingPerms.canDownload ||
          shipmentPerms.canDownload ||
          bookingPerms.canView ||
          shipmentPerms.canView
      ),
    }),
    [bookingPerms, shipmentPerms]
  );

  const [searchParams, setSearchParams] = useSearchParams();
  const initialIdParam = useRef(searchParams.get("id"));

  const [consignments, setConsignments] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [bookings, setBookings] = useState([]);
  const [isMockData, setIsMockData] = useState(false);

  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState("");
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("ALL");

  const [selectedConsignment, setSelectedConsignment] = useState(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [pdfPreviewUrl, setPdfPreviewUrl] = useState("");
  const [pdfBusyId, setPdfBusyId] = useState(null);

  // Create consignment dialog ({ bookingId })
  const [createOpen, setCreateOpen] = useState(false);
  const [selectedBookingId, setSelectedBookingId] = useState("");
  const [creating, setCreating] = useState(false);

  // Clean up created object URL whenever preview unmounts or rotates
  useEffect(() => {
    return () => {
      if (pdfPreviewUrl) {
        URL.revokeObjectURL(pdfPreviewUrl);
      }
    };
  }, [pdfPreviewUrl]);

  const loadData = useCallback(
    async (targetPage = page) => {
      setLoading(true);
      setLoadError("");
      try {
        // Fetch paginated consignments and bookings list for Generate LR picker
        const [consRes, bookRes] = await Promise.all([
          consignmentService.listConsignments({
            page: targetPage,
            pageSize: 20,
            search,
            status: statusFilter,
          }),
          bookingService.listBookings({ page: 1, pageSize: 20 }),
        ]);

        const list = Array.isArray(consRes?.items) ? consRes.items : [];
        const bookingsList = Array.isArray(bookRes?.items) ? bookRes.items : [];
        setConsignments(list);
        setTotalCount(Number(consRes?.totalCount ?? list.length));
        setBookings(bookingsList);
        setIsMockData(Boolean(consRes?.isMockData));

        if (bookingsList[0]?.id) {
          setSelectedBookingId((prev) => prev || String(bookingsList[0].id));
        }

        // Preserve selection or select ID from ?id= query string
        setSelectedConsignment((prev) => {
          const targetId = prev?.id || initialIdParam.current;
          if (targetId) {
            const matched = list.find((c) => Number(c.id) === Number(targetId));
            if (matched) return matched;
          }
          return list[0] || null;
        });
      } catch (err) {
        const msg = getLogisticsErrorMessage(err, "Failed to load consignments.");
        setLoadError(msg);
        logisticsToast.error(msg);
      } finally {
        setLoading(false);
      }
    },
    [page, search, statusFilter]
  );

  useEffect(() => {
    loadData(page);
  }, [loadData, page]);

  /**
   * Hydrates fresh server detail via GET /api/logistics/consignments/{id} on row selection.
   */
  const handleSelectConsignment = async (row) => {
    setSelectedConsignment(row);
    setPdfPreviewUrl((prev) => {
      if (prev) URL.revokeObjectURL(prev);
      return "";
    });
    if (row?.id) {
      setSearchParams({ id: String(row.id) }, { replace: true });
    }
    setDetailLoading(true);
    try {
      const res = await consignmentService.getConsignmentById(row.id);
      if (res?.item) {
        setSelectedConsignment(res.item);
      }
    } catch {
      // Keep list row snapshot if single-record refresh fails gracefully
    } finally {
      setDetailLoading(false);
    }
  };

  /**
   * Generates a consignment via POST /api/logistics/consignments ({ bookingId }).
   */
  const handleCreateConsignment = async (e) => {
    e.preventDefault();
    if (!selectedBookingId) {
      logisticsToast.error("Select a booking to create a consignment.");
      return;
    }
    const bookingPreview = bookings.find(
      (b) => Number(b.id) === Number(selectedBookingId)
    );
    setCreating(true);
    try {
      const res = await consignmentService.createConsignment(
        Number(selectedBookingId),
        bookingPreview
      );
      const created = res?.item;
      logisticsToast.success(
        `Consignment ${created?.lrNumber || ""} generated for Booking #${selectedBookingId}.`
      );
      setCreateOpen(false);
      await loadData(1);
      if (created) {
        await handleSelectConsignment(created);
      }
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Failed to generate consignment."));
    } finally {
      setCreating(false);
    }
  };

  /**
   * Fetches LR PDF via GET /api/logistics/consignments/{id}/lr-pdf (or /documents/lr/{consignmentId})
   * for inline iframe preview or file download.
   */
  const handleLrPdf = async (consignment, mode = "preview", source = "consignments") => {
    if (!consignment?.id) return;
    setPdfBusyId(consignment.id);
    try {
      const res =
        source === "documents"
          ? await documentsService.fetchLrDocumentPdf(consignment.id, consignment)
          : await consignmentService.fetchLrPdf(consignment);
      if (mode === "download") {
        triggerPdfDownload(res.blob, res.filename);
        logisticsToast.success(`Downloaded ${res.filename}.`);
      } else {
        const nextUrl = URL.createObjectURL(res.blob);
        setPdfPreviewUrl((prev) => {
          if (prev) URL.revokeObjectURL(prev);
          return nextUrl;
        });
        setSelectedConsignment(consignment);
        logisticsToast.info(`Loaded LR PDF preview (${res.filename}).`);
      }
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Failed to fetch LR PDF."));
    } finally {
      setPdfBusyId(null);
    }
  };

  const kpis = useMemo(
    () => ({
      total: totalCount || consignments.length,
      assigned: consignments.filter((c) => String(c.status).toUpperCase() === "ASSIGNED").length,
      pdfReady: consignments.filter(
        (c) => String(c.pdfGenerationStatus).toUpperCase() === "GENERATED"
      ).length,
      freightTotal: consignments.reduce((s, c) => s + Number(c.freightAmount || 0), 0),
    }),
    [consignments, totalCount]
  );

  const columns = [
    {
      key: "lrNumber",
      label: "LR # / Booking",
      sortable: true,
      render: (r) => (
        <div>
          <strong>{r.lrNumber}</strong>
          <div className="log-muted" style={{ fontSize: "11.5px" }}>
            Booking #{r.bookingId}
          </div>
        </div>
      ),
    },
    {
      key: "consignorNameSnapshot",
      label: "Consignor & Consignee",
      sortable: true,
      render: (r) => (
        <div>
          <div style={{ fontWeight: 600 }}>{r.consignorNameSnapshot}</div>
          <div className="log-muted" style={{ fontSize: "11.5px" }}>
            → {r.consigneeLocationSnapshot}
          </div>
        </div>
      ),
    },
    {
      key: "originCitySnapshot",
      label: "Corridor",
      render: (r) => `${r.originCitySnapshot} → ${r.destinationCitySnapshot}`,
    },
    {
      key: "totalWeightKg",
      label: "Cargo / Freight",
      sortable: true,
      render: (r) => (
        <div>
          <strong>
            {r.currencyCode} {Number(r.freightAmount || 0).toLocaleString()}
          </strong>
          <div className="log-muted" style={{ fontSize: "11.5px" }}>
            {r.totalWeightKg} kg · {r.totalPackages} pkgs
          </div>
        </div>
      ),
    },
    {
      key: "status",
      label: "Status & PDF",
      render: (r) => (
        <div style={{ display: "flex", gap: "4px", flexWrap: "wrap" }}>
          <StatusPill status={r.status} size="sm" />
          <StatusPill
            status={r.pdfGenerationStatus}
            label={`PDF: ${r.pdfGenerationStatus}`}
            size="sm"
            dot={false}
          />
        </div>
      ),
    },
    {
      key: "actions",
      label: "Actions",
      render: (r) => (
        <div
          style={{ display: "flex", gap: "6px", flexWrap: "nowrap" }}
          onClick={(e) => e.stopPropagation()}
        >
          <button
            type="button"
            className="log-btn log-btn-sm"
            disabled={pdfBusyId === r.id}
            onClick={() => handleLrPdf(r, "preview")}
            aria-label={`Preview LR PDF for ${r.lrNumber}`}
          >
            <FaEye /> Preview PDF
          </button>
          {perms.canDownload && (
            <button
              type="button"
              className="log-btn log-btn-primary log-btn-sm"
              disabled={pdfBusyId === r.id}
              onClick={() => handleLrPdf(r, "download")}
              aria-label={`Download LR PDF for ${r.lrNumber}`}
            >
              <FaDownload /> PDF
            </button>
          )}
        </div>
      ),
    },
  ];

  return (
    <AppShell>
      <LogisticsModuleHeader
        showHeader={false}
        moduleId={1004}
        moduleName="Consignments & LR"
        defaultCategory="Booking & Dispatch"
        description="Generate Lorry Receipts (LR) from bookings and preview or download signed PDF documents."
        icon={FaFileContract}
        badge={
          isMockData ? (
            <StatusPill status="OPEN" tone="accent" label="Mock Fallback Active" size="sm" />
          ) : null
        }
        actions={
          <>
            <button type="button" className="log-btn" onClick={() => loadData(page)} disabled={loading}>
              <FaRedo /> Refresh
            </button>
            {perms.canAdd && (
              <button
                type="button"
                className="log-btn log-btn-primary"
                onClick={() => setCreateOpen(true)}
              >
                <FaPlus /> Generate Consignment (LR)
              </button>
            )}
          </>
        }
        banner={
          isMockData ? (
            <Toast
              variant="accent"
              title="Consignments API Fallback Active"
              message="Using local seed LR data (/api/logistics/consignments* unreachable)."
            />
          ) : null
        }
      />

      <StepFlow flowId="booking" currentStepKey="consignment" />

      <div className="log-page-actions" style={{ justifyContent: "flex-end", marginBottom: "12px" }}>
        <button type="button" className="log-btn" onClick={() => loadData(page)} disabled={loading}>
          <FaRedo /> Refresh
        </button>
        {perms.canAdd && (
          <button type="button" className="log-btn log-btn-primary" onClick={() => setCreateOpen(true)}>
            <FaPlus /> Generate Consignment (LR)
          </button>
        )}
      </div>

      {loadError && consignments.length === 0 ? (
        <section className="log-card log-empty" role="alert">
          <div className="log-empty-icon" aria-hidden="true">
            <FaExclamationTriangle />
          </div>
          <h2 className="log-empty-title">Unable to load Consignments</h2>
          <p className="log-empty-msg">{loadError}</p>
          <button type="button" className="log-btn log-btn-primary" onClick={() => loadData(page)}>
            <FaRedo /> Retry
          </button>
        </section>
      ) : (
        <>
          <div className="log-kpi-grid" aria-label="Consignment metrics">
            <KpiCard
              label="Total Consignments"
              value={kpis.total}
              hint="Active LR numbers"
              icon={FaFileContract}
              tone="accent"
              loading={loading}
            />
            <KpiCard
              label="Assigned LRs"
              value={kpis.assigned}
              hint="Linked to bookings"
              icon={FaFileContract}
              tone="accent"
              loading={loading}
            />
            <KpiCard
              label="PDFs Generated"
              value={kpis.pdfReady}
              hint="Cached printable LRs"
              icon={FaFilePdf}
              tone="ok"
              loading={loading}
            />
            <KpiCard
              label="Consigned Freight"
              value={`INR ${Number(kpis.freightTotal || 0).toLocaleString()}`}
              hint="Page total freight value"
              icon={FaFileContract}
              tone="ok"
              loading={loading}
            />
          </div>

          <SplitLayout
            left={
              <section className="log-card" aria-label="Consignments list">
                <div className="log-card-header">
                  <div>
                    <h2 className="log-card-title">Consignments &amp; LR Registry</h2>
                    <p className="log-card-subtitle">
                      Select any row to fetch GET /api/logistics/consignments/{"{id}"} details or load its PDF
                    </p>
                  </div>
                </div>

                <DataTable
                  ariaLabel="Consignments table"
                  columns={columns}
                  rows={consignments}
                  loading={loading}
                  error={loadError}
                  onRetry={() => loadData(page)}
                  selectedRowKey={selectedConsignment?.id ?? null}
                  onRowClick={handleSelectConsignment}
                  searchValue={search}
                  onSearchChange={setSearch}
                  searchPlaceholder="Search LR #, consignor, city..."
                  filters={[
                    {
                      key: "status",
                      label: "Consignment status",
                      value: statusFilter,
                      onChange: setStatusFilter,
                      options: [
                        { value: "ALL", label: "All Status" },
                        { value: "Assigned", label: "Assigned" },
                        { value: "InTransit", label: "In Transit" },
                        { value: "Delivered", label: "Delivered" },
                      ],
                    },
                  ]}
                  emptyState={{
                    icon: FaFileContract,
                    title: "No consignments found",
                    message: "Create a consignment from an existing booking via Generate Consignment (LR).",
                    actionLabel: perms.canAdd ? "Generate LR" : "Retry",
                    onAction: () => (perms.canAdd ? setCreateOpen(true) : loadData(page)),
                  }}
                />

                <div
                  className="log-muted"
                  style={{
                    display: "flex",
                    justifyContent: "space-between",
                    alignItems: "center",
                    marginTop: "10px",
                    fontSize: "12px",
                  }}
                >
                  <span>
                    Page {page} · {totalCount} server record(s)
                  </span>
                  <div style={{ display: "flex", gap: "6px" }}>
                    <button
                      type="button"
                      className="log-btn log-btn-sm"
                      disabled={loading || page <= 1}
                      onClick={() => setPage((p) => Math.max(1, p - 1))}
                    >
                      Prev
                    </button>
                    <button
                      type="button"
                      className="log-btn log-btn-sm"
                      disabled={loading || consignments.length < 20}
                      onClick={() => setPage((p) => p + 1)}
                    >
                      Next
                    </button>
                  </div>
                </div>
              </section>
            }
            right={
              <section className="log-card" aria-label="LR document and PDF preview">
                <div className="log-card-header">
                  <div>
                    <h2 className="log-card-title">
                      {selectedConsignment ? selectedConsignment.lrNumber : "Lorry Receipt Preview"}
                    </h2>
                    <p className="log-card-subtitle">
                      {detailLoading
                        ? "Loading consignment details..."
                        : selectedConsignment
                          ? `Booking #${selectedConsignment.bookingId} · PDF Status: ${selectedConsignment.pdfGenerationStatus}`
                          : "Choose a consignment from the table"}
                    </p>
                  </div>
                  {selectedConsignment && (
                    <div style={{ display: "flex", gap: "6px", flexWrap: "wrap" }}>
                      <button
                        type="button"
                        className="log-btn log-btn-sm"
                        disabled={pdfBusyId === selectedConsignment.id}
                        onClick={() => handleLrPdf(selectedConsignment, "preview", "consignments")}
                      >
                        <FaFilePdf /> {pdfBusyId === selectedConsignment.id ? "Loading..." : "Load PDF"}
                      </button>
                      <button
                        type="button"
                        className="log-btn log-btn-sm"
                        disabled={pdfBusyId === selectedConsignment.id}
                        onClick={() => handleLrPdf(selectedConsignment, "preview", "documents")}
                        title="Stream via GET /api/logistics/documents/lr/{consignmentId}"
                      >
                        <FaEye /> Docs LR PDF
                      </button>
                      {perms.canDownload && (
                        <button
                          type="button"
                          className="log-btn log-btn-primary log-btn-sm"
                          disabled={pdfBusyId === selectedConsignment.id}
                          onClick={() => handleLrPdf(selectedConsignment, "download", "documents")}
                        >
                          <FaDownload /> Download
                        </button>
                      )}
                    </div>
                  )}
                </div>

                {selectedConsignment ? (
                  <div className="log-pdf-sheet">
                    <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                      <strong>LORRY RECEIPT / CONSIGNMENT NOTE</strong>
                      <StatusPill status={selectedConsignment.status} size="sm" />
                    </div>

                    <div className="log-grid-2">
                      <div>
                        <span className="log-field-label">Consignor</span>
                        <div style={{ fontWeight: 600, fontSize: "13px" }}>
                          {selectedConsignment.consignorNameSnapshot}
                        </div>
                      </div>
                      <div>
                        <span className="log-field-label">Consignee Location</span>
                        <div style={{ fontWeight: 600, fontSize: "13px" }}>
                          {selectedConsignment.consigneeLocationSnapshot}
                        </div>
                      </div>
                    </div>

                    <div className="log-grid-2">
                      <div>
                        <span className="log-field-label">Route Corridor</span>
                        <div style={{ fontSize: "13px" }}>
                          {selectedConsignment.originCitySnapshot} → {selectedConsignment.destinationCitySnapshot}
                        </div>
                      </div>
                      <div>
                        <span className="log-field-label">Goods &amp; Freight</span>
                        <div style={{ fontSize: "13px", fontWeight: 700 }}>
                          {selectedConsignment.totalWeightKg} kg · {selectedConsignment.totalPackages} pkgs ·{" "}
                          {selectedConsignment.currencyCode}{" "}
                          {Number(selectedConsignment.freightAmount || 0).toLocaleString()}
                        </div>
                      </div>
                    </div>

                    {pdfPreviewUrl ? (
                      <iframe
                        title={`${selectedConsignment.lrNumber} PDF Preview`}
                        src={pdfPreviewUrl}
                        style={{
                          width: "100%",
                          height: "360px",
                          border: "1px solid var(--log-border)",
                          borderRadius: "var(--log-radius-sm)",
                          background: "var(--log-card)",
                        }}
                      />
                    ) : (
                      <EmptyState
                        variant="compact"
                        icon={FaFilePdf}
                        title="Binary LR PDF ready"
                        message="Click Load PDF to stream GET /api/logistics/consignments/{id}/lr-pdf inline."
                        actionLabel="Load LR PDF Preview"
                        onAction={() => handleLrPdf(selectedConsignment, "preview")}
                      />
                    )}
                  </div>
                ) : (
                  <EmptyState
                    variant="compact"
                    icon={FaFileContract}
                    title="No consignment selected"
                    message="Select a consignment row on the left to inspect snapshot details and PDF."
                  />
                )}
              </section>
            }
          />
        </>
      )}

      {/* Create Consignment Drawer */}
      <FormDrawer
        open={createOpen}
        size="sm"
        busy={creating}
        title="Generate Consignment (LR)"
        subtitle="Calls POST /api/logistics/consignments with { bookingId }."
        onClose={() => setCreateOpen(false)}
        footer={
          <>
            <button type="button" className="log-btn" onClick={() => setCreateOpen(false)} disabled={creating}>
              Cancel
            </button>
            <button
              type="submit"
              form="create-consignment-form"
              className="log-btn log-btn-primary"
              disabled={creating || !selectedBookingId}
            >
              {creating ? "Generating..." : "Create Consignment"}
            </button>
          </>
        }
      >
        <form id="create-consignment-form" onSubmit={handleCreateConsignment} style={{ display: "flex", flexDirection: "column", gap: "12px" }}>
          <label className="log-field">
            <span className="log-field-label">Select Booking</span>
            <select
              className="log-select"
              value={selectedBookingId}
              onChange={(e) => setSelectedBookingId(e.target.value)}
            >
              {bookings.map((b) => (
                <option key={b.id} value={b.id}>
                  #{b.id} · {b.bookingNumber} — {b.customerName} ({b.status})
                </option>
              ))}
            </select>
          </label>
          <div className="log-muted" style={{ fontSize: "12px" }}>
            Payload sent: <code>{JSON.stringify({ bookingId: Number(selectedBookingId || 0) })}</code>
          </div>
        </form>
      </FormDrawer>
    </AppShell>
  );
}

function ConsignmentsPage() {
  return (
    <ErrorBoundary moduleName="Consignments & LR">
      <ConsignmentsView />
    </ErrorBoundary>
  );
}

export default ConsignmentsPage;
