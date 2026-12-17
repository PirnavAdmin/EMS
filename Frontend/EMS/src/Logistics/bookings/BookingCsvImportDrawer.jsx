import React, { useCallback, useEffect, useMemo, useState } from "react";
import { FaCheckCircle, FaDownload, FaExclamationTriangle, FaFileImport, FaHistory, FaRedo } from "react-icons/fa";
import {
  DataTable,
  FileUploader,
  FormDrawer,
  KpiCard,
  ProgressBar,
  StatusPill,
  Stepper,
  Toast,
  logisticsToast,
} from "../components/shared";
import bookingService, { parseCsvText } from "../../services/logistics/bookingService";
import { getLogisticsErrorMessage } from "../services/logisticsHttp";
import {
  downloadTextFile,
  exportImportErrorsToCsv,
  formatCurrency,
} from "./bookingUtils";

const IMPORT_STEPS = [
  { key: "upload", label: "Upload CSV", description: "Select or test sample CSV" },
  { key: "validate", label: "Validate & Errors", description: "Inspect row errors & RateCard quotes" },
  { key: "summary", label: "Import Summary", description: "Review created bookings" },
];

/**
 * 3-step CSV Bulk Import drawer with row-level error table and RateCard preview.
 */
function BookingCsvImportDrawer({ open, perms, onClose, onImported }) {
  // Active tab inside drawer: "upload" (CSV validator wizard) or "batches" (GET /api/logistics/bookings/bulk-import/batches)
  const [drawerTab, setDrawerTab] = useState("upload");
  const [step, setStep] = useState("upload");
  const [selectedFile, setSelectedFile] = useState(null);
  const [fileSourceLabel, setFileSourceLabel] = useState("");
  const [validating, setValidating] = useState(false);
  const [importing, setImporting] = useState(false);
  const [validationResult, setValidationResult] = useState(null);
  const [importResult, setImportResult] = useState(null);
  const [previewMode, setPreviewMode] = useState("errors");
  const [errorSearch, setErrorSearch] = useState("");
  const [bannerError, setBannerError] = useState("");

  // Server-backed Bulk Import Batches history state
  const [batches, setBatches] = useState([]);
  const [batchesTotalCount, setBatchesTotalCount] = useState(0);
  const [batchPage, setBatchPage] = useState(1);
  const [batchesLoading, setBatchesLoading] = useState(false);
  const [batchesError, setBatchesError] = useState("");
  const [selectedBatch, setSelectedBatch] = useState(null);

  const loadBatches = useCallback(async (targetPage = batchPage) => {
    setBatchesLoading(true);
    setBatchesError("");
    try {
      // Fetches paginated batches from GET /api/logistics/bookings/bulk-import/batches
      const res = await bookingService.getBulkImportBatches({
        page: targetPage,
        pageSize: 20,
      });
      setBatches(Array.isArray(res?.items) ? res.items : []);
      setBatchesTotalCount(Number(res?.totalCount ?? 0));
      if (res?.page != null) {
        setBatchPage(Math.max(1, Number(res.page)));
      }
    } catch (err) {
      setBatchesError(getLogisticsErrorMessage(err, "Failed to load bulk import batches."));
    } finally {
      setBatchesLoading(false);
    }
  }, [batchPage]);

  useEffect(() => {
    if (open && drawerTab === "batches") {
      loadBatches(batchPage);
    }
  }, [batchPage, drawerTab, loadBatches, open]);

  const canImport = Boolean(perms?.canAdd || perms?.canUpload);

  const runCsvValidation = async (csvText, sourceName) => {
    setBannerError("");
    const parsed = parseCsvText(csvText);
    if (parsed.rows.length === 0) {
      setBannerError("The CSV file contains no data rows.");
      return;
    }

    setValidating(true);
    try {
      const result = await bookingService.validateCsvImport(parsed.rows);
      setValidationResult(result);
      setFileSourceLabel(sourceName);
      setPreviewMode(result.errors.length > 0 ? "errors" : "valid");
      setStep("validate");
    } catch (err) {
      const msg = getLogisticsErrorMessage(err, "Failed to validate CSV rows.");
      setBannerError(msg);
      logisticsToast.error(msg);
    } finally {
      setValidating(false);
    }
  };

  const handleFilePicked = async (files) => {
    const file = files?.[0];
    if (!file) return;
    setSelectedFile(file);
    try {
      const text = await file.text();
      await runCsvValidation(text, file.name);
    } catch {
      setBannerError("Unable to read the selected CSV file.");
    }
  };

  const handleLoadSampleWithErrors = async () => {
    const sampleCsv = bookingService.getSampleCsvWithErrorsContent();
    setSelectedFile(null);
    await runCsvValidation(sampleCsv, "sample-bookings-with-errors.csv");
  };

  const handleCommitImport = async () => {
    if (!validationResult?.validBookingsPreview?.length) return;
    setImporting(true);
    setBannerError("");
    try {
      const res = await bookingService.importValidatedBookings(
        validationResult.validBookingsPreview,
        {
          file: selectedFile,
          fileName: fileSourceLabel,
        }
      );
      setImportResult(res);
      setStep("summary");
      logisticsToast.success(`Imported ${res.importedCount} booking(s).`);
      await onImported?.();
    } catch (err) {
      const msg = getLogisticsErrorMessage(err, "Bulk import failed.");
      setBannerError(msg);
      logisticsToast.error(msg);
    } finally {
      setImporting(false);
    }
  };

  const filteredErrors = useMemo(() => {
    const list = validationResult?.errors || [];
    const q = errorSearch.trim().toLowerCase();
    if (!q) return list;
    return list.filter((err) =>
      `${err.rowNumber} ${err.bookingRef} ${err.field} ${err.value} ${err.message}`
        .toLowerCase()
        .includes(q)
    );
  }, [errorSearch, validationResult?.errors]);

  const errorColumns = [
    { key: "rowNumber", label: "Row #", sortable: true, width: "80px", render: (r) => <strong>#{r.rowNumber}</strong> },
    { key: "bookingRef", label: "Booking Ref", sortable: true },
    { key: "field", label: "Column / Field", sortable: true, render: (r) => <code>{r.field}</code> },
    { key: "value", label: "Raw Value", render: (r) => r.value || <span className="log-muted">(empty)</span> },
    { key: "severity", label: "Severity", render: (r) => <StatusPill status={r.severity} size="sm" /> },
    { key: "message", label: "Validation Error" },
  ];

  const validPreviewColumns = [
    { key: "bookingRef", label: "Booking Ref", sortable: true, render: (r) => <strong>{r.bookingRef}</strong> },
    { key: "customerName", label: "Customer", sortable: true },
    { key: "routeName", label: "Route", sortable: true },
    { key: "totalQuantity", label: "Qty", sortable: true },
    { key: "totalWeightKg", label: "Weight (KG)", sortable: true },
    { key: "rateCardCode", label: "Matched RateCard", render: (r) => <StatusPill status="ACTIVE" tone="accent" label={r.rateCardCode} size="sm" /> },
    {
      key: "freightAmount",
      label: "Auto Freight",
      sortable: true,
      render: (r) => <strong>{formatCurrency(r.freightAmount, r.currency)}</strong>,
    },
  ];

  const stepperItems = IMPORT_STEPS.map((s) => ({
    ...s,
    status:
      s.key === step
        ? "current"
        : (step === "validate" && s.key === "upload") || step === "summary"
          ? "completed"
          : "pending",
  }));

  return (
    <FormDrawer
      open={open}
      size="xl"
      busy={validating || importing}
      title="Bulk Import Bookings"
      subtitle="Upload CSV shipments, track validation progress, inspect row errors, and auto-calculate freight from RateCards."
      onClose={onClose}
      footer={
        <>
          <button type="button" className="log-btn" onClick={onClose} disabled={validating || importing}>
            {step === "summary" ? "Close" : "Cancel"}
          </button>

          {step === "validate" && (
            <>
              <button
                type="button"
                className="log-btn"
                onClick={() => setStep("upload")}
                disabled={importing}
              >
                Upload Different CSV
              </button>
              {canImport && (
                <button
                  type="button"
                  className="log-btn log-btn-primary"
                  disabled={importing || !(validationResult?.validBookingCount > 0)}
                  onClick={handleCommitImport}
                >
                  <FaFileImport />
                  {importing
                    ? "Importing..."
                    : `Import ${validationResult?.validBookingCount || 0} Valid Booking(s)`}
                </button>
              )}
            </>
          )}
        </>
      }
    >
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", flexWrap: "wrap", gap: "10px" }}>
        <div className="log-chip-group" role="tablist" aria-label="Bulk import drawer views">
          <button
            type="button"
            role="tab"
            aria-selected={drawerTab === "upload"}
            className={`log-chip ${drawerTab === "upload" ? "is-active" : ""}`}
            onClick={() => setDrawerTab("upload")}
          >
            CSV Upload &amp; Validation
          </button>
          <button
            type="button"
            role="tab"
            aria-selected={drawerTab === "batches"}
            className={`log-chip ${drawerTab === "batches" ? "is-active" : ""}`}
            onClick={() => setDrawerTab("batches")}
          >
            Import Batches ({batchesTotalCount})
          </button>
        </div>
        {drawerTab === "batches" && (
          <button
            type="button"
            className="log-btn log-btn-sm"
            disabled={batchesLoading}
            onClick={() => loadBatches(batchPage)}
          >
            <FaRedo aria-hidden="true" /> Refresh Batches
          </button>
        )}
      </div>

      {drawerTab === "batches" ? (
        <div style={{ display: "flex", flexDirection: "column", gap: "12px" }}>
          <DataTable
            ariaLabel="Bulk import batches history"
            loading={batchesLoading}
            error={batchesError}
            onRetry={() => loadBatches(batchPage)}
            rows={batches}
            onRowClick={async (row) => {
              setSelectedBatch(row);
              try {
                // Fetch full batch status & rowErrors via GET /api/logistics/bookings/bulk-import/batches/{batchId}
                const detail = await bookingService.getBulkImportBatchById(row.id);
                if (detail?.id) setSelectedBatch(detail);
              } catch {
                // Keep summary row if detail fetch fails
              }
            }}
            columns={[
              {
                key: "clientBatchId",
                label: "Batch / File",
                render: (b) => (
                  <div>
                    <strong>{b.originalFileName || b.clientBatchId || `Batch #${b.id}`}</strong>
                    <div className="log-muted" style={{ fontSize: "11.5px" }}>
                      {b.clientBatchId}
                    </div>
                  </div>
                ),
              },
              {
                key: "status",
                label: "Status",
                render: (b) => <StatusPill status={b.status || "Completed"} size="sm" />,
              },
              {
                key: "totalRows",
                label: "Success / Failed / Total",
                render: (b) =>
                  `${b.successCount ?? 0} ok · ${b.failureCount ?? 0} err / ${b.totalRows ?? 0}`,
              },
              {
                key: "createdAtUtc",
                label: "Created At",
                render: (b) => String(b.createdAtUtc || b.createdAt || "—").slice(0, 19).replace("T", " "),
              },
            ]}
            emptyState={{
              icon: FaHistory,
              title: "No bulk import batches recorded",
              message: "Completed CSV bulk-import runs from GET /api/logistics/bookings/bulk-import/batches will appear here.",
            }}
          />
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", fontSize: "12px" }} className="log-muted">
            <span>
              Page {batchPage} · {batchesTotalCount} total batch(es)
            </span>
            <div style={{ display: "flex", gap: "6px" }}>
              <button
                type="button"
                className="log-btn log-btn-sm"
                disabled={batchesLoading || batchPage <= 1}
                onClick={() => setBatchPage((p) => Math.max(1, p - 1))}
              >
                Prev
              </button>
              <button
                type="button"
                className="log-btn log-btn-sm"
                disabled={batchesLoading || batches.length < 20}
                onClick={() => setBatchPage((p) => p + 1)}
              >
                Next
              </button>
            </div>
          </div>
          {selectedBatch && (
            <div className="log-section-box" aria-live="polite">
              <div className="log-section-title">
                <span>
                  Batch #{selectedBatch.id} · {selectedBatch.clientBatchId}
                </span>
                <button
                  type="button"
                  className="log-btn log-btn-sm"
                  onClick={() => setSelectedBatch(null)}
                >
                  Dismiss
                </button>
              </div>
              <div className="log-muted" style={{ fontSize: "12.5px" }}>
                File: <strong>{selectedBatch.originalFileName}</strong> · Status:{" "}
                <strong>{selectedBatch.status}</strong> · Success:{" "}
                <strong>{selectedBatch.successCount ?? 0}</strong> / Failed:{" "}
                <strong>{selectedBatch.failureCount ?? 0}</strong> / Total:{" "}
                <strong>{selectedBatch.totalRows ?? 0}</strong>
              </div>
              {Array.isArray(selectedBatch.rowErrors) && selectedBatch.rowErrors.length > 0 && (
                <div className="log-muted" style={{ fontSize: "12px", marginTop: "6px" }}>
                  Row errors: {selectedBatch.rowErrors.length}
                </div>
              )}
            </div>
          )}
        </div>
      ) : (
        <>
          <Stepper steps={stepperItems} activeStepKey={step} />

      <ProgressBar
        value={
          step === "summary"
            ? 100
            : step === "validate" && validationResult
              ? Math.round(
                  ((validationResult.validRowCount || 0) /
                    Math.max(1, validationResult.totalRows || 1)) *
                    100
                )
              : validating
                ? 50
                : importing
                  ? 85
                  : 0
        }
        max={100}
        label={
          step === "summary"
            ? "Import Progress"
            : step === "validate"
              ? "CSV Validation Rate"
              : "Upload Progress"
        }
        rightLabel={
          step === "summary"
            ? `${importResult?.importedCount || 0} booking(s) imported (100%)`
            : step === "validate" && validationResult
              ? `${validationResult.validRowCount} / ${validationResult.totalRows} valid row(s)`
              : validating
                ? "Validating rows..."
                : "Awaiting CSV file"
        }
        tone={
          step === "summary"
            ? "ok"
            : step === "validate" && validationResult?.errorRowCount > 0
              ? "warn"
              : "accent"
        }
      />

      {bannerError && (
        <Toast variant="bad" title="Import Error" message={bannerError} onDismiss={() => setBannerError("")} />
      )}

      {step === "upload" && (
        <div style={{ display: "flex", flexDirection: "column", gap: "14px" }}>
          <div className="log-section-box">
            <div className="log-section-title">
              <span>Step 1 · Select CSV File or Download Template</span>
              <div style={{ display: "flex", flexWrap: "wrap", gap: "8px" }}>
                <button
                  type="button"
                  className="log-btn log-btn-sm"
                  onClick={() =>
                    downloadTextFile(
                      "booking-import-template.csv",
                      bookingService.getCsvTemplateContent()
                    )
                  }
                >
                  <FaDownload /> Download CSV Template
                </button>
                <button
                  type="button"
                  className="log-btn log-btn-warn log-btn-sm"
                  disabled={validating}
                  onClick={handleLoadSampleWithErrors}
                >
                  <FaExclamationTriangle /> Test Sample CSV (with Errors)
                </button>
              </div>
            </div>

            <FileUploader
              accept=".csv,text/csv"
              file={selectedFile}
              disabled={validating}
              label={validating ? "Validating CSV rows..." : "Drop bookings CSV here or click to browse"}
              hint="Required columns: customerCode, routeCode, itemDescription, quantity, weightKg"
              onFilesSelected={handleFilePicked}
              onClear={() => setSelectedFile(null)}
            />
          </div>

          <div className="log-section-box">
            <div className="log-section-title">CSV Column Reference</div>
            <div className="log-muted" style={{ fontSize: "12.5px", lineHeight: 1.6 }}>
              <strong>Required:</strong> <code>customerCode</code> (e.g. CUST-APX),{" "}
              <code>routeCode</code> (e.g. RT-MUM-PUN), <code>itemDescription</code>,{" "}
              <code>quantity</code>, <code>weightKg</code>.
              <br />
              <strong>Optional:</strong> <code>bookingRef</code>, <code>vehicleTypeCode</code> (VT-14FT),{" "}
              <code>scheduledPickupAt</code>, <code>serviceType</code> (FTL/LTL/EXPRESS/COLD_CHAIN),{" "}
              <code>paymentMode</code> (CREDIT/PREPAID/TO_PAY), <code>itemSku</code>,{" "}
              <code>materialCategoryCode</code> (MAT-FMCG), <code>unitType</code>, <code>volumeCbm</code>.
            </div>
          </div>
          {selectedBatch && (
            <div className="log-section-box" aria-live="polite">
              <div className="log-section-title">
                <span>
                  Batch #{selectedBatch.id} · {selectedBatch.clientBatchId}
                </span>
                <button
                  type="button"
                  className="log-btn log-btn-sm"
                  onClick={() => setSelectedBatch(null)}
                >
                  Dismiss
                </button>
              </div>
              <div className="log-muted" style={{ fontSize: "12.5px" }}>
                File: <strong>{selectedBatch.originalFileName}</strong> · Status:{" "}
                <strong>{selectedBatch.status}</strong> · Success:{" "}
                <strong>{selectedBatch.successCount ?? 0}</strong> / Failed:{" "}
                <strong>{selectedBatch.failureCount ?? 0}</strong> / Total:{" "}
                <strong>{selectedBatch.totalRows ?? 0}</strong>
              </div>
              {Array.isArray(selectedBatch.rowErrors) && selectedBatch.rowErrors.length > 0 && (
                <div className="log-muted" style={{ fontSize: "12px", marginTop: "6px" }}>
                  Row errors: {selectedBatch.rowErrors.length}
                </div>
              )}
            </div>
          )}
        </div>
      )}

      {step === "validate" && validationResult && (
        <div style={{ display: "flex", flexDirection: "column", gap: "14px" }}>
          <div className="log-kpi-grid" style={{ marginBottom: 0 }}>
            <KpiCard label="Source Rows" value={validationResult.totalRows} hint={fileSourceLabel} tone="accent" />
            <KpiCard label="Valid Rows" value={validationResult.validRowCount} hint={`${validationResult.validBookingCount} booking(s)`} tone="ok" />
            <KpiCard label="Row Errors" value={validationResult.errorRowCount} hint={`${validationResult.errors.length} issue(s)`} tone={validationResult.errorRowCount > 0 ? "bad" : "ok"} />
            <KpiCard
              label="Projected Freight"
              value={formatCurrency(validationResult.projectedFreightTotal, validationResult.currency)}
              hint="Auto-calculated from RateCards"
              tone="accent"
            />
          </div>

          {validationResult.errorRowCount > 0 && (
            <Toast
              variant="warn"
              title="Some rows failed validation"
              message="Error rows will be skipped. Only validated rows are imported when you proceed."
            />
          )}

          <DataTable
            ariaLabel={previewMode === "errors" ? "CSV row validation errors" : "Valid CSV bookings preview"}
            columns={previewMode === "errors" ? errorColumns : validPreviewColumns}
            rows={previewMode === "errors" ? filteredErrors : validationResult.validBookingsPreview}
            rowKey={(row, idx) =>
              previewMode === "errors"
                ? `${row.rowNumber}-${row.field}-${idx}`
                : `${row.bookingRef}-${idx}`
            }
            searchValue={previewMode === "errors" ? errorSearch : undefined}
            onSearchChange={previewMode === "errors" ? setErrorSearch : undefined}
            searchPlaceholder="Filter row errors..."
            defaultPageSize={10}
            filters={[
              {
                key: "view",
                label: "Validation view",
                value: previewMode,
                onChange: setPreviewMode,
                options: [
                  { value: "errors", label: `Row Errors (${validationResult.errors.length})` },
                  { value: "valid", label: `Valid Bookings (${validationResult.validBookingCount})` },
                ],
              },
            ]}
            toolbarActions={
              perms?.canExport &&
              validationResult.errors.length > 0 && (
                <button
                  type="button"
                  className="log-btn log-btn-sm"
                  onClick={() =>
                    downloadTextFile(
                      "booking-import-errors.csv",
                      exportImportErrorsToCsv(validationResult.errors)
                    )
                  }
                >
                  <FaDownload /> Export Error CSV
                </button>
              )
            }
            emptyState={{
              icon: FaCheckCircle,
              title: previewMode === "errors" ? "Zero validation errors" : "No valid bookings",
              message:
                previewMode === "errors"
                  ? "Every row in the uploaded CSV passed validation."
                  : "Fix the errors in the CSV and upload again.",
            }}
          />
        </div>
      )}

      {step === "summary" && importResult && (
        <div className="log-section-box">
          <Toast
            variant="ok"
            title="CSV Bulk Import Complete"
            message={`Successfully created ${importResult.importedCount} booking(s) with RateCard freight applied.`}
          />

          <div style={{ display: "flex", flexWrap: "wrap", gap: "8px" }}>
            {(importResult.bookingNumbers || []).map((num) => (
              <StatusPill key={num} status="CONFIRMED" label={num} />
            ))}
          </div>

          {validationResult?.errorRowCount > 0 && (
            <div className="log-muted" style={{ fontSize: "13px" }}>
              {validationResult.errorRowCount} invalid row(s) were skipped.
            </div>
          )}
        </div>
      )}
        </>
      )}
    </FormDrawer>
  );
}

export default BookingCsvImportDrawer;
