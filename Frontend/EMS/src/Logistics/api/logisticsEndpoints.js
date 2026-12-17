import { API } from "../../api/endpoints";

/**
 * Compatibility re-export so Logistics modules referencing LOGISTICS_API
 * share the single canonical endpoint definitions maintained in src/api/endpoints.js.
 */
export const LOGISTICS_API = API.LOGISTICS;

export default LOGISTICS_API;
