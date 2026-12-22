import axiosInstance from "../../api/axiosInstance";
import { API } from "../../api/endpoints";
const LOGISTICS_API = API.LOGISTICS;

const unwrap = (response) => {
  const body = response?.data;
  if (body?.success === false) throw new Error(body.message || "The Logistics report request failed.");
  return body?.data ?? body ?? null;
};

const get = async (url, params = {}) => axiosInstance.get(url, {
  params,
  skipCache: true,
});

const getList = async (url, params = {}) => {
  const response = await get(url, params);
  const body = response.data || {};
  if (body.success === false) throw new Error(body.message || "The Logistics report request failed.");
  const payload = body.data ?? body;
  const rows = Array.isArray(payload)
    ? payload
    : ["items", "rows", "results", "records"].map((key) => payload?.[key]).find(Array.isArray) || [];
  return {
    data: rows,
    pagination: body.pagination || payload?.pagination || null,
    success: body.success !== false,
    message: body.message || "",
  };
};

const logisticsReportService = {
  getFilters: async () => unwrap(await get(LOGISTICS_API.REPORTS.FILTERS)),
  getDashboard: async (params) => unwrap(await get(LOGISTICS_API.REPORTS.DASHBOARD, params)),
  getRevenueExpenses: async (params) => unwrap(await get(LOGISTICS_API.REPORTS.REVENUE_EXPENSES, params)),
  getPayments: async (params) => getList(LOGISTICS_API.REPORTS.PAYMENTS, params),
  getBranches: async (params) => getList(LOGISTICS_API.REPORTS.BRANCHES, params),
  getFuelConsumption: async (params) => getList(LOGISTICS_API.REPORTS.FUEL_CONSUMPTION, params),
  getDeliveryDelays: async (params) => getList(LOGISTICS_API.REPORTS.DELIVERY_DELAYS, params),
  getCustomers: async (params) => getList(LOGISTICS_API.REPORTS.CUSTOMERS, params),
  getCustomerPerformance: async (params) => getList(LOGISTICS_API.REPORTS.CUSTOMER_PERFORMANCE, params),
  getTransporters: async (params) => getList(LOGISTICS_API.REPORTS.TRANSPORTERS, params),
  getTransporterPerformance: async (params) => getList(LOGISTICS_API.REPORTS.TRANSPORTER_PERFORMANCE, params),
  getProfitability: async (params) => getList(LOGISTICS_API.REPORTS.PROFITABILITY, params),
  getShipments: async (params) => getList(LOGISTICS_API.REPORTS.SHIPMENTS, params),
  getTripExpenses: async (params) => getList(LOGISTICS_API.REPORTS.TRIP_EXPENSES, params),
  getShipmentTrends: async (params) => unwrap(await get(LOGISTICS_API.REPORTS.SHIPMENT_TRENDS, params)),
  getShipmentStatus: async (params) => unwrap(await get(LOGISTICS_API.REPORTS.SHIPMENT_STATUS, params)),
  getVehicleUtilization: async (params) => unwrap(await get(LOGISTICS_API.REPORTS.VEHICLE_UTILIZATION, params)),
  getDriverPerformance: async (params) => unwrap(await get(LOGISTICS_API.REPORTS.DRIVER_PERFORMANCE, params)),
  getDeliveryPerformance: async (params) => unwrap(await get(LOGISTICS_API.REPORTS.DELIVERY_PERFORMANCE, params)),
  getPendingDeliveries: async (params) => getList(LOGISTICS_API.REPORTS.PENDING_DELIVERIES, params),
  exportExcel: async (params) => (await axiosInstance.get(LOGISTICS_API.REPORTS.EXPORT_EXCEL, { params, responseType: "blob", skipCache: true })).data,
  exportPdf: async (params) => (await axiosInstance.get(LOGISTICS_API.REPORTS.EXPORT_PDF, { params, responseType: "blob", skipCache: true })).data,
};

export default logisticsReportService;
