import React, { useEffect, useState } from "react";
import { FaBoxes, FaCalculator, FaList, FaMapMarkerAlt, FaPercent, FaRoute, FaTags, FaTruckLoading, FaUsers } from "react-icons/fa";
import { TableSkeleton } from "../../components/Skeletons";
import { toastError } from "../../components/common/Toast/toastService";
import LogisticsShell from "../components/LogisticsShell";
import LogisticsTabs from "../components/LogisticsTabs";
import useLogisticsPermissions from "../hooks/useLogisticsPermissions";
import logisticsMastersService from "../services/logisticsMastersService";
import VehicleTypesTab from "./VehicleTypesTab";
import MaterialCategoriesTab from "./MaterialCategoriesTab";
import CustomersTab from "./CustomersTab";
import LocationsTab from "./LocationsTab";
import RoutesTab from "./RoutesTab";
import RateCardsTab from "./RateCardsTab";
import TaxChargesTab from "./TaxChargesTab";
import QuoteSimulatorTab from "./QuoteSimulatorTab";

function LogisticsMastersPage() {
  const perms = useLogisticsPermissions(1002, "Logistics Masters");
  const [activeTab, setActiveTab] = useState("vehicle-types");
  const [loading, setLoading] = useState(true);

  const [vehicleTypes, setVehicleTypes] = useState([]);
  const [categories, setCategories] = useState([]);
  const [customers, setCustomers] = useState([]);
  const [branches, setBranches] = useState([]);
  const [locations, setLocations] = useState([]);
  const [routes, setRoutes] = useState([]);
  const [rateCards, setRateCards] = useState([]);
  const [taxCharges, setTaxCharges] = useState([]);
  const [audits, setAudits] = useState([]);

  const loadAll = async () => {
    setLoading(true);
    try {
      const [vt, mc, cust, br, loc, rt, rc, tc, au] = await Promise.all([
        logisticsMastersService.getVehicleTypes(),
        logisticsMastersService.getMaterialCategories(),
        logisticsMastersService.getCustomers(),
        logisticsMastersService.getBranches(),
        logisticsMastersService.getLocations(),
        logisticsMastersService.getRoutes(),
        logisticsMastersService.getRateCards(),
        logisticsMastersService.getTaxCharges(),
        logisticsMastersService.getRateOverrideAudits(),
      ]);
      setVehicleTypes(vt || []);
      setCategories(mc || []);
      setCustomers(cust || []);
      setBranches(br || []);
      setLocations(loc || []);
      setRoutes(rt || []);
      setRateCards(rc || []);
      setTaxCharges(tc || []);
      setAudits(au || []);
    } catch (error) {
      toastError(error?.response?.data?.message || "Failed to load Logistics masters.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadAll();
  }, []);

  const tabs = [
    { key: "vehicle-types", label: "Vehicle Types", icon: FaTruckLoading, count: vehicleTypes.length },
    { key: "material-categories", label: "Material Categories", icon: FaBoxes, count: categories.length },
    { key: "customers", label: "Customers & Addresses", icon: FaUsers, count: customers.length },
    { key: "locations", label: "Locations & Geofencing", icon: FaMapMarkerAlt, count: locations.length },
    { key: "routes", label: "Routes & Stops", icon: FaRoute, count: routes.length },
    { key: "rate-cards", label: "Rate Cards & Slabs", icon: FaTags, count: rateCards.length },
    { key: "tax-charges", label: "Taxes & Charges", icon: FaPercent, count: taxCharges.length },
    { key: "quote-simulator", label: "Quote Simulator & Audits", icon: FaCalculator },
  ];

  return (
    <LogisticsShell
      moduleId={1002}
      title="Logistics Masters"
      subtitle="Manage vehicle types, material categories, customers, branch-linked geofenced hubs, corridors, and commercial pricing."
      icon={FaList}
    >
      <LogisticsTabs tabs={tabs} activeTab={activeTab} onChange={setActiveTab} />

      {loading ? (
        <div className="logistics-card"><TableSkeleton rows={6} columns={6} /></div>
      ) : (
        <>
          {activeTab === "vehicle-types" && <VehicleTypesTab items={vehicleTypes} perms={perms} onReload={loadAll} />}
          {activeTab === "material-categories" && <MaterialCategoriesTab items={categories} perms={perms} onReload={loadAll} />}
          {activeTab === "customers" && <CustomersTab items={customers} perms={perms} onReload={loadAll} />}
          {activeTab === "locations" && <LocationsTab items={locations} branches={branches} perms={perms} onReload={loadAll} />}
          {activeTab === "routes" && <RoutesTab items={routes} locations={locations} perms={perms} onReload={loadAll} />}
          {activeTab === "rate-cards" && (
            <RateCardsTab
              items={rateCards}
              customers={customers}
              routes={routes}
              vehicleTypes={vehicleTypes}
              categories={categories}
              perms={perms}
              onReload={loadAll}
            />
          )}
          {activeTab === "tax-charges" && <TaxChargesTab items={taxCharges} perms={perms} onReload={loadAll} />}
          {activeTab === "quote-simulator" && (
            <QuoteSimulatorTab
              customers={customers}
              routes={routes}
              vehicleTypes={vehicleTypes}
              categories={categories}
              audits={audits}
              perms={perms}
              onReload={loadAll}
            />
          )}
        </>
      )}
    </LogisticsShell>
  );
}

export default LogisticsMastersPage;
