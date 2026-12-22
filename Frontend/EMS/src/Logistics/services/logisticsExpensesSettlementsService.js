import axiosInstance from "../../api/axiosInstance";
import { API as ENDPOINTS } from "../../api/endpoints";

const API = ENDPOINTS.LOGISTICS.EXPENSES_SETTLEMENTS;

const unwrapResponse = (response) => {
  const data = response.data;
  if (data?.success === false) {
    const error = new Error(data.message || "Expenses API request failed.");
    error.response = { data, status: response.status };
    throw error;
  }
  return data;
};
const get = (url, params, config = {}) => axiosInstance.get(url, { ...config, params, skipCache: true });
const post = (url, body, config = {}) => axiosInstance.post(url, body, config);
const put = (url, body) => axiosInstance.put(url, body);
const patch = (url, body) => axiosInstance.patch(url, body);
const del = (url) => axiosInstance.delete(url);

const download = async (url, params) => {
  let response;
  try {
    response = await get(url, params, { responseType: "blob" });
  } catch (error) {
    const body = error?.response?.data;
    if (typeof Blob !== "undefined" && body instanceof Blob) {
      const text = await body.text();
      try { error.response.data = JSON.parse(text); }
      catch { error.response.data = { message: text || error.message }; }
    }
    throw error;
  }
  const disposition = response.headers?.["content-disposition"] || "";
  const match = disposition.match(/filename\*=UTF-8''([^;]+)|filename="?([^";]+)"?/i);
  const rawFilename = match?.[1] || match?.[2] || "";
  let filename = rawFilename;
  try { filename = decodeURIComponent(rawFilename); } catch { /* keep the literal server value */ }
  return { blob: response.data, filename, contentType: response.headers?.["content-type"] || "application/octet-stream" };
};

const service = {
  dashboard: {
    get: (params) => get(API.DASHBOARD.SUMMARY, params).then(unwrapResponse),
    expenseSummary: (params) => get(API.DASHBOARD.EXPENSES, params).then(unwrapResponse),
    advanceSummary: (params) => get(API.DASHBOARD.ADVANCES, params).then(unwrapResponse),
    settlementSummary: (params) => get(API.DASHBOARD.SETTLEMENTS, params).then(unwrapResponse),
    pendingApprovals: (params) => get(API.DASHBOARD.PENDING_APPROVALS, params).then(unwrapResponse),
    driverBalances: (params) => get(API.DASHBOARD.DRIVER_BALANCES, params).then(unwrapResponse),
    recentExpenses: (params) => get(API.DASHBOARD.RECENT_EXPENSES, params).then(unwrapResponse),
    recentSettlements: (params) => get(API.DASHBOARD.RECENT_SETTLEMENTS, params).then(unwrapResponse),
  },
  categories: {
    list: (params) => get(API.CATEGORIES.LIST, params).then(unwrapResponse),
    detail: (id) => get(API.CATEGORIES.DETAIL(id)).then(unwrapResponse),
    create: (payload) => post(API.CATEGORIES.CREATE, payload).then(unwrapResponse),
    update: (id, payload) => put(API.CATEGORIES.UPDATE(id), payload).then(unwrapResponse),
    remove: (id) => del(API.CATEGORIES.DELETE(id)).then(unwrapResponse),
    setStatus: (id, payload) => patch(API.CATEGORIES.STATUS(id), payload).then(unwrapResponse),
  },
  expenses: {
    list: (params) => get(API.EXPENSES.LIST, params).then(unwrapResponse),
    detail: (id) => get(API.EXPENSES.DETAIL(id)).then(unwrapResponse),
    create: (payload) => post(API.EXPENSES.CREATE, payload).then(unwrapResponse),
    update: (id, payload) => put(API.EXPENSES.UPDATE(id), payload).then(unwrapResponse),
    remove: (id) => del(API.EXPENSES.DELETE(id)).then(unwrapResponse),
    byTrip: (id, params) => get(API.EXPENSES.BY_TRIP(id), params).then(unwrapResponse),
    byDriver: (id, params) => get(API.EXPENSES.BY_DRIVER(id), params).then(unwrapResponse),
    byVehicle: (id, params) => get(API.EXPENSES.BY_VEHICLE(id), params).then(unwrapResponse),
    byBranch: (id, params) => get(API.EXPENSES.BY_BRANCH(id), params).then(unwrapResponse),
    submit: (id, payload = {}) => post(API.EXPENSES.SUBMIT(id), payload).then(unwrapResponse),
    approve: (id, payload = {}) => post(API.EXPENSES.APPROVE(id), payload).then(unwrapResponse),
    reject: (id, payload = {}) => post(API.EXPENSES.REJECT(id), payload).then(unwrapResponse),
    history: (id) => get(API.EXPENSES.HISTORY(id)).then(unwrapResponse),
    statistics: (params) => get(API.EXPENSES.STATISTICS, params).then(unwrapResponse),
    attachments: (id) => get(API.EXPENSES.ATTACHMENTS(id)).then(unwrapResponse),
    uploadAttachment: (id, file, category) => {
      const body = new FormData();
      body.append("file", file);
      return post(API.EXPENSES.ATTACHMENTS(id), body, { params: category ? { category } : undefined }).then(unwrapResponse);
    },
    receipt: (id, fileId) => download(API.EXPENSES.RECEIPT(id), fileId ? { fileId } : undefined),
  },
  advances: {
    list: (params) => get(API.ADVANCES.LIST, params).then(unwrapResponse),
    detail: (id) => get(API.ADVANCES.DETAIL(id)).then(unwrapResponse),
    create: (payload) => post(API.ADVANCES.CREATE, payload).then(unwrapResponse),
    update: (id, payload) => put(API.ADVANCES.UPDATE(id), payload).then(unwrapResponse),
    byDriver: (id, params) => get(API.ADVANCES.BY_DRIVER(id), params).then(unwrapResponse),
    byTrip: (id, params) => get(API.ADVANCES.BY_TRIP(id), params).then(unwrapResponse),
    approve: (id, payload) => post(API.ADVANCES.APPROVE(id), payload).then(unwrapResponse),
    reject: (id, payload = {}) => post(API.ADVANCES.REJECT(id), payload).then(unwrapResponse),
    issue: (id, payload) => post(API.ADVANCES.ISSUE(id), payload).then(unwrapResponse),
    driverBalance: (id) => get(API.ADVANCES.DRIVER_BALANCE(id)).then(unwrapResponse),
    driverHistory: (id) => get(API.ADVANCES.DRIVER_HISTORY(id)).then(unwrapResponse),
  },
  adjustments: {
    list: (params) => get(API.ADJUSTMENTS.LIST, params).then(unwrapResponse),
    create: (payload) => post(API.ADJUSTMENTS.CREATE, payload).then(unwrapResponse),
    reverse: (id, payload = {}) => post(API.ADJUSTMENTS.REVERSE(id), payload).then(unwrapResponse),
  },
  settlements: {
    list: (params) => get(API.SETTLEMENTS.LIST, params).then(unwrapResponse),
    detail: (id) => get(API.SETTLEMENTS.DETAIL(id)).then(unwrapResponse),
    update: (id, payload) => put(API.SETTLEMENTS.UPDATE(id), payload).then(unwrapResponse),
    byDriver: (id, params) => get(API.SETTLEMENTS.BY_DRIVER(id), params).then(unwrapResponse),
    byTrip: (id, params) => get(API.SETTLEMENTS.BY_TRIP(id), params).then(unwrapResponse),
    preview: (payload) => post(API.SETTLEMENTS.PREVIEW, payload).then(unwrapResponse),
    generate: (payload) => post(API.SETTLEMENTS.GENERATE, payload).then(unwrapResponse),
    breakdown: (id) => get(API.SETTLEMENTS.BREAKDOWN(id)).then(unwrapResponse),
    submit: (id, payload = {}) => post(API.SETTLEMENTS.SUBMIT(id), payload).then(unwrapResponse),
    approve: (id, payload = {}) => post(API.SETTLEMENTS.APPROVE(id), payload).then(unwrapResponse),
    reject: (id, payload = {}) => post(API.SETTLEMENTS.REJECT(id), payload).then(unwrapResponse),
    close: (id, payload = {}) => post(API.SETTLEMENTS.CLOSE(id), payload).then(unwrapResponse),
    history: (id) => get(API.SETTLEMENTS.HISTORY(id)).then(unwrapResponse),
    details: (id) => get(API.SETTLEMENTS.DETAILS(id)).then(unwrapResponse),
    statement: (id) => download(API.SETTLEMENTS.STATEMENT(id)),
    statementPdf: (id) => download(API.SETTLEMENTS.STATEMENT_PDF(id)),
  },
  payments: {
    list: (params) => get(API.PAYMENTS.LIST, params).then(unwrapResponse),
    detail: (id) => get(API.PAYMENTS.DETAIL(id)).then(unwrapResponse),
    bySettlement: (id, params) => get(API.PAYMENTS.BY_SETTLEMENT(id), params).then(unwrapResponse),
    byDriver: (id, params) => get(API.PAYMENTS.BY_DRIVER(id), params).then(unwrapResponse),
    payDriver: (payload) => post(API.PAYMENTS.PAY_DRIVER, payload).then(unwrapResponse),
    recoverDriver: (payload) => post(API.PAYMENTS.RECOVER_DRIVER, payload).then(unwrapResponse),
    reverse: (id, payload = {}) => post(API.PAYMENTS.REVERSE(id), payload).then(unwrapResponse),
    history: (params) => get(API.PAYMENTS.HISTORY, params).then(unwrapResponse),
    outstanding: (params) => get(API.PAYMENTS.OUTSTANDING, params).then(unwrapResponse),
  },
  reports: {
    tripExpenses: (params) => get(API.REPORTS.TRIP_EXPENSES, params).then(unwrapResponse),
    driverExpenses: (params) => get(API.REPORTS.DRIVER_EXPENSES, params).then(unwrapResponse),
    categories: (params) => get(API.REPORTS.CATEGORIES, params).then(unwrapResponse),
    pendingApprovals: (params) => get(API.REPORTS.PENDING_APPROVALS, params).then(unwrapResponse),
    driverAdvances: (params) => get(API.REPORTS.DRIVER_ADVANCES, params).then(unwrapResponse),
    advanceUtilization: (params) => get(API.REPORTS.ADVANCE_UTILIZATION, params).then(unwrapResponse),
    settlements: (params) => get(API.REPORTS.SETTLEMENTS, params).then(unwrapResponse),
    driverPayable: (params) => get(API.REPORTS.DRIVER_PAYABLE, params).then(unwrapResponse),
    driverRecoverable: (params) => get(API.REPORTS.DRIVER_RECOVERABLE, params).then(unwrapResponse),
    settlementPayments: (params) => get(API.REPORTS.SETTLEMENT_PAYMENTS, params).then(unwrapResponse),
    branchExpenses: (params) => get(API.REPORTS.BRANCH_EXPENSES, params).then(unwrapResponse),
    monthlyExpenses: (params) => get(API.REPORTS.MONTHLY_EXPENSES, params).then(unwrapResponse),
    export: (reportKey, params) => download(API.REPORTS.EXPORT(reportKey), params),
  },
};

export default service;
