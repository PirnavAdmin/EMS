import axiosInstance from "../../api/axiosInstance";
import { extractCollection } from "../../utils/collections";
import { API } from "../../api/endpoints";
const LOGISTICS_API = API.LOGISTICS;

const logisticsMastersService = {
  getVehicleTypes: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.MASTERS.VEHICLE_TYPES.LIST, { skipCache: true })).data),
  createVehicleType: async (payload) => (await axiosInstance.post(LOGISTICS_API.MASTERS.VEHICLE_TYPES.CREATE, payload)).data,
  updateVehicleType: async (id, payload) => (await axiosInstance.put(LOGISTICS_API.MASTERS.VEHICLE_TYPES.UPDATE(id), payload)).data,
  deleteVehicleType: async (id) => (await axiosInstance.delete(LOGISTICS_API.MASTERS.VEHICLE_TYPES.DELETE(id))).data,

  getMaterialCategories: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.MASTERS.MATERIAL_CATEGORIES.LIST, { skipCache: true })).data),
  createMaterialCategory: async (payload) => (await axiosInstance.post(LOGISTICS_API.MASTERS.MATERIAL_CATEGORIES.CREATE, payload)).data,
  updateMaterialCategory: async (id, payload) => (await axiosInstance.put(LOGISTICS_API.MASTERS.MATERIAL_CATEGORIES.UPDATE(id), payload)).data,
  deleteMaterialCategory: async (id) => (await axiosInstance.delete(LOGISTICS_API.MASTERS.MATERIAL_CATEGORIES.DELETE(id))).data,

  getCustomers: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.MASTERS.CUSTOMERS.LIST, { skipCache: true })).data),
  createCustomer: async (payload) => (await axiosInstance.post(LOGISTICS_API.MASTERS.CUSTOMERS.CREATE, payload)).data,
  updateCustomer: async (id, payload) => (await axiosInstance.put(LOGISTICS_API.MASTERS.CUSTOMERS.UPDATE(id), payload)).data,
  deleteCustomer: async (id) => (await axiosInstance.delete(LOGISTICS_API.MASTERS.CUSTOMERS.DELETE(id))).data,
  getCustomerAddresses: async (customerId) => extractCollection((await axiosInstance.get(LOGISTICS_API.MASTERS.CUSTOMERS.ADDRESSES(customerId), { skipCache: true })).data),
  createCustomerAddress: async (customerId, payload) => (await axiosInstance.post(LOGISTICS_API.MASTERS.CUSTOMERS.ADDRESSES(customerId), payload)).data,
  updateCustomerAddress: async (customerId, addressId, payload) => (await axiosInstance.put(LOGISTICS_API.MASTERS.CUSTOMERS.UPDATE_ADDRESS(customerId, addressId), payload)).data,
  deleteCustomerAddress: async (customerId, addressId) => (await axiosInstance.delete(LOGISTICS_API.MASTERS.CUSTOMERS.DELETE_ADDRESS(customerId, addressId))).data,

  getBranches: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.MASTERS.BRANCHES, { skipCache: true })).data),
  getLocations: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.MASTERS.LOCATIONS.LIST, { skipCache: true })).data),
  createLocation: async (payload) => (await axiosInstance.post(LOGISTICS_API.MASTERS.LOCATIONS.CREATE, payload)).data,
  updateLocation: async (id, payload) => (await axiosInstance.put(LOGISTICS_API.MASTERS.LOCATIONS.UPDATE(id), payload)).data,
  deleteLocation: async (id) => (await axiosInstance.delete(LOGISTICS_API.MASTERS.LOCATIONS.DELETE(id))).data,
  checkGeofence: async (id, payload) => (await axiosInstance.post(LOGISTICS_API.MASTERS.LOCATIONS.CHECK_GEOFENCE(id), payload)).data,

  getRoutes: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.MASTERS.ROUTES.LIST, { skipCache: true })).data),
  createRoute: async (payload) => (await axiosInstance.post(LOGISTICS_API.MASTERS.ROUTES.CREATE, payload)).data,
  updateRoute: async (id, payload) => (await axiosInstance.put(LOGISTICS_API.MASTERS.ROUTES.UPDATE(id), payload)).data,
  deleteRoute: async (id) => (await axiosInstance.delete(LOGISTICS_API.MASTERS.ROUTES.DELETE(id))).data,

  getRateCards: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.MASTERS.RATE_CARDS.LIST, { skipCache: true })).data),
  createRateCard: async (payload) => (await axiosInstance.post(LOGISTICS_API.MASTERS.RATE_CARDS.CREATE, payload)).data,
  updateRateCard: async (id, payload) => (await axiosInstance.put(LOGISTICS_API.MASTERS.RATE_CARDS.UPDATE(id), payload)).data,
  deleteRateCard: async (id) => (await axiosInstance.delete(LOGISTICS_API.MASTERS.RATE_CARDS.DELETE(id))).data,

  getTaxCharges: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.MASTERS.TAX_CHARGES.LIST, { skipCache: true })).data),
  createTaxCharge: async (payload) => (await axiosInstance.post(LOGISTICS_API.MASTERS.TAX_CHARGES.CREATE, payload)).data,
  updateTaxCharge: async (id, payload) => (await axiosInstance.put(LOGISTICS_API.MASTERS.TAX_CHARGES.UPDATE(id), payload)).data,
  deleteTaxCharge: async (id) => (await axiosInstance.delete(LOGISTICS_API.MASTERS.TAX_CHARGES.DELETE(id))).data,

  calculateQuote: async (payload) => (await axiosInstance.post(LOGISTICS_API.MASTERS.RATE_CARDS.CALCULATE_QUOTE, payload)).data,
  getRateOverrideAudits: async () => extractCollection((await axiosInstance.get(LOGISTICS_API.MASTERS.RATE_OVERRIDE_AUDITS.LIST, { skipCache: true })).data),
  createRateOverrideAudit: async (payload) => (await axiosInstance.post(LOGISTICS_API.MASTERS.RATE_OVERRIDE_AUDITS.CREATE, payload)).data,
};

export default logisticsMastersService;
