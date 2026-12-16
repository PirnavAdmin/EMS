import React from "react";
import { FaBan, FaCheckCircle, FaEdit, FaPaperPlane } from "react-icons/fa";
import { FormDrawer, StatusPill } from "../components/shared";
import { formatCurrency, formatDateTime } from "./bookingUtils";

/**
 * Read-only Booking detail inspection drawer with permission-gated status workflow actions.
 */
function BookingDetailDrawer({
  booking,
  perms,
  busy = false,
  onClose,
  onEdit,
  onStatusAction,
}) {
  if (!booking) return null;

  const canSubmit = (perms?.canAdd || perms?.canEdit) && booking.status === "DRAFT";
  const canConfirm =
    Boolean(perms?.canApprove) &&
    (booking.status === "DRAFT" || booking.status === "PENDING_APPROVAL");
  const canCancel =
    Boolean(perms?.canReject) &&
    booking.status !== "COMPLETED" &&
    booking.status !== "CANCELLED" &&
    booking.status !== "DISPATCHED";

  return (
    <FormDrawer
      open={Boolean(booking)}
      size="lg"
      busy={busy}
      title={`Booking ${booking.bookingNumber}`}
      subtitle={`${booking.customerName} (${booking.customerCode}) · Created ${booking.bookingDate}`}
      headerExtra={<StatusPill status={booking.status} />}
      onClose={onClose}
      footer={
        <>
          <button type="button" className="log-btn" onClick={onClose} disabled={busy}>
            Close
          </button>
          {perms?.canEdit && booking.status !== "CANCELLED" && booking.status !== "COMPLETED" && (
            <button
              type="button"
              className="log-btn"
              disabled={busy}
              onClick={() => onEdit?.(booking)}
            >
              <FaEdit /> Edit Booking
            </button>
          )}
          {canCancel && (
            <button
              type="button"
              className="log-btn log-btn-bad"
              disabled={busy}
              onClick={() => onStatusAction?.(booking, "CANCELLED")}
            >
              <FaBan /> Cancel Booking
            </button>
          )}
          {canSubmit && (
            <button
              type="button"
              className="log-btn log-btn-warn"
              disabled={busy}
              onClick={() => onStatusAction?.(booking, "PENDING_APPROVAL")}
            >
              <FaPaperPlane /> Submit for Approval
            </button>
          )}
          {canConfirm && (
            <button
              type="button"
              className="log-btn log-btn-ok"
              disabled={busy}
              onClick={() => onStatusAction?.(booking, "CONFIRMED")}
            >
              <FaCheckCircle /> Approve & Confirm
            </button>
          )}
        </>
      }
    >
      <div className="log-grid-2">
        <div className="log-section-box">
          <h3 className="log-section-title">Corridor & Equipment</h3>
          <div className="log-quote-row">
            <span>Route</span>
            <strong>{booking.routeName}</strong>
          </div>
          <div className="log-quote-row">
            <span>Origin</span>
            <span>{booking.pickupAddress || booking.originName}</span>
          </div>
          <div className="log-quote-row">
            <span>Destination</span>
            <span>{booking.deliveryAddress || booking.destinationName}</span>
          </div>
          <div className="log-quote-row">
            <span>Distance</span>
            <strong>{booking.distanceKm} km</strong>
          </div>
          <div className="log-quote-row">
            <span>Vehicle Type</span>
            <span>{booking.vehicleTypeName}</span>
          </div>
        </div>

        <div className="log-section-box">
          <h3 className="log-section-title">Schedule & Terms</h3>
          <div className="log-quote-row">
            <span>Service / Priority</span>
            <span>
              <StatusPill status={booking.serviceType} size="sm" />{" "}
              <StatusPill status={booking.priority} size="sm" />
            </span>
          </div>
          <div className="log-quote-row">
            <span>Payment Mode</span>
            <strong>{booking.paymentMode}</strong>
          </div>
          <div className="log-quote-row">
            <span>Scheduled Pickup</span>
            <span>{formatDateTime(booking.scheduledPickupAt)}</span>
          </div>
          <div className="log-quote-row">
            <span>Expected Delivery</span>
            <span>{formatDateTime(booking.expectedDeliveryAt)}</span>
          </div>
          <div className="log-quote-row">
            <span>Linked Consignments</span>
            <strong>{booking.consignmentCount ?? 0}</strong>
          </div>
        </div>
      </div>

      <div className="log-section-box">
        <h3 className="log-section-title">
          <span>
            Cargo Line Items ({booking.items?.length || 0}) — {booking.totalQuantity} units ·{" "}
            {booking.totalWeightKg} kg · {booking.totalVolumeCbm} CBM
          </span>
        </h3>
        <div className="log-table-wrap">
          <table className="log-table" aria-label="Booking cargo items">
            <thead>
              <tr>
                <th>#</th>
                <th>SKU</th>
                <th>Description</th>
                <th>Category</th>
                <th>Qty</th>
                <th>Weight (KG)</th>
                <th>Flags</th>
              </tr>
            </thead>
            <tbody>
              {(booking.items || []).map((item) => (
                <tr key={item.id || item.lineNo}>
                  <td>{item.lineNo}</td>
                  <td>{item.skuCode}</td>
                  <td><strong>{item.description}</strong></td>
                  <td>{item.materialCategoryName}</td>
                  <td>
                    {item.quantity} {item.unitType}
                  </td>
                  <td>{item.weightKg}</td>
                  <td>
                    <div style={{ display: "flex", gap: "4px", flexWrap: "wrap" }}>
                      {item.isFragile && <StatusPill status="WARNING" label="Fragile" size="sm" />}
                      {item.isHazmat && <StatusPill status="CRITICAL" label="Hazmat" size="sm" />}
                      {!item.isFragile && !item.isHazmat && "—"}
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      {booking.quote && (
        <div className="log-quote-panel">
          <div className="log-section-title">
            <span>RateCard Freight Breakdown</span>
            <StatusPill
              status="ACTIVE"
              tone="accent"
              label={`${booking.quote.rateCardCode} · ${booking.quote.pricingModel}`}
              size="sm"
            />
          </div>
          <div className="log-quote-row">
            <span>RateCard</span>
            <strong>{booking.quote.rateCardName}</strong>
          </div>
          <div className="log-quote-row">
            <span>Freight Subtotal</span>
            <span>{formatCurrency(booking.quote.freightSubtotal, booking.currency)}</span>
          </div>
          {(booking.quote.taxLines || []).map((tax) => (
            <div key={tax.code} className="log-quote-row">
              <span>{tax.name}</span>
              <span>{formatCurrency(tax.amount, booking.currency)}</span>
            </div>
          ))}
          <div className="log-quote-row log-quote-total">
            <span>Final Freight Amount</span>
            <span>{formatCurrency(booking.freightAmount, booking.currency)}</span>
          </div>
          {booking.quote.wasOverridden && (
            <div className="log-quote-row log-text-warn">
              <span>Override Reason</span>
              <strong>{booking.quote.overrideReason}</strong>
            </div>
          )}
        </div>
      )}

      {booking.notes && (
        <div className="log-section-box">
          <h3 className="log-section-title">Operational Notes</h3>
          <p style={{ margin: 0, fontSize: "13px" }}>{booking.notes}</p>
        </div>
      )}
    </FormDrawer>
  );
}

export default BookingDetailDrawer;
