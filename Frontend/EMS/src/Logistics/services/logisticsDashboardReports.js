const REPORT_QUERY_PARAMETERS = new Set([
  "FromDate",
  "ToDate",
  "BranchId",
  "TripStatus",
  "DispatchStatus",
  "DeliveryStatus",
  "DriverId",
  "VehicleId",
  "CustomerId",
  "Search",
  "PageNumber",
  "PageSize",
  "SortBy",
  "SortDirection",
  "Format",
]);

const SWAGGER_REPORT_MEDIA_TYPES = new Set([
  "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
  "text/csv",
  "application/pdf",
  "application/json",
]);

export const buildDashboardReportParams = (params = {}) => Object.fromEntries(
  Object.entries(params).filter(([key, value]) => (
    REPORT_QUERY_PARAMETERS.has(key) && value !== undefined && value !== null && value !== ""
  )),
);

export const parseDashboardReportFilename = (disposition = "") => {
  const match = String(disposition).match(/filename\*=UTF-8''([^;]+)|filename="?([^";]+)"?/i);
  const encoded = match?.[1] || match?.[2] || "";
  if (!encoded) return "";
  try { return decodeURIComponent(encoded); }
  catch { return encoded; }
};

const responseContentType = (headers) => String(headers?.["content-type"] || "application/octet-stream")
  .split(";")[0]
  .trim()
  .toLowerCase();

const errorFromBlob = async (error) => {
  const data = error?.response?.data;
  if (typeof Blob === "undefined" || !(data instanceof Blob)) return error;
  const content = await data.text();
  try { error.response.data = JSON.parse(content); }
  catch { error.response.data = { message: content || error.message }; }
  return error;
};

const parseJsonBlob = async (blob) => {
  const content = await blob.text();
  try { return JSON.parse(content); }
  catch { throw new Error("The report API returned invalid JSON content."); }
};

export const canRunDashboardReport = (permissions, action) => {
  if (action === "export") return Boolean(permissions?.canExport);
  if (action === "download") return Boolean(permissions?.canDownload);
  return false;
};

export const createDashboardReportClient = ({ get, endpoints }) => {
  const inFlight = new Map();

  const request = async (action, reportType, params = {}) => {
    if (action !== "export" && action !== "download") {
      throw new Error("Unsupported dashboard report action.");
    }
    const type = String(reportType || "").trim();
    if (!type) throw new Error("A report type is required by the Logistics Dashboard API.");

    const url = endpoints[action](type);
    const query = buildDashboardReportParams(params);
    const key = `${action}:${url}:${JSON.stringify(query)}`;
    if (inFlight.has(key)) return inFlight.get(key);

    const promise = get(url, {
      params: query,
      responseType: "blob",
      skipCache: true,
    }).then(async (response) => {
      const blob = response.data;
      const contentType = responseContentType(response.headers);
      if (!(typeof Blob !== "undefined" && blob instanceof Blob) || blob.size === 0) {
        throw new Error("The report API returned an empty response.");
      }
      if (!SWAGGER_REPORT_MEDIA_TYPES.has(contentType)) {
        throw new Error(`The report API returned an unsupported content type: ${contentType}.`);
      }

      const filename = parseDashboardReportFilename(response.headers?.["content-disposition"]);
      if (contentType === "application/json") {
        return { kind: "json", data: await parseJsonBlob(blob), filename, contentType };
      }
      return { kind: "file", blob, filename, contentType };
    }).catch(async (error) => {
      throw await errorFromBlob(error);
    }).finally(() => {
      inFlight.delete(key);
    });

    inFlight.set(key, promise);
    return promise;
  };

  return {
    export: (reportType, params) => request("export", reportType, params),
    download: (reportType, params) => request("download", reportType, params),
  };
};
