 
import api from "../api/axiosInstance";
 
// Employee-facing Activity Agent APIs.
// The logged-in employee is identified by the backend from the JWT, so no
// EmployeeId is ever sent from the browser. Device credentials issued to the
// Windows Activity Agent never pass through this service.
const activityAgentService = {
  // Generate a one-time enrollment token (expires after 10 minutes)
  async generateEnrollment() {
    const response = await api.post("/Monitoring/devices/enroll", {});
 
    return response.data;
  },
 
  // Get the current employee's registered device
  async getMyDevice() {
    const response = await api.get("/Monitoring/devices/my-device", {
      // Device status must always be fresh; never serve it from the GET cache.
      cacheTTL: 0,
    });
 
    return response.data;
  },
 
  // Current employee's own daily active/idle time (UTC days, yyyy-MM-dd)
  async getMyActivity({ fromDate, toDate } = {}) {
    const response = await api.get("/Monitoring/devices/my-activity", {
      params: { fromDate, toDate },
      cacheTTL: 0,
    });
 
    return response.data;
  },
};
 
export default activityAgentService;
 
 