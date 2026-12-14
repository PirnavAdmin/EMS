using EmployeeManagementSystem.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeManagementSystem.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261211000001_AddLogisticsExpensesSettlementsStructures")]
    public partial class AddLogisticsExpensesSettlementsStructures : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE `logistics_trip_expenses`
    ADD COLUMN `ExpenseCategoryId` INT NULL,
    ADD COLUMN `Description` VARCHAR(300) NULL,
    ADD COLUMN `BaseAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `TaxAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `CurrencyCode` VARCHAR(16) NOT NULL DEFAULT 'INR',
    ADD COLUMN `PaymentMode` VARCHAR(32) NOT NULL DEFAULT 'CASH',
    ADD COLUMN `PaidBy` VARCHAR(32) NOT NULL DEFAULT 'DRIVER',
    ADD COLUMN `SettlementStatus` VARCHAR(32) NOT NULL DEFAULT 'UNSETTLED',
    ADD COLUMN `ActiveSettlementId` INT NULL,
    ADD COLUMN `ReferenceNumber` VARCHAR(120) NULL,
    ADD COLUMN `ReceiptDocumentId` INT NULL,
    ADD COLUMN `SubmittedBy` VARCHAR(150) NULL,
    ADD COLUMN `SubmittedAt` DATETIME(6) NULL,
    ADD COLUMN `ApprovedBy` VARCHAR(150) NULL,
    ADD COLUMN `ApprovedAt` DATETIME(6) NULL,
    ADD COLUMN `RejectedBy` VARCHAR(150) NULL,
    ADD COLUMN `RejectedAt` DATETIME(6) NULL,
    ADD COLUMN `RejectionReason` VARCHAR(500) NULL,
    ADD INDEX `IX_logistics_trip_exp_Org_Drv_Set` (`OrganizationId`, `DriverProfileId`, `SettlementStatus`),
    ADD INDEX `IX_logistics_trip_exp_Org_ActiveSet` (`OrganizationId`, `ActiveSettlementId`);

CREATE TABLE IF NOT EXISTS `logistics_expense_categories` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `CategoryCode` VARCHAR(64) NOT NULL,
    `CategoryName` VARCHAR(150) NOT NULL,
    `Description` VARCHAR(500) NULL,
    `ExpenseType` VARCHAR(32) NOT NULL DEFAULT 'OTHER',
    `IsSystemDefined` TINYINT(1) NOT NULL DEFAULT 0,
    `RequiresReceipt` TINYINT(1) NOT NULL DEFAULT 0,
    `RequiresApproval` TINYINT(1) NOT NULL DEFAULT 1,
    `DefaultApprovalLimit` DECIMAL(14,2) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_exp_cat_Org_Code` (`OrganizationId`, `CategoryCode`),
    INDEX `IX_logistics_exp_cat_Org_Active` (`OrganizationId`, `IsDeleted`, `IsActive`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_driver_advances` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `AdvanceNumber` VARCHAR(64) NOT NULL,
    `BranchId` INT NULL,
    `TripId` INT NULL,
    `DriverProfileId` INT NOT NULL,
    `VehicleId` INT NULL,
    `AdvanceDate` DATETIME(6) NOT NULL,
    `RequestedAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `ApprovedAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `IssuedAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `AdjustedAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `CurrencyCode` VARCHAR(16) NOT NULL DEFAULT 'INR',
    `PaymentMode` VARCHAR(32) NOT NULL DEFAULT 'CASH',
    `PaymentReference` VARCHAR(120) NULL,
    `SupportingDocumentId` INT NULL,
    `ActiveSettlementId` INT NULL,
    `Purpose` VARCHAR(500) NULL,
    `Status` VARCHAR(32) NOT NULL DEFAULT 'REQUESTED',
    `RequestedBy` VARCHAR(150) NULL,
    `ApprovedBy` VARCHAR(150) NULL,
    `ApprovedAt` DATETIME(6) NULL,
    `RejectedBy` VARCHAR(150) NULL,
    `RejectedAt` DATETIME(6) NULL,
    `RejectionReason` VARCHAR(500) NULL,
    `IssuedBy` VARCHAR(150) NULL,
    `IssuedAt` DATETIME(6) NULL,
    `Remarks` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_drv_adv_Org_Num` (`OrganizationId`, `AdvanceNumber`),
    INDEX `IX_logistics_drv_adv_Org_Drv_Date` (`OrganizationId`, `DriverProfileId`, `AdvanceDate`),
    INDEX `IX_logistics_drv_adv_Org_Trip_Status` (`OrganizationId`, `TripId`, `Status`),
    INDEX `IX_logistics_drv_adv_Org_Branch` (`OrganizationId`, `BranchId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_advance_adjustments` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `DriverAdvanceId` INT NOT NULL,
    `TripExpenseId` INT NULL,
    `SettlementId` INT NULL,
    `AdjustmentType` VARCHAR(32) NOT NULL DEFAULT 'EXPENSE_ADJUSTMENT',
    `AdjustmentAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `AdjustmentDate` DATETIME(6) NOT NULL,
    `IsReversed` TINYINT(1) NOT NULL DEFAULT 0,
    `ReversedAt` DATETIME(6) NULL,
    `ReversedBy` VARCHAR(150) NULL,
    `ReversalReason` VARCHAR(500) NULL,
    `Remarks` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_adv_adj_Org_Adv` (`OrganizationId`, `DriverAdvanceId`),
    INDEX `IX_logistics_adv_adj_Org_Exp` (`OrganizationId`, `TripExpenseId`),
    INDEX `IX_logistics_adv_adj_Org_Set` (`OrganizationId`, `SettlementId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_driver_settlements` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `SettlementNumber` VARCHAR(64) NOT NULL,
    `BranchId` INT NULL,
    `TripId` INT NULL,
    `DriverProfileId` INT NOT NULL,
    `VehicleId` INT NULL,
    `SettlementDate` DATETIME(6) NOT NULL,
    `PeriodFrom` DATETIME(6) NULL,
    `PeriodTo` DATETIME(6) NULL,
    `TotalApprovedExpenses` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `CompanyPaidExpenses` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `TotalAdvancesIssued` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `TotalAdvanceAdjustments` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `OtherRecoveries` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `AdditionalPayables` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `NetPayable` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `NetRecoverable` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `PaidAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `RecoveredAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `OutstandingPayable` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `OutstandingRecoverable` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `CurrencyCode` VARCHAR(16) NOT NULL DEFAULT 'INR',
    `SettlementStatus` VARCHAR(32) NOT NULL DEFAULT 'DRAFT',
    `PaymentStatus` VARCHAR(32) NOT NULL DEFAULT 'UNPAID',
    `SupportingDocumentId` INT NULL,
    `SubmittedBy` VARCHAR(150) NULL,
    `SubmittedAt` DATETIME(6) NULL,
    `ApprovedBy` VARCHAR(150) NULL,
    `ApprovedAt` DATETIME(6) NULL,
    `RejectedBy` VARCHAR(150) NULL,
    `RejectedAt` DATETIME(6) NULL,
    `RejectionReason` VARCHAR(500) NULL,
    `ClosedBy` VARCHAR(150) NULL,
    `ClosedAt` DATETIME(6) NULL,
    `Remarks` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_drv_set_Org_Num` (`OrganizationId`, `SettlementNumber`),
    INDEX `IX_logistics_drv_set_Org_Drv_Date` (`OrganizationId`, `DriverProfileId`, `SettlementDate`),
    INDEX `IX_logistics_drv_set_Org_Trip_Status` (`OrganizationId`, `TripId`, `SettlementStatus`),
    INDEX `IX_logistics_drv_set_Org_Branch` (`OrganizationId`, `BranchId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_driver_settlement_details` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `SettlementId` INT NOT NULL,
    `DetailType` VARCHAR(32) NOT NULL,
    `ReferenceId` INT NULL,
    `Description` VARCHAR(300) NOT NULL,
    `DebitAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `CreditAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `CurrencyCode` VARCHAR(16) NOT NULL DEFAULT 'INR',
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_drv_set_det_Org_Set` (`OrganizationId`, `SettlementId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_settlement_payments` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `SettlementId` INT NOT NULL,
    `DriverProfileId` INT NOT NULL,
    `PaymentNumber` VARCHAR(64) NOT NULL,
    `PaymentDate` DATETIME(6) NOT NULL,
    `PaymentType` VARCHAR(32) NOT NULL,
    `Amount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `PaymentMode` VARCHAR(32) NOT NULL DEFAULT 'BANK_TRANSFER',
    `TransactionReference` VARCHAR(120) NULL,
    `BankReference` VARCHAR(120) NULL,
    `ProofDocumentId` INT NULL,
    `Status` VARCHAR(32) NOT NULL DEFAULT 'COMPLETED',
    `PaidBy` VARCHAR(150) NOT NULL,
    `ReversedBy` VARCHAR(150) NULL,
    `ReversedAt` DATETIME(6) NULL,
    `ReversalReason` VARCHAR(500) NULL,
    `Remarks` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_set_pay_Org_Num` (`OrganizationId`, `PaymentNumber`),
    INDEX `IX_logistics_set_pay_Org_Set_Status` (`OrganizationId`, `SettlementId`, `Status`),
    INDEX `IX_logistics_set_pay_Org_Drv_Date` (`OrganizationId`, `DriverProfileId`, `PaymentDate`),
    INDEX `IX_logistics_set_pay_Org_TxRef` (`OrganizationId`, `TransactionReference`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_expense_approval_histories` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `ExpenseId` INT NOT NULL,
    `Action` VARCHAR(64) NOT NULL,
    `PreviousStatus` VARCHAR(32) NULL,
    `NewStatus` VARCHAR(32) NULL,
    `ActionBy` VARCHAR(150) NOT NULL,
    `ActionAt` DATETIME(6) NOT NULL,
    `Comments` VARCHAR(500) NULL,
    `Remarks` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_exp_hist_Org_Exp` (`OrganizationId`, `ExpenseId`, `ActionAt`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_settlement_approval_histories` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `SettlementId` INT NOT NULL,
    `Action` VARCHAR(64) NOT NULL,
    `PreviousStatus` VARCHAR(32) NULL,
    `NewStatus` VARCHAR(32) NULL,
    `ActionBy` VARCHAR(150) NOT NULL,
    `ActionAt` DATETIME(6) NOT NULL,
    `Comments` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_set_hist_Org_Set` (`OrganizationId`, `SettlementId`, `ActionAt`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TABLE IF EXISTS `logistics_settlement_approval_histories`;
DROP TABLE IF EXISTS `logistics_expense_approval_histories`;
DROP TABLE IF EXISTS `logistics_settlement_payments`;
DROP TABLE IF EXISTS `logistics_driver_settlement_details`;
DROP TABLE IF EXISTS `logistics_driver_settlements`;
DROP TABLE IF EXISTS `logistics_advance_adjustments`;
DROP TABLE IF EXISTS `logistics_driver_advances`;
DROP TABLE IF EXISTS `logistics_expense_categories`;

DROP INDEX `IX_logistics_trip_exp_Org_Drv_Set` ON `logistics_trip_expenses`;
DROP INDEX `IX_logistics_trip_exp_Org_ActiveSet` ON `logistics_trip_expenses`;

ALTER TABLE `logistics_trip_expenses`
    DROP COLUMN `ExpenseCategoryId`,
    DROP COLUMN `Description`,
    DROP COLUMN `BaseAmount`,
    DROP COLUMN `TaxAmount`,
    DROP COLUMN `CurrencyCode`,
    DROP COLUMN `PaymentMode`,
    DROP COLUMN `PaidBy`,
    DROP COLUMN `SettlementStatus`,
    DROP COLUMN `ActiveSettlementId`,
    DROP COLUMN `ReferenceNumber`,
    DROP COLUMN `ReceiptDocumentId`,
    DROP COLUMN `SubmittedBy`,
    DROP COLUMN `SubmittedAt`,
    DROP COLUMN `ApprovedBy`,
    DROP COLUMN `ApprovedAt`,
    DROP COLUMN `RejectedBy`,
    DROP COLUMN `RejectedAt`,
    DROP COLUMN `RejectionReason`;
");
        }
    }
}
