import warehouseService from "./warehouseService";

export const { getWarehouses, getStructure, addZone } = warehouseService;
export const {
  createWarehouse,
  setWarehouseStatus,
  createRack,
  createBin,
  getItems,
  createItem,
  getGrns,
  getGrn,
  createGrn,
  updateGrn,
  postGrn,
  reverseGrn,
} = warehouseService;
export default warehouseService;

