 
import api from "../api/axiosInstance";
 
// Admin Device Management APIs (AdminDeviceController).
// The backend enforces the role check and the company scope from the JWT;
// the frontend only displays what these endpoints return.
// GETs under /admin are cached for 60s by axiosInstance, so caching is disabled
// here to always show the current device state.
const adminDeviceService = {
  // { success, totalDevices, activeDevices, revokedDevices, devices: [...] }
  async getDevices() {
    const response = await api.get("/admin/devices", {
      cacheTTL: 0,
    });
 
    return response.data;
  },
 
  // { success, device: {...} }
  async getDeviceById(deviceId) {
    const response = await api.get(
      `/admin/devices/${encodeURIComponent(deviceId)}`,
      {
        cacheTTL: 0,
      }
    );
 
    return response.data;
  },
 
  // { success, message, deviceId, employeeId, deviceName, revokedDate }
  async revokeDevice(deviceId) {
    const response = await api.put(
      `/admin/devices/${encodeURIComponent(deviceId)}/revoke`,
      {}
    );
 
    return response.data;
  },
 
  // Application allowlist (AdminActivityAppsController). Company comes from the JWT.
  // { success, scope, configVersion, categories, detectionMethods, items: [...] }
  async getActivityApps() {
    const response = await api.get("/admin/activity-apps", { cacheTTL: 0 });
 
    return response.data;
  },
 
  async addActivityApp(app) {
    const response = await api.post("/admin/activity-apps", app);
 
    return response.data;
  },
 
  async updateActivityApp(appKey, app) {
    const response = await api.put(`/admin/activity-apps/${encodeURIComponent(appKey)}`, app);
 
    return response.data;
  },
 
  async setActivityAppStatus(appKey, isEnabled) {
    const response = await api.put(
      `/admin/activity-apps/${encodeURIComponent(appKey)}/status`,
      { isEnabled }
    );
 
    return response.data;
  },
 
  // Removes a company app, or resets a customized platform default.
  async removeActivityApp(appKey) {
    const response = await api.delete(`/admin/activity-apps/${encodeURIComponent(appKey)}`);
 
    return response.data;
  },
 
  // Approved work folders (company; default %USERPROFILE%\source\repos).
  async getWorkFolders() {
    const response = await api.get("/admin/activity-apps/folders", { cacheTTL: 0 });
 
    return response.data;
  },
 
  async setWorkFolders(folders) {
    const response = await api.put("/admin/activity-apps/folders", { folders });
 
    return response.data;
  },
 
  async resetWorkFolders() {
    const response = await api.delete("/admin/activity-apps/folders");
 
    return response.data;
  },
 
  // Classification thresholds (company).
  async getClassificationSettings() {
    const response = await api.get("/admin/activity-apps/settings", { cacheTTL: 0 });
 
    return response.data;
  },
 
  async setClassificationSettings(settings) {
    const response = await api.put("/admin/activity-apps/settings", settings);
 
    return response.data;
  },
 
  async resetClassificationSettings() {
    const response = await api.delete("/admin/activity-apps/settings");
 
    return response.data;
  },
 
  // Multi-signal activity report (scoped by the backend).
  // { success, period, summary, totalCount, items: [...] }
  async getActivityReport({ fromDate, toDate, period, department, category, search, page = 1, pageSize = 20 } = {}) {
    const response = await api.get("/admin/devices/activity-report", {
      params: {
        fromDate,
        toDate,
        period,
        department: department || undefined,
        category: category || undefined,
        search: search || undefined,
        page,
        pageSize,
      },
      cacheTTL: 0,
    });
 
    return response.data;
  },
 
  async getActivityDepartments() {
    const response = await api.get("/admin/devices/activity-report/departments", { cacheTTL: 0 });
 
    return response.data;
  },
 
  // Idle time report, scoped by the backend to the caller's organization.
  // { success, fromDate, toDate, page, pageSize, totalCount, summary, items: [...] }
  async getIdleReport({ fromDate, toDate, search, page = 1, pageSize = 20 } = {}) {
    const response = await api.get("/admin/devices/idle-report", {
      params: { fromDate, toDate, search: search || undefined, page, pageSize },
      cacheTTL: 0,
    });
 
    return response.data;
  },
};
 
export default adminDeviceService;
 
 