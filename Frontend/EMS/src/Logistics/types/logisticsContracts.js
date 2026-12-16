/**
 * @file Typed contracts (JSDoc typedefs) for the PeopleHRSync Logistics Suite (/api/logistics/*).
 */

/**
 * @typedef {"DRAFT" | "PENDING_APPROVAL" | "CONFIRMED" | "PARTIALLY_ALLOCATED" | "DISPATCHED" | "COMPLETED" | "CANCELLED"} BookingStatus
 */

/**
 * @typedef {"FTL" | "LTL" | "EXPRESS" | "COLD_CHAIN"} ServiceType
 */

/**
 * @typedef {"STANDARD" | "URGENT" | "CRITICAL"} BookingPriority
 */

/**
 * @typedef {"CREDIT" | "PREPAID" | "TO_PAY"} PaymentMode
 */

/**
 * @typedef {Object} BookingCustomerOption
 * @property {number} id
 * @property {string} customerCode
 * @property {string} customerName
 * @property {string} customerType
 * @property {string} contactPerson
 * @property {string} phone
 * @property {string} email
 * @property {number} creditLimit
 * @property {number} paymentTermsDays
 * @property {string} billingAddress
 * @property {Array<{id:number, label:string, addressLine:string, city:string, state:string, contactName:string, contactPhone:string, isDefault:boolean}>} [addresses]
 */

/**
 * @typedef {Object} BookingRouteOption
 * @property {number} id
 * @property {string} routeCode
 * @property {string} routeName
 * @property {number} originLocationId
 * @property {string} originName
 * @property {number} destinationLocationId
 * @property {string} destinationName
 * @property {number} totalDistanceKm
 * @property {number} estimatedDurationMinutes
 * @property {string} routeType
 * @property {boolean} isActive
 */

/**
 * @typedef {Object} VehicleTypeOption
 * @property {number} id
 * @property {string} code
 * @property {string} name
 * @property {number} maxWeightKg
 * @property {number} maxVolumeCbm
 * @property {boolean} isRefrigerated
 */

/**
 * @typedef {Object} MaterialCategoryOption
 * @property {number} id
 * @property {string} code
 * @property {string} name
 * @property {boolean} isHazmat
 * @property {boolean} requiresColdChain
 */

/**
 * @typedef {Object} RateCardSlab
 * @property {number} fromValue
 * @property {number} toValue
 * @property {number} ratePerUnit
 * @property {number} fixedCharge
 * @property {"KG" | "KM" | "CBM"} unitType
 */

/**
 * @typedef {Object} RateCardSummary
 * @property {number} id
 * @property {string} rateCardCode
 * @property {string} rateCardName
 * @property {number|null} customerId
 * @property {number|null} routeId
 * @property {number|null} vehicleTypeId
 * @property {number|null} materialCategoryId
 * @property {"PER_KM" | "PER_KG" | "FLAT" | "SLAB_WEIGHT" | "SLAB_DISTANCE"} pricingModel
 * @property {number} baseRate
 * @property {number} minimumCharge
 * @property {string} currency
 * @property {string} effectiveFrom
 * @property {string|null} effectiveTo
 * @property {number} priority
 * @property {boolean} isActive
 * @property {RateCardSlab[]} slabs
 */

/**
 * @typedef {Object} BookingItem
 * @property {string} id
 * @property {number} lineNo
 * @property {string} skuCode
 * @property {string} description
 * @property {number|null} materialCategoryId
 * @property {string} materialCategoryCode
 * @property {string} materialCategoryName
 * @property {number} quantity
 * @property {"BOX" | "PALLET" | "CARTON" | "UNIT" | "BAG"} unitType
 * @property {number} weightKg
 * @property {number} volumeCbm
 * @property {number} declaredValue
 * @property {boolean} isFragile
 * @property {boolean} isHazmat
 */

/**
 * @typedef {Object} FreightChargeLine
 * @property {string} code
 * @property {string} name
 * @property {string} calculationType
 * @property {number} rate
 * @property {number} amount
 */

/**
 * @typedef {Object} FreightQuoteBreakdown
 * @property {number|null} rateCardId
 * @property {string} rateCardCode
 * @property {string} rateCardName
 * @property {string} pricingModel
 * @property {string} matchScope
 * @property {string} currency
 * @property {number} distanceKm
 * @property {number} chargeableWeightKg
 * @property {number} baseAmount
 * @property {number} slabAmount
 * @property {boolean} minimumApplied
 * @property {number} minimumCharge
 * @property {number} freightSubtotal
 * @property {FreightChargeLine[]} taxLines
 * @property {number} totalTaxAndCharges
 * @property {number} quotedTotal
 * @property {number} finalTotal
 * @property {boolean} wasOverridden
 * @property {string} overrideReason
 * @property {string} [warning]
 */

/**
 * @typedef {Object} BookingRecord
 * @property {number} id
 * @property {string} bookingNumber
 * @property {string} bookingDate
 * @property {string} scheduledPickupAt
 * @property {string|null} expectedDeliveryAt
 * @property {number} customerId
 * @property {string} customerCode
 * @property {string} customerName
 * @property {number|null} customerAddressId
 * @property {string} pickupAddress
 * @property {string} deliveryAddress
 * @property {number} routeId
 * @property {string} routeCode
 * @property {string} routeName
 * @property {string} originName
 * @property {string} destinationName
 * @property {number} distanceKm
 * @property {number|null} vehicleTypeId
 * @property {string} vehicleTypeCode
 * @property {string} vehicleTypeName
 * @property {ServiceType} serviceType
 * @property {BookingPriority} priority
 * @property {PaymentMode} paymentMode
 * @property {BookingStatus} status
 * @property {BookingItem[]} items
 * @property {number} totalQuantity
 * @property {number} totalWeightKg
 * @property {number} totalVolumeCbm
 * @property {FreightQuoteBreakdown} quote
 * @property {number} freightAmount
 * @property {string} currency
 * @property {string} notes
 * @property {number} consignmentCount
 * @property {string} createdBy
 * @property {string} createdAt
 * @property {string} updatedAt
 */

/**
 * @typedef {Object} CsvImportRowError
 * @property {number} rowNumber
 * @property {string} bookingRef
 * @property {string} field
 * @property {string} value
 * @property {string} message
 * @property {"error" | "warning"} severity
 */

/**
 * @typedef {Object} CsvImportValidationResult
 * @property {number} totalRows
 * @property {number} validRowCount
 * @property {number} errorRowCount
 * @property {number} validBookingCount
 * @property {number} projectedFreightTotal
 * @property {string} currency
 * @property {CsvImportRowError[]} errors
 * @property {Array<Object>} validBookingsPreview
 */

/**
 * @typedef {Object} BookingListResult
 * @property {BookingRecord[]} items
 * @property {{ totalBookings: number, pendingCount: number, confirmedCount: number, totalFreightValue: number, currency: string }} kpis
 * @property {boolean} isMockData
 */

export const LOGISTICS_CONTRACT_VERSION = "2026.1";
