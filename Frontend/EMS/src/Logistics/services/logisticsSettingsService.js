import axiosInstance from "../../api/axiosInstance";
import { extractCollection } from "../../utils/collections";
import { API } from "../../api/endpoints";
const LOGISTICS_API = API.LOGISTICS;

const logisticsSettingsService = {
  getSettings: async () => {
    const res = await axiosInstance.get(LOGISTICS_API.SETTINGS.GET, { skipCache: true });
    return res.data;
  },

  updateSettings: async (payload) => {
    const res = await axiosInstance.put(LOGISTICS_API.SETTINGS.UPDATE, payload);
    return res.data;
  },

  getNumberSequences: async () => {
    const res = await axiosInstance.get(LOGISTICS_API.NUMBER_SEQUENCES.LIST, { skipCache: true });
    return extractCollection(res.data);
  },

  createNumberSequence: async (payload) => {
    const res = await axiosInstance.post(LOGISTICS_API.NUMBER_SEQUENCES.CREATE, payload);
    return res.data;
  },

  updateNumberSequence: async (id, payload) => {
    const res = await axiosInstance.put(LOGISTICS_API.NUMBER_SEQUENCES.UPDATE(id), payload);
    return res.data;
  },

  previewNumberSequence: async (key) => {
    const res = await axiosInstance.post(LOGISTICS_API.NUMBER_SEQUENCES.PREVIEW(key), {});
    return res.data;
  },
};

export default logisticsSettingsService;
