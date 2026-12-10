using EmployeeManagementSystem.Constants;

namespace EmployeeManagementSystem.Authorization.Logistics
{
    public static class LogisticsAuthorizationConstants
    {
        public static readonly int[] Group1ModuleIds =
        {
            ModuleIds.LogisticsMasters,
            ModuleIds.FleetManagement,
            ModuleIds.DriverManagement,
            ModuleIds.ComplianceAndSafety,
            ModuleIds.LogisticsSettings
        };

        public static readonly int[] AllLogisticsModuleIds =
        {
            ModuleIds.LogisticsDashboard,
            ModuleIds.LogisticsMasters,
            ModuleIds.FleetManagement,
            ModuleIds.DriverManagement,
            ModuleIds.BookingManagement,
            ModuleIds.DispatchAndTrips,
            ModuleIds.LiveTracking,
            ModuleIds.DriverMobileApp,
            ModuleIds.WarehouseManagement,
            ModuleIds.ExpensesAndSettlements,
            ModuleIds.FreightAndBilling,
            ModuleIds.ComplianceAndSafety,
            ModuleIds.LogisticsReports,
            ModuleIds.LogisticsSettings
        };
    }
}
