import { calculateFreightFromRateCards } from "../logisticsRateEngine";

const STORAGE_KEY = "ems_logistics_mock_v1";

function createInitialSeed() {
  const customers = [
    {
      id: 1,
      customerCode: "CUST-APX",
      customerName: "Apex Retail India Pvt Ltd",
      customerType: "CORPORATE",
      contactPerson: "Rohan Deshmukh",
      phone: "+91 98201 44120",
      email: "logistics@apexretail.in",
      creditLimit: 2500000,
      paymentTermsDays: 30,
      billingAddress: "Plot 18, Bhiwandi Logistics Park, Thane 421302",
      addresses: [
        {
          id: 101,
          label: "Bhiwandi Fulfilment Hub",
          addressLine: "Gate 4, Bhiwandi Logistics Park",
          city: "Thane",
          state: "Maharashtra",
          contactName: "Rohan Deshmukh",
          contactPhone: "+91 98201 44120",
          isDefault: true,
        },
        {
          id: 102,
          label: "Chakan Regional DC",
          addressLine: "MIDC Phase II, Sector C, Chakan",
          city: "Pune",
          state: "Maharashtra",
          contactName: "Meera Joshi",
          contactPhone: "+91 98204 88310",
          isDefault: false,
        },
      ],
    },
    {
      id: 2,
      customerCode: "CUST-ZNP",
      customerName: "Zenith Pharma Distributors",
      customerType: "ENTERPRISE",
      contactPerson: "Dr. Kavita Nair",
      phone: "+91 99450 21800",
      email: "coldchain@zenithpharma.co.in",
      creditLimit: 4000000,
      paymentTermsDays: 45,
      billingAddress: "Tower B, Electronic City Phase 1, Bengaluru 560100",
      addresses: [
        {
          id: 201,
          label: "Nelamangala Cold Store",
          addressLine: "Plot 7, Tumkur Road Cold Hub",
          city: "Bengaluru",
          state: "Karnataka",
          contactName: "Dr. Kavita Nair",
          contactPhone: "+91 99450 21800",
          isDefault: true,
        },
      ],
    },
    {
      id: 3,
      customerCode: "CUST-ORN",
      customerName: "Orion Auto Components Ltd",
      customerType: "CORPORATE",
      contactPerson: "Vikram Kulkarni",
      phone: "+91 97650 31045",
      email: "dispatch@orionauto.com",
      creditLimit: 1800000,
      paymentTermsDays: 30,
      billingAddress: "Sector 8, IMT Manesar, Gurugram 122051",
      addresses: [
        {
          id: 301,
          label: "IMT Manesar Plant 2",
          addressLine: "Sector 8, Plot 44, IMT Manesar",
          city: "Gurugram",
          state: "Haryana",
          contactName: "Vikram Kulkarni",
          contactPhone: "+91 97650 31045",
          isDefault: true,
        },
      ],
    },
    {
      id: 4,
      customerCode: "CUST-KVR",
      customerName: "Kaveri Agro & FMCG Exports",
      customerType: "SMB",
      contactPerson: "Arjun Reddy",
      phone: "+91 98490 77211",
      email: "supply@kaveriagro.in",
      creditLimit: 950000,
      paymentTermsDays: 15,
      billingAddress: "Shamshabad Cargo Zone, Hyderabad 501218",
      addresses: [
        {
          id: 401,
          label: "Shamshabad Agro Terminal",
          addressLine: "NH-44 Cargo Park, Shamshabad",
          city: "Hyderabad",
          state: "Telangana",
          contactName: "Arjun Reddy",
          contactPhone: "+91 98490 77211",
          isDefault: true,
        },
      ],
    },
  ];

  const locations = [
    { id: 1, code: "LOC-MUM", name: "Mumbai Bhiwandi Hub", city: "Thane", lat: 19.2967, lng: 73.0631, geofenceRadiusMeters: 300 },
    { id: 2, code: "LOC-PUN", name: "Pune Chakan DC", city: "Pune", lat: 18.7606, lng: 73.8636, geofenceRadiusMeters: 250 },
    { id: 3, code: "LOC-BLR", name: "Bengaluru Nelamangala Hub", city: "Bengaluru", lat: 13.0998, lng: 77.3924, geofenceRadiusMeters: 350 },
    { id: 4, code: "LOC-CHE", name: "Chennai Sriperumbudur Depot", city: "Chennai", lat: 12.9675, lng: 79.9419, geofenceRadiusMeters: 300 },
    { id: 5, code: "LOC-DEL", name: "Delhi Manesar Hub", city: "Gurugram", lat: 28.3568, lng: 76.9351, geofenceRadiusMeters: 350 },
    { id: 6, code: "LOC-HYD", name: "Hyderabad Shamshabad Hub", city: "Hyderabad", lat: 17.2543, lng: 78.4071, geofenceRadiusMeters: 300 },
  ];

  const routes = [
    {
      id: 1,
      routeCode: "RT-MUM-PUN",
      routeName: "Mumbai ↔ Pune Express",
      originLocationId: 1,
      originName: "Mumbai Bhiwandi Hub",
      destinationLocationId: 2,
      destinationName: "Pune Chakan DC",
      totalDistanceKm: 155,
      estimatedDurationMinutes: 210,
      routeType: "EXPRESS",
      isActive: true,
    },
    {
      id: 2,
      routeCode: "RT-MUM-BLR",
      routeName: "Mumbai ↔ Bengaluru Trunk",
      originLocationId: 1,
      originName: "Mumbai Bhiwandi Hub",
      destinationLocationId: 3,
      destinationName: "Bengaluru Nelamangala Hub",
      totalDistanceKm: 985,
      estimatedDurationMinutes: 1080,
      routeType: "LONG_HAUL",
      isActive: true,
    },
    {
      id: 3,
      routeCode: "RT-CHE-BLR",
      routeName: "Chennai ↔ Bengaluru Corridor",
      originLocationId: 4,
      originName: "Chennai Sriperumbudur Depot",
      destinationLocationId: 3,
      destinationName: "Bengaluru Nelamangala Hub",
      totalDistanceKm: 345,
      estimatedDurationMinutes: 390,
      routeType: "STANDARD",
      isActive: true,
    },
    {
      id: 4,
      routeCode: "RT-DEL-MUM",
      routeName: "Delhi Manesar ↔ Mumbai Corridor",
      originLocationId: 5,
      originName: "Delhi Manesar Hub",
      destinationLocationId: 1,
      destinationName: "Mumbai Bhiwandi Hub",
      totalDistanceKm: 1380,
      estimatedDurationMinutes: 1560,
      routeType: "LONG_HAUL",
      isActive: true,
    },
    {
      id: 5,
      routeCode: "RT-PUN-HYD",
      routeName: "Pune ↔ Hyderabad Line",
      originLocationId: 2,
      originName: "Pune Chakan DC",
      destinationLocationId: 6,
      destinationName: "Hyderabad Shamshabad Hub",
      totalDistanceKm: 560,
      estimatedDurationMinutes: 630,
      routeType: "STANDARD",
      isActive: true,
    },
  ];

  const vehicleTypes = [
    { id: 1, code: "VT-14FT", name: "14ft Eicher Canter", maxWeightKg: 3500, maxVolumeCbm: 18, isRefrigerated: false },
    { id: 2, code: "VT-20FT", name: "20ft Closed Container", maxWeightKg: 7500, maxVolumeCbm: 32, isRefrigerated: false },
    { id: 3, code: "VT-32SXL", name: "32ft SXL Multi-Axle", maxWeightKg: 15000, maxVolumeCbm: 58, isRefrigerated: false },
    { id: 4, code: "VT-REEF", name: "Reefer Van (2–8°C)", maxWeightKg: 5000, maxVolumeCbm: 22, isRefrigerated: true },
  ];

  const materialCategories = [
    { id: 1, code: "MAT-FMCG", name: "FMCG & Retail Cartons", isHazmat: false, requiresColdChain: false },
    { id: 2, code: "MAT-PHRM", name: "Pharmaceuticals (2–8°C)", isHazmat: false, requiresColdChain: true },
    { id: 3, code: "MAT-AUTO", name: "Automotive Spare Parts", isHazmat: false, requiresColdChain: false },
    { id: 4, code: "MAT-ELEC", name: "Industrial Electronics", isHazmat: false, requiresColdChain: false },
    { id: 5, code: "MAT-HAZM", name: "Hazmat Class 3 Solvents", isHazmat: true, requiresColdChain: false },
  ];

  const taxCharges = [
    { id: 1, code: "FSC-08", name: "Fuel Surcharge", calculationType: "PERCENTAGE", rate: 8, isActive: true },
    { id: 2, code: "GST-12", name: "Freight GST (12%)", calculationType: "PERCENTAGE", rate: 12, isActive: true },
    { id: 3, code: "DOC-FEE", name: "LR & Docket Handling", calculationType: "FLAT", rate: 250, isActive: true },
  ];

  const rateCards = [
    {
      id: 1,
      rateCardCode: "RC-APX-MUMPUN",
      rateCardName: "Apex Express Mumbai-Pune Slab",
      customerId: 1,
      routeId: 1,
      vehicleTypeId: null,
      materialCategoryId: null,
      pricingModel: "SLAB_WEIGHT",
      baseRate: 4200,
      minimumCharge: 5500,
      currency: "INR",
      effectiveFrom: "2026-01-01",
      effectiveTo: null,
      priority: 1,
      isActive: true,
      slabs: [
        { fromValue: 0, toValue: 1000, ratePerUnit: 3.2, fixedCharge: 0, unitType: "KG" },
        { fromValue: 1000.01, toValue: 5000, ratePerUnit: 2.65, fixedCharge: 400, unitType: "KG" },
        { fromValue: 5000.01, toValue: 20000, ratePerUnit: 2.1, fixedCharge: 900, unitType: "KG" },
      ],
    },
    {
      id: 2,
      rateCardCode: "RC-ZNP-COLD",
      rateCardName: "Zenith Pharma Cold-Chain Per KM",
      customerId: 2,
      routeId: null,
      vehicleTypeId: 4,
      materialCategoryId: 2,
      pricingModel: "PER_KM",
      baseRate: 54,
      minimumCharge: 8500,
      currency: "INR",
      effectiveFrom: "2026-01-01",
      effectiveTo: null,
      priority: 1,
      isActive: true,
      slabs: [],
    },
    {
      id: 3,
      rateCardCode: "RC-32SXL-CORR",
      rateCardName: "32ft Long-Haul Corridor Tariff",
      customerId: null,
      routeId: null,
      vehicleTypeId: 3,
      materialCategoryId: null,
      pricingModel: "PER_KM",
      baseRate: 46,
      minimumCharge: 12000,
      currency: "INR",
      effectiveFrom: "2026-01-01",
      effectiveTo: null,
      priority: 2,
      isActive: true,
      slabs: [],
    },
    {
      id: 4,
      rateCardCode: "RC-STD-DIST",
      rateCardName: "Standard Distance Slab (All India)",
      customerId: null,
      routeId: null,
      vehicleTypeId: null,
      materialCategoryId: null,
      pricingModel: "SLAB_DISTANCE",
      baseRate: 1800,
      minimumCharge: 3500,
      currency: "INR",
      effectiveFrom: "2026-01-01",
      effectiveTo: null,
      priority: 10,
      isActive: true,
      slabs: [
        { fromValue: 0, toValue: 250, ratePerUnit: 34, fixedCharge: 0, unitType: "KM" },
        { fromValue: 250.01, toValue: 700, ratePerUnit: 31, fixedCharge: 500, unitType: "KM" },
        { fromValue: 700.01, toValue: 2500, ratePerUnit: 28, fixedCharge: 1200, unitType: "KM" },
      ],
    },
  ];

  const makeBooking = ({
    id,
    bookingNumber,
    bookingDate,
    scheduledPickupAt,
    expectedDeliveryAt,
    customerId,
    routeId,
    vehicleTypeId,
    serviceType,
    priority,
    paymentMode,
    status,
    items,
    notes,
    consignmentCount = 0,
    manualOverrideAmount = null,
    overrideReason = "",
  }) => {
    const customer = customers.find((c) => c.id === customerId) || customers[0];
    const route = routes.find((r) => r.id === routeId) || routes[0];
    const vehicleType = vehicleTypes.find((v) => v.id === vehicleTypeId) || vehicleTypes[0];
    const defaultAddress = customer.addresses?.[0];
    const normalizedItems = items.map((item, idx) => {
      const cat = materialCategories.find((m) => m.id === item.materialCategoryId) || materialCategories[0];
      return {
        id: `itm-${id}-${idx + 1}`,
        lineNo: idx + 1,
        skuCode: item.skuCode || `SKU-${id}0${idx + 1}`,
        description: item.description,
        materialCategoryId: cat.id,
        materialCategoryCode: cat.code,
        materialCategoryName: cat.name,
        quantity: Number(item.quantity),
        unitType: item.unitType || "BOX",
        weightKg: Number(item.weightKg),
        volumeCbm: Number(item.volumeCbm || 1.2),
        declaredValue: Number(item.declaredValue || 50000),
        isFragile: Boolean(item.isFragile),
        isHazmat: Boolean(item.isHazmat || cat.isHazmat),
      };
    });

    const totalQuantity = normalizedItems.reduce((s, x) => s + x.quantity, 0);
    const totalWeightKg = normalizedItems.reduce((s, x) => s + x.weightKg, 0);
    const totalVolumeCbm = Math.round(normalizedItems.reduce((s, x) => s + x.volumeCbm, 0) * 100) / 100;

    const quote = calculateFreightFromRateCards({
      customerId: customer.id,
      routeId: route.id,
      vehicleTypeId: vehicleType.id,
      materialCategoryId: normalizedItems[0]?.materialCategoryId ?? null,
      distanceKm: route.totalDistanceKm,
      weightKg: totalWeightKg,
      manualOverrideAmount,
      overrideReason,
      referenceDate: bookingDate,
      rateCards,
      taxCharges,
    });

    return {
      id,
      bookingNumber,
      bookingDate,
      scheduledPickupAt,
      expectedDeliveryAt,
      customerId: customer.id,
      customerCode: customer.customerCode,
      customerName: customer.customerName,
      customerAddressId: defaultAddress?.id || null,
      pickupAddress: `${route.originName} — Dock 2`,
      deliveryAddress: defaultAddress ? `${defaultAddress.label}, ${defaultAddress.city}` : route.destinationName,
      routeId: route.id,
      routeCode: route.routeCode,
      routeName: route.routeName,
      originName: route.originName,
      destinationName: route.destinationName,
      distanceKm: route.totalDistanceKm,
      vehicleTypeId: vehicleType.id,
      vehicleTypeCode: vehicleType.code,
      vehicleTypeName: vehicleType.name,
      serviceType,
      priority,
      paymentMode,
      status,
      items: normalizedItems,
      totalQuantity,
      totalWeightKg,
      totalVolumeCbm,
      quote,
      freightAmount: quote.finalTotal,
      currency: quote.currency,
      notes: notes || "",
      consignmentCount,
      createdBy: "ops.manager@peoplehrsync.com",
      createdAt: `${bookingDate}T08:30:00Z`,
      updatedAt: `${bookingDate}T09:15:00Z`,
    };
  };

  const todayIso = new Date().toISOString().slice(0, 10);

  const bookings = [
    makeBooking({
      id: 5001,
      bookingNumber: "BK-2026-0101",
      bookingDate: todayIso,
      scheduledPickupAt: `${todayIso}T10:00`,
      expectedDeliveryAt: "2026-12-10T16:30",
      customerId: 1,
      routeId: 1,
      vehicleTypeId: 1,
      serviceType: "EXPRESS",
      priority: "URGENT",
      paymentMode: "CREDIT",
      status: "CONFIRMED",
      consignmentCount: 1,
      items: [
        { skuCode: "APX-440", description: "Apparel Seasonal Cartons", materialCategoryId: 1, quantity: 48, unitType: "CARTON", weightKg: 1450, volumeCbm: 6.8, declaredValue: 420000 },
        { skuCode: "APX-441", description: "POS Display Stands", materialCategoryId: 1, quantity: 12, unitType: "PALLET", weightKg: 620, volumeCbm: 3.4, declaredValue: 95000, isFragile: true },
      ],
      notes: "Gate pass pre-approved for Chakan Dock B.",
    }),
    makeBooking({
      id: 5002,
      bookingNumber: "BK-2026-0102",
      bookingDate: "2026-12-09",
      scheduledPickupAt: "2026-12-10T14:00",
      expectedDeliveryAt: "2026-12-11T10:00",
      customerId: 2,
      routeId: 2,
      vehicleTypeId: 4,
      serviceType: "COLD_CHAIN",
      priority: "CRITICAL",
      paymentMode: "CREDIT",
      status: "PENDING_APPROVAL",
      items: [
        { skuCode: "ZNP-901", description: "Biologics Thermal Totes (2-8C)", materialCategoryId: 2, quantity: 32, unitType: "BOX", weightKg: 2100, volumeCbm: 11.2, declaredValue: 1850000, isFragile: true },
      ],
      notes: "Continuous temperature logger mandatory.",
    }),
    makeBooking({
      id: 5003,
      bookingNumber: "BK-2026-0103",
      bookingDate: "2026-12-08",
      scheduledPickupAt: "2026-12-09T09:00",
      expectedDeliveryAt: "2026-12-10T18:00",
      customerId: 3,
      routeId: 4,
      vehicleTypeId: 3,
      serviceType: "FTL",
      priority: "STANDARD",
      paymentMode: "CREDIT",
      status: "DISPATCHED",
      consignmentCount: 2,
      items: [
        { skuCode: "ORN-710", description: "CNC Brake Caliper Pallets", materialCategoryId: 3, quantity: 24, unitType: "PALLET", weightKg: 11200, volumeCbm: 26.5, declaredValue: 960000 },
      ],
      notes: "Escort seal #99182 applied at Manesar.",
    }),
    makeBooking({
      id: 5004,
      bookingNumber: "BK-2026-0104",
      bookingDate: "2026-12-10",
      scheduledPickupAt: "2026-12-11T08:00",
      expectedDeliveryAt: "2026-12-11T20:00",
      customerId: 4,
      routeId: 5,
      vehicleTypeId: 2,
      serviceType: "LTL",
      priority: "STANDARD",
      paymentMode: "PREPAID",
      status: "DRAFT",
      items: [
        { skuCode: "KVR-205", description: "Packaged Organic Rice Bags", materialCategoryId: 1, quantity: 110, unitType: "BAG", weightKg: 2750, volumeCbm: 9.0, declaredValue: 195000 },
      ],
      notes: "Awaiting customer PO confirmation.",
    }),
    makeBooking({
      id: 5005,
      bookingNumber: "BK-2026-0105",
      bookingDate: "2026-12-08",
      scheduledPickupAt: "2026-12-10T11:30",
      expectedDeliveryAt: "2026-12-10T19:00",
      customerId: 1,
      routeId: 3,
      vehicleTypeId: 2,
      serviceType: "FTL",
      priority: "STANDARD",
      paymentMode: "CREDIT",
      status: "CONFIRMED",
      consignmentCount: 1,
      items: [
        { skuCode: "APX-512", description: "LED Smart Signage Units", materialCategoryId: 4, quantity: 18, unitType: "BOX", weightKg: 3400, volumeCbm: 14.5, declaredValue: 740000, isFragile: true },
      ],
      notes: "Forklift unloading required at Nelamangala.",
    }),
    makeBooking({
      id: 5006,
      bookingNumber: "BK-2026-0106",
      bookingDate: "2026-12-07",
      scheduledPickupAt: "2026-12-08T07:00",
      expectedDeliveryAt: "2026-12-09T14:00",
      customerId: 3,
      routeId: 2,
      vehicleTypeId: 3,
      serviceType: "FTL",
      priority: "URGENT",
      paymentMode: "CREDIT",
      status: "COMPLETED",
      consignmentCount: 1,
      items: [
        { skuCode: "ORN-889", description: "Transmission Assemblies", materialCategoryId: 3, quantity: 16, unitType: "PALLET", weightKg: 9800, volumeCbm: 22.0, declaredValue: 1320000 },
      ],
      notes: "POD verified without discrepancies.",
    }),
    makeBooking({
      id: 5007,
      bookingNumber: "BK-2026-0107",
      bookingDate: "2026-12-06",
      scheduledPickupAt: "2026-12-07T15:00",
      expectedDeliveryAt: "2026-12-08T11:00",
      customerId: 4,
      routeId: 1,
      vehicleTypeId: 1,
      serviceType: "LTL",
      priority: "STANDARD",
      paymentMode: "TO_PAY",
      status: "CANCELLED",
      items: [
        { skuCode: "KVR-110", description: "Spice Bulk Sacks", materialCategoryId: 1, quantity: 40, unitType: "BAG", weightKg: 1000, volumeCbm: 4.2, declaredValue: 82000 },
      ],
      notes: "Cancelled by customer due to schedule shift.",
    }),
    makeBooking({
      id: 5008,
      bookingNumber: "BK-2026-0108",
      bookingDate: "2026-12-10",
      scheduledPickupAt: "2026-12-11T06:30",
      expectedDeliveryAt: "2026-12-11T22:00",
      customerId: 2,
      routeId: 3,
      vehicleTypeId: 4,
      serviceType: "COLD_CHAIN",
      priority: "URGENT",
      paymentMode: "CREDIT",
      status: "PENDING_APPROVAL",
      manualOverrideAmount: 22500,
      overrideReason: "Contracted Q4 cold-chain surge cap",
      items: [
        { skuCode: "ZNP-944", description: "Diagnostic Reagents Kit", materialCategoryId: 2, quantity: 20, unitType: "BOX", weightKg: 940, volumeCbm: 5.5, declaredValue: 610000, isFragile: true },
      ],
      notes: "Manual freight cap applied per Q4 SLA.",
    }),
  ];

  return {
    version: 1,
    nextBookingId: 5009,
    nextBookingSeq: 109,
    customers,
    locations,
    routes,
    vehicleTypes,
    materialCategories,
    taxCharges,
    rateCards,
    bookings,
  };
}

function loadStore() {
  if (typeof window === "undefined") {
    return createInitialSeed();
  }
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY);
    if (!raw) {
      const seed = createInitialSeed();
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(seed));
      return seed;
    }
    const parsed = JSON.parse(raw);
    if (!parsed || !Array.isArray(parsed.bookings)) {
      const seed = createInitialSeed();
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(seed));
      return seed;
    }
    return parsed;
  } catch {
    return createInitialSeed();
  }
}

function saveStore(store) {
  if (typeof window !== "undefined") {
    try {
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(store));
    } catch {
      // Ignore quota errors in sandboxed/private mode.
    }
  }
  return store;
}

export const logisticsMockStore = {
  getState: () => loadStore(),
  updateState: (updater) => {
    const current = loadStore();
    const next = updater(current);
    return saveStore(next);
  },
  reset: () => {
    const seed = createInitialSeed();
    return saveStore(seed);
  },
};
