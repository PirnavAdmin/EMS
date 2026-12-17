import driverAppService from "./driverAppService";

export const {
  getPods,
  getPodById,
  uploadPodMedia,
  downloadPodMedia,
  getOfflineQueue,
  syncQueue,
  submitDriverPod,
} = driverAppService;

export default driverAppService;

