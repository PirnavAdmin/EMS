using System.Security.Claims;
using EmployeeManagementSystem.Authorization.Logistics;
using EmployeeManagementSystem.Constants;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
using EmployeeManagementSystem.Models;
using EmployeeManagementSystem.Models.Logistics;
using EmployeeManagementSystem.Models.Master;
using EmployeeManagementSystem.Repositories.Logistics;
using EmployeeManagementSystem.Services;
using EmployeeManagementSystem.Services.Logistics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;

namespace EmployeeManagementSystem.Tests.Logistics
{
    public sealed class LogisticsReportTestFixture : IDisposable
    {
        private readonly SqliteConnection _appConn;
        private readonly SqliteConnection _masterConn;

        public LogisticsTestAppDbContext AppContext { get; }
        public LogisticsTestMasterDbContext MasterContext { get; }
        public IPermissionService PermissionService { get; }
        public ILogisticsReportAccessResolver AccessResolver { get; }
        public ILogisticsReportRepository Repository { get; }
        public ILogisticsReportService ReportService { get; }
        public ILogisticsReportExportService ExportService { get; }

        static LogisticsReportTestFixture()
        {
            QuestPDF.Settings.License = LicenseType.Community;
        }

        public LogisticsReportTestFixture(bool seedStandardData = true)
        {
            _appConn = new SqliteConnection("DataSource=:memory:");
            _appConn.Open();
            _masterConn = new SqliteConnection("DataSource=:memory:");
            _masterConn.Open();

            var appOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_appConn)
                .Options;

            var masterOptions = new DbContextOptionsBuilder<MasterDbContext>()
                .UseSqlite(_masterConn)
                .Options;

            AppContext = new LogisticsTestAppDbContext(appOptions);
            MasterContext = new LogisticsTestMasterDbContext(masterOptions);

            AppContext.Database.EnsureCreated();
            MasterContext.Database.EnsureCreated();

            PermissionService = new PermissionService(AppContext, MasterContext, new TestTenantProvider());
            AccessResolver = new LogisticsReportAccessResolver(AppContext, PermissionService);
            Repository = new LogisticsReportRepository(AppContext);
            ReportService = new LogisticsReportService(Repository, AccessResolver);
            ExportService = new LogisticsReportExportService(Repository, AccessResolver);

            if (seedStandardData)
            {
                SeedStandardData();
            }
        }

        public ClaimsPrincipal CreateAdminPrincipal(int orgId = 1, int adminId = 10, string email = "admin@org1.test")
        {
            return new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Role, "Admin"),
                new Claim("AdminId", adminId.ToString()),
                new Claim("OrganizationId", orgId.ToString()),
                new Claim(ClaimTypes.Email, email)
            }, "TestAuth"));
        }

        public ClaimsPrincipal CreateEmployeePrincipal(int orgId, string employeeId, string email)
        {
            return new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Role, "Employee"),
                new Claim("EmployeeId", employeeId),
                new Claim("OrganizationId", orgId.ToString()),
                new Claim(ClaimTypes.Email, email)
            }, "TestAuth"));
        }

        public ClaimsPrincipal CreateSuperAdminPrincipal()
        {
            return new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Role, "SuperAdmin"),
                new Claim("SuperAdminId", "1"),
                new Claim("OrganizationId", "1")
            }, "TestAuth"));
        }

        private void SeedStandardData()
        {
            MasterContext.Organizations.AddRange(
                new Organization
                {
                    Id = 1,
                    OrganizationCode = "ORG1",
                    OrganizationName = "Org One",
                    DatabaseName = "test_org1",
                    DbHost = "localhost",
                    DbPort = 3306,
                    Status = "Active"
                },
                new Organization
                {
                    Id = 2,
                    OrganizationCode = "ORG2",
                    OrganizationName = "Org Two",
                    DatabaseName = "test_org2",
                    DbHost = "localhost",
                    DbPort = 3306,
                    Status = "Active"
                });

            MasterContext.OrganizationModulePermissions.AddRange(
                new OrganizationModulePermission { OrganizationCode = "ORG1", ModuleKey = "LOGISTICS", IsEnabled = true },
                new OrganizationModulePermission { OrganizationCode = "ORG2", ModuleKey = "LOGISTICS", IsEnabled = true });
            MasterContext.SaveChanges();

            AppContext.Modules.AddRange(
                new Module { ModuleId = ModuleIds.LogisticsMasters, ModuleName = "Logistics Masters", Suite = "Logistics" },
                new Module { ModuleId = ModuleIds.FleetManagement, ModuleName = "Fleet Management", Suite = "Logistics" },
                new Module { ModuleId = ModuleIds.DriverManagement, ModuleName = "Driver Management", Suite = "Logistics" },
                new Module { ModuleId = ModuleIds.LogisticsReports, ModuleName = "Logistics Reports", Suite = "Logistics" },
                new Module { ModuleId = ModuleIds.FreightAndBilling, ModuleName = "Freight & Billing", Suite = "Logistics" },
                new Module { ModuleId = ModuleIds.ExpensesAndSettlements, ModuleName = "Expenses & Settlements", Suite = "Logistics" },
                new Module { ModuleId = ModuleIds.LogisticsSettings, ModuleName = "Logistics Settings", Suite = "Logistics" });

            AppContext.Admins.AddRange(
                new Admin { Id = 10, FullName = "Admin Org1", Email = "admin@org1.test", Password = "x", OrganizationId = 1 },
                new Admin { Id = 20, FullName = "Admin Org2", Email = "admin@org2.test", Password = "x", OrganizationId = 2 });

            AppContext.AdminPermissions.AddRange(
                new AdminPermission { AdminId = 10, ModuleId = ModuleIds.LogisticsMasters, CanAccess = true, CanView = true },
                new AdminPermission { AdminId = 10, ModuleId = ModuleIds.FleetManagement, CanAccess = true, CanView = true },
                new AdminPermission { AdminId = 10, ModuleId = ModuleIds.DriverManagement, CanAccess = true, CanView = true },
                new AdminPermission { AdminId = 10, ModuleId = ModuleIds.LogisticsSettings, CanAccess = true, CanView = true },
                new AdminPermission { AdminId = 10, ModuleId = ModuleIds.LogisticsReports, CanAccess = true, CanView = true, CanExport = true },
                new AdminPermission { AdminId = 10, ModuleId = ModuleIds.FreightAndBilling, CanAccess = true, CanView = true },
                new AdminPermission { AdminId = 20, ModuleId = ModuleIds.LogisticsReports, CanAccess = true, CanView = true, CanExport = true },
                new AdminPermission { AdminId = 20, ModuleId = ModuleIds.FreightAndBilling, CanAccess = true, CanView = true });

            AppContext.Roles.AddRange(
                new Role { RoleId = 101, Name = "Logistics Ops", SuiteType = "Logistics", OrganizationId = 1 },
                new Role { RoleId = 102, Name = "Logistics Finance", SuiteType = "Logistics", OrganizationId = 1 },
                new Role { RoleId = 103, Name = "HR Basic", SuiteType = "HRMS", OrganizationId = 1 });

            AppContext.RolePermissions.AddRange(
                new RolePermission { RoleId = 101, OrganizationId = 1, ModuleId = ModuleIds.LogisticsReports, CanAccess = true, CanView = true, CanExport = false },
                new RolePermission { RoleId = 102, OrganizationId = 1, ModuleId = ModuleIds.LogisticsReports, CanAccess = true, CanView = true, CanExport = true },
                new RolePermission { RoleId = 102, OrganizationId = 1, ModuleId = ModuleIds.FreightAndBilling, CanAccess = true, CanView = true });

            AppContext.Branches.AddRange(
                new Branch { Id = 1, OrganizationId = 1, BranchName = "Mumbai Hub", Branch_Id = "BR-MUM" },
                new Branch { Id = 2, OrganizationId = 1, BranchName = "Delhi Hub", Branch_Id = "BR-DEL" },
                new Branch { Id = 3, OrganizationId = 2, BranchName = "Org2 Hub", Branch_Id = "BR-O2" });

            AppContext.Employees.AddRange(
                new Employee { Id = 1, OrganizationId = 1, Employee_Id = "DRV-001", Name = "Ramesh Kumar", Department = "Logistics", RoleName = "Driver", Status = "Active", Branch_Id = "BR-MUM", RoleId = 101 },
                new Employee { Id = 2, OrganizationId = 1, Employee_Id = "OPS-BR1", Name = "Branch1 Ops", Department = "Logistics", RoleName = "Logistics Ops", Status = "Active", Branch_Id = "BR-MUM", RoleId = 101, Email = "ops1@org1.test" },
                new Employee { Id = 3, OrganizationId = 1, Employee_Id = "FIN-HQ", Name = "HQ Finance", Department = "Logistics", RoleName = "Logistics Finance", Status = "Active", Branch_Id = null, RoleId = 102, Email = "fin@org1.test" },
                new Employee { Id = 4, OrganizationId = 1, Employee_Id = "HR-001", Name = "HR Clerk", Department = "HR", RoleName = "HR Basic", Status = "Active", RoleId = 103, Email = "hr@org1.test" });

            AppContext.LogisticsSettings.Add(new LogisticsSettings { OrganizationId = 1, DefaultCurrency = "INR" });

            AppContext.LogisticsVehicleTypes.Add(new VehicleType { Id = 1, OrganizationId = 1, TypeCode = "TRK-10T", Name = "10T Truck", CapacityKg = 10000m });

            AppContext.LogisticsLocations.AddRange(
                new LogisticsLocation { Id = 1, OrganizationId = 1, LocationCode = "MUM-HUB", LocationName = "Mumbai Warehouse", BranchId = 1 },
                new LogisticsLocation { Id = 2, OrganizationId = 1, LocationCode = "DEL-HUB", LocationName = "Delhi Warehouse", BranchId = 2 },
                new LogisticsLocation { Id = 3, OrganizationId = 2, LocationCode = "O2-HUB", LocationName = "Org2 Hub", BranchId = 3 });

            AppContext.LogisticsVehicles.AddRange(
                new Vehicle { Id = 1, OrganizationId = 1, VehicleCode = "VEH-01", RegistrationNumber = "MH01AB1234", VehicleTypeId = 1, HomeLocationId = 1, CurrentStatus = "AVAILABLE" },
                new Vehicle { Id = 2, OrganizationId = 1, VehicleCode = "VEH-02", RegistrationNumber = "DL02CD5678", VehicleTypeId = 1, HomeLocationId = 2, CurrentStatus = "ON_TRIP" },
                new Vehicle { Id = 3, OrganizationId = 2, VehicleCode = "VEH-O2", RegistrationNumber = "KA03EF9999", HomeLocationId = 3, CurrentStatus = "AVAILABLE" });

            AppContext.LogisticsDriverProfiles.AddRange(
                new DriverProfile { Id = 1, OrganizationId = 1, EmployeeId = "DRV-001", DriverCode = "DRV001", HomeLocationId = 1, AvailabilityStatus = "AVAILABLE" });

            AppContext.LogisticsCustomers.AddRange(
                new LogisticsCustomer { Id = 1, OrganizationId = 1, CustomerCode = "CUST-1", CustomerName = "Acme Logistics Ltd" },
                new LogisticsCustomer { Id = 2, OrganizationId = 1, CustomerCode = "CUST-2", CustomerName = "=HYPERLINK(\"http://evil\",\"FormulaCo\")" },
                new LogisticsCustomer { Id = 3, OrganizationId = 2, CustomerCode = "CUST-O2", CustomerName = "Org2 Customer" });

            AppContext.LogisticsTransporters.AddRange(
                new Transporter { Id = 1, OrganizationId = 1, TransporterCode = "TRN-1", TransporterName = "Swift Carriers" });

            // Previous period (Feb 2026) and Current period (Mar 2026)
            AppContext.LogisticsTrips.AddRange(
                new LogisticsTrip
                {
                    Id = 1, OrganizationId = 1, TripNumber = "TRP-1001", TripDate = new DateTime(2026, 3, 2),
                    BranchId = 1, OriginLocationId = 1, DestinationLocationId = 2, VehicleId = 1, DriverProfileId = 1,
                    TransporterId = 1, TripStatus = "COMPLETED",
                    ScheduledStartDate = new DateTime(2026, 3, 2, 8, 0, 0), ActualStartDate = new DateTime(2026, 3, 2, 8, 0, 0),
                    ExpectedArrivalDate = new DateTime(2026, 3, 4, 18, 0, 0), ActualArrivalDate = new DateTime(2026, 3, 4, 16, 0, 0),
                    PlannedDistanceKm = 1400m, ActualDistanceKm = 1420m, TransporterFreightAmount = 3000m
                },
                new LogisticsTrip
                {
                    Id = 2, OrganizationId = 1, TripNumber = "TRP-1002", TripDate = new DateTime(2026, 3, 10),
                    BranchId = 2, OriginLocationId = 2, DestinationLocationId = 1, VehicleId = 2, DriverProfileId = 1,
                    TripStatus = "DELAYED",
                    ScheduledStartDate = new DateTime(2026, 3, 10, 8, 0, 0), ActualStartDate = new DateTime(2026, 3, 10, 9, 0, 0),
                    ExpectedArrivalDate = new DateTime(2026, 3, 12, 12, 0, 0), ActualArrivalDate = new DateTime(2026, 3, 12, 18, 0, 0),
                    PlannedDistanceKm = 1400m, ActualDistanceKm = 1450m
                },
                new LogisticsTrip
                {
                    Id = 3, OrganizationId = 1, TripNumber = "TRP-0901", TripDate = new DateTime(2026, 2, 10),
                    BranchId = 1, OriginLocationId = 1, DestinationLocationId = 2, VehicleId = 1, DriverProfileId = 1,
                    TripStatus = "COMPLETED",
                    ScheduledStartDate = new DateTime(2026, 2, 10, 8, 0, 0), ActualStartDate = new DateTime(2026, 2, 10, 8, 0, 0),
                    ExpectedArrivalDate = new DateTime(2026, 2, 12, 18, 0, 0), ActualArrivalDate = new DateTime(2026, 2, 12, 15, 0, 0),
                    PlannedDistanceKm = 1200m, ActualDistanceKm = 1200m
                });

            AppContext.LogisticsShipments.AddRange(
                // Current period (Mar 2026): 1 Completed On-Time, 1 Completed Delayed, 1 In-Transit, 1 Pending, 1 Cancelled
                new LogisticsShipment
                {
                    Id = 1, OrganizationId = 1, ShipmentNumber = "SHP-1001", TripId = 1, CustomerId = 1, BranchId = 1,
                    OriginLocationId = 1, DestinationLocationId = 2, OriginName = "Mumbai", DestinationName = "Delhi",
                    VehicleId = 1, DriverProfileId = 1, TransporterId = 1,
                    BookingDate = new DateTime(2026, 3, 2, 6, 0, 0), DispatchedAt = new DateTime(2026, 3, 2, 8, 0, 0),
                    ExpectedDeliveryDate = new DateTime(2026, 3, 4, 18, 0, 0), ActualDeliveryDate = new DateTime(2026, 3, 4, 16, 0, 0),
                    ShipmentStatus = "DELIVERED", DeliveryStatus = "ON_TIME", WeightKg = 5000m, FreightAmount = 25000m,
                    LastStatusUpdatedAt = new DateTime(2026, 3, 4, 16, 0, 0)
                },
                new LogisticsShipment
                {
                    Id = 2, OrganizationId = 1, ShipmentNumber = "SHP-1002", TripId = 2, CustomerId = 2, BranchId = 2,
                    OriginLocationId = 2, DestinationLocationId = 1, OriginName = "Delhi", DestinationName = "Mumbai",
                    VehicleId = 2, DriverProfileId = 1,
                    BookingDate = new DateTime(2026, 3, 10, 6, 0, 0), DispatchedAt = new DateTime(2026, 3, 10, 9, 0, 0),
                    ExpectedDeliveryDate = new DateTime(2026, 3, 12, 12, 0, 0), ActualDeliveryDate = new DateTime(2026, 3, 12, 18, 0, 0),
                    ShipmentStatus = "COMPLETED", DeliveryStatus = "DELAYED", DelayReason = "Highway congestion",
                    WeightKg = 4500m, FreightAmount = 18000m, LastStatusUpdatedAt = new DateTime(2026, 3, 12, 18, 0, 0)
                },
                new LogisticsShipment
                {
                    Id = 3, OrganizationId = 1, ShipmentNumber = "SHP-1003", CustomerId = 1, BranchId = 1,
                    OriginLocationId = 1, DestinationLocationId = 2, OriginName = "Mumbai", DestinationName = "Delhi",
                    VehicleId = 1, DriverProfileId = 1,
                    BookingDate = new DateTime(2026, 3, 15, 10, 0, 0), DispatchedAt = new DateTime(2026, 3, 15, 12, 0, 0),
                    ExpectedDeliveryDate = new DateTime(2026, 3, 18, 12, 0, 0),
                    ShipmentStatus = "IN_TRANSIT", DeliveryStatus = "IN_TRANSIT", WeightKg = 3000m, FreightAmount = 12000m,
                    LastStatusUpdatedAt = new DateTime(2026, 3, 16, 9, 0, 0)
                },
                new LogisticsShipment
                {
                    Id = 4, OrganizationId = 1, ShipmentNumber = "SHP-1004", CustomerId = 1, BranchId = 1,
                    OriginLocationId = 1, DestinationLocationId = 2, OriginName = "Mumbai", DestinationName = "Pune",
                    BookingDate = new DateTime(2026, 3, 20, 10, 0, 0),
                    ExpectedDeliveryDate = new DateTime(2026, 3, 22, 10, 0, 0),
                    ShipmentStatus = "PENDING", DeliveryStatus = "PENDING", WeightKg = 1500m, FreightAmount = 6000m,
                    LastStatusUpdatedAt = new DateTime(2026, 3, 20, 10, 0, 0)
                },
                new LogisticsShipment
                {
                    Id = 5, OrganizationId = 1, ShipmentNumber = "SHP-1005", CustomerId = 1, BranchId = 1,
                    OriginLocationId = 1, DestinationLocationId = 2, OriginName = "Mumbai", DestinationName = "Surat",
                    BookingDate = new DateTime(2026, 3, 21, 10, 0, 0),
                    ShipmentStatus = "CANCELLED", DeliveryStatus = "CANCELLED", WeightKg = 1000m, FreightAmount = 4000m,
                    LastStatusUpdatedAt = new DateTime(2026, 3, 21, 12, 0, 0)
                },
                // Previous period (Feb 2026)
                new LogisticsShipment
                {
                    Id = 6, OrganizationId = 1, ShipmentNumber = "SHP-0901", TripId = 3, CustomerId = 1, BranchId = 1,
                    OriginLocationId = 1, DestinationLocationId = 2, OriginName = "Mumbai", DestinationName = "Delhi",
                    VehicleId = 1, DriverProfileId = 1,
                    BookingDate = new DateTime(2026, 2, 10, 6, 0, 0), DispatchedAt = new DateTime(2026, 2, 10, 8, 0, 0),
                    ExpectedDeliveryDate = new DateTime(2026, 2, 12, 18, 0, 0), ActualDeliveryDate = new DateTime(2026, 2, 12, 15, 0, 0),
                    ShipmentStatus = "DELIVERED", DeliveryStatus = "ON_TIME", WeightKg = 4000m, FreightAmount = 20000m,
                    LastStatusUpdatedAt = new DateTime(2026, 2, 12, 15, 0, 0)
                },
                // Tenant 2 shipment (must remain isolated)
                new LogisticsShipment
                {
                    Id = 7, OrganizationId = 2, ShipmentNumber = "SHP-ORG2", CustomerId = 3, BranchId = 3,
                    OriginLocationId = 3, DestinationLocationId = 3, OriginName = "Org2 A", DestinationName = "Org2 B",
                    VehicleId = 3, BookingDate = new DateTime(2026, 3, 5, 10, 0, 0),
                    ShipmentStatus = "DELIVERED", DeliveryStatus = "ON_TIME", WeightKg = 2000m, FreightAmount = 99999m,
                    LastStatusUpdatedAt = new DateTime(2026, 3, 5, 12, 0, 0)
                });

            // FuelLog: #1 linked to TripExpense (must NOT double count), #2 standalone
            AppContext.LogisticsFuelLogs.AddRange(
                new FuelLog
                {
                    Id = 1, OrganizationId = 1, VehicleId = 1, FuelDate = new DateTime(2026, 3, 2),
                    QuantityLiters = 100m, PricePerLiter = 90m, TotalCost = 9000m,
                    PreviousOdometerKm = 10000m, OdometerKm = 10500m, DistanceCoveredKm = 500m
                },
                new FuelLog
                {
                    Id = 2, OrganizationId = 1, VehicleId = 2, FuelDate = new DateTime(2026, 3, 11),
                    QuantityLiters = 50m, PricePerLiter = 90m, TotalCost = 4500m,
                    PreviousOdometerKm = 20000m, OdometerKm = 20250m, DistanceCoveredKm = 250m
                });

            // TripExpenses: Trip 1 has Fuel (9000 linked to FuelLog#1), Duplicate Fuel (9000 same SourceReferenceKey -> deduplicated!), Toll (1200), Food (500)
            // Trip 2 has Driver (1000)
            AppContext.LogisticsTripExpenses.AddRange(
                new TripExpense { Id = 1, OrganizationId = 1, ExpenseCode = "EXP-1", TripId = 1, VehicleId = 1, DriverProfileId = 1, BranchId = 1, ExpenseDate = new DateTime(2026, 3, 2), ExpenseCategory = "FUEL", Amount = 9000m, ApprovalStatus = "APPROVED", FuelLogId = 1, SourceReferenceKey = "FUEL-DUP-KEY" },
                new TripExpense { Id = 2, OrganizationId = 1, ExpenseCode = "EXP-2", TripId = 1, VehicleId = 1, DriverProfileId = 1, BranchId = 1, ExpenseDate = new DateTime(2026, 3, 2), ExpenseCategory = "FUEL", Amount = 9000m, ApprovalStatus = "APPROVED", FuelLogId = 1, SourceReferenceKey = "FUEL-DUP-KEY" },
                new TripExpense { Id = 3, OrganizationId = 1, ExpenseCode = "EXP-3", TripId = 1, VehicleId = 1, DriverProfileId = 1, BranchId = 1, ExpenseDate = new DateTime(2026, 3, 3), ExpenseCategory = "TOLL", Amount = 1200m, ApprovalStatus = "APPROVED" },
                new TripExpense { Id = 4, OrganizationId = 1, ExpenseCode = "EXP-4", TripId = 1, VehicleId = 1, DriverProfileId = 1, BranchId = 1, ExpenseDate = new DateTime(2026, 3, 3), ExpenseCategory = "FOOD", Amount = 500m, ApprovalStatus = "APPROVED" },
                new TripExpense { Id = 5, OrganizationId = 1, ExpenseCode = "EXP-5", TripId = 2, VehicleId = 2, DriverProfileId = 1, BranchId = 2, ExpenseDate = new DateTime(2026, 3, 11), ExpenseCategory = "DRIVER", Amount = 1000m, ApprovalStatus = "APPROVED" },
                new TripExpense { Id = 6, OrganizationId = 1, ExpenseCode = "EXP-6", TripId = 1, VehicleId = 1, DriverProfileId = 1, BranchId = 1, ExpenseDate = new DateTime(2026, 3, 3), ExpenseCategory = "OTHER", Amount = 999m, ApprovalStatus = "REJECTED" });

            AppContext.LogisticsTransporterSettlements.Add(
                new TransporterSettlement
                {
                    Id = 1, OrganizationId = 1, SettlementNumber = "SET-1", TransporterId = 1, TripId = 1, BranchId = 1,
                    SettlementDate = new DateTime(2026, 3, 5), FreightAmount = 3000m, DeductionAmount = 200m, PaidAmount = 2000m, Status = "PARTIAL"
                });

            // Invoices:
            // INV-1 (Mar 4): 25,000 - 2,000 (approved credit note) = 23,000 net; 15,000 paid (with 1 duplicate payment ref ignored!) => 8,000 outstanding
            // INV-2 (Mar 12): 18,000 net; 0 paid => 18,000 outstanding
            // INV-3 (Mar 15): DRAFT 50,000 (must NOT count)
            // INV-4 (Mar 16): CANCELLED 30,000 (must NOT count)
            // INV-5 (Mar 17): VOID 40,000 (must NOT count)
            // INV-0901 (Feb 12): 20,000 net; 20,000 paid => 0 outstanding
            // INV-ORG2 (Mar 5, Org 2): 99,999 (must NOT leak to Org 1)
            AppContext.LogisticsInvoices.AddRange(
                new LogisticsInvoice { Id = 1, OrganizationId = 1, InvoiceNumber = "INV-1001", InvoiceDate = new DateTime(2026, 3, 4), DueDate = new DateTime(2026, 4, 3), CustomerId = 1, ShipmentId = 1, TripId = 1, BranchId = 1, SubTotal = 25000m, TotalAmount = 25000m, InvoiceStatus = "PARTIALLY_PAID", PaymentStatus = "PARTIAL" },
                new LogisticsInvoice { Id = 2, OrganizationId = 1, InvoiceNumber = "INV-1002", InvoiceDate = new DateTime(2026, 3, 12), DueDate = new DateTime(2026, 3, 15), CustomerId = 2, ShipmentId = 2, TripId = 2, BranchId = 2, SubTotal = 18000m, TotalAmount = 18000m, InvoiceStatus = "ISSUED", PaymentStatus = "UNPAID" },
                new LogisticsInvoice { Id = 3, OrganizationId = 1, InvoiceNumber = "INV-DRAFT", InvoiceDate = new DateTime(2026, 3, 15), CustomerId = 1, BranchId = 1, TotalAmount = 50000m, InvoiceStatus = "DRAFT", PaymentStatus = "UNPAID" },
                new LogisticsInvoice { Id = 4, OrganizationId = 1, InvoiceNumber = "INV-CANC", InvoiceDate = new DateTime(2026, 3, 16), CustomerId = 1, BranchId = 1, TotalAmount = 30000m, InvoiceStatus = "CANCELLED", PaymentStatus = "CANCELLED" },
                new LogisticsInvoice { Id = 5, OrganizationId = 1, InvoiceNumber = "INV-VOID", InvoiceDate = new DateTime(2026, 3, 17), CustomerId = 1, BranchId = 1, TotalAmount = 40000m, InvoiceStatus = "VOID", PaymentStatus = "VOID" },
                new LogisticsInvoice { Id = 6, OrganizationId = 1, InvoiceNumber = "INV-0901", InvoiceDate = new DateTime(2026, 2, 12), DueDate = new DateTime(2026, 3, 12), CustomerId = 1, ShipmentId = 6, TripId = 3, BranchId = 1, TotalAmount = 20000m, InvoiceStatus = "PAID", PaymentStatus = "PAID" },
                new LogisticsInvoice { Id = 7, OrganizationId = 2, InvoiceNumber = "INV-ORG2", InvoiceDate = new DateTime(2026, 3, 5), CustomerId = 3, ShipmentId = 7, BranchId = 3, TotalAmount = 99999m, InvoiceStatus = "PAID", PaymentStatus = "PAID" });

            AppContext.LogisticsInvoiceAdjustments.AddRange(
                new LogisticsInvoiceAdjustment { Id = 1, OrganizationId = 1, AdjustmentNumber = "CN-1", InvoiceId = 1, AdjustmentType = "CREDIT_NOTE", AdjustmentDate = new DateTime(2026, 3, 5), Amount = 2000m, ApprovalStatus = "APPROVED", Reason = "Rate correction" },
                new LogisticsInvoiceAdjustment { Id = 2, OrganizationId = 1, AdjustmentNumber = "CN-PEND", InvoiceId = 1, AdjustmentType = "CREDIT_NOTE", AdjustmentDate = new DateTime(2026, 3, 6), Amount = 5000m, ApprovalStatus = "PENDING", Reason = "Unapproved" });

            AppContext.LogisticsInvoicePayments.AddRange(
                new LogisticsInvoicePayment { Id = 1, OrganizationId = 1, PaymentReference = "PAY-1", InvoiceId = 1, CustomerId = 1, PaymentDate = new DateTime(2026, 3, 6), Amount = 10000m, PaymentStatus = "SETTLED", ExternalTransactionRef = "UTR-101" },
                new LogisticsInvoicePayment { Id = 2, OrganizationId = 1, PaymentReference = "PAY-1-DUP", InvoiceId = 1, CustomerId = 1, PaymentDate = new DateTime(2026, 3, 6), Amount = 10000m, PaymentStatus = "SETTLED", ExternalTransactionRef = "UTR-101" },
                new LogisticsInvoicePayment { Id = 3, OrganizationId = 1, PaymentReference = "PAY-2", InvoiceId = 1, CustomerId = 1, PaymentDate = new DateTime(2026, 3, 8), Amount = 5000m, PaymentStatus = "SETTLED", ExternalTransactionRef = "UTR-102" },
                new LogisticsInvoicePayment { Id = 4, OrganizationId = 1, PaymentReference = "PAY-3-VOID", InvoiceId = 1, CustomerId = 1, PaymentDate = new DateTime(2026, 3, 9), Amount = 8000m, PaymentStatus = "VOID" },
                new LogisticsInvoicePayment { Id = 5, OrganizationId = 1, PaymentReference = "PAY-0901", InvoiceId = 6, CustomerId = 1, PaymentDate = new DateTime(2026, 2, 15), Amount = 20000m, PaymentStatus = "SETTLED" });

            AppContext.SaveChanges();
        }

        public void Dispose()
        {
            AppContext.Dispose();
            MasterContext.Dispose();
            _appConn.Dispose();
            _masterConn.Dispose();
        }
    }
}
