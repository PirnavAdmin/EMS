import React, { useCallback, useEffect, useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import {
  FaBoxOpen,
  FaCalendarDay,
  FaCheckCircle,
  FaDownload,
  FaEdit,
  FaEye,
  FaFileContract,
  FaFileCsv,
  FaPlus,
  FaRedo,
  FaTrash,
  FaTruckLoading,
} from "react-icons/fa";
import useLogisticsPermissions from "../hooks/useLogisticsPermissions";
import {
  AppShell,
  ConfirmDialog,
  DataTable,
  ErrorBoundary,
  KpiCard,
  PageHeader,
  StatusPill,
  StepFlow,
  Toast,
  logisticsToast,
} from "../components/shared";
import {
  markWorkflowStepDone,
  readStepFlowState,
} from "../components/shared/stepFlowConfig";
import bookingService from "../../services/logistics/bookingService";
import consignmentService from "../../services/logistics/consignmentService";
import { getLogisticsErrorMessage } from "../services/logisticsHttp";
import { logisticsMockStore } from "../services/mock/logisticsMockStore";
import BookingCsvImportDrawer from "./BookingCsvImportDrawer";
import BookingDetailDrawer from "./BookingDetailDrawer";
import BookingFormDrawer from "./BookingFormDrawer";
import {
  BOOKING_STATUS_OPTIONS,
  SERVICE_TYPE_OPTIONS,
  downloadTextFile,
  exportBookingsToCsv,
  formatCurrency,
} from "./bookingUtils";

/**
 * Screen 1: Booking Management
 * - Sequential 2-step workflow (Booking -> Consignment & LR locked until saved)
 * - KPI row (Open, Today, Unassigned) + compact bookings table
 * - "New booking" drawer with RateCard live freight preview (rate x weight + GST)
 * - "Bulk import" dialog with CSV upload, progress bar, and row-error table
 */
function BookingManagementView() {
  const perms = useLogisticsPermissions(1005, "Booking Management");
  const navigate = useNavigate();

  const [bookings, setBookings] = useState([]);
  const [kpis, setKpis] = useState({
    totalBookings: 0,
    openCount: 0,
    todayCount: 0,
    unassignedCount: 0,
    pendingCount: 0,
    confirmedCount: 0,
    totalFreightValue: 0,
    currency: "INR",
  });
  const [refs, setRefs] = useState({
    customers: [],
    routes: [],
    vehicleTypes: [],
    materialCategories: [],
    rateCards: [],
    taxCharges: [],
  });
  const [isMockData, setIsMockData] = useState(false);

  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState("");
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("ALL");
  const [serviceFilter, setServiceFilter] = useState("ALL");
  const [kpiFilter, setKpiFilter] = useState("ALL");

  const [bookingFlowDone, setBookingFlowDone] = useState(() =>
    Boolean(readStepFlowState().completedSteps?.booking?.booking)
  );

  const [formOpen, setFormOpen] = useState(false);
  const [editingBooking, setEditingBooking] = useState(null);
  const [detailBooking, setDetailBooking] = useState(null);
  const [csvImportOpen, setCsvImportOpen] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState(null);
  const [actionBusy, setActionBusy] = useState(false);

  const loadData = useCallback(async () => {
    setLoading(true);
    setLoadError("");
    try {
      // Requests paginated list from GET /api/logistics/bookings?page=1&pageSize=20
      const [bookingRes, refRes] = await Promise.all([
        bookingService.listBookings({
          page: 1,
          pageSize: 20,
          status: statusFilter,
          serviceType: serviceFilter,
        }),
        bookingService.getBookingReferenceData(),
      ]);
      const nextList = Array.isArray(bookingRes?.items) ? bookingRes.items : [];
      setBookings(nextList);
      if (bookingRes?.kpis) {
        setKpis(bookingRes.kpis);
      }
      setIsMockData(Boolean(bookingRes?.isMockData || refRes?.isMockData));
      setRefs({
        customers: refRes?.customers || [],
        routes: refRes?.routes || [],
        vehicleTypes: refRes?.vehicleTypes || [],
        materialCategories: refRes?.materialCategories || [],
        rateCards: refRes?.rateCards || [],
        taxCharges: refRes?.taxCharges || [],
      });
      setDetailBooking((prev) =>
        prev ? nextList.find((b) => Number(b.id) === Number(prev.id)) || null : null
      );
    } catch (err) {
      const msg = getLogisticsErrorMessage(err, "Failed to load bookings.");
      setLoadError(msg);
      logisticsToast.error(msg);
    } finally {
      setLoading(false);
    }
  }, [serviceFilter, statusFilter]);

  useEffect(() => {
    loadData();
  }, [loadData]);

  const todayIso = useMemo(() => new Date().toISOString().slice(0, 10), []);

  const derivedKpis = useMemo(() => {
    const open = bookings.filter(
      (b) => b.status !== "CANCELLED" && b.status !== "COMPLETED"
    );
    const today = bookings.filter(
      (b) =>
        String(b.bookingDate || "").slice(0, 10) === todayIso ||
        String(b.scheduledPickupAt || "").slice(0, 10) === todayIso
    );
    const unassigned = open.filter((b) => Number(b.consignmentCount || 0) === 0);
    return {
      openCount: kpis.openCount ?? open.length,
      todayCount: kpis.todayCount ?? today.length,
      unassignedCount: kpis.unassignedCount ?? unassigned.length,
    };
  }, [bookings, kpis.openCount, kpis.todayCount, kpis.unassignedCount, todayIso]);

  const filteredBookings = useMemo(() => {
    const q = search.trim().toLowerCase();
    return bookings.filter((b) => {
      if (kpiFilter === "OPEN" && (b.status === "CANCELLED" || b.status === "COMPLETED")) {
        return false;
      }
      if (kpiFilter === "TODAY") {
        const isToday =
          String(b.bookingDate || "").slice(0, 10) === todayIso ||
          String(b.scheduledPickupAt || "").slice(0, 10) === todayIso;
        if (!isToday) return false;
      }
      if (
        kpiFilter === "UNASSIGNED" &&
        (Number(b.consignmentCount || 0) > 0 || b.status === "CANCELLED" || b.status === "COMPLETED")
      ) {
        return false;
      }

      if (!q) return true;
      const text = [
        b.bookingNumber,
        b.customerCode,
        b.customerName,
        b.routeName,
        b.originName,
        b.destinationName,
        b.vehicleTypeName,
        ...(b.items || []).map((i) => `${i.skuCode} ${i.description}`),
      ]
        .join(" ")
        .toLowerCase();
      return text.includes(q);
    });
  }, [bookings, kpiFilter, search, todayIso]);

  const handleBookingWorkflowSaved = async () => {
    markWorkflowStepDone("booking", "booking", true);
    setBookingFlowDone(true);
    await loadData();
  };

  const handleStatusTransition = async (booking, nextStatus) => {
    setActionBusy(true);
    try {
      await bookingService.updateBookingStatus(booking.id, nextStatus);
      logisticsToast.success(`Booking ${booking.bookingNumber} marked ${nextStatus.replace("_", " ")}.`);
      if (nextStatus === "CONFIRMED") {
        markWorkflowStepDone("booking", "booking", true);
        setBookingFlowDone(true);
      }
      await loadData();
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Failed to update booking status."));
    } finally {
      setActionBusy(false);
    }
  };

  const handleDeleteBooking = async () => {
    if (!deleteTarget) return;
    setActionBusy(true);
    try {
      await bookingService.deleteBooking(deleteTarget.id);
      logisticsToast.success(`Booking ${deleteTarget.bookingNumber} deleted.`);
      setDeleteTarget(null);
      await loadData();
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Failed to delete booking."));
    } finally {
      setActionBusy(false);
    }
  };

  /**
   * Generates a Consignment (Lorry Receipt) directly from a booking via
   * POST /api/logistics/consignments ({ bookingId }), unlocks Step 2 in StepFlow,
   * and navigates to /logistics/consignments with the new LR selected.
   */
  const handleGenerateConsignment = async (booking) => {
    setActionBusy(true);
    try {
      const res = await consignmentService.createConsignment(booking.id, booking);
      const created = res?.item;
      markWorkflowStepDone("booking", "booking", true);
      setBookingFlowDone(true);
      logisticsToast.success(
        `Consignment ${created?.lrNumber || ""} created for ${booking.bookingNumber}.`
      );
      navigate(`/logistics/consignments?id=${encodeURIComponent(created?.id || "")}`);
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Failed to generate consignment."));
    } finally {
      setActionBusy(false);
    }
  };

  const canImportCsv = Boolean(perms.canAdd || perms.canUpload);

  const columns = [
    {
      key: "bookingNumber",
      label: "No.",
      align: "left",
      sortable: true,
      render: (b) => (
        <div className="log-booking-two-line log-booking-no">
          <div className="log-booking-cell-main" title={b.bookingNumber || ""}>{b.bookingNumber}</div>
          <div className="log-booking-cell-details log-muted" title={`${b.bookingDate || ""} · ${b.paymentMode || ""}`}>
            {b.bookingDate} · {b.paymentMode}
          </div>
        </div>
      ),
    },
    {
      key: "customerName",
      label: "Customer",
      align: "left",
      sortable: true,
      render: (b) => (
        <div className="log-booking-two-line">
          <div className="log-booking-cell-main log-booking-wrap" title={b.customerName || ""}>{b.customerName}</div>
          <div className="log-booking-cell-details log-muted log-booking-wrap" title={b.customerCode || ""}>
            {b.customerCode}
          </div>
        </div>
      ),
    },
    {
      key: "routeName",
      label: "Route",
      align: "left",
      sortable: true,
      render: (b) => (
        <div className="log-booking-two-line">
          <div className="log-booking-cell-main log-booking-wrap" title={b.routeName || ""}>{b.routeName}</div>
          <div className="log-booking-cell-details log-muted log-booking-wrap" title={`${b.distanceKm ?? ""} km · ${b.vehicleTypeName || ""}`}>
            {b.distanceKm} km · {b.vehicleTypeName}
          </div>
        </div>
      ),
    },
    {
      key: "totalWeightKg",
      label: "Weight",
      align: "right",
      sortable: true,
      render: (b) => (
        <div className="log-booking-two-line log-booking-numeric">
          <div className="log-booking-cell-main" title={`${b.totalWeightKg} kg`}>{b.totalWeightKg} kg</div>
          <div className="log-booking-cell-details log-muted" title={`${(b.items || []).length} item(s) · ${b.totalQuantity} units`}>
            {(b.items || []).length} item(s) · {b.totalQuantity} units
          </div>
        </div>
      ),
    },
    {
      key: "freightAmount",
      label: "Freight",
      align: "right",
      sortable: true,
      render: (b) => (
        <div className="log-booking-two-line log-booking-numeric">
          <div className="log-booking-cell-main" title={formatCurrency(b.freightAmount, b.currency)}>
            {formatCurrency(b.freightAmount, b.currency)}
          </div>
          <div className="log-booking-cell-details log-booking-freight-badges">
            <span title={b.quote?.rateCardCode || "RATE"}>
              <StatusPill status="ACTIVE" tone="accent" label={b.quote?.rateCardCode || "RATE"} size="sm" dot={false} />
            </span>
            {b.quote?.wasOverridden && (
              <span title="Override"><StatusPill status="WARNING" label="Override" size="sm" dot={false} /></span>
            )}
          </div>
        </div>
      ),
    },
    {
      key: "status",
      label: "Status",
      align: "center",
      sortable: true,
      render: (b) => <div className="log-booking-status"><StatusPill status={b.status} /></div>,
    },
    {
      key: "actions",
      label: "Actions",
      align: "center",
      render: (b) => (
        <div
          className="log-booking-actions-grid"
          onClick={(e) => e.stopPropagation()}
        >
          <button
            type="button"
            className="log-btn log-btn-sm log-booking-action-details"
            onClick={() => setDetailBooking(b)}
            aria-label={`View booking ${b.bookingNumber}`}
          >
            <FaEye /> Details
          </button>
          {perms.canEdit && b.status !== "CANCELLED" && b.status !== "COMPLETED" && (
            <button
              type="button"
              className="log-btn log-btn-sm log-booking-action-edit"
              onClick={() => {
                setEditingBooking(b);
                setFormOpen(true);
              }}
              aria-label={`Edit booking ${b.bookingNumber}`}
            >
              <FaEdit />
            </button>
          )}
          {perms.canApprove && (b.status === "DRAFT" || b.status === "PENDING_APPROVAL") && (
            <button
              type="button"
              className="log-btn log-btn-ok log-btn-sm log-booking-action-approve"
              disabled={actionBusy}
              onClick={() => handleStatusTransition(b, "CONFIRMED")}
              aria-label={`Approve booking ${b.bookingNumber}`}
              title="Approve & Confirm"
            >
              <FaCheckCircle />
            </button>
          )}
          {(perms.canAdd || perms.canAssign) &&
            String(b.status || "").toUpperCase() !== "CANCELLED" &&
            String(b.status || "").toUpperCase() !== "CONSIGNED" && (
              <button
                type="button"
                className="log-btn log-btn-primary log-btn-sm log-booking-action-lr"
                disabled={actionBusy}
                onClick={() => handleGenerateConsignment(b)}
                aria-label={`Generate consignment LR for ${b.bookingNumber}`}
                title="Generate Consignment & LR"
              >
                <FaFileContract /> Generate LR
              </button>
            )}
          {perms.canDelete && (b.status === "DRAFT" || b.status === "CANCELLED") && (
            <button
              type="button"
              className="log-btn log-btn-bad log-btn-sm log-booking-action-delete"
              disabled={actionBusy}
              onClick={() => setDeleteTarget(b)}
              aria-label={`Delete booking ${b.bookingNumber}`}
            >
              <FaTrash />
            </button>
          )}
        </div>
      ),
    },
  ];

  return (
    <AppShell>
      <PageHeader
        showHeader={false}
        kicker="Logistics Suite · Module #1005"
        title="Booking Management"
        subtitle="Create freight bookings with automatic RateCard tariff computation, manage approvals, and bulk-import shipments via CSV."
        icon={FaBoxOpen}
        breadcrumbs={[
          { label: "Logistics", to: "/logistics/dashboard" },
          { label: "Booking Management" },
        ]}
        badge={
          isMockData ? (
            <StatusPill status="OPEN" tone="accent" label="Mock Service Active" size="sm" />
          ) : null
        }
        actions={
          <>
            {perms.canExport && (
              <button
                type="button"
                className="log-btn"
                disabled={filteredBookings.length === 0}
                onClick={() =>
                  downloadTextFile("logistics-bookings.csv", exportBookingsToCsv(filteredBookings))
                }
              >
                <FaDownload /> Export CSV
              </button>
            )}
            {canImportCsv && (
              <button
                type="button"
                className="log-btn"
                onClick={() => setCsvImportOpen(true)}
              >
                <FaFileCsv /> Bulk import
              </button>
            )}
            {perms.canAdd && (
              <button
                type="button"
                className="log-btn log-btn-primary"
                onClick={() => {
                  setEditingBooking(null);
                  setFormOpen(true);
                }}
              >
                <FaPlus /> New booking
              </button>
            )}
          </>
        }
        banner={
          isMockData ? (
            <Toast
              variant="accent"
              title="Typed Mock Service Mode (/api/logistics/bookings)"
              message="Live backend endpoints were unavailable, so requests are backed by the persistent local mock store."
              action={
                <button
                  type="button"
                  className="log-btn log-btn-sm"
                  onClick={() => {
                    logisticsMockStore.reset();
                    loadData();
                    logisticsToast.info("Mock booking dataset reset.");
                  }}
                >
                  <FaRedo /> Reset Demo Data
                </button>
              }
            />
          ) : null
        }
      />

      <StepFlow
        flowId="booking"
        currentStepKey="booking"
        externalCompletedMap={{ booking: bookingFlowDone }}
        onCompleteStep={() => {
          if (!bookingFlowDone) {
            logisticsToast.info("Save or import at least one booking to unlock Consignment & LR.");
            return false;
          }
          return true;
        }}
        onReset={() => setBookingFlowDone(false)}
      />

      <div className="log-page-actions" style={{ justifyContent: "flex-end", marginBottom: "12px" }}>
        {perms.canExport && (
          <button
            type="button"
            className="log-btn"
            disabled={filteredBookings.length === 0}
            onClick={() => downloadTextFile("logistics-bookings.csv", exportBookingsToCsv(filteredBookings))}
          >
            <FaDownload /> Export CSV
          </button>
        )}
        {canImportCsv && (
          <button type="button" className="log-btn" onClick={() => setCsvImportOpen(true)}>
            <FaFileCsv /> Bulk import
          </button>
        )}
        {perms.canAdd && (
          <button
            type="button"
            className="log-btn log-btn-primary"
            onClick={() => { setEditingBooking(null); setFormOpen(true); }}
          >
            <FaPlus /> New booking
          </button>
        )}
      </div>

      <div className="log-kpi-grid cols-3" aria-label="Booking summary metrics">
        <KpiCard
          label="Open"
          value={derivedKpis.openCount}
          hint="Active drafts, pending & confirmed"
          icon={FaBoxOpen}
          tone="accent"
          loading={loading}
          active={kpiFilter === "OPEN"}
          onClick={() => setKpiFilter((prev) => (prev === "OPEN" ? "ALL" : "OPEN"))}
        />
        <KpiCard
          label="Today"
          value={derivedKpis.todayCount}
          hint="Booked or scheduled today"
          icon={FaCalendarDay}
          tone="ok"
          loading={loading}
          active={kpiFilter === "TODAY"}
          onClick={() => setKpiFilter((prev) => (prev === "TODAY" ? "ALL" : "TODAY"))}
        />
        <KpiCard
          label="Unassigned"
          value={derivedKpis.unassignedCount}
          hint="Awaiting consignment / LR link"
          icon={FaTruckLoading}
          tone="warn"
          loading={loading}
          active={kpiFilter === "UNASSIGNED"}
          onClick={() => setKpiFilter((prev) => (prev === "UNASSIGNED" ? "ALL" : "UNASSIGNED"))}
        />
      </div>

      <DataTable
        ariaLabel="Freight bookings table"
        tableClassName="log-booking-table"
        tableColumnWidths={["215px", "190px", "215px", "105px", "135px", "165px", "376px"]}
        columns={columns}
        rows={filteredBookings}
        loading={loading}
        error={loadError}
        onRetry={loadData}
        searchValue={search}
        onSearchChange={setSearch}
        searchPlaceholder="Search booking #, customer, route, SKU..."
        selectedRowKey={detailBooking?.id ?? null}
        onRowClick={(row) => {
          setDetailBooking(row);
          // Refresh live single-booking record via GET /api/logistics/bookings/{id}
          bookingService
            .getBookingById(row.id)
            .then((res) => {
              if (res?.id && Number(res.id) === Number(row.id)) {
                setDetailBooking(res);
              }
            })
            .catch(() => {
              // Keep row snapshot if detail refresh fails
            });
        }}
        filters={[
          {
            key: "status",
            label: "Booking status filter",
            value: statusFilter,
            onChange: setStatusFilter,
            options: BOOKING_STATUS_OPTIONS,
          },
          {
            key: "serviceType",
            label: "Service",
            type: "select",
            value: serviceFilter,
            onChange: setServiceFilter,
            options: SERVICE_TYPE_OPTIONS,
          },
        ]}
        emptyState={{
          icon: FaBoxOpen,
          title: "No bookings match your filters",
          message:
            "Try clearing your search or status filter, or create a new freight booking.",
          actionLabel: "Create Booking",
          canAction: perms.canAdd,
          onAction: () => {
            setEditingBooking(null);
            setFormOpen(true);
          },
        }}
      />

      <BookingFormDrawer
        key={formOpen ? (editingBooking?.id || "new-booking") : "closed"}
        open={formOpen}
        editingBooking={editingBooking}
        refs={refs}
        perms={perms}
        onClose={() => {
          setFormOpen(false);
          setEditingBooking(null);
        }}
        onSaved={handleBookingWorkflowSaved}
      />

      <BookingDetailDrawer
        booking={detailBooking}
        perms={perms}
        busy={actionBusy}
        onClose={() => setDetailBooking(null)}
        onEdit={(bk) => {
          setDetailBooking(null);
          setEditingBooking(bk);
          setFormOpen(true);
        }}
        onStatusAction={handleStatusTransition}
      />

      <BookingCsvImportDrawer
        key={csvImportOpen ? "csv-import-open" : "csv-import-closed"}
        open={csvImportOpen}
        perms={perms}
        onClose={() => setCsvImportOpen(false)}
        onImported={handleBookingWorkflowSaved}
      />

      <ConfirmDialog
        open={Boolean(deleteTarget)}
        title="Delete Booking"
        message={`Delete booking "${deleteTarget?.bookingNumber}" for ${deleteTarget?.customerName}?`}
        confirmLabel="Delete Booking"
        loading={actionBusy}
        onCancel={() => setDeleteTarget(null)}
        onConfirm={handleDeleteBooking}
      />
    </AppShell>
  );
}

function BookingManagementPage() {
  return (
    <ErrorBoundary moduleName="Booking Management">
      <BookingManagementView />
    </ErrorBoundary>
  );
}

export default BookingManagementPage;
