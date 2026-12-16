namespace EmployeeManagementSystem.Constants
{
    public static class ModuleIds
    {
        // Admin Modules
        public const int Dashboard = 46;
        public const int Employees = 47;
        public const int AddEmployee = 48;
        public const int ScreenPermissions = 49;
        public const int CompanyDetails = 51;
        public const int Departments = 50;
        public const int Holidays = 52;
        public const int Projects = 53;
        public const int JobOpenings = 54;
        public const int Roles = 55;
        public const int Assets = 56;
        public const int Clients = 57;
        public const int Attendance = 58;
        public const int LeaveManagement = 60;
        public const int TaskManagement = 62;
        public const int Payroll = 64;
        public const int OfferLetters = 66;
        public const int Reports = 67;
        public const int AuditLogs = 74;
        public const int FaceIdentity = 81;
        public const int FaceIdentityViewFaces = 82;
        public const int FaceIdentityRegister = 83;
        public const int FaceIdentityReRegister = 84;
        public const int FaceIdentityHistory = 85;


        // User Modules
        public const int UserAttendance = 59;
        public const int UserLeaveManagement = 61;
        public const int UserTaskManagement = 63;
        public const int UserPayslip = 65;
        public const int Notifications = 68;
        public const int UserHolidays = 70;
        public const int UserNotifications = 71;
        public const int AllTickets = 72;
        public const int MyTickets = 73;

        // Logistics Modules (1001-1014)
        public const int LogisticsDashboard = 1001;
        public const int LogisticsMasters = 1002;
        public const int FleetManagement = 1003;
        public const int DriverManagement = 1004;
        public const int BookingManagement = 1005;
        public const int DispatchAndTrips = 1006;
        public const int LogisticsDispatch = DispatchAndTrips;
        public const int LiveTracking = 1007;
        public const int DriverMobileApp = 1008;
        public const int WarehouseManagement = 1009;
        public const int ExpensesAndSettlements = 1010;
        public const int FreightAndBilling = 1011;
        public const int ComplianceAndSafety = 1012;
        public const int LogisticsReports = 1013;
        public const int LogisticsSettings = 1014;

        // Compatibility aliases for Logistics controllers
        public const int LogisticsOrders = BookingManagement;
        public const int LogisticsShipments = DispatchAndTrips;
        public const int LogisticsWarehouse = WarehouseManagement;
        public const int LogisticsInventory = WarehouseManagement;
        public const int LogisticsDeliveryProof = DriverMobileApp;
        public const int LogisticsDrivers = DriverManagement;
        public const int LogisticsFleet = FleetManagement;
        public const int LogisticsRoutes = LogisticsMasters;
        public const int LogisticsTracking = LiveTracking;
        public const int LogisticsBilling = FreightAndBilling;
    }
}