import axiosInstance from "../../api/axiosInstance";
import LOGISTICS_API from "../api/logisticsEndpoints";

const eligibilityService = {
  checkEligibility: async ({ vehicleId, driverProfileId, materialCategoryId, requiredLicenceClass } = {}) => {
    const res = await axiosInstance.get(LOGISTICS_API.ELIGIBILITY.CHECK, {
      params: {
        vehicleId: vehicleId || undefined,
        driverProfileId: driverProfileId || undefined,
        materialCategoryId: materialCategoryId || undefined,
        requiredLicenceClass: requiredLicenceClass || undefined,
      },
      skipCache: true,
    });
    return res.data;
  },
};

export default eligibilityService;
