import axiosInstance from "../../api/axiosInstance";
import { extractCollection } from "../../utils/collections";
import { API } from "../../api/endpoints";
const LOGISTICS_API = API.LOGISTICS;

const fleetService = {
  getVehicles: async (status = "") => {
    const res = await axiosInstance.get(LOGISTICS_API.FLEET.VEHICLES.LIST, {
      params: status && status !== "ALL" ? { status } : undefined,
      skipCache: true,
    });
    return extractCollection(res.data);
  },
  createVehicle: async (payload) => (await axiosInstance.post(LOGISTICS_API.FLEET.VEHICLES.CREATE, payload)).data,
  updateVehicle: async (id, payload) => (await axiosInstance.put(LOGISTICS_API.FLEET.VEHICLES.UPDATE(id), payload)).data,
  deleteVehicle: async (id) => (await axiosInstance.delete(LOGISTICS_API.FLEET.VEHICLES.DELETE(id))).data,
  updateVehicleStatus: async (id, payload) => (await axiosInstance.patch(LOGISTICS_API.FLEET.VEHICLES.STATUS(id), payload)).data,

  getDocuments: async (vehicleId) =>
    extractCollection((await axiosInstance.get(LOGISTICS_API.FLEET.DOCUMENTS.LIST(vehicleId), { skipCache: true })).data),
  uploadDocument: async (vehicleId, formData) =>
    (await axiosInstance.post(LOGISTICS_API.FLEET.DOCUMENTS.CREATE(vehicleId), formData, {
      headers: { "Content-Type": "multipart/form-data" },
    })).data,
  verifyDocument: async (docId, payload) => (await axiosInstance.post(LOGISTICS_API.FLEET.DOCUMENTS.VERIFY(docId), payload)).data,
  downloadDocumentBlob: async (docId) =>
    (await axiosInstance.get(LOGISTICS_API.FLEET.DOCUMENTS.DOWNLOAD(docId), { responseType: "blob" })).data,
  deleteDocument: async (docId) => (await axiosInstance.delete(LOGISTICS_API.FLEET.DOCUMENTS.DELETE(docId))).data,

  getMaintenance: async (vehicleId) =>
    extractCollection((await axiosInstance.get(LOGISTICS_API.FLEET.MAINTENANCE.LIST(vehicleId), { skipCache: true })).data),
  startMaintenance: async (vehicleId, payload) => (await axiosInstance.post(LOGISTICS_API.FLEET.MAINTENANCE.CREATE(vehicleId), payload)).data,
  updateMaintenanceStatus: async (id, payload) =>
    (await axiosInstance.patch(`${LOGISTICS_API.FLEET.MAINTENANCE.ALL}/${id}/status`, payload)).data,
  completeMaintenance: async (id, payload) => (await axiosInstance.put(LOGISTICS_API.FLEET.MAINTENANCE.COMPLETE(id), payload)).data,

  getFuelLogs: async (vehicleId) =>
    extractCollection((await axiosInstance.get(LOGISTICS_API.FLEET.FUEL_LOGS.LIST(vehicleId), { skipCache: true })).data),
  addFuelLog: async (vehicleId, payload) => (await axiosInstance.post(LOGISTICS_API.FLEET.FUEL_LOGS.CREATE(vehicleId), payload)).data,
  deleteFuelLog: async (id) => (await axiosInstance.delete(LOGISTICS_API.FLEET.FUEL_LOGS.DELETE(id))).data,
};

export default fleetService;
