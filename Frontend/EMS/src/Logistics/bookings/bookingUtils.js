export const BOOKING_STATUS_OPTIONS = [
  { value: "ALL", label: "All Statuses" },
  { value: "DRAFT", label: "Draft" },
  { value: "PENDING_APPROVAL", label: "Pending Approval" },
  { value: "CONFIRMED", label: "Confirmed" },
  { value: "Consigned", label: "Consigned" },
  { value: "DISPATCHED", label: "Dispatched" },
  { value: "COMPLETED", label: "Completed" },
  { value: "CANCELLED", label: "Cancelled" },
];

export const SERVICE_TYPE_OPTIONS = [
  { value: "ALL", label: "All Services" },
  { value: "FTL", label: "FTL" },
  { value: "LTL", label: "LTL" },
  { value: "EXPRESS", label: "Express" },
  { value: "COLD_CHAIN", label: "Cold Chain" },
];

export const PRIORITY_OPTIONS = ["STANDARD", "URGENT", "CRITICAL"];
export const PAYMENT_MODE_OPTIONS = ["CREDIT", "PREPAID", "TO_PAY"];
export const UNIT_TYPE_OPTIONS = ["BOX", "PALLET", "CARTON", "UNIT", "BAG"];

export function createEmptyBookingItem(defaultCategoryId = "") {
  return {
    id: `draft-item-${Date.now()}-${Math.random().toString(36).slice(2, 6)}`,
    skuCode: "",
    description: "",
    materialCategoryId: defaultCategoryId,
    quantity: 10,
    unitType: "BOX",
    weightKg: 250,
    volumeCbm: 1.5,
    declaredValue: 25000,
    isFragile: false,
  };
}

export function createInitialBookingForm(editingBooking, refs = {}) {
  const defaultCategoryId = refs.materialCategories?.[0]?.id ?? "";

  if (editingBooking) {
    return {
      customerId: String(editingBooking.customerId ?? ""),
      customerAddressId: String(editingBooking.customerAddressId ?? ""),
      routeId: String(editingBooking.routeId ?? ""),
      vehicleTypeId: String(editingBooking.vehicleTypeId ?? ""),
      scheduledPickupAt: editingBooking.scheduledPickupAt
        ? String(editingBooking.scheduledPickupAt).slice(0, 16)
        : "",
      expectedDeliveryAt: editingBooking.expectedDeliveryAt
        ? String(editingBooking.expectedDeliveryAt).slice(0, 16)
        : "",
      serviceType: editingBooking.serviceType || "FTL",
      priority: editingBooking.priority || "STANDARD",
      paymentMode: editingBooking.paymentMode || "CREDIT",
      pickupAddress: editingBooking.pickupAddress || "",
      deliveryAddress: editingBooking.deliveryAddress || "",
      notes: editingBooking.notes || "",
      enableOverride: Boolean(editingBooking.quote?.wasOverridden),
      manualOverrideAmount: editingBooking.quote?.wasOverridden
        ? String(editingBooking.quote.finalTotal ?? "")
        : "",
      overrideReason: editingBooking.quote?.overrideReason || "",
      items:
        Array.isArray(editingBooking.items) && editingBooking.items.length > 0
          ? editingBooking.items.map((item) => ({
              id: item.id,
              skuCode: item.skuCode || "",
              description: item.description || "",
              materialCategoryId: String(item.materialCategoryId ?? defaultCategoryId),
              quantity: item.quantity ?? 1,
              unitType: item.unitType || "BOX",
              weightKg: item.weightKg ?? 0,
              volumeCbm: item.volumeCbm ?? 0,
              declaredValue: item.declaredValue ?? 0,
              isFragile: Boolean(item.isFragile),
            }))
          : [createEmptyBookingItem(defaultCategoryId)],
    };
  }

  const today = new Date();
  const pickupDefault = new Date(today.getTime() + 2 * 3600 * 1000).toISOString().slice(0, 16);

  return {
    customerId: String(refs.customers?.[0]?.id ?? ""),
    customerAddressId: String(refs.customers?.[0]?.addresses?.[0]?.id ?? ""),
    routeId: String(refs.routes?.[0]?.id ?? ""),
    vehicleTypeId: String(refs.vehicleTypes?.[0]?.id ?? ""),
    scheduledPickupAt: pickupDefault,
    expectedDeliveryAt: "",
    serviceType: "FTL",
    priority: "STANDARD",
    paymentMode: "CREDIT",
    pickupAddress: refs.routes?.[0]?.originName || "",
    deliveryAddress: refs.customers?.[0]?.addresses?.[0]?.addressLine || refs.routes?.[0]?.destinationName || "",
    notes: "",
    enableOverride: false,
    manualOverrideAmount: "",
    overrideReason: "",
    items: [createEmptyBookingItem(String(defaultCategoryId))],
  };
}

export function formatCurrency(amount, currency = "INR") {
  const num = Number(amount || 0);
  try {
    return new Intl.NumberFormat("en-IN", {
      style: "currency",
      currency: currency || "INR",
      maximumFractionDigits: 2,
    }).format(num);
  } catch {
    return `${currency || "INR"} ${num.toFixed(2)}`;
  }
}

export function formatDateTime(value) {
  if (!value) return "—";
  const parsed = new Date(value);
  if (Number.isNaN(parsed.getTime())) return String(value);
  return parsed.toLocaleString("en-IN", {
    day: "2-digit",
    month: "short",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  });
}

export function downloadTextFile(filename, content, mimeType = "text/csv;charset=utf-8;") {
  const blob = new Blob([content], { type: mimeType });
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.download = filename;
  document.body.appendChild(anchor);
  anchor.click();
  document.body.removeChild(anchor);
  window.setTimeout(() => URL.revokeObjectURL(url), 500);
}

const escapeCsvCell = (val) => {
  const str = String(val ?? "");
  if (/[",\n\r]/.test(str)) {
    return `"${str.replace(/"/g, '""')}"`;
  }
  return str;
};

export function exportBookingsToCsv(bookings = []) {
  const headers = [
    "Booking Number",
    "Booking Date",
    "Customer Code",
    "Customer Name",
    "Route",
    "Origin",
    "Destination",
    "Distance (KM)",
    "Vehicle Type",
    "Service Type",
    "Priority",
    "Total Qty",
    "Total Weight (KG)",
    "Rate Card",
    "Freight Amount",
    "Currency",
    "Status",
  ];
  const lines = bookings.map((b) =>
    [
      b.bookingNumber,
      b.bookingDate,
      b.customerCode,
      b.customerName,
      b.routeName,
      b.originName,
      b.destinationName,
      b.distanceKm,
      b.vehicleTypeName,
      b.serviceType,
      b.priority,
      b.totalQuantity,
      b.totalWeightKg,
      b.quote?.rateCardCode || "",
      b.freightAmount,
      b.currency,
      b.status,
    ]
      .map(escapeCsvCell)
      .join(",")
  );
  return [headers.join(","), ...lines].join("\n");
}

export function exportImportErrorsToCsv(errors = []) {
  const headers = ["Row Number", "Booking Ref", "Field", "Raw Value", "Severity", "Error Message"];
  const lines = errors.map((err) =>
    [err.rowNumber, err.bookingRef, err.field, err.value, err.severity, err.message]
      .map(escapeCsvCell)
      .join(",")
  );
  return [headers.join(","), ...lines].join("\n");
}
