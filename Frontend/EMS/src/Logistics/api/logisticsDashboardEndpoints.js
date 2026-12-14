const BASE = "/LogisticsDashboard";

const LOGISTICS_DASHBOARD_API = {
  SUMMARY: BASE,
  RECENT_TRIPS: `${BASE}/trips/recent`,
  ACTIVE_DISPATCHES: `${BASE}/dispatches/active`,
  FLEET_AVAILABILITY: `${BASE}/fleet/availability`,
  DRIVER_AVAILABILITY: `${BASE}/drivers/availability`,
  PENDING_DELIVERIES: `${BASE}/deliveries/pending`,
  BRANCH_PERFORMANCE: `${BASE}/branches/performance`,
  ALERTS: `${BASE}/alerts`,
  RECENT_ACTIVITIES: `${BASE}/activities/recent`,
  EXPORT: (reportType) => `${BASE}/exports/${encodeURIComponent(reportType)}`,
  DOWNLOAD: (reportType) => `${BASE}/downloads/${encodeURIComponent(reportType)}`,
};

export default LOGISTICS_DASHBOARD_API;
