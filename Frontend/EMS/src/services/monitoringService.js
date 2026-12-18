 
import api from "../api/axiosInstance";
 
const monitoringService = {
  // Get monitoring dashboard summary
  async getDashboard() {
    const response = await api.get("/Monitoring/dashboard", {
      skipCache: true,
    });
 
    return response.data;
  },
 
  // Get current employee monitoring details
  async getEmployees() {
    const response = await api.get("/Monitoring/employees", {
      skipCache: true,
    });
 
    return response.data;
  },
 
  // Get activity history using date and employee filters
  async getHistory({
    fromDate,
    toDate,
    employeeId,
  } = {}) {
    const response = await api.get("/Monitoring/history", {
      params: {
        fromDate,
        toDate,
        employeeId: employeeId || undefined,
      },
      skipCache: true,
    });
 
    return response.data;
  },
};
 
export default monitoringService;
 
 