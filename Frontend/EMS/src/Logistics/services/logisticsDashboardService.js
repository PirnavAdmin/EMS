import axiosInstance from "../../api/axiosInstance";
import { API as ENDPOINTS } from "../../api/endpoints";
import { createDashboardReportClient } from "./logisticsDashboardReports";

const API = ENDPOINTS.LOGISTICS.LEGACY_DASHBOARD;

const ensureSuccess = (body) => {
  if (body?.success === false) throw new Error(body.message || "The Logistics Dashboard request failed.");
  return body;
};

const get = (url, params, signal) => axiosInstance.get(url, {
  params,
  signal,
  skipCache: true,
});

const readSummary = async (params, signal) => {
  const body = ensureSuccess((await get(API.SUMMARY, params, signal)).data);
  return body?.data ?? body;
};

const readPaged = async (url, params, signal) => {
  const body = ensureSuccess((await get(url, params, signal)).data);
  const data = body?.data ?? body;
  return {
    rows: Array.isArray(data) ? data : [],
    pagination: body?.pagination ?? null,
  };
};

const readBranches = async (params, signal) => {
  const body = ensureSuccess((await get(API.BRANCH_PERFORMANCE, params, signal)).data);
  const data = body?.data ?? body;
  return Array.isArray(data) ? data : [];
};

const dashboardReports = createDashboardReportClient({
  get: (url, config) => axiosInstance.get(url, config),
  endpoints: { export: API.EXPORT, download: API.DOWNLOAD },
});

const logisticsDashboardService = {
  summary: (params, signal) => readSummary(params, signal),
  recentTrips: (params, signal) => readPaged(API.RECENT_TRIPS, params, signal),
  activeDispatches: (params, signal) => readPaged(API.ACTIVE_DISPATCHES, params, signal),
  fleetAvailability: (params, signal) => readPaged(API.FLEET_AVAILABILITY, params, signal),
  driverAvailability: (params, signal) => readPaged(API.DRIVER_AVAILABILITY, params, signal),
  pendingDeliveries: (params, signal) => readPaged(API.PENDING_DELIVERIES, params, signal),
  branchPerformance: (params, signal) => readBranches(params, signal),
  alerts: (params, signal) => readPaged(API.ALERTS, params, signal),
  recentActivities: (params, signal) => readPaged(API.RECENT_ACTIVITIES, params, signal),
  export: dashboardReports.export,
  download: dashboardReports.download,
};

export default logisticsDashboardService;
