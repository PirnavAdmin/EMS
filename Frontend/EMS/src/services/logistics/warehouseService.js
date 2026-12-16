import {
  logisticsGet,
  logisticsPost,
  logisticsPut,
  requestWithMockFallback,
} from "./logisticsApiClient";
import { API } from "../../api/endpoints";

/**
 * @typedef {{
 *   id: string,
 *   code: string,
 *   skuHint: string,
 *   occupiedUnits: number,
 *   capacityUnits: number,
 *   fillPercent: number
 * }} WarehouseBin
 *
 * @typedef {{
 *   id: string,
 *   code: string,
 *   name: string,
 *   bins: WarehouseBin[]
 * }} WarehouseRack
 *
 * @typedef {{
 *   id: string,
 *   code: string,
 *   name: string,
 *   temperatureMode: string,
 *   fillPercent: number,
 *   racks: WarehouseRack[]
 * }} WarehouseZone
 *
 * @typedef {{
 *   id: string,
 *   code: string,
 *   name: string,
 *   city: string,
 *   pendingGrnCount: number,
 *   putawayTaskCount: number,
 *   capacityPercent: number
 * }} WarehouseSummary
 */

const STORAGE_KEY = "ems_logistics_warehouse_structure_v1";
const delay = (ms = 130) => new Promise((resolve) => setTimeout(resolve, ms));

export function resolveCapacityTone(percent) {
  const num = Number(percent || 0);
  if (num > 90) return "bad";
  if (num > 70) return "warn";
  return "accent";
}

function calcZoneFillPercent(zone) {
  const bins = (zone.racks || []).flatMap((r) => r.bins || []);
  if (bins.length === 0) return Number(zone.fillPercent || 0);
  const totalCap = bins.reduce((sum, b) => sum + Number(b.capacityUnits || 100), 0);
  const totalOcc = bins.reduce((sum, b) => sum + Number(b.occupiedUnits || 0), 0);
  return totalCap > 0 ? Math.round((totalOcc / totalCap) * 100) : 0;
}

function createSeedWarehouseData() {
  const warehouses = [
    {
      id: "wh-mum-01",
      code: "WH-MUM-01",
      name: "Mumbai Bhiwandi Central Hub",
      city: "Mumbai, MH",
      pendingGrnCount: 4,
      putawayTaskCount: 6,
      capacityPercent: 74,
    },
    {
      id: "wh-pun-02",
      code: "WH-PUN-02",
      name: "Pune Chakan Auto DC",
      city: "Pune, MH",
      pendingGrnCount: 2,
      putawayTaskCount: 3,
      capacityPercent: 58,
    },
    {
      id: "wh-blr-03",
      code: "WH-BLR-03",
      name: "Bengaluru Nelamangala Cold Hub",
      city: "Bengaluru, KA",
      pendingGrnCount: 3,
      putawayTaskCount: 5,
      capacityPercent: 81,
    },
  ];

  const structures = {
    "wh-mum-01": {
      warehouseId: "wh-mum-01",
      warehouseName: "Mumbai Bhiwandi Central Hub",
      zones: [
        {
          id: "zn-mum-a",
          code: "Z-A",
          name: "FMCG Bulk Staging",
          temperatureMode: "Ambient",
          fillPercent: 54,
          racks: [
            {
              id: "rk-mum-a1",
              code: "R-A01",
              name: "Rack A01 (Pallet)",
              bins: [
                { id: "bn-mum-1", code: "B-A01-01", skuHint: "APX-440 Apparel", occupiedUnits: 58, capacityUnits: 100, fillPercent: 58 },
                { id: "bn-mum-2", code: "B-A01-02", skuHint: "KVR-205 Grains", occupiedUnits: 50, capacityUnits: 100, fillPercent: 50 },
              ],
            },
            {
              id: "rk-mum-a2",
              code: "R-A02",
              name: "Rack A02 (Carton)",
              bins: [
                { id: "bn-mum-3", code: "B-A02-01", skuHint: "APX-441 Displays", occupiedUnits: 54, capacityUnits: 100, fillPercent: 54 },
              ],
            },
          ],
        },
        {
          id: "zn-mum-b",
          code: "Z-B",
          name: "Cold Chain Vault (2–8°C)",
          temperatureMode: "Chilled 2–8°C",
          fillPercent: 79,
          racks: [
            {
              id: "rk-mum-b1",
              code: "R-B01",
              name: "Cold Rack B01",
              bins: [
                { id: "bn-mum-4", code: "B-B01-01", skuHint: "ZNP-901 Biologics", occupiedUnits: 82, capacityUnits: 100, fillPercent: 82 },
                { id: "bn-mum-5", code: "B-B01-02", skuHint: "ZNP-902 Insulin", occupiedUnits: 76, capacityUnits: 100, fillPercent: 76 },
              ],
            },
          ],
        },
        {
          id: "zn-mum-c",
          code: "Z-C",
          name: "High-Bay Dispatch Buffer",
          temperatureMode: "Ambient",
          fillPercent: 94,
          racks: [
            {
              id: "rk-mum-c1",
              code: "R-C01",
              name: "Dispatch Lane C01",
              bins: [
                { id: "bn-mum-6", code: "B-C01-01", skuHint: "ORN-710 Brake Calipers", occupiedUnits: 96, capacityUnits: 100, fillPercent: 96 },
                { id: "bn-mum-7", code: "B-C01-02", skuHint: "APX-512 Signage", occupiedUnits: 92, capacityUnits: 100, fillPercent: 92 },
              ],
            },
          ],
        },
        {
          id: "zn-mum-d",
          code: "Z-D",
          name: "Quarantine & Returns Bay",
          temperatureMode: "Ambient",
          fillPercent: 35,
          racks: [
            {
              id: "rk-mum-d1",
              code: "R-D01",
              name: "Hold Rack D01",
              bins: [
                { id: "bn-mum-8", code: "B-D01-01", skuHint: "Pending QC Inspection", occupiedUnits: 35, capacityUnits: 100, fillPercent: 35 },
              ],
            },
          ],
        },
      ],
    },
    "wh-pun-02": {
      warehouseId: "wh-pun-02",
      warehouseName: "Pune Chakan Auto DC",
      zones: [
        {
          id: "zn-pun-a",
          code: "Z-A",
          name: "Powertrain Heavy Racks",
          temperatureMode: "Ambient",
          fillPercent: 62,
          racks: [
            {
              id: "rk-pun-a1",
              code: "R-P01",
              name: "Heavy Rack P01",
              bins: [
                { id: "bn-pun-1", code: "B-P01-01", skuHint: "ORN-889 Transmissions", occupiedUnits: 68, capacityUnits: 100, fillPercent: 68 },
                { id: "bn-pun-2", code: "B-P01-02", skuHint: "ORN-715 Axles", occupiedUnits: 56, capacityUnits: 100, fillPercent: 56 },
              ],
            },
          ],
        },
        {
          id: "zn-pun-b",
          code: "Z-B",
          name: "Hazmat Class 3 Bunker",
          temperatureMode: "Ventilated",
          fillPercent: 78,
          racks: [
            {
              id: "rk-pun-b1",
              code: "R-P02",
              name: "Solvent Rack P02",
              bins: [
                { id: "bn-pun-3", code: "B-P02-01", skuHint: "MAT-HAZM Solvents", occupiedUnits: 78, capacityUnits: 100, fillPercent: 78 },
              ],
            },
          ],
        },
      ],
    },
    "wh-blr-03": {
      warehouseId: "wh-blr-03",
      warehouseName: "Bengaluru Nelamangala Cold Hub",
      zones: [
        {
          id: "zn-blr-a",
          code: "Z-A",
          name: "Pharma Ultra-Cool (-20°C)",
          temperatureMode: "Frozen -20°C",
          fillPercent: 92,
          racks: [
            {
              id: "rk-blr-a1",
              code: "R-N01",
              name: "Cryo Rack N01",
              bins: [
                { id: "bn-blr-1", code: "B-N01-01", skuHint: "ZNP-990 Vaccines", occupiedUnits: 92, capacityUnits: 100, fillPercent: 92 },
              ],
            },
          ],
        },
        {
          id: "zn-blr-b",
          code: "Z-B",
          name: "Electronics & Clean Room",
          temperatureMode: "Humidity Controlled",
          fillPercent: 66,
          racks: [
            {
              id: "rk-blr-b1",
              code: "R-N02",
              name: "ESD Rack N02",
              bins: [
                { id: "bn-blr-2", code: "B-N02-01", skuHint: "MAT-ELEC Controllers", occupiedUnits: 66, capacityUnits: 100, fillPercent: 66 },
              ],
            },
          ],
        },
      ],
    },
  };

  return { warehouses, structures };
}

function readState() {
  if (typeof window === "undefined") return createSeedWarehouseData();
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY);
    if (!raw) {
      const seed = createSeedWarehouseData();
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(seed));
      return seed;
    }
    const parsed = JSON.parse(raw);
    if (!Array.isArray(parsed?.warehouses) || !parsed?.structures) {
      const seed = createSeedWarehouseData();
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(seed));
      return seed;
    }
    return parsed;
  } catch {
    return createSeedWarehouseData();
  }
}

function writeState(nextState) {
  if (typeof window !== "undefined") {
    try {
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(nextState));
    } catch {
      // Ignore quota errors.
    }
  }
  return nextState;
}

const warehouseService = {
  /**
   * Fetch all warehouses and top-level KPI metrics.
   */
  getWarehouses: async () => {
    const response = await logisticsGet(API.LOGISTICS.WAREHOUSES.LIST);
    const list = Array.isArray(response) ? response : response?.items || response?.warehouses || [];
    return { warehouses: list.map((warehouse) => ({
      ...warehouse,
      code: warehouse.warehouseCode,
      name: warehouse.warehouseName,
      zones: (warehouse.zones || []).map((zone) => ({
        ...zone, code: zone.zoneCode, name: zone.zoneName,
        racks: (zone.racks || []).map((rack) => ({
          ...rack, code: rack.rackCode,
          bins: (rack.bins || []).map((bin) => ({ ...bin, code: bin.binCode })),
        })),
      })),
    })), isMockData: false };
  },

  /**
   * Fetch Zone > Rack > Bin hierarchy for the selected warehouse.
   */
  getStructure: async (warehouseId) => {
    const result = await warehouseService.getWarehouses();
    const warehouse = result.warehouses.find((item) => String(item.id) === String(warehouseId));
    const zones = (warehouse?.zones || []).map((zone) => ({
      ...zone, fillPercent: calcZoneFillPercent(zone),
    }));
    return { warehouseId, zones, isMockData: false };
  },

  /**
   * Add a new zone (with initial rack & starter bin) under a warehouse.
   */
  addZone: async (warehouseId, { code, name, temperatureMode = "Ambient", initialFillPercent = 0 }) => {
    const { data, isMockData } = await requestWithMockFallback({
      request: () => logisticsPost(API.LOGISTICS.WAREHOUSES.ZONES(warehouseId), {
        zoneCode: code, zoneName: name,
      }),
      mock: async () => {
        await delay(140);
        const state = readState();
        const currentStruct = state.structures[warehouseId] || {
          warehouseId,
          zones: [],
        };
        const zoneCode = String(code || `Z-${currentStruct.zones.length + 1}`).toUpperCase();
        const clampedFill = Math.max(0, Math.min(100, Math.round(Number(initialFillPercent || 0))));
        const newZone = {
          id: `zn-${Date.now()}`,
          code: zoneCode,
          name: String(name || "New Storage Zone").trim(),
          temperatureMode,
          fillPercent: clampedFill,
          racks: [
            {
              id: `rk-${Date.now()}`,
              code: `R-${zoneCode}01`,
              name: `Rack ${zoneCode}01`,
              bins: [
                {
                  id: `bn-${Date.now()}`,
                  code: `B-${zoneCode}01-01`,
                  skuHint: "Open Staging",
                  occupiedUnits: clampedFill,
                  capacityUnits: 100,
                  fillPercent: clampedFill,
                },
              ],
            },
          ],
        };

        const updatedStruct = {
          ...currentStruct,
          zones: [...(currentStruct.zones || []), newZone],
        };
        writeState({
          ...state,
          structures: {
            ...state.structures,
            [warehouseId]: updatedStruct,
          },
        });
        return newZone;
      },
    });
    return { zone: data, isMockData };
  },

  createWarehouse: (payload) => logisticsPost(API.LOGISTICS.WAREHOUSES.CREATE, payload),
  setWarehouseStatus: (warehouseId, isActive) => logisticsPost(
    API.LOGISTICS.WAREHOUSES.STATUS(warehouseId), null, { params: { isActive } }
  ),
  createRack: (zoneId, payload) => logisticsPost(API.LOGISTICS.WAREHOUSES.RACKS(zoneId), payload),
  createBin: (rackId, payload) => logisticsPost(API.LOGISTICS.WAREHOUSES.BINS(rackId), payload),
  getItems: () => logisticsGet(API.LOGISTICS.WAREHOUSES.ITEMS),
  createItem: (payload) => logisticsPost(API.LOGISTICS.WAREHOUSES.ITEMS, payload),
  getGrns: (params = { page: 1, pageSize: 20 }) => logisticsGet(API.LOGISTICS.WAREHOUSES.GRNS, params),
  getGrn: (grnId) => logisticsGet(API.LOGISTICS.WAREHOUSES.GRN_BY_ID(grnId)),
  createGrn: (payload) => logisticsPost(API.LOGISTICS.WAREHOUSES.CREATE_GRN, payload),
  updateGrn: (grnId, payload) => logisticsPut(API.LOGISTICS.WAREHOUSES.UPDATE_GRN(grnId), payload),
  postGrn: (grnId) => logisticsPost(API.LOGISTICS.WAREHOUSES.POST_GRN(grnId)),
  reverseGrn: (grnId, payload) => logisticsPost(API.LOGISTICS.WAREHOUSES.REVERSE_GRN(grnId), payload),

  resetMockData: () => writeState(createSeedWarehouseData()),
};

export default warehouseService;
