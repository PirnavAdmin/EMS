const STEP_STORAGE_KEY = "ems_logistics_stepflow_v1";

export const LOGISTICS_STEP_FLOWS = {
  booking: {
    id: "booking",
    sequential: true,
    steps: [
      {
        key: "booking",
        label: "Booking",
        to: "/logistics/bookings",
        lockReason: "",
        moduleIds: [1005],
        moduleNames: ["Booking Management"],
      },
      {
        key: "consignment",
        label: "Consignment & LR",
        to: "/logistics/consignments",
        lockReason: "Save at least one booking to unlock Consignment & LR.",
        moduleIds: [1005, 1004],
        moduleNames: ["Booking Management", "Consignments & LR", "LogisticsShipments"],
      },
    ],
  },
  driverApp: {
    id: "driverApp",
    sequential: false,
    steps: [
      {
        key: "driver-app",
        label: "Driver mobile app",
        to: "/logistics/driver-app",
        moduleIds: [1008],
        moduleNames: ["Driver Mobile App", "LogisticsDrivers"],
      },
      {
        key: "pod-sync",
        label: "POD and offline sync",
        to: "/logistics/pod-sync",
        moduleIds: [1008, 1011, 1007],
        moduleNames: ["Driver Mobile App", "POD & Offline Sync", "LogisticsDeliveryProof", "LogisticsDrivers"],
      },
      {
        key: "ems-tickets",
        label: "Exceptions and EMS tickets",
        to: "/logistics/ems-tickets",
        moduleIds: [1008, 1011],
        moduleNames: ["Driver Mobile App", "Exceptions & EMS Tickets", "LogisticsDeliveryProof"],
      },
    ],
  },
  warehouse: {
    id: "warehouse",
    sequential: false,
    steps: [
      {
        key: "inbound",
        label: "Warehouse and inbound",
        to: "/logistics/warehouse/inbound",
        moduleIds: [1009],
        moduleNames: ["Warehouse Management", "Warehouse Inbound", "LogisticsWarehouse"],
      },
      {
        key: "outbound",
        label: "Outbound and inventory",
        to: "/logistics/warehouse/outbound",
        moduleIds: [1009, 1010],
        moduleNames: ["Warehouse Management", "Outbound & Inventory", "LogisticsWarehouse", "LogisticsInventory"],
      },
    ],
  },
  reports: {
    id: "reports",
    sequential: false,
    steps: [
      {
        key: "reports",
        label: "Reports",
        to: "/logistics/reports",
        moduleIds: [1013],
        moduleNames: ["Logistics Reports"],
      },
      {
        key: "documents",
        label: "Documents & Contracts",
        to: "/logistics/documents",
        moduleIds: [1013, 1003, 1004, 1009, 1010],
        moduleNames: ["Logistics Reports", "Documents & Contracts"],
      },
    ],
  },
};

export function readStepFlowState() {
  if (typeof window === "undefined") {
    return { completedSteps: {} };
  }
  try {
    const raw = window.localStorage.getItem(STEP_STORAGE_KEY);
    if (!raw) return { completedSteps: {} };
    const parsed = JSON.parse(raw);
    return parsed && typeof parsed.completedSteps === "object"
      ? parsed
      : { completedSteps: {} };
  } catch {
    return { completedSteps: {} };
  }
}

export function markWorkflowStepDone(flowId, stepKey, done = true) {
  const state = readStepFlowState();
  const prevFlow = state.completedSteps?.[flowId] || {};
  const nextState = {
    ...state,
    completedSteps: {
      ...state.completedSteps,
      [flowId]: {
        ...prevFlow,
        [stepKey]: Boolean(done),
      },
    },
  };
  if (typeof window !== "undefined") {
    try {
      window.localStorage.setItem(STEP_STORAGE_KEY, JSON.stringify(nextState));
    } catch {
      // Ignore storage quota issues.
    }
  }
  return nextState;
}

export function resetWorkflowProgress(flowId) {
  const state = readStepFlowState();
  const nextState = {
    ...state,
    completedSteps: {
      ...state.completedSteps,
      [flowId]: {},
    },
  };
  if (typeof window !== "undefined") {
    try {
      window.localStorage.setItem(STEP_STORAGE_KEY, JSON.stringify(nextState));
    } catch {
      // Ignore storage quota issues.
    }
  }
  return nextState;
}
