import api from "./axiosInstance";
 
// Files served by the API need the login token. window.open() and plain links send no
// Authorization header, so fetch the file through the authenticated client and hand the
// browser a temporary blob URL instead.
//   path: API path relative to /api, e.g. "/PaySlip/preview/12" (a leading "/api" is accepted).
const toApiPath = (path) => String(path || "").replace(/^\/?api(?=\/)/i, "");
 
const fileNameFrom = (headers, fallback) => {
  const disposition = headers?.["content-disposition"] || "";
  const match = /filename\*?=(?:UTF-8'')?["']?([^"';]+)/i.exec(disposition);
  return match ? decodeURIComponent(match[1]) : fallback;
};
 
// Leave/WFH and ticket attachments are private: they are served by /api/Attachments (which
// checks ownership, permission and company), never as public static files.
export const isPrivateAttachmentPath = (path) =>
  /^\/?uploads\/(leave-attachments|tickets)\//i.test(String(path || "").replace(/\\/g, "/"));
 
export const openPrivateAttachment = (path, options = {}) =>
  openAuthenticatedFile(`/Attachments?path=${encodeURIComponent(String(path || ""))}`, options);
 
export const openAuthenticatedFile = async (path, { download = false, fileName = "document" } = {}) => {
  // Open the tab synchronously (inside the click) so pop-up blockers allow it.
  const tab = download ? null : window.open("", "_blank");
 
  try {
    const response = await api.get(toApiPath(path), { responseType: "blob" });
    const url = URL.createObjectURL(response.data);
 
    if (download) {
      const anchor = document.createElement("a");
      anchor.href = url;
      anchor.download = fileNameFrom(response.headers, fileName);
      document.body.appendChild(anchor);
      anchor.click();
      anchor.remove();
    } else if (tab) {
      tab.location.href = url;
    } else {
      window.open(url, "_blank");
    }
 
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  } catch (error) {
    tab?.close();
    throw error;
  }
};
 
 