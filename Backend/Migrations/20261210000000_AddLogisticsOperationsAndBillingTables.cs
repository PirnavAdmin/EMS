using EmployeeManagementSystem.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeManagementSystem.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261210000000_AddLogisticsOperationsAndBillingTables")]
    public partial class AddLogisticsOperationsAndBillingTables : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS `logistics_transporters` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `TransporterCode` VARCHAR(64) NOT NULL,
    `TransporterName` VARCHAR(200) NOT NULL,
    `ContactPerson` VARCHAR(150) NULL,
    `Phone` VARCHAR(32) NULL,
    `Email` VARCHAR(150) NULL,
    `TaxNumber` VARCHAR(64) NULL,
    `Address` VARCHAR(500) NULL,
    `PaymentTermsDays` INT NOT NULL DEFAULT 30,
    `Notes` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_transporters_Org_Code` (`OrganizationId`, `TransporterCode`),
    INDEX `IX_logistics_transporters_Org_Active` (`OrganizationId`, `IsDeleted`, `IsActive`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_bookings` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `BookingNumber` VARCHAR(64) NOT NULL,
    `BookingDate` DATETIME(6) NOT NULL,
    `CustomerId` INT NOT NULL,
    `BranchId` INT NULL,
    `OriginLocationId` INT NULL,
    `DestinationLocationId` INT NULL,
    `RouteId` INT NULL,
    `MaterialCategoryId` INT NULL,
    `OriginAddress` VARCHAR(300) NULL,
    `DestinationAddress` VARCHAR(300) NULL,
    `WeightKg` DECIMAL(12,2) NOT NULL DEFAULT 0.00,
    `VolumeCbm` DECIMAL(12,2) NULL,
    `QuotedAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `AgreedFreightAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `BookingStatus` VARCHAR(32) NOT NULL,
    `ExpectedPickupDate` DATETIME(6) NULL,
    `ExpectedDeliveryDate` DATETIME(6) NULL,
    `Notes` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_bookings_Org_Num` (`OrganizationId`, `BookingNumber`),
    INDEX `IX_logistics_bookings_Org_Date_Status` (`OrganizationId`, `BookingDate`, `BookingStatus`),
    INDEX `IX_logistics_bookings_Org_Customer` (`OrganizationId`, `CustomerId`),
    INDEX `IX_logistics_bookings_Org_Branch` (`OrganizationId`, `BranchId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_trips` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `TripNumber` VARCHAR(64) NOT NULL,
    `TripDate` DATETIME(6) NOT NULL,
    `BranchId` INT NULL,
    `BookingId` INT NULL,
    `RouteId` INT NULL,
    `OriginLocationId` INT NULL,
    `DestinationLocationId` INT NULL,
    `VehicleId` INT NULL,
    `DriverProfileId` INT NULL,
    `TransporterId` INT NULL,
    `TripStatus` VARCHAR(32) NOT NULL,
    `ScheduledStartDate` DATETIME(6) NULL,
    `ActualStartDate` DATETIME(6) NULL,
    `ExpectedArrivalDate` DATETIME(6) NULL,
    `ActualArrivalDate` DATETIME(6) NULL,
    `PlannedDistanceKm` DECIMAL(12,2) NOT NULL DEFAULT 0.00,
    `ActualDistanceKm` DECIMAL(12,2) NULL,
    `StartOdometerKm` DECIMAL(14,2) NULL,
    `EndOdometerKm` DECIMAL(14,2) NULL,
    `TransporterFreightAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `DelayReason` VARCHAR(500) NULL,
    `Notes` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_trips_Org_Num` (`OrganizationId`, `TripNumber`),
    INDEX `IX_logistics_trips_Org_Date_Status` (`OrganizationId`, `TripDate`, `TripStatus`),
    INDEX `IX_logistics_trips_Org_Vehicle_Date` (`OrganizationId`, `VehicleId`, `TripDate`),
    INDEX `IX_logistics_trips_Org_Driver_Date` (`OrganizationId`, `DriverProfileId`, `TripDate`),
    INDEX `IX_logistics_trips_Org_Transporter_Date` (`OrganizationId`, `TransporterId`, `TripDate`),
    INDEX `IX_logistics_trips_Org_Branch` (`OrganizationId`, `BranchId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_shipments` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `ShipmentNumber` VARCHAR(64) NOT NULL,
    `BookingId` INT NULL,
    `TripId` INT NULL,
    `CustomerId` INT NOT NULL,
    `BranchId` INT NULL,
    `OriginLocationId` INT NULL,
    `DestinationLocationId` INT NULL,
    `VehicleId` INT NULL,
    `DriverProfileId` INT NULL,
    `TransporterId` INT NULL,
    `OriginName` VARCHAR(200) NULL,
    `DestinationName` VARCHAR(200) NULL,
    `BookingDate` DATETIME(6) NOT NULL,
    `DispatchedAt` DATETIME(6) NULL,
    `ExpectedDeliveryDate` DATETIME(6) NULL,
    `ActualDeliveryDate` DATETIME(6) NULL,
    `ShipmentStatus` VARCHAR(32) NOT NULL,
    `DeliveryStatus` VARCHAR(32) NOT NULL,
    `DelayReason` VARCHAR(500) NULL,
    `WeightKg` DECIMAL(12,2) NOT NULL DEFAULT 0.00,
    `FreightAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `LastStatusUpdatedAt` DATETIME(6) NOT NULL,
    `Notes` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_shipments_Org_Num` (`OrganizationId`, `ShipmentNumber`),
    INDEX `IX_logistics_shipments_Org_Date_Status` (`OrganizationId`, `BookingDate`, `ShipmentStatus`),
    INDEX `IX_logistics_shipments_Org_Cust_Date` (`OrganizationId`, `CustomerId`, `BookingDate`),
    INDEX `IX_logistics_shipments_Org_Branch_Date` (`OrganizationId`, `BranchId`, `BookingDate`),
    INDEX `IX_logistics_shipments_Org_Trip` (`OrganizationId`, `TripId`),
    INDEX `IX_logistics_shipments_Org_Vehicle` (`OrganizationId`, `VehicleId`),
    INDEX `IX_logistics_shipments_Org_Driver` (`OrganizationId`, `DriverProfileId`),
    INDEX `IX_logistics_shipments_Org_Transporter` (`OrganizationId`, `TransporterId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_shipment_status_history` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `ShipmentId` INT NOT NULL,
    `PreviousStatus` VARCHAR(32) NULL,
    `NewStatus` VARCHAR(32) NOT NULL,
    `ChangedAt` DATETIME(6) NOT NULL,
    `ChangedBy` VARCHAR(150) NULL,
    `LocationId` INT NULL,
    `LocationName` VARCHAR(200) NULL,
    `Remarks` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_shipment_hist_Org_Ship` (`OrganizationId`, `ShipmentId`, `ChangedAt`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_delivery_records` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `ShipmentId` INT NOT NULL,
    `TripId` INT NULL,
    `DeliveredAt` DATETIME(6) NULL,
    `ReceivedByName` VARCHAR(150) NULL,
    `ReceivedByPhone` VARCHAR(32) NULL,
    `PodDocumentPath` VARCHAR(500) NULL,
    `DeliveryOutcome` VARCHAR(32) NOT NULL,
    `DelayMinutes` INT NULL,
    `DelayReason` VARCHAR(500) NULL,
    `IsOnTime` TINYINT(1) NOT NULL DEFAULT 0,
    `Remarks` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_delivery_Org_Ship` (`OrganizationId`, `ShipmentId`),
    INDEX `IX_logistics_delivery_Org_Date_Outcome` (`OrganizationId`, `DeliveredAt`, `DeliveryOutcome`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_trip_expenses` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `ExpenseCode` VARCHAR(64) NOT NULL,
    `TripId` INT NOT NULL,
    `VehicleId` INT NULL,
    `DriverProfileId` INT NULL,
    `BranchId` INT NULL,
    `ExpenseDate` DATETIME(6) NOT NULL,
    `ExpenseCategory` VARCHAR(32) NOT NULL,
    `Amount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `ApprovalStatus` VARCHAR(32) NOT NULL,
    `SourceReferenceKey` VARCHAR(120) NULL,
    `FuelLogId` INT NULL,
    `MaintenanceId` INT NULL,
    `VendorName` VARCHAR(150) NULL,
    `ReceiptNumber` VARCHAR(120) NULL,
    `IsVoid` TINYINT(1) NOT NULL DEFAULT 0,
    `Notes` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_trip_exp_Org_Code` (`OrganizationId`, `ExpenseCode`),
    INDEX `IX_logistics_trip_exp_Org_Trip_Cat` (`OrganizationId`, `TripId`, `ExpenseCategory`),
    INDEX `IX_logistics_trip_exp_Org_Date_Status` (`OrganizationId`, `ExpenseDate`, `ApprovalStatus`),
    INDEX `IX_logistics_trip_exp_Org_FuelLog` (`OrganizationId`, `FuelLogId`),
    INDEX `IX_logistics_trip_exp_Org_Maint` (`OrganizationId`, `MaintenanceId`),
    INDEX `IX_logistics_trip_exp_Org_Branch` (`OrganizationId`, `BranchId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_invoices` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `InvoiceNumber` VARCHAR(64) NOT NULL,
    `InvoiceDate` DATETIME(6) NOT NULL,
    `DueDate` DATETIME(6) NULL,
    `CustomerId` INT NOT NULL,
    `ShipmentId` INT NULL,
    `TripId` INT NULL,
    `BookingId` INT NULL,
    `BranchId` INT NULL,
    `SubTotal` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `TaxAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `DiscountAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `TotalAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `Currency` VARCHAR(16) NOT NULL DEFAULT 'INR',
    `InvoiceStatus` VARCHAR(32) NOT NULL,
    `PaymentStatus` VARCHAR(32) NOT NULL,
    `Notes` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_invoices_Org_Num` (`OrganizationId`, `InvoiceNumber`),
    INDEX `IX_logistics_invoices_Org_Date_Status` (`OrganizationId`, `InvoiceDate`, `InvoiceStatus`),
    INDEX `IX_logistics_invoices_Org_Cust_PayStatus` (`OrganizationId`, `CustomerId`, `PaymentStatus`),
    INDEX `IX_logistics_invoices_Org_Ship` (`OrganizationId`, `ShipmentId`),
    INDEX `IX_logistics_invoices_Org_Branch` (`OrganizationId`, `BranchId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_invoice_payments` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `PaymentReference` VARCHAR(64) NOT NULL,
    `InvoiceId` INT NOT NULL,
    `CustomerId` INT NOT NULL,
    `PaymentDate` DATETIME(6) NOT NULL,
    `Amount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `PaymentMethod` VARCHAR(32) NOT NULL,
    `PaymentStatus` VARCHAR(32) NOT NULL,
    `ExternalTransactionRef` VARCHAR(120) NULL,
    `Notes` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_inv_pay_Org_Ref` (`OrganizationId`, `PaymentReference`),
    INDEX `IX_logistics_inv_pay_Org_Inv_Status` (`OrganizationId`, `InvoiceId`, `PaymentStatus`),
    INDEX `IX_logistics_inv_pay_Org_Cust_Date` (`OrganizationId`, `CustomerId`, `PaymentDate`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_invoice_adjustments` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `AdjustmentNumber` VARCHAR(64) NOT NULL,
    `InvoiceId` INT NOT NULL,
    `AdjustmentType` VARCHAR(32) NOT NULL,
    `AdjustmentDate` DATETIME(6) NOT NULL,
    `Amount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `ApprovalStatus` VARCHAR(32) NOT NULL,
    `Reason` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_inv_adj_Org_Num` (`OrganizationId`, `AdjustmentNumber`),
    INDEX `IX_logistics_inv_adj_Org_Inv_Status` (`OrganizationId`, `InvoiceId`, `ApprovalStatus`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_transporter_settlements` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `SettlementNumber` VARCHAR(64) NOT NULL,
    `TransporterId` INT NOT NULL,
    `TripId` INT NULL,
    `BranchId` INT NULL,
    `SettlementDate` DATETIME(6) NOT NULL,
    `FreightAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `DeductionAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `PaidAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `Status` VARCHAR(32) NOT NULL,
    `Notes` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_trans_set_Org_Num` (`OrganizationId`, `SettlementNumber`),
    INDEX `IX_logistics_trans_set_Org_Trans_Status` (`OrganizationId`, `TransporterId`, `Status`),
    INDEX `IX_logistics_trans_set_Org_Trip` (`OrganizationId`, `TripId`),
    INDEX `IX_logistics_trans_set_Org_Branch` (`OrganizationId`, `BranchId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TABLE IF EXISTS `logistics_transporter_settlements`;
DROP TABLE IF EXISTS `logistics_invoice_adjustments`;
DROP TABLE IF EXISTS `logistics_invoice_payments`;
DROP TABLE IF EXISTS `logistics_invoices`;
DROP TABLE IF EXISTS `logistics_trip_expenses`;
DROP TABLE IF EXISTS `logistics_delivery_records`;
DROP TABLE IF EXISTS `logistics_shipment_status_history`;
DROP TABLE IF EXISTS `logistics_shipments`;
DROP TABLE IF EXISTS `logistics_trips`;
DROP TABLE IF EXISTS `logistics_bookings`;
DROP TABLE IF EXISTS `logistics_transporters`;
");
        }
    }
}
