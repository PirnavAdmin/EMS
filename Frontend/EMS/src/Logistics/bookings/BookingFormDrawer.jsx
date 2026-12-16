import React, { useEffect, useMemo, useRef, useState } from "react";
import { FaCalculator, FaPlus, FaTrash } from "react-icons/fa";
import {
  FormDrawer,
  StatusPill,
  Toast,
  logisticsToast,
} from "../components/shared";
import bookingService from "../../services/logistics/bookingService";
import { getLogisticsErrorMessage } from "../services/logisticsHttp";
import {
  PAYMENT_MODE_OPTIONS,
  PRIORITY_OPTIONS,
  SERVICE_TYPE_OPTIONS,
  UNIT_TYPE_OPTIONS,
  createEmptyBookingItem,
  createInitialBookingForm,
  formatCurrency,
} from "./bookingUtils";

const BOOKING_FORM_ID = "logistics-booking-form";

/**
 * Create / Edit Booking drawer with live RateCard auto-freight calculation.
 */
function BookingFormDrawer({
  open,
  editingBooking = null,
  refs = {},
  perms,
  onClose,
  onSaved,
}) {
  const {
    customers = [],
    routes = [],
    vehicleTypes = [],
    materialCategories = [],
  } = refs;

  const [form, setForm] = useState(() => createInitialBookingForm(editingBooking, refs));
  const [quote, setQuote] = useState(() => editingBooking?.quote || null);
  const [calculatingQuote, setCalculatingQuote] = useState(false);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState("");
  const [validationErrors, setValidationErrors] = useState({});
  const bodyRef = useRef(null);

  const canOverrideFreight = Boolean(perms?.canEdit || perms?.canApprove);

  const selectedCustomer = useMemo(
    () => customers.find((c) => String(c.id) === String(form.customerId)) || null,
    [customers, form.customerId]
  );

  const selectedRoute = useMemo(
    () => routes.find((r) => String(r.id) === String(form.routeId)) || null,
    [routes, form.routeId]
  );

  const selectedVehicleType = useMemo(
    () => vehicleTypes.find((v) => String(v.id) === String(form.vehicleTypeId)) || null,
    [vehicleTypes, form.vehicleTypeId]
  );

  const cargoTotals = useMemo(() => {
    return (form.items || []).reduce(
      (acc, item) => ({
        quantity: acc.quantity + Number(item.quantity || 0),
        weightKg: Math.round((acc.weightKg + Number(item.weightKg || 0)) * 100) / 100,
        volumeCbm: Math.round((acc.volumeCbm + Number(item.volumeCbm || 0)) * 100) / 100,
        declaredValue: acc.declaredValue + Number(item.declaredValue || 0),
      }),
      { quantity: 0, weightKg: 0, volumeCbm: 0, declaredValue: 0 }
    );
  }, [form.items]);

  const capacityWarnings = useMemo(() => {
    const warnings = [];
    if (selectedVehicleType) {
      if (cargoTotals.weightKg > Number(selectedVehicleType.maxWeightKg || Infinity)) {
        warnings.push(
          `Cargo weight (${cargoTotals.weightKg} kg) exceeds ${selectedVehicleType.name} limit (${selectedVehicleType.maxWeightKg} kg).`
        );
      }
      if (cargoTotals.volumeCbm > Number(selectedVehicleType.maxVolumeCbm || Infinity)) {
        warnings.push(
          `Cargo volume (${cargoTotals.volumeCbm} CBM) exceeds ${selectedVehicleType.name} capacity (${selectedVehicleType.maxVolumeCbm} CBM).`
        );
      }
    }
    const needsColdChain = (form.items || []).some((item) => {
      const mat = materialCategories.find((m) => String(m.id) === String(item.materialCategoryId));
      return Boolean(mat?.requiresColdChain);
    });
    if (needsColdChain && selectedVehicleType && !selectedVehicleType.isRefrigerated) {
      warnings.push("Cold-chain material selected, but the chosen vehicle type is not refrigerated.");
    }
    return warnings;
  }, [cargoTotals.volumeCbm, cargoTotals.weightKg, form.items, materialCategories, selectedVehicleType]);

  const primaryMaterialCategoryId = form.items?.[0]?.materialCategoryId || "";

  useEffect(() => {
    if (!open || !form.customerId || !form.routeId) return undefined;

    let cancelled = false;
    const timer = window.setTimeout(async () => {
      setCalculatingQuote(true);
      try {
        const result = await bookingService.calculateFreight({
          customerId: Number(form.customerId),
          routeId: Number(form.routeId),
          vehicleTypeId: form.vehicleTypeId ? Number(form.vehicleTypeId) : null,
          materialCategoryId: primaryMaterialCategoryId ? Number(primaryMaterialCategoryId) : null,
          distanceKm: Number(selectedRoute?.totalDistanceKm || 0),
          weightKg: cargoTotals.weightKg,
          manualOverrideAmount:
            canOverrideFreight && form.enableOverride && form.manualOverrideAmount !== ""
              ? Number(form.manualOverrideAmount)
              : null,
          overrideReason: form.overrideReason || "",
        });
        if (!cancelled) {
          setQuote(result);
        }
      } catch {
        if (!cancelled) {
          setQuote(null);
        }
      } finally {
        if (!cancelled) {
          setCalculatingQuote(false);
        }
      }
    }, 160);

    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [
    canOverrideFreight,
    cargoTotals.weightKg,
    form.customerId,
    form.enableOverride,
    form.manualOverrideAmount,
    form.overrideReason,
    form.routeId,
    form.vehicleTypeId,
    open,
    primaryMaterialCategoryId,
    selectedRoute?.totalDistanceKm,
  ]);

  const handleCustomerChange = (customerId) => {
    const cust = customers.find((c) => String(c.id) === String(customerId));
    const defaultAddr = cust?.addresses?.[0];
    setForm((prev) => ({
      ...prev,
      customerId,
      customerAddressId: defaultAddr ? String(defaultAddr.id) : "",
      deliveryAddress: defaultAddr ? `${defaultAddr.label}, ${defaultAddr.city}` : prev.deliveryAddress,
    }));
  };

  const handleRouteChange = (routeId) => {
    const rt = routes.find((r) => String(r.id) === String(routeId));
    setForm((prev) => ({
      ...prev,
      routeId,
      pickupAddress: rt ? rt.originName : prev.pickupAddress,
      deliveryAddress: rt ? rt.destinationName : prev.deliveryAddress,
    }));
  };

  const updateItem = (index, patch) => {
    setForm((prev) => ({
      ...prev,
      items: prev.items.map((item, idx) => (idx === index ? { ...item, ...patch } : item)),
    }));
  };

  const addItem = () => {
    clearValidationError("items");
    const defaultCat = materialCategories[0]?.id ? String(materialCategories[0].id) : "";
    setForm((prev) => ({
      ...prev,
      items: [...prev.items, createEmptyBookingItem(defaultCat)],
    }));
  };

  const removeItem = (index) => {
    setForm((prev) => ({
      ...prev,
      items: prev.items.filter((_, idx) => idx !== index),
    }));
  };

  const submitWithStatus = async (targetStatus) => {
    setFormError("");
    const errors = {};
    if (!form.customerId) errors.customer = "Customer is required.";
    if (!form.routeId) errors.route = "Corridor route is required.";
    if (!form.items.length) errors.items = "Add at least one cargo line.";
    form.items.forEach((item, index) => {
      if (!String(item.description || "").trim()) {
        errors[`item-${index}-description`] = `Line ${index + 1}: cargo description is required.`;
      }
      if (Number(item.quantity) <= 0) {
        errors[`item-${index}-quantity`] = `Line ${index + 1}: quantity must be greater than zero.`;
      }
      if (Number(item.weightKg) <= 0) {
        errors[`item-${index}-weight`] = `Line ${index + 1}: weight must be greater than zero.`;
      }
    });
    if (form.enableOverride && canOverrideFreight) {
      if (form.manualOverrideAmount === "" || Number(form.manualOverrideAmount) <= 0) {
        errors.overrideAmount = "Enter a valid manual override freight amount.";
      }
      if (!String(form.overrideReason || "").trim()) {
        errors.overrideReason = "Override reason is required when overriding RateCard freight.";
      }
    }
    setValidationErrors(errors);
    if (Object.keys(errors).length) {
      const firstInvalidKey = Object.keys(errors)[0];
      setFormError(Object.values(errors).join(" "));
      requestAnimationFrame(() => {
        const invalidControl = bodyRef.current?.querySelector(
          `[data-booking-validation="${firstInvalidKey}"]`
        );
        invalidControl?.scrollIntoView({ behavior: "smooth", block: "center" });
        invalidControl?.focus({ preventScroll: true });
      });
      return;
    }

    setSaving(true);
    try {
      const payload = {
        externalReference: form.externalReference || undefined,
        customerId: Number(form.customerId),
        customerAddressId: form.customerAddressId ? Number(form.customerAddressId) : null,
        routeId: Number(form.routeId),
        pickupLocationId: Number(
          selectedRoute?.originLocationId ?? selectedRoute?.pickupLocationId ?? 1
        ),
        deliveryLocationId: Number(
          selectedRoute?.destinationLocationId ?? selectedRoute?.deliveryLocationId ?? 2
        ),
        vehicleTypeId: form.vehicleTypeId ? Number(form.vehicleTypeId) : null,
        vehicleType:
          selectedVehicleType?.code || selectedVehicleType?.name || "Truck-14FT",
        scheduledPickupAt: form.scheduledPickupAt,
        expectedDeliveryAt: form.expectedDeliveryAt || null,
        serviceType: form.serviceType,
        priority: form.priority,
        paymentMode: form.paymentMode,
        pickupAddress: form.pickupAddress,
        deliveryAddress: form.deliveryAddress,
        notes: form.notes,
        status: targetStatus,
        manualOverrideAmount:
          canOverrideFreight && form.enableOverride && form.manualOverrideAmount !== ""
            ? Number(form.manualOverrideAmount)
            : null,
        overrideReason: canOverrideFreight && form.enableOverride ? form.overrideReason : "",
        items: form.items.map((item) => ({
          id: item.id,
          skuCode: item.skuCode,
          description: item.description,
          materialCategoryId: item.materialCategoryId ? Number(item.materialCategoryId) : null,
          quantity: Number(item.quantity),
          unitType: item.unitType,
          weightKg: Number(item.weightKg),
          volumeCbm: Number(item.volumeCbm || 0),
          declaredValue: Number(item.declaredValue || 0),
          isFragile: Boolean(item.isFragile),
        })),
      };

      if (editingBooking) {
        await bookingService.updateBooking(editingBooking.id, payload);
        logisticsToast.success(`Booking ${editingBooking.bookingNumber} updated.`);
      } else {
        const created = await bookingService.createBooking(payload);
        logisticsToast.success(`Booking ${created?.bookingNumber || ""} created.`);
      }

      await onSaved?.();
      onClose?.();
    } catch (err) {
      const message = getLogisticsErrorMessage(err, "Failed to save booking.");
      setFormError(message);
      logisticsToast.error(message);
    } finally {
      setSaving(false);
    }
  };

  const handleFormSubmit = (event) => {
    event.preventDefault();
    submitWithStatus(perms?.canApprove ? "CONFIRMED" : "PENDING_APPROVAL");
  };

  const handleFormKeyDown = (event) => {
    if (event.key === "Enter" && event.target.matches("input, select")) {
      event.preventDefault();
    }
  };

  const validationMessage = (key) =>
    validationErrors[key] ? <span className="log-field-error">{validationErrors[key]}</span> : null;

  const clearValidationError = (key) => {
    setValidationErrors((current) => {
      if (!current[key]) return current;
      const next = { ...current };
      delete next[key];
      return next;
    });
    setFormError("");
  };

  return (
    <FormDrawer
      open={open}
      size="lg"
      fitViewport
      formId={BOOKING_FORM_ID}
      bodyRef={bodyRef}
      onSubmit={handleFormSubmit}
      onFormKeyDown={handleFormKeyDown}
      busy={saving}
      title={editingBooking ? `Edit Booking ${editingBooking.bookingNumber}` : "Create Freight Booking"}
      subtitle="Select customer, corridor route, and cargo items. Freight is auto-calculated from active RateCards."
      onClose={onClose}
      footer={
        <div className="log-booking-footer-content">
          <div className="log-booking-footer-estimate" aria-live="polite">
            <span>Estimated freight (incl. GST)</span>
            <strong>
              {calculatingQuote
                ? "Calculating…"
                : quote
                  ? formatCurrency(quote.finalTotal ?? quote.quotedTotal, quote.currency)
                  : "—"}
            </strong>
          </div>
          <div className="log-booking-footer-actions">
            <button type="button" className="log-btn" onClick={onClose} disabled={saving}>
              Cancel
            </button>
            <button type="button" className="log-btn" disabled={saving} onClick={() => submitWithStatus("DRAFT")}>
              Save Draft
            </button>
            <button
              type="submit"
              form={BOOKING_FORM_ID}
              className="log-btn log-btn-primary"
              disabled={saving}
            >
              {saving ? (
                <><span className="log-booking-submit-spinner" aria-hidden="true" />Saving…</>
              ) : editingBooking ? "Save changes" : perms?.canApprove ? "Create booking" : "Submit"}
            </button>
          </div>
        </div>
      }
    >
      {formError && (
        <Toast
          variant="bad"
          title="Validation Error"
          message={formError}
          onDismiss={() => setFormError("")}
        />
      )}

      {capacityWarnings.length > 0 && (
        <Toast
          variant="warn"
          title="Load & Vehicle Advisory"
          message={capacityWarnings.join(" ")}
        />
      )}

      {/* Customer & Commercial Terms */}
      <section className="log-section-box" aria-label="Customer and schedule">
        <div className="log-section-title">
          <span>1. Customer & Schedule</span>
          {selectedCustomer && (
            <StatusPill
              status="ACTIVE"
              tone="accent"
              label={`Terms: ${selectedCustomer.paymentTermsDays || 30}d · Credit ${formatCurrency(selectedCustomer.creditLimit)}`}
              size="sm"
            />
          )}
        </div>

        <div className="log-grid-2">
          <label className="log-field">
            <span className="log-field-label">
              Customer <span className="log-field-required">*</span>
            </span>
            <select
              className="log-select"
              data-booking-validation="customer"
              aria-invalid={Boolean(validationErrors.customer)}
              value={form.customerId}
              onChange={(e) => {
                clearValidationError("customer");
                handleCustomerChange(e.target.value);
              }}
            >
              <option value="">-- Select Customer --</option>
              {customers.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.customerCode} — {c.customerName}
                </option>
              ))}
            </select>
            {validationMessage("customer")}
          </label>

          <label className="log-field">
            <span className="log-field-label">Delivery Address / Site</span>
            <select
              className="log-select"
              value={form.customerAddressId}
              onChange={(e) => {
                const addrId = e.target.value;
                const addr = selectedCustomer?.addresses?.find((a) => String(a.id) === String(addrId));
                setForm((prev) => ({
                  ...prev,
                  customerAddressId: addrId,
                  deliveryAddress: addr ? `${addr.label}, ${addr.city}` : prev.deliveryAddress,
                }));
              }}
            >
              <option value="">-- Route Destination Hub --</option>
              {(selectedCustomer?.addresses || []).map((addr) => (
                <option key={addr.id} value={addr.id}>
                  {addr.label} ({addr.city})
                </option>
              ))}
            </select>
          </label>
        </div>

        <details className="log-booking-more-details">
          <summary>More schedule details</summary>
        <div className="log-grid-3">
          <label className="log-field">
            <span className="log-field-label">Service Type</span>
            <select
              className="log-select"
              value={form.serviceType}
              onChange={(e) => setForm({ ...form, serviceType: e.target.value })}
            >
              {SERVICE_TYPE_OPTIONS.filter((o) => o.value !== "ALL").map((opt) => (
                <option key={opt.value} value={opt.value}>
                  {opt.label}
                </option>
              ))}
            </select>
          </label>

          <label className="log-field">
            <span className="log-field-label">Priority</span>
            <select
              className="log-select"
              value={form.priority}
              onChange={(e) => setForm({ ...form, priority: e.target.value })}
            >
              {PRIORITY_OPTIONS.map((p) => (
                <option key={p} value={p}>
                  {p}
                </option>
              ))}
            </select>
          </label>

          <label className="log-field">
            <span className="log-field-label">Payment Mode</span>
            <select
              className="log-select"
              value={form.paymentMode}
              onChange={(e) => setForm({ ...form, paymentMode: e.target.value })}
            >
              {PAYMENT_MODE_OPTIONS.map((pm) => (
                <option key={pm} value={pm}>
                  {pm.replace("_", " ")}
                </option>
              ))}
            </select>
          </label>
        </div>

        <div className="log-grid-2">
          <label className="log-field">
            <span className="log-field-label">Scheduled Pickup</span>
            <input
              type="datetime-local"
              className="log-input"
              value={form.scheduledPickupAt}
              onChange={(e) => setForm({ ...form, scheduledPickupAt: e.target.value })}
            />
          </label>

          <label className="log-field">
            <span className="log-field-label">Expected Delivery (Optional)</span>
            <input
              type="datetime-local"
              className="log-input"
              value={form.expectedDeliveryAt}
              onChange={(e) => setForm({ ...form, expectedDeliveryAt: e.target.value })}
            />
          </label>
        </div>
        </details>
      </section>

      {/* Route & Equipment */}
      <section className="log-section-box" aria-label="Route and vehicle type">
        <div className="log-section-title">
          <span>2. Route Corridor & Equipment</span>
          {selectedRoute && (
            <StatusPill
              status="OPEN"
              tone="accent"
              label={`${selectedRoute.totalDistanceKm} km · ~${Math.round(selectedRoute.estimatedDurationMinutes / 60)}h`}
              size="sm"
            />
          )}
        </div>

        <div className="log-grid-2">
          <label className="log-field">
            <span className="log-field-label">
              Corridor Route <span className="log-field-required">*</span>
            </span>
            <select
              className="log-select"
              data-booking-validation="route"
              aria-invalid={Boolean(validationErrors.route)}
              value={form.routeId}
              onChange={(e) => {
                clearValidationError("route");
                handleRouteChange(e.target.value);
              }}
            >
              <option value="">-- Select Route --</option>
              {routes.map((r) => (
                <option key={r.id} value={r.id}>
                  {r.routeCode} — {r.routeName} ({r.totalDistanceKm} km)
                </option>
              ))}
            </select>
            {validationMessage("route")}
          </label>

          <label className="log-field">
            <span className="log-field-label">Preferred Vehicle Type</span>
            <select
              className="log-select"
              value={form.vehicleTypeId}
              onChange={(e) => setForm({ ...form, vehicleTypeId: e.target.value })}
            >
              <option value="">-- Any Vehicle Type --</option>
              {vehicleTypes.map((vt) => (
                <option key={vt.id} value={vt.id}>
                  {vt.name} (Max {vt.maxWeightKg} kg / {vt.maxVolumeCbm} CBM)
                </option>
              ))}
            </select>
          </label>
        </div>

        <details className="log-booking-more-details">
          <summary>More address details</summary>
        <div className="log-grid-2">
          <label className="log-field">
            <span className="log-field-label">Pickup Address / Dock</span>
            <input
              className="log-input"
              value={form.pickupAddress}
              onChange={(e) => setForm({ ...form, pickupAddress: e.target.value })}
              placeholder="Origin warehouse or dock"
            />
          </label>

          <label className="log-field">
            <span className="log-field-label">Delivery Address / Gate</span>
            <input
              className="log-input"
              value={form.deliveryAddress}
              onChange={(e) => setForm({ ...form, deliveryAddress: e.target.value })}
              placeholder="Destination consignee address"
            />
          </label>
        </div>
        </details>
      </section>

      {/* Cargo Items */}
      <section className="log-section-box" aria-label="Cargo line items">
        <div className="log-section-title">
          <span>
            3. Cargo Items ({form.items.length}) · {cargoTotals.quantity} units ·{" "}
            {cargoTotals.weightKg} kg
          </span>
          <button type="button" className="log-btn log-btn-sm" data-booking-validation="items" onClick={addItem}>
            <FaPlus /> Add Item
          </button>
        </div>

        {form.items.map((item, idx) => {
          const matchedMat = materialCategories.find(
            (m) => String(m.id) === String(item.materialCategoryId)
          );
          return (
            <div key={item.id} className="log-item-row">
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                <div style={{ display: "flex", alignItems: "center", gap: "8px" }}>
                  <strong style={{ fontSize: "12.5px" }}>Line #{idx + 1}</strong>
                  {matchedMat?.isHazmat && <StatusPill status="CRITICAL" label="Hazmat" size="sm" />}
                  {matchedMat?.requiresColdChain && (
                    <StatusPill status="COLD_CHAIN" label="2–8°C Cold" size="sm" />
                  )}
                </div>
                {form.items.length > 1 && (
                  <button
                    type="button"
                    className="log-btn log-btn-bad log-btn-sm"
                    onClick={() => removeItem(idx)}
                    aria-label={`Remove line ${idx + 1}`}
                  >
                    <FaTrash /> Remove
                  </button>
                )}
              </div>

              <div className="log-booking-cargo-grid">
                <label className="log-field log-booking-cargo-sku">
                  <span className="log-field-label">SKU / Reference</span>
                  <input
                    className="log-input"
                    value={item.skuCode}
                    onChange={(e) => updateItem(idx, { skuCode: e.target.value })}
                    placeholder="e.g. SKU-402"
                  />
                </label>

                <label className="log-field log-booking-cargo-description">
                  <span className="log-field-label">
                    Cargo Description <span className="log-field-required">*</span>
                  </span>
                  <input
                    className="log-input"
                    data-booking-validation={`item-${idx}-description`}
                    aria-invalid={Boolean(validationErrors[`item-${idx}-description`])}
                    value={item.description}
                    onChange={(e) => {
                      clearValidationError(`item-${idx}-description`);
                      updateItem(idx, { description: e.target.value });
                    }}
                    placeholder="Cartons, pallets, parts..."
                  />
                  {validationMessage(`item-${idx}-description`)}
                </label>

                <label className="log-field log-booking-cargo-category">
                  <span className="log-field-label">Material Category</span>
                  <select
                    className="log-select"
                    value={item.materialCategoryId}
                    onChange={(e) => updateItem(idx, { materialCategoryId: e.target.value })}
                  >
                    {materialCategories.map((mat) => (
                      <option key={mat.id} value={mat.id}>
                        {mat.name}
                      </option>
                    ))}
                  </select>
                </label>
                <label className="log-field log-booking-cargo-quantity">
                  <span className="log-field-label">
                    Quantity <span className="log-field-required">*</span>
                  </span>
                  <input
                    type="number"
                    min="1"
                    className="log-input"
                    data-booking-validation={`item-${idx}-quantity`}
                    aria-invalid={Boolean(validationErrors[`item-${idx}-quantity`])}
                    value={item.quantity}
                    onChange={(e) => {
                      clearValidationError(`item-${idx}-quantity`);
                      updateItem(idx, { quantity: e.target.value });
                    }}
                  />
                  {validationMessage(`item-${idx}-quantity`)}
                </label>

                <label className="log-field log-booking-cargo-unit">
                  <span className="log-field-label">Unit</span>
                  <select
                    className="log-select"
                    value={item.unitType}
                    onChange={(e) => updateItem(idx, { unitType: e.target.value })}
                  >
                    {UNIT_TYPE_OPTIONS.map((u) => (
                      <option key={u} value={u}>
                        {u}
                      </option>
                    ))}
                  </select>
                </label>

                <label className="log-field log-booking-cargo-weight">
                  <span className="log-field-label">
                    Weight (KG) <span className="log-field-required">*</span>
                  </span>
                  <input
                    type="number"
                    min="0.1"
                    step="0.1"
                    className="log-input"
                    data-booking-validation={`item-${idx}-weight`}
                    aria-invalid={Boolean(validationErrors[`item-${idx}-weight`])}
                    value={item.weightKg}
                    onChange={(e) => {
                      clearValidationError(`item-${idx}-weight`);
                      updateItem(idx, { weightKg: e.target.value });
                    }}
                  />
                  {validationMessage(`item-${idx}-weight`)}
                </label>

                <label className="log-field log-booking-cargo-volume">
                  <span className="log-field-label">Volume (CBM)</span>
                  <input
                    type="number"
                    min="0"
                    step="0.1"
                    className="log-input"
                    value={item.volumeCbm}
                    onChange={(e) => updateItem(idx, { volumeCbm: e.target.value })}
                  />
                </label>
              </div>

              <details className="log-booking-more-details">
                <summary>More item details</summary>
                <div className="log-grid-2" style={{ alignItems: "center" }}>
                  <label className="log-field">
                    <span className="log-field-label">Declared Value (INR)</span>
                    <input
                      type="number"
                      min="0"
                      className="log-input"
                      value={item.declaredValue}
                      onChange={(e) => updateItem(idx, { declaredValue: e.target.value })}
                    />
                  </label>
                  <label className="log-checkbox-row" style={{ marginTop: "18px" }}>
                    <input
                      type="checkbox"
                      checked={Boolean(item.isFragile)}
                      onChange={(e) => updateItem(idx, { isFragile: e.target.checked })}
                    />
                    Fragile / Handle with Care
                  </label>
                </div>
              </details>
            </div>
          );
        })}
      </section>

      {/* Auto-Calculated RateCard Freight */}
      <section className="log-quote-panel" aria-label="Auto-calculated RateCard freight">
        <div className="log-section-title">
          <span style={{ display: "inline-flex", alignItems: "center", gap: "8px" }}>
            <FaCalculator aria-hidden="true" />
            <span>4. RateCard Freight Auto-Calculation</span>
          </span>
          {calculatingQuote ? (
            <StatusPill status="PENDING" label="Calculating..." size="sm" />
          ) : quote ? (
            <StatusPill status="ACTIVE" tone="accent" label={`${quote.rateCardCode} · ${quote.pricingModel}`} size="sm" />
          ) : null}
        </div>

        {quote ? (
          <>
            {quote.warning && <Toast variant="warn" message={quote.warning} />}
            <details className="log-booking-more-details">
              <summary>Freight breakdown</summary>
            <div className="log-quote-row">
              <span>Matched RateCard</span>
              <strong>
                {quote.rateCardName} ({quote.matchScope})
              </strong>
            </div>
            <div className="log-quote-row">
              <span>
                Rate × Weight ({formatCurrency(quote.effectiveRatePerKg || quote.slabRatePerUnit || 0, quote.currency)}/kg × {quote.chargeableWeightKg} kg)
              </span>
              <span>{formatCurrency(quote.freightSubtotal, quote.currency)}</span>
            </div>
            <div className="log-quote-row">
              <span>
                Tariff Base ({quote.distanceKm} km · {quote.pricingModel?.replace("_", " ")})
              </span>
              <span>{formatCurrency(quote.baseAmount, quote.currency)}</span>
            </div>
            {quote.slabAmount > 0 && (
              <div className="log-quote-row">
                <span>Slab Tier Charge</span>
                <span>{formatCurrency(quote.slabAmount, quote.currency)}</span>
              </div>
            )}
            {quote.minimumApplied && (
              <div className="log-quote-row">
                <span className="log-text-warn">Minimum Charge Applied</span>
                <span>{formatCurrency(quote.minimumCharge, quote.currency)}</span>
              </div>
            )}
            {(quote.taxLines || []).map((tax) => (
              <div key={tax.code} className="log-quote-row">
                <span>
                  {tax.name} ({tax.calculationType === "FLAT" ? "Flat" : `${tax.rate}%`})
                </span>
                <span>{formatCurrency(tax.amount, quote.currency)}</span>
              </div>
            ))}
            </details>
            <div className="log-quote-row log-quote-total">
              <span>{quote.wasOverridden ? "Quoted Total (Before Override)" : "Total Freight"}</span>
              <span>{formatCurrency(quote.quotedTotal, quote.currency)}</span>
            </div>
            {quote.wasOverridden && (
              <div className="log-quote-row log-text-warn" style={{ fontWeight: 700 }}>
                <span>Overridden Final Freight</span>
                <span>{formatCurrency(quote.finalTotal, quote.currency)}</span>
              </div>
            )}
          </>
        ) : (
          <div className="log-muted" style={{ fontSize: "13px" }}>
            Select a customer, route, and cargo weight to auto-calculate freight from RateCards.
          </div>
        )}

        {canOverrideFreight && (
          <div className="log-item-row" style={{ marginTop: "4px" }}>
            <label className="log-checkbox-row">
              <input
                type="checkbox"
                checked={form.enableOverride}
                onChange={(e) => setForm({ ...form, enableOverride: e.target.checked })}
              />
              Apply Manual Freight Override (audited)
            </label>

            {form.enableOverride && (
              <div className="log-grid-2">
                <label className="log-field">
                  <span className="log-field-label">
                    Override Total (INR) <span className="log-field-required">*</span>
                  </span>
                  <input
                    type="number"
                    min="1"
                    step="0.01"
                    className="log-input"
                    data-booking-validation="overrideAmount"
                    aria-invalid={Boolean(validationErrors.overrideAmount)}
                    value={form.manualOverrideAmount}
                    onChange={(e) => {
                      clearValidationError("overrideAmount");
                      setForm({ ...form, manualOverrideAmount: e.target.value });
                    }}
                  />
                  {validationMessage("overrideAmount")}
                </label>

                <label className="log-field">
                  <span className="log-field-label">
                    Override Reason <span className="log-field-required">*</span>
                  </span>
                  <input
                    className="log-input"
                    data-booking-validation="overrideReason"
                    aria-invalid={Boolean(validationErrors.overrideReason)}
                    value={form.overrideReason}
                    onChange={(e) => {
                      clearValidationError("overrideReason");
                      setForm({ ...form, overrideReason: e.target.value });
                    }}
                    placeholder="Contract SLA, spot rate approval..."
                  />
                  {validationMessage("overrideReason")}
                </label>
              </div>
            )}
          </div>
        )}
      </section>

      <label className="log-field">
        <span className="log-field-label">Operational Notes</span>
        <textarea
          rows={2}
          className="log-textarea"
          value={form.notes}
          onChange={(e) => setForm({ ...form, notes: e.target.value })}
          placeholder="Dock instructions, seal requirements, special handling..."
        />
      </label>
    </FormDrawer>
  );
}

export default BookingFormDrawer;
