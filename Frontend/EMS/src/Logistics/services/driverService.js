import axiosInstance from "../../api/axiosInstance";
import { extractCollection } from "../../utils/collections";
import { API } from "../../api/endpoints";
const LOGISTICS_API = API.LOGISTICS;

const driverService = {
  getEligibleEmployees: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.DRIVERS.ELIGIBLE_EMPLOYEES, { skipCache: true })).data),
  getDrivers: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.DRIVERS.LIST, { skipCache: true })).data),
  createDriver: async (payload) => (await axiosInstance.post(LOGISTICS_API.DRIVERS.CREATE, payload)).data,
  updateDriver: async (id, payload) => (await axiosInstance.put(LOGISTICS_API.DRIVERS.UPDATE(id), payload)).data,
  updateDriverStatus: async (id, payload) => (await axiosInstance.patch(`${LOGISTICS_API.DRIVERS.BY_ID(id)}/status`, payload)).data,
  deleteDriver: async (id) => (await axiosInstance.delete(LOGISTICS_API.DRIVERS.DELETE(id))).data,

  getLicences: async (driverId) => extractCollection((await axiosInstance.get(LOGISTICS_API.DRIVERS.LICENCES.LIST(driverId), { skipCache: true })).data),
  addLicence: async (driverId, formData) =>
    (await axiosInstance.post(LOGISTICS_API.DRIVERS.LICENCES.CREATE(driverId), formData, {
      headers: { "Content-Type": "multipart/form-data" },
    })).data,
  verifyLicence: async (licenceId, payload) => (await axiosInstance.post(LOGISTICS_API.DRIVERS.LICENCES.VERIFY(licenceId), payload)).data,
  deleteLicence: async (licenceId) => (await axiosInstance.delete(LOGISTICS_API.DRIVERS.LICENCES.DELETE(licenceId))).data,

  getAssignments: async (driverId) => extractCollection((await axiosInstance.get(LOGISTICS_API.DRIVERS.ASSIGNMENTS.LIST(driverId), { skipCache: true })).data),
  assignVehicle: async (driverId, payload) => (await axiosInstance.post(LOGISTICS_API.DRIVERS.ASSIGNMENTS.CREATE(driverId), payload)).data,
  releaseAssignment: async (assignmentId) => (await axiosInstance.patch(LOGISTICS_API.DRIVERS.ASSIGNMENTS.RELEASE(assignmentId))).data,

  getDutyLogs: async (driverId) => extractCollection((await axiosInstance.get(LOGISTICS_API.DRIVERS.DUTY_LOGS.LIST(driverId), { skipCache: true })).data),
  startDuty: async (driverId, payload) => (await axiosInstance.post(LOGISTICS_API.DRIVERS.DUTY_LOGS.START(driverId), payload)).data,
  endDuty: async (dutyLogId, payload) => (await axiosInstance.post(LOGISTICS_API.DRIVERS.DUTY_LOGS.END(dutyLogId), payload)).data,
};

export default driverService;
