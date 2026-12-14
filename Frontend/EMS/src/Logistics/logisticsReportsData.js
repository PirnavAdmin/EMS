export const LOGISTICS_REPORTS = [
  { id: "shipments", label: "Shipment Summary", columns: [["id", "Shipment ID"], ["bookingDate", "Booking Date", "date"], ["customer", "Customer"], ["origin", "Origin"], ["destination", "Destination"], ["vehicle", "Vehicle"], ["driver", "Driver"], ["status", "Shipment Status", "status"], ["deliveryDate", "Delivery Date", "date"]] },
  { id: "expenses", label: "Trip Expense Report", columns: [["tripId", "Trip ID"], ["vehicle", "Vehicle"], ["driver", "Driver"], ["fuelExpense", "Fuel Expense", "currency"], ["tollExpense", "Toll Expense", "currency"], ["foodExpense", "Food Expense", "currency"], ["otherExpenses", "Other Expenses", "currency"], ["totalExpense", "Total Expense", "currency"]] },
  { id: "drivers", label: "Driver Performance", columns: [["driver", "Driver Name"], ["totalTrips", "Total Trips", "number"], ["completedTrips", "Completed Trips", "number"], ["delayedTrips", "Delayed Trips", "number"], ["onTimeDelivery", "On-Time Delivery %", "percent"], ["totalDistance", "Total Distance", "distance"]] },
  { id: "vehicles", label: "Vehicle Utilization", columns: [["vehicle", "Vehicle Number"], ["vehicleType", "Vehicle Type"], ["totalTrips", "Total Trips", "number"], ["totalDistance", "Total Distance", "distance"], ["utilization", "Utilization %", "percent"], ["vehicleStatus", "Vehicle Status", "status"]] },
  { id: "customers", label: "Customer-wise Report", columns: [["customer", "Customer"], ["totalShipments", "Total Shipments", "number"], ["completedShipments", "Completed Shipments", "number"], ["pendingShipments", "Pending Shipments", "number"], ["totalRevenue", "Total Revenue", "currency"], ["outstanding", "Outstanding Amount", "currency"]] },
  { id: "transporters", label: "Transporter-wise Report", columns: [["transporter", "Transporter"], ["totalTrips", "Total Trips", "number"], ["completedTrips", "Completed Trips", "number"], ["pendingTrips", "Pending Trips", "number"], ["totalFreight", "Total Freight", "currency"], ["outstanding", "Outstanding Amount", "currency"]] },
  { id: "profitability", label: "Revenue & Profitability", columns: [["period", "Period"], ["totalRevenue", "Total Revenue", "currency"], ["totalExpenses", "Total Expenses", "currency"], ["grossProfit", "Gross Profit", "currency"], ["profitMargin", "Profit Margin %", "percent"]] },
  { id: "pending", label: "Pending Deliveries", columns: [["id", "Shipment ID"], ["customer", "Customer"], ["origin", "Origin"], ["destination", "Destination"], ["vehicle", "Vehicle"], ["expectedDelivery", "Expected Delivery", "date"], ["status", "Current Status", "status"], ["delayDuration", "Delay Duration"]] },
];

export const formatLogisticsReportValue = (value, type) => {
  if (value === null || value === undefined || value === "") return "—";
  if (type === "currency") return `₹${Number(value).toLocaleString("en-IN", { maximumFractionDigits: 0 })}`;
  if (type === "percent") return `${Number(value).toFixed(1)}%`;
  if (type === "distance") return `${Number(value).toLocaleString("en-IN")} km`;
  if (type === "date") {
    const date = new Date(value);
    return Number.isNaN(date.getTime()) ? "—" : date.toLocaleDateString("en-IN", { day: "2-digit", month: "short", year: "numeric" });
  }
  return value;
};
