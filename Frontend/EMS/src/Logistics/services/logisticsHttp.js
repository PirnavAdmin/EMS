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

/**
 * Extracts a clean user-facing error message from an API or mock error.
 * @param {unknown} error
 * @param {string} [fallback]
 * @returns {string}
 */
export function getLogisticsErrorMessage(error, fallback = "Unable to complete logistics operation.") {
  if (!error) return fallback;
  if (typeof error === "string") return error;
  const data = error?.response?.data;
  if (typeof data === "string" && data.trim()) return data;
  return (
    data?.message ||
    data?.Message ||
    data?.error ||
    data?.title ||
    data?.detail ||
    error?.message ||
    fallback
  );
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
