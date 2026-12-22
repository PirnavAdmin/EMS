import assert from "node:assert/strict";
import test from "node:test";
import { API as ENDPOINTS } from "../../api/endpoints.js";

const API = ENDPOINTS.LOGISTICS.LEGACY_DASHBOARD;
import {
  buildDashboardReportParams,
  canRunDashboardReport,
  createDashboardReportClient,
  parseDashboardReportFilename,
} from "./logisticsDashboardReports.js";

const response = (data, contentType, disposition = "") => ({
  data,
  headers: { "content-type": contentType, "content-disposition": disposition },
});

test("export and download use documented GET routes, blob response, and Swagger query names", async () => {
  const calls = [];
  const client = createDashboardReportClient({
    get: async (url, config) => {
      calls.push({ url, config });
      return response(new Blob(["report"]), "text/csv", "attachment; filename=report.csv");
    },
    endpoints: { export: API.EXPORT, download: API.DOWNLOAD },
  });
  const params = {
    FromDate: "2026-01-01T00:00:00.000Z",
    ToDate: "2026-01-31T23:59:59.999Z",
    BranchId: 12,
    Format: "text/csv",
    guessed: "must be omitted",
  };

  await client.export("known-by-caller", params);
  await client.download("known-by-caller", params);

  assert.deepEqual(calls.map((call) => call.url), [
    "/LogisticsDashboard/exports/known-by-caller",
    "/LogisticsDashboard/downloads/known-by-caller",
  ]);
  for (const call of calls) {
    assert.equal(call.config.responseType, "blob");
    assert.equal(call.config.skipCache, true);
    assert.deepEqual(call.config.params, {
      FromDate: params.FromDate,
      ToDate: params.ToDate,
      BranchId: 12,
      Format: "text/csv",
    });
  }
});

test("report filter builder preserves supported date and branch names and omits empty or unsupported values", () => {
  assert.deepEqual(buildDashboardReportParams({
    FromDate: "2026-04-01T00:00:00.000Z",
    ToDate: "2026-04-30T23:59:59.999Z",
    BranchId: 7,
    TripStatus: "InProgress",
    PageSize: 50,
    SortDirection: "DESC",
    Format: "application/pdf",
    Empty: "",
    Unsupported: true,
  }), {
    FromDate: "2026-04-01T00:00:00.000Z",
    ToDate: "2026-04-30T23:59:59.999Z",
    BranchId: 7,
    TripStatus: "InProgress",
    PageSize: 50,
    SortDirection: "DESC",
    Format: "application/pdf",
  });
});

test("binary response and Content-Disposition filename are preserved", async () => {
  const blob = new Blob(["pdf"], { type: "application/pdf" });
  const client = createDashboardReportClient({
    get: async () => response(blob, "application/pdf; charset=binary", "attachment; filename*=UTF-8''r%C3%A9sum%C3%A9.pdf"),
    endpoints: { export: API.EXPORT, download: API.DOWNLOAD },
  });
  const result = await client.download("test-report");
  assert.equal(result.kind, "file");
  assert.equal(result.blob, blob);
  assert.equal(result.contentType, "application/pdf");
  assert.equal(result.filename, "résumé.pdf");
  assert.equal(parseDashboardReportFilename("attachment; filename=plain.csv"), "plain.csv");
});

test("JSON response is parsed separately and Swagger-supported JSON media type is accepted", async () => {
  const client = createDashboardReportClient({
    get: async () => response(new Blob(['{"rows":[]}']), "application/json"),
    endpoints: { export: API.EXPORT, download: API.DOWNLOAD },
  });
  assert.deepEqual(await client.export("test-report"), {
    kind: "json",
    data: { rows: [] },
    filename: "",
    contentType: "application/json",
  });
});

test("empty, invalid JSON, and undocumented response content are rejected", async () => {
  const createClient = (blob, contentType) => createDashboardReportClient({
    get: async () => response(blob, contentType),
    endpoints: { export: API.EXPORT, download: API.DOWNLOAD },
  });
  await assert.rejects(createClient(new Blob([]), "text/csv").export("test"), /empty response/);
  await assert.rejects(createClient(new Blob(["not-json"]), "application/json").export("test"), /invalid JSON/);
  await assert.rejects(createClient(new Blob(["html"]), "text/html").export("test"), /unsupported content type/);
  await assert.rejects(createClient(new Blob([" "]), "application/json").export("test"), /empty response/);
});

test("API validation errors retain parsed backend details", async () => {
  const error = new Error("Request failed");
  error.response = { status: 403, data: new Blob(['{"title":"Forbidden","detail":"Export denied"}']) };
  const client = createDashboardReportClient({
    get: async () => { throw error; },
    endpoints: { export: API.EXPORT, download: API.DOWNLOAD },
  });
  await assert.rejects(client.export("test"), (caught) => {
    assert.equal(caught.response.status, 403);
    assert.deepEqual(caught.response.data, { title: "Forbidden", detail: "Export denied" });
    return true;
  });
});

test("same report request is deduplicated and blank report type is rejected", async () => {
  let resolveGet;
  let calls = 0;
  const client = createDashboardReportClient({
    get: () => {
      calls += 1;
      return new Promise((resolve) => { resolveGet = resolve; });
    },
    endpoints: { export: API.EXPORT, download: API.DOWNLOAD },
  });
  const first = client.export("test", { BranchId: 1 });
  const second = client.export("test", { BranchId: 1 });
  assert.equal(calls, 1);
  resolveGet(response(new Blob(["csv"]), "text/csv"));
  await Promise.all([first, second]);
  await assert.rejects(client.export(" "), /report type is required/);
});

test("export and download permissions are checked separately", () => {
  assert.equal(canRunDashboardReport({ canExport: true, canDownload: false }, "export"), true);
  assert.equal(canRunDashboardReport({ canExport: true, canDownload: false }, "download"), false);
  assert.equal(canRunDashboardReport({ canExport: false, canDownload: true }, "download"), true);
  assert.equal(canRunDashboardReport({}, "export"), false);
});
