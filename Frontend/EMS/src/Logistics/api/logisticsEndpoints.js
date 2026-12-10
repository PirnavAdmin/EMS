const LOGISTICS_BASE = "/logistics";

export const LOGISTICS_API = {
  SETTINGS: {
    GET: `${LOGISTICS_BASE}/settings`,
    UPDATE: `${LOGISTICS_BASE}/settings`,
  },
  NUMBER_SEQUENCES: {
    LIST: `${LOGISTICS_BASE}/number-sequences`,
    CREATE: `${LOGISTICS_BASE}/number-sequences`,
    UPDATE: (id) => `${LOGISTICS_BASE}/number-sequences/${id}`,
    PREVIEW: (key) => `${LOGISTICS_BASE}/number-sequences/${encodeURIComponent(String(key || "").trim())}/preview`,
  },
  MASTERS: {
    VEHICLE_TYPES: {
      LIST: `${LOGISTICS_BASE}/masters/vehicle-types`,
      CREATE: `${LOGISTICS_BASE}/masters/vehicle-types`,
      UPDATE: (id) => `${LOGISTICS_BASE}/masters/vehicle-types/${id}`,
      DELETE: (id) => `${LOGISTICS_BASE}/masters/vehicle-types/${id}`,
    },
    MATERIAL_CATEGORIES: {
      LIST: `${LOGISTICS_BASE}/masters/material-categories`,
      CREATE: `${LOGISTICS_BASE}/masters/material-categories`,
      UPDATE: (id) => `${LOGISTICS_BASE}/masters/material-categories/${id}`,
      DELETE: (id) => `${LOGISTICS_BASE}/masters/material-categories/${id}`,
    },
    CUSTOMERS: {
      LIST: `${LOGISTICS_BASE}/masters/customers`,
      BY_ID: (id) => `${LOGISTICS_BASE}/masters/customers/${id}`,
      CREATE: `${LOGISTICS_BASE}/masters/customers`,
      UPDATE: (id) => `${LOGISTICS_BASE}/masters/customers/${id}`,
      DELETE: (id) => `${LOGISTICS_BASE}/masters/customers/${id}`,
      ADDRESSES: (customerId) => `${LOGISTICS_BASE}/masters/customers/${customerId}/addresses`,
      UPDATE_ADDRESS: (customerId, addressId) =>
        `${LOGISTICS_BASE}/masters/customers/${customerId}/addresses/${addressId}`,
      DELETE_ADDRESS: (customerId, addressId) =>
        `${LOGISTICS_BASE}/masters/customers/${customerId}/addresses/${addressId}`,
    },
    BRANCHES: `${LOGISTICS_BASE}/masters/branches`,
    LOCATIONS: {
      LIST: `${LOGISTICS_BASE}/masters/locations`,
      BY_ID: (id) => `${LOGISTICS_BASE}/masters/locations/${id}`,
      CREATE: `${LOGISTICS_BASE}/masters/locations`,
      UPDATE: (id) => `${LOGISTICS_BASE}/masters/locations/${id}`,
      DELETE: (id) => `${LOGISTICS_BASE}/masters/locations/${id}`,
      CHECK_GEOFENCE: (id) => `${LOGISTICS_BASE}/masters/locations/${id}/check-geofence`,
    },
    ROUTES: {
      LIST: `${LOGISTICS_BASE}/masters/routes`,
      BY_ID: (id) => `${LOGISTICS_BASE}/masters/routes/${id}`,
      CREATE: `${LOGISTICS_BASE}/masters/routes`,
      UPDATE: (id) => `${LOGISTICS_BASE}/masters/routes/${id}`,
      DELETE: (id) => `${LOGISTICS_BASE}/masters/routes/${id}`,
    },
    RATE_CARDS: {
      LIST: `${LOGISTICS_BASE}/masters/rate-cards`,
      BY_ID: (id) => `${LOGISTICS_BASE}/masters/rate-cards/${id}`,
      CREATE: `${LOGISTICS_BASE}/masters/rate-cards`,
      UPDATE: (id) => `${LOGISTICS_BASE}/masters/rate-cards/${id}`,
      DELETE: (id) => `${LOGISTICS_BASE}/masters/rate-cards/${id}`,
      CALCULATE_QUOTE: `${LOGISTICS_BASE}/masters/rate-cards/calculate-quote`,
    },
    TAX_CHARGES: {
      LIST: `${LOGISTICS_BASE}/masters/tax-charges`,
      CREATE: `${LOGISTICS_BASE}/masters/tax-charges`,
      UPDATE: (id) => `${LOGISTICS_BASE}/masters/tax-charges/${id}`,
      DELETE: (id) => `${LOGISTICS_BASE}/masters/tax-charges/${id}`,
    },
    RATE_OVERRIDE_AUDITS: {
      LIST: `${LOGISTICS_BASE}/masters/rate-override-audits`,
      CREATE: `${LOGISTICS_BASE}/masters/rate-override-audits`,
    },
  },
  FLEET: {
    VEHICLES: {
      LIST: `${LOGISTICS_BASE}/fleet/vehicles`,
      BY_ID: (id) => `${LOGISTICS_BASE}/fleet/vehicles/${id}`,
      CREATE: `${LOGISTICS_BASE}/fleet/vehicles`,
      UPDATE: (id) => `${LOGISTICS_BASE}/fleet/vehicles/${id}`,
      DELETE: (id) => `${LOGISTICS_BASE}/fleet/vehicles/${id}`,
      STATUS: (id) => `${LOGISTICS_BASE}/fleet/vehicles/${id}/status`,
    },
    DOCUMENTS: {
      LIST: (vehicleId) => `${LOGISTICS_BASE}/fleet/vehicles/${vehicleId}/documents`,
      CREATE: (vehicleId) => `${LOGISTICS_BASE}/fleet/vehicles/${vehicleId}/documents`,
      VERIFY: (docId) => `${LOGISTICS_BASE}/fleet/documents/${docId}/verify`,
      DOWNLOAD: (docId) => `${LOGISTICS_BASE}/fleet/documents/${docId}/download`,
      DELETE: (docId) => `${LOGISTICS_BASE}/fleet/documents/${docId}`,
    },
    MAINTENANCE: {
      LIST: (vehicleId) => `${LOGISTICS_BASE}/fleet/vehicles/${vehicleId}/maintenance`,
      ALL: `${LOGISTICS_BASE}/fleet/maintenance`,
      CREATE: (vehicleId) => `${LOGISTICS_BASE}/fleet/vehicles/${vehicleId}/maintenance`,
      COMPLETE: (id) => `${LOGISTICS_BASE}/fleet/maintenance/${id}/complete`,
    },
    FUEL_LOGS: {
      LIST: (vehicleId) => `${LOGISTICS_BASE}/fleet/vehicles/${vehicleId}/fuel-logs`,
      CREATE: (vehicleId) => `${LOGISTICS_BASE}/fleet/vehicles/${vehicleId}/fuel-logs`,
      DELETE: (id) => `${LOGISTICS_BASE}/fleet/fuel-logs/${id}`,
    },
  },
  DRIVERS: {
    ELIGIBLE_EMPLOYEES: `${LOGISTICS_BASE}/drivers/eligible-employees`,
    LIST: `${LOGISTICS_BASE}/drivers`,
    BY_ID: (id) => `${LOGISTICS_BASE}/drivers/${id}`,
    CREATE: `${LOGISTICS_BASE}/drivers`,
    UPDATE: (id) => `${LOGISTICS_BASE}/drivers/${id}`,
    DELETE: (id) => `${LOGISTICS_BASE}/drivers/${id}`,
    LICENCES: {
      LIST: (driverId) => `${LOGISTICS_BASE}/drivers/${driverId}/licences`,
      CREATE: (driverId) => `${LOGISTICS_BASE}/drivers/${driverId}/licences`,
      VERIFY: (licenceId) => `${LOGISTICS_BASE}/drivers/licences/${licenceId}/verify`,
      DELETE: (licenceId) => `${LOGISTICS_BASE}/drivers/licences/${licenceId}`,
    },
    ASSIGNMENTS: {
      LIST: (driverId) => `${LOGISTICS_BASE}/drivers/${driverId}/assignments`,
      CREATE: (driverId) => `${LOGISTICS_BASE}/drivers/${driverId}/assignments`,
      RELEASE: (assignmentId) => `${LOGISTICS_BASE}/drivers/assignments/${assignmentId}/end`,
    },
    DUTY_LOGS: {
      LIST: (driverId) => `${LOGISTICS_BASE}/drivers/${driverId}/duty-logs`,
      START: (driverId) => `${LOGISTICS_BASE}/drivers/${driverId}/duty-logs/start`,
      END: (dutyLogId) => `${LOGISTICS_BASE}/drivers/duty-logs/${dutyLogId}/end`,
    },
  },
  COMPLIANCE: {
    TEMPLATES: {
      LIST: `${LOGISTICS_BASE}/compliance/inspection-templates`,
      CREATE: `${LOGISTICS_BASE}/compliance/inspection-templates`,
      UPDATE: (id) => `${LOGISTICS_BASE}/compliance/inspection-templates/${id}`,
      DELETE: (id) => `${LOGISTICS_BASE}/compliance/inspection-templates/${id}`,
    },
    INSPECTIONS: {
      LIST: `${LOGISTICS_BASE}/compliance/inspections`,
      CREATE: `${LOGISTICS_BASE}/compliance/inspections`,
      CLEAR_BLOCK: (id) => `${LOGISTICS_BASE}/compliance/inspections/${id}/signoff`,
    },
    INCIDENTS: {
      LIST: `${LOGISTICS_BASE}/compliance/incidents`,
      CREATE: `${LOGISTICS_BASE}/compliance/incidents`,
      UPDATE: (id) => `${LOGISTICS_BASE}/compliance/incidents/${id}`,
      CLOSE: (id) => `${LOGISTICS_BASE}/compliance/incidents/${id}/close`,
    },
    CLAIMS: {
      LIST: `${LOGISTICS_BASE}/compliance/insurance-claims`,
      CREATE: `${LOGISTICS_BASE}/compliance/insurance-claims`,
      UPDATE: (id) => `${LOGISTICS_BASE}/compliance/insurance-claims/${id}`,
      APPROVE: (id) => `${LOGISTICS_BASE}/compliance/insurance-claims/${id}/approve`,
    },
    VIOLATIONS: {
      LIST: `${LOGISTICS_BASE}/compliance/safety-violations`,
      CREATE: `${LOGISTICS_BASE}/compliance/safety-violations`,
      UPDATE: (id) => `${LOGISTICS_BASE}/compliance/safety-violations/${id}`,
      CLOSE: (id) => `${LOGISTICS_BASE}/compliance/safety-violations/${id}/close`,
    },
    EXPIRY_ALERTS: {
      LIST: `${LOGISTICS_BASE}/compliance/expiry-alerts`,
      SCAN: `${LOGISTICS_BASE}/compliance/expiry-alerts/scan`,
      ACKNOWLEDGE: (id) => `${LOGISTICS_BASE}/compliance/expiry-alerts/${id}/resolve`,
    },
  },
  ELIGIBILITY: {
    CHECK: `${LOGISTICS_BASE}/eligibility/check`,
  },
};

export default LOGISTICS_API;
