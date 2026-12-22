import axiosInstance from "../../api/axiosInstance";
import { API as ENDPOINTS } from "../../api/endpoints";

const API = ENDPOINTS.LOGISTICS.BILLING;

const responseData = async (promise) => {
  const data = (await promise).data;
  if (data?.success === false) {
    const error = new Error(data.message || "Billing API request failed.");
    error.response = { data, status: 200 };
    throw error;
  }
  return data;
};
const get = (url, params) => axiosInstance.get(url, { params, skipCache: true });
const post = (url, body) => axiosInstance.post(url, body);
const put = (url, body) => axiosInstance.put(url, body);
const del = (url) => axiosInstance.delete(url);
const download = async (url, params) => {
  let response;
  try {
    response = await axiosInstance.get(url, { params, responseType: "blob", skipCache: true });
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
  const filename = disposition.match(/filename\*=UTF-8''([^;]+)|filename="?([^";]+)"?/i);
  return {
    blob: response.data,
    filename: (() => {
      const value = filename?.[1] || filename?.[2] || "";
      try { return decodeURIComponent(value); } catch { return value; }
    })(),
    contentType: response.headers?.["content-type"] || "application/octet-stream",
  };
};

const logisticsBillingService = {
  dashboard: {
    summary: (params) => responseData(get(API.DASHBOARD.SUMMARY, params)),
    monthlyTrend: (params) => responseData(get(API.DASHBOARD.MONTHLY_TREND, params)),
    paymentStatus: (params) => responseData(get(API.DASHBOARD.PAYMENT_STATUS, params)),
    customerSummary: (params) => responseData(get(API.DASHBOARD.CUSTOMER_SUMMARY, params)),
    transporterSummary: (params) => responseData(get(API.DASHBOARD.TRANSPORTER_SUMMARY, params)),
    ageingSummary: (params) => responseData(get(API.DASHBOARD.AGEING_SUMMARY, params)),
  },
  invoices: {
    list: (params) => responseData(get(API.INVOICES.LIST, params)),
    detail: (id) => responseData(get(API.INVOICES.DETAIL(id))),
    create: (payload) => responseData(post(API.INVOICES.CREATE, payload)),
    update: (id, payload) => responseData(put(API.INVOICES.UPDATE(id), payload)),
    remove: (id) => responseData(del(API.INVOICES.DELETE(id))),
    submit: (id, payload = {}) => responseData(post(API.INVOICES.ACTION(id, "submit"), payload)),
    approve: (id, payload = {}) => responseData(post(API.INVOICES.ACTION(id, "approve"), payload)),
    reject: (id, payload = {}) => responseData(post(API.INVOICES.ACTION(id, "reject"), payload)),
    post: (id, payload = {}) => responseData(post(API.INVOICES.ACTION(id, "post"), payload)),
    cancel: (id, payload = {}) => responseData(post(API.INVOICES.ACTION(id, "cancel"), payload)),
    history: (id) => responseData(get(API.INVOICES.HISTORY(id))),
    pdf: (id) => download(API.INVOICES.PDF(id)),
    export: (params) => download(API.INVOICES.EXPORT, params),
    items: (id) => responseData(get(API.INVOICES.ITEMS(id))),
    addItem: (id, payload) => responseData(post(API.INVOICES.ITEMS(id), payload)),
    updateItem: (id, itemId, payload) => responseData(put(API.INVOICES.ITEM(id, itemId), payload)),
    removeItem: (id, itemId) => responseData(del(API.INVOICES.ITEM(id, itemId))),
  },
  customerPayments: {
    list: (params) => responseData(get(API.CUSTOMER_PAYMENTS.LIST, params)),
    detail: (id) => responseData(get(API.CUSTOMER_PAYMENTS.DETAIL(id))),
    create: (payload) => responseData(post(API.CUSTOMER_PAYMENTS.CREATE, payload)),
    update: (id, payload) => responseData(put(API.CUSTOMER_PAYMENTS.UPDATE(id), payload)),
    allocate: (id, payload) => responseData(post(API.CUSTOMER_PAYMENTS.ALLOCATE(id), payload)),
    allocations: (id) => responseData(get(API.CUSTOMER_PAYMENTS.ALLOCATIONS(id))),
    reverse: (id, payload = {}) => responseData(post(API.CUSTOMER_PAYMENTS.REVERSE(id), payload)),
    receipt: (id) => download(API.CUSTOMER_PAYMENTS.RECEIPT(id)),
    export: (params) => download(API.CUSTOMER_PAYMENTS.EXPORT, params),
  },
  transporterBills: {
    list: (params) => responseData(get(API.TRANSPORTER_BILLS.LIST, params)),
    detail: (id) => responseData(get(API.TRANSPORTER_BILLS.DETAIL(id))),
    create: (payload) => responseData(post(API.TRANSPORTER_BILLS.CREATE, payload)),
    update: (id, payload) => responseData(put(API.TRANSPORTER_BILLS.UPDATE(id), payload)),
    remove: (id) => responseData(del(API.TRANSPORTER_BILLS.DELETE(id))),
    submit: (id, payload = {}) => responseData(post(API.TRANSPORTER_BILLS.ACTION(id, "submit"), payload)),
    approve: (id, payload = {}) => responseData(post(API.TRANSPORTER_BILLS.ACTION(id, "approve"), payload)),
    reject: (id, payload = {}) => responseData(post(API.TRANSPORTER_BILLS.ACTION(id, "reject"), payload)),
    post: (id, payload = {}) => responseData(post(API.TRANSPORTER_BILLS.ACTION(id, "post"), payload)),
    cancel: (id, payload = {}) => responseData(post(API.TRANSPORTER_BILLS.ACTION(id, "cancel"), payload)),
    history: (id) => responseData(get(API.TRANSPORTER_BILLS.HISTORY(id))),
    pdf: (id) => download(API.TRANSPORTER_BILLS.PDF(id)),
    export: (params) => download(API.TRANSPORTER_BILLS.EXPORT, params),
  },
  transporterPayments: {
    list: (params) => responseData(get(API.TRANSPORTER_PAYMENTS.LIST, params)),
    detail: (id) => responseData(get(API.TRANSPORTER_PAYMENTS.DETAIL(id))),
    create: (payload) => responseData(post(API.TRANSPORTER_PAYMENTS.CREATE, payload)),
    allocate: (id, payload) => responseData(post(API.TRANSPORTER_PAYMENTS.ALLOCATE(id), payload)),
    reverse: (id, payload = {}) => responseData(post(API.TRANSPORTER_PAYMENTS.REVERSE(id), payload)),
    voucher: (id) => download(API.TRANSPORTER_PAYMENTS.VOUCHER(id)),
    export: (params) => download(API.TRANSPORTER_PAYMENTS.EXPORT, params),
  },
  notes: {
    credit: {
      list: (params) => responseData(get(API.NOTES.CREDIT_LIST, params)),
      detail: (id) => responseData(get(API.NOTES.CREDIT_DETAIL(id))),
      create: (payload) => responseData(post(API.NOTES.CREDIT_CREATE, payload)),
      submit: (id, payload = {}) => responseData(post(API.NOTES.CREDIT_ACTION(id, "submit"), payload)),
      approve: (id, payload = {}) => responseData(post(API.NOTES.CREDIT_ACTION(id, "approve"), payload)),
      post: (id, payload = {}) => responseData(post(API.NOTES.CREDIT_ACTION(id, "post"), payload)),
      pdf: (id) => download(API.NOTES.CREDIT_PDF(id)),
    },
    debit: {
      list: (params) => responseData(get(API.NOTES.DEBIT_LIST, params)),
      detail: (id) => responseData(get(API.NOTES.DEBIT_DETAIL(id))),
      create: (payload) => responseData(post(API.NOTES.DEBIT_CREATE, payload)),
      submit: (id, payload = {}) => responseData(post(API.NOTES.DEBIT_ACTION(id, "submit"), payload)),
      approve: (id, payload = {}) => responseData(post(API.NOTES.DEBIT_ACTION(id, "approve"), payload)),
      post: (id, payload = {}) => responseData(post(API.NOTES.DEBIT_ACTION(id, "post"), payload)),
      pdf: (id) => download(API.NOTES.DEBIT_PDF(id)),
    },
  },
  receivables: {
    list: (params) => responseData(get(API.RECEIVABLES.LIST, params)),
    customers: (params) => responseData(get(API.RECEIVABLES.CUSTOMERS, params)),
    ageing: (params) => responseData(get(API.RECEIVABLES.AGEING, params)),
    ageingDetails: (params) => responseData(get(API.RECEIVABLES.AGEING_DETAILS, params)),
    overdue: (params) => responseData(get(API.RECEIVABLES.OVERDUE, params)),
    customerStatement: (id, params) => responseData(get(API.RECEIVABLES.CUSTOMER_STATEMENT(id), params)),
  },
  payables: {
    list: (params) => responseData(get(API.PAYABLES.LIST, params)),
    transporters: (params) => responseData(get(API.PAYABLES.TRANSPORTERS, params)),
    ageing: (params) => responseData(get(API.PAYABLES.AGEING, params)),
    overdue: (params) => responseData(get(API.PAYABLES.OVERDUE, params)),
    transporterStatement: (id, params) => responseData(get(API.PAYABLES.TRANSPORTER_STATEMENT(id), params)),
  },
  tax: {
    summary: (params) => responseData(get(API.TAX.SUMMARY, params)),
    monthly: (params) => responseData(get(API.TAX.MONTHLY, params)),
    customerWise: (params) => responseData(get(API.TAX.CUSTOMER_WISE, params)),
    invoiceWise: (params) => responseData(get(API.TAX.INVOICE_WISE, params)),
    export: (params) => download(API.TAX.EXPORT, params),
  },
  reports: Object.fromEntries(Object.entries(API.REPORTS).map(([key, url]) => [
    key.toLowerCase().replace(/_([a-z])/g, (_, letter) => letter.toUpperCase()),
    (params) => responseData(get(url, params)),
  ])),
};

export default logisticsBillingService;
