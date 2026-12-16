import { API } from "../../api/endpoints";
import { extractCollection } from "../../utils/collections";
import {
  getLogisticsErrorMessage,
  logisticsDelete,
  logisticsGet,
  logisticsGetBlob,
  logisticsPatch,
  logisticsPost,
  logisticsPut,
  requestWithMockFallback,
} from "../../Logistics/services/logisticsHttp";

/** Canonical Logistics API paths imported directly from src/api/endpoints.js */
const LOGISTICS_API = API.LOGISTICS;

export {
  API,
  LOGISTICS_API,
  extractCollection,
  getLogisticsErrorMessage,
  logisticsDelete,
  logisticsGet,
  logisticsGetBlob,
  logisticsPatch,
  logisticsPost,
  logisticsPut,
  requestWithMockFallback,
};
