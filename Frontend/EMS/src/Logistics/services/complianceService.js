import axiosInstance from "../../api/axiosInstance";
import { extractCollection } from "../../utils/collections";
import { API } from "../../api/endpoints";
const LOGISTICS_API = API.LOGISTICS;

const complianceService = {
  getTemplates: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.COMPLIANCE.TEMPLATES.LIST, { skipCache: true })).data),
  createTemplate: async (payload) => (await axiosInstance.post(LOGISTICS_API.COMPLIANCE.TEMPLATES.CREATE, payload)).data,
  updateTemplate: async (id, payload) => (await axiosInstance.put(LOGISTICS_API.COMPLIANCE.TEMPLATES.UPDATE(id), payload)).data,
  deleteTemplate: async (id) => (await axiosInstance.delete(LOGISTICS_API.COMPLIANCE.TEMPLATES.DELETE(id))).data,

  getInspections: async (vehicleId) =>
    extractCollection(
      (
        await axiosInstance.get(LOGISTICS_API.COMPLIANCE.INSPECTIONS.LIST, {
          params: vehicleId ? { vehicleId } : undefined,
          skipCache: true,
        })
      ).data
    ),
  createInspection: async (payload) => (await axiosInstance.post(LOGISTICS_API.COMPLIANCE.INSPECTIONS.CREATE, payload)).data,
  signoffInspection: async (id, notes = "") =>
    (await axiosInstance.post(LOGISTICS_API.COMPLIANCE.INSPECTIONS.CLEAR_BLOCK(id), { notes })).data,
  deleteInspection: async (id) => (await axiosInstance.delete(`${LOGISTICS_API.COMPLIANCE.INSPECTIONS.LIST}/${id}`)).data,

  getIncidents: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.COMPLIANCE.INCIDENTS.LIST, { skipCache: true })).data),
  createIncident: async (payload) => (await axiosInstance.post(LOGISTICS_API.COMPLIANCE.INCIDENTS.CREATE, payload)).data,
  updateIncidentStatus: async (id, payload) =>
    (await axiosInstance.patch(`${LOGISTICS_API.COMPLIANCE.INCIDENTS.LIST}/${id}/status`, payload)).data,
  deleteIncident: async (id) => (await axiosInstance.delete(`${LOGISTICS_API.COMPLIANCE.INCIDENTS.LIST}/${id}`)).data,

  getClaims: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.COMPLIANCE.CLAIMS.LIST, { skipCache: true })).data),
  createClaim: async (payload) => (await axiosInstance.post(LOGISTICS_API.COMPLIANCE.CLAIMS.CREATE, payload)).data,
  updateClaimStatus: async (id, payload) =>
    (await axiosInstance.patch(`${LOGISTICS_API.COMPLIANCE.CLAIMS.LIST}/${id}/status`, payload)).data,
  approveClaim: async (id, approvedAmount) =>
    (await axiosInstance.put(LOGISTICS_API.COMPLIANCE.CLAIMS.APPROVE(id), { approvedAmount })).data,
  deleteClaim: async (id) => (await axiosInstance.delete(`${LOGISTICS_API.COMPLIANCE.CLAIMS.LIST}/${id}`)).data,

  getViolations: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.COMPLIANCE.VIOLATIONS.LIST, { skipCache: true })).data),
  createViolation: async (payload) => (await axiosInstance.post(LOGISTICS_API.COMPLIANCE.VIOLATIONS.CREATE, payload)).data,
  updateViolationStatus: async (id, payload) =>
    (await axiosInstance.patch(`${LOGISTICS_API.COMPLIANCE.VIOLATIONS.LIST}/${id}/status`, payload)).data,
  deleteViolation: async (id) => (await axiosInstance.delete(`${LOGISTICS_API.COMPLIANCE.VIOLATIONS.LIST}/${id}`)).data,

  getExpiryAlerts: async ({ entityType, unacknowledgedOnly } = {}) =>
    extractCollection(
      (
        await axiosInstance.get(LOGISTICS_API.COMPLIANCE.EXPIRY_ALERTS.LIST, {
          params: { entityType, unacknowledgedOnly },
          skipCache: true,
        })
      ).data
    ),
  scanExpiryAlerts: async () => (await axiosInstance.post(LOGISTICS_API.COMPLIANCE.EXPIRY_ALERTS.SCAN)).data,
  resolveExpiryAlert: async (id) => (await axiosInstance.patch(LOGISTICS_API.COMPLIANCE.EXPIRY_ALERTS.ACKNOWLEDGE(id))).data,
};

export default complianceService;
