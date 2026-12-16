import bookingService, { parseCsvText } from "../../Logistics/services/bookingService";

/**
 * Typed Logistics Booking Service (/api/logistics/bookings/*).
 * Calls the real backend API first via bookingService and seamlessly falls back
 * to the deterministic mock store + RateCard calculation engine when endpoints are offline.
 *
 * @typedef {import("../../Logistics/types/logisticsContracts").BookingRecord} BookingRecord
 * @typedef {import("../../Logistics/types/logisticsContracts").BookingListResult} BookingListResult
 * @typedef {import("../../Logistics/types/logisticsContracts").FreightQuoteBreakdown} FreightQuoteBreakdown
 * @typedef {import("../../Logistics/types/logisticsContracts").CsvImportValidationResult} CsvImportValidationResult
 */

export { parseCsvText };
export default bookingService;
