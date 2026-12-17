import axiosInstance from "../../api/axiosInstance";

const MOCK_MODE_STORAGE_KEY = "logistics-mock-mode";

/**
 * Determines whether Logistics services should bypass live HTTP calls and run purely in mock mode.
 * Defaults to false so real /api/logistics/* calls are attempted first with graceful fallback.
 * @returns {boolean}
 */
export function isLogisticsMockModeForced() {
  if (import.meta.env.VITE_LOGISTICS_USE_MOCK === "true") {
    return true;
  }
  if (typeof window !== "undefined") {
    return window.localStorage.getItem(MOCK_MODE_STORAGE_KEY) === "true";
  }
  return false;
}

/**
 * Determines if an axios error represents an unreachable/unimplemented backend endpoint
 * where falling back to typed mock data is safe (never swallows 400/401/403/409/422 errors).
 * @param {unknown} error
 * @returns {boolean}
 */
export function shouldFallbackToMock(error) {
  if (!error || typeof error !== "object") {
    return false;
  }
  const status = error?.response?.status;
  if (!status) {
    return true;
  }
  return status === 404 || status === 405 || status === 501 || status >= 502;
}

function safeParsePayload(rawData) {
  if (rawData == null || rawData === "") return null;
  if (typeof rawData === "object") return rawData;
  if (typeof rawData !== "string") return null;
  const trimmed = rawData.trim();
  if (!trimmed) return null;
  if (trimmed.startsWith("{") || trimmed.startsWith("[")) {
    try {
      return JSON.parse(trimmed);
    } catch {
      return null;
    }
  }
  return trimmed;
}

function getStatusDefaultMessage(status, fallback) {
  switch (status) {
    case 400:
      return "Invalid request data (400). Please check your inputs and try again.";
    case 401:
      return "Authentication required (401). Please sign in again.";
    case 403:
      return "Access denied (403). You do not have permission for this Logistics operation.";
    case 404:
      return "Requested API endpoint or record was not found (404).";
    case 409:
      return "Conflict detected (409). Please refresh and retry.";
    default:
      if (status >= 500) {
        return `Server error (${status}). Please try again later.`;
      }
      return fallback;
  }
}

/**
 * Safely parses Axios/fetch errors across 400/401/403/404/409/500+/network failures
 * and empty or non-JSON response payloads without throwing or leaking credentials.
 * @param {unknown} error
 * @param {string} [fallback]
 */
export function parseLogisticsApiError(error, fallback = "Unable to complete logistics operation.") {
  if (!error) {
    return { status: null, code: "", message: fallback, isNetworkError: false };
  }
  if (typeof error === "string") {
    return { status: null, code: "", message: error, isNetworkError: false };
  }

  const status = error?.response?.status ?? null;
  const isNetworkError =
    !error?.response &&
    (error?.code === "ERR_NETWORK" ||
      error?.code === "ECONNABORTED" ||
      /network/i.test(String(error?.message || "")));
  const rawData = error?.response?.data;
  const parsed = safeParsePayload(rawData);

  let serverMessage = "";
  if (typeof parsed === "string") {
    const looksLikeHtml = /^<!doctype|<html/i.test(parsed);
    if (!looksLikeHtml && parsed.length <= 300) {
      serverMessage = parsed;
    }
  } else if (parsed && typeof parsed === "object") {
    const candidate =
      parsed.message ||
      parsed.Message ||
      parsed.error ||
      parsed.title ||
      parsed.detail ||
      (Array.isArray(parsed.errors) ? parsed.errors.join("; ") : "");
    if (typeof candidate === "string" && candidate.trim()) {
      serverMessage = candidate.trim();
    }
  }

  let message = serverMessage;
  if (!message) {
    if (isNetworkError) {
      message = "Network error: unable to reach the EMS backend server. Check your connection and retry.";
    } else if (status != null) {
      message = getStatusDefaultMessage(status, fallback);
    } else {
      message = error?.message || fallback;
    }
  }

  return {
    status,
    code: String(error?.code || parsed?.code || parsed?.errorCode || ""),
    message,
    isNetworkError,
  };
}

/**
 * Logs concise API failure details to console without exposing auth headers or tokens.
 * @param {string} context
 * @param {unknown} error
 */
export function logLogisticsApiError(context, error) {
  const parsed = parseLogisticsApiError(error);
  const method = String(error?.config?.method || "GET").toUpperCase();
  const url = String(error?.config?.url || "unknown-endpoint");
  console.error(`[Logistics API] ${context}`, {
    method,
    url,
    status: parsed.status ?? "NETWORK",
    code: parsed.code || undefined,
    message: parsed.message,
  });
  return parsed;
}

/**
 * Extracts a clean user-facing error message from an API or mock error.
 * @param {unknown} error
 * @param {string} [fallback]
 * @returns {string}
 */
export function getLogisticsErrorMessage(error, fallback = "Unable to complete logistics operation.") {
  return parseLogisticsApiError(error, fallback).message;
}

/**
 * Executes a real /api/logistics/* HTTP operation with transparent fallback to a typed mock handler.
 * @template T
 * @param {{ request: () => Promise<T>, mock: () => Promise<T> | T, forceMock?: boolean }} options
 * @returns {Promise<{ data: T, isMockData: boolean }>}
 */
export async function requestWithMockFallback({ request, mock, forceMock = false }) {
  if (forceMock || isLogisticsMockModeForced()) {
    const data = await Promise.resolve(mock());
    return { data, isMockData: true };
  }

  try {
    const data = await request();
    return { data, isMockData: false };
  } catch (error) {
    if (shouldFallbackToMock(error)) {
      const data = await Promise.resolve(mock());
      return { data, isMockData: true };
    }
    throw error;
  }
}

/**
 * Convenience GET helper using shared axiosInstance (/api baseURL).
 * @param {string} url
 * @param {Record<string, any>} [params]
 */
export async function logisticsGet(url, params) {
  const response = await axiosInstance.get(url, { params, skipCache: true });
  return response.data;
}

/**
 * Convenience POST helper using shared axiosInstance (/api baseURL).
 * @param {string} url
 * @param {any} payload
 */
export async function logisticsPost(url, payload, config = {}) {
  const response = await axiosInstance.post(url, payload, config);
  return response.data;
}

/**
 * Convenience PUT helper using shared axiosInstance (/api baseURL).
 * @param {string} url
 * @param {any} payload
 */
export async function logisticsPut(url, payload) {
  const response = await axiosInstance.put(url, payload);
  return response.data;
}

/**
 * Convenience PATCH helper using shared axiosInstance (/api baseURL).
 * @param {string} url
 * @param {any} payload
 */
export async function logisticsPatch(url, payload) {
  const response = await axiosInstance.patch(url, payload);
  return response.data;
}

/**
 * Fetches binary PDF/file blobs via axiosInstance (attaches Bearer token & ngrok headers).
 * Parses Content-Disposition filenames (including RFC 5987 filename*=UTF-8''...).
 * @param {string} url
 * @param {Record<string, any>} [params]
 * @returns {Promise<{ blob: Blob, filename: string, contentType: string }>}
 */
export async function logisticsGetBlob(url, params) {
  const response = await axiosInstance.get(url, {
    params,
    responseType: "blob",
    skipCache: true,
  });

  const headers = response.headers || {};
  const disposition = String(headers["content-disposition"] || "");
  const contentType = String(headers["content-type"] || "application/pdf");

  // Prefer RFC 5987 UTF-8 filename*, falling back to standard filename= attribute
  let filename = "";
  const utf8Match = disposition.match(/filename\*=UTF-8''([^;]+)/i);
  if (utf8Match?.[1]) {
    try {
      filename = decodeURIComponent(utf8Match[1].trim());
    } catch {
      filename = utf8Match[1].trim();
    }
  } else {
    const plainMatch = disposition.match(/filename="?([^";]+)"?/i);
    if (plainMatch?.[1]) {
      filename = plainMatch[1].trim();
    }
  }

  return {
    blob: response.data instanceof Blob ? response.data : new Blob([response.data], { type: contentType }),
    filename,
    contentType,
  };
}

/**
 * Convenience DELETE helper using shared axiosInstance (/api baseURL).
 * @param {string} url
 */
export async function logisticsDelete(url) {
  const response = await axiosInstance.delete(url);
  return response.data;
}
