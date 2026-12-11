import api from "../api/axiosInstance";
import { API_ENDPOINTS } from "../api/endpoints";

export const createOnboardingCandidate = (payload, config = {}) =>
  api.post(API_ENDPOINTS.onboarding.createCandidate, payload, config);

export const completeOnboarding = (config = {}) =>
  api.post(API_ENDPOINTS.onboarding.complete, undefined, config);
