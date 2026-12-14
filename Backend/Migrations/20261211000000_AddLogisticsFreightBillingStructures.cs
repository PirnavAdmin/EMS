using EmployeeManagementSystem.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeManagementSystem.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261211000000_AddLogisticsFreightBillingStructures")]
    public partial class AddLogisticsFreightBillingStructures : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE `logistics_invoices`
    ADD COLUMN `BillingAddress` VARCHAR(500) NULL,
    ADD COLUMN `CustomerGstin` VARCHAR(64) NULL,
    ADD COLUMN `CompanyGstin` VARCHAR(64) NULL,
    ADD COLUMN `LRNumber` VARCHAR(80) NULL,
    ADD COLUMN `PurchaseOrderNumber` VARCHAR(80) NULL,
    ADD COLUMN `PaymentTerms` VARCHAR(120) NULL,
    ADD COLUMN `GstSupplyType` VARCHAR(32) NOT NULL DEFAULT 'INTRA_STATE',
    ADD COLUMN `TaxableAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `CgstAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `SgstAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `IgstAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `PaidAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `OutstandingAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `RejectionReason` VARCHAR(500) NULL,
    ADD COLUMN `CancellationReason` VARCHAR(500) NULL,
    ADD COLUMN `SubmittedAt` DATETIME(6) NULL,
    ADD COLUMN `SubmittedBy` VARCHAR(150) NULL,
    ADD COLUMN `ApprovedAt` DATETIME(6) NULL,
    ADD COLUMN `ApprovedBy` VARCHAR(150) NULL,
    ADD COLUMN `PostedAt` DATETIME(6) NULL,
    ADD COLUMN `PostedBy` VARCHAR(150) NULL,
    ADD COLUMN `CancelledAt` DATETIME(6) NULL,
    ADD COLUMN `CancelledBy` VARCHAR(150) NULL;

ALTER TABLE `logistics_invoice_adjustments`
    ADD COLUMN `CustomerId` INT NULL,
    ADD COLUMN `BranchId` INT NULL,
    ADD COLUMN `SubTotal` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `TaxRate` DECIMAL(8,4) NOT NULL DEFAULT 0.0000,
    ADD COLUMN `CgstAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `SgstAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `IgstAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `TaxAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `WorkflowStatus` VARCHAR(32) NOT NULL DEFAULT 'POSTED',
    ADD COLUMN `RejectionReason` VARCHAR(500) NULL,
    ADD COLUMN `SubmittedAt` DATETIME(6) NULL,
    ADD COLUMN `SubmittedBy` VARCHAR(150) NULL,
    ADD COLUMN `ApprovedAt` DATETIME(6) NULL,
    ADD COLUMN `ApprovedBy` VARCHAR(150) NULL,
    ADD COLUMN `PostedAt` DATETIME(6) NULL,
    ADD COLUMN `PostedBy` VARCHAR(150) NULL,
    ADD INDEX `IX_logistics_inv_adj_Org_Type_Wf` (`OrganizationId`, `AdjustmentType`, `WorkflowStatus`);

ALTER TABLE `logistics_transporter_settlements`
    ADD COLUMN `ShipmentId` INT NULL,
    ADD COLUMN `VehicleId` INT NULL,
    ADD COLUMN `DriverProfileId` INT NULL,
    ADD COLUMN `LRNumber` VARCHAR(80) NULL,
    ADD COLUMN `DueDate` DATETIME(6) NULL,
    ADD COLUMN `AdditionalCharges` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `TaxAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `TotalPayable` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `OutstandingAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    ADD COLUMN `ApprovalStatus` VARCHAR(32) NOT NULL DEFAULT 'POSTED',
    ADD COLUMN `RejectionReason` VARCHAR(500) NULL,
    ADD COLUMN `CancellationReason` VARCHAR(500) NULL,
    ADD COLUMN `SubmittedAt` DATETIME(6) NULL,
    ADD COLUMN `SubmittedBy` VARCHAR(150) NULL,
    ADD COLUMN `ApprovedAt` DATETIME(6) NULL,
    ADD COLUMN `ApprovedBy` VARCHAR(150) NULL,
    ADD COLUMN `PostedAt` DATETIME(6) NULL,
    ADD COLUMN `PostedBy` VARCHAR(150) NULL,
    ADD COLUMN `CancelledAt` DATETIME(6) NULL,
    ADD COLUMN `CancelledBy` VARCHAR(150) NULL;

CREATE TABLE IF NOT EXISTS `logistics_invoice_items` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `InvoiceId` INT NOT NULL,
    `Description` VARCHAR(300) NOT NULL,
    `ChargeType` VARCHAR(32) NOT NULL DEFAULT 'FREIGHT',
    `ShipmentId` INT NULL,
    `TripId` INT NULL,
    `Quantity` DECIMAL(12,3) NOT NULL DEFAULT 1.000,
    `Unit` VARCHAR(32) NOT NULL DEFAULT 'TRIP',
    `Rate` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `TaxConfigId` INT NULL,
    `TaxRate` DECIMAL(8,4) NOT NULL DEFAULT 0.0000,
    `CgstRate` DECIMAL(8,4) NOT NULL DEFAULT 0.0000,
    `SgstRate` DECIMAL(8,4) NOT NULL DEFAULT 0.0000,
    `IgstRate` DECIMAL(8,4) NOT NULL DEFAULT 0.0000,
    `TaxableAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `CgstAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `SgstAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `IgstAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `TaxAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `TotalAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_inv_items_Org_Inv` (`OrganizationId`, `InvoiceId`),
    INDEX `IX_logistics_inv_items_Org_Ship` (`OrganizationId`, `ShipmentId`),
    INDEX `IX_logistics_inv_items_Org_Trip` (`OrganizationId`, `TripId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_customer_payments` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `ReceiptNumber` VARCHAR(64) NOT NULL,
    `CustomerId` INT NOT NULL,
    `BranchId` INT NULL,
    `PaymentDate` DATETIME(6) NOT NULL,
    `PaymentMethod` VARCHAR(32) NOT NULL DEFAULT 'BANK_TRANSFER',
    `TransactionReference` VARCHAR(120) NULL,
    `BankName` VARCHAR(150) NULL,
    `AmountReceived` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `AllocatedAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `UnallocatedAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `Status` VARCHAR(32) NOT NULL DEFAULT 'POSTED',
    `Remarks` VARCHAR(500) NULL,
    `ReversalReason` VARCHAR(500) NULL,
    `ReversedAt` DATETIME(6) NULL,
    `ReversedBy` VARCHAR(150) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_cust_pay_Org_Rcpt` (`OrganizationId`, `ReceiptNumber`),
    INDEX `IX_logistics_cust_pay_Org_Cust_Date` (`OrganizationId`, `CustomerId`, `PaymentDate`),
    INDEX `IX_logistics_cust_pay_Org_TxRef` (`OrganizationId`, `TransactionReference`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_customer_payment_allocations` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `CustomerPaymentId` INT NOT NULL,
    `InvoiceId` INT NOT NULL,
    `AllocatedAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `AllocationDate` DATETIME(6) NOT NULL,
    `LinkedInvoicePaymentId` INT NULL,
    `IsReversed` TINYINT(1) NOT NULL DEFAULT 0,
    `ReversedAt` DATETIME(6) NULL,
    `ReversedBy` VARCHAR(150) NULL,
    `Notes` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_cust_pay_alloc_Org_Pay` (`OrganizationId`, `CustomerPaymentId`),
    INDEX `IX_logistics_cust_pay_alloc_Org_Inv` (`OrganizationId`, `InvoiceId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_transporter_payments` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `VoucherNumber` VARCHAR(64) NOT NULL,
    `TransporterId` INT NOT NULL,
    `BranchId` INT NULL,
    `PaymentDate` DATETIME(6) NOT NULL,
    `PaymentMethod` VARCHAR(32) NOT NULL DEFAULT 'BANK_TRANSFER',
    `TransactionReference` VARCHAR(120) NULL,
    `BankName` VARCHAR(150) NULL,
    `AmountPaid` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `AllocatedAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `UnallocatedAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `Status` VARCHAR(32) NOT NULL DEFAULT 'POSTED',
    `Remarks` VARCHAR(500) NULL,
    `ReversalReason` VARCHAR(500) NULL,
    `ReversedAt` DATETIME(6) NULL,
    `ReversedBy` VARCHAR(150) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_trans_pay_Org_Vch` (`OrganizationId`, `VoucherNumber`),
    INDEX `IX_logistics_trans_pay_Org_Trans_Date` (`OrganizationId`, `TransporterId`, `PaymentDate`),
    INDEX `IX_logistics_trans_pay_Org_TxRef` (`OrganizationId`, `TransactionReference`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_transporter_payment_allocations` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `TransporterPaymentId` INT NOT NULL,
    `TransporterBillId` INT NOT NULL,
    `AllocatedAmount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `AllocationDate` DATETIME(6) NOT NULL,
    `IsReversed` TINYINT(1) NOT NULL DEFAULT 0,
    `ReversedAt` DATETIME(6) NULL,
    `ReversedBy` VARCHAR(150) NULL,
    `Notes` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_trans_pay_alloc_Org_Pay` (`OrganizationId`, `TransporterPaymentId`),
    INDEX `IX_logistics_trans_pay_alloc_Org_Bill` (`OrganizationId`, `TransporterBillId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_billing_audit_logs` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `CreatedBy` LONGTEXT NULL,
    `UpdatedBy` LONGTEXT NULL,
    `EntityType` VARCHAR(64) NOT NULL,
    `EntityId` INT NOT NULL,
    `EntityNumber` VARCHAR(64) NULL,
    `Action` VARCHAR(64) NOT NULL,
    `PreviousStatus` VARCHAR(32) NULL,
    `NewStatus` VARCHAR(32) NULL,
    `Actor` VARCHAR(150) NOT NULL,
    `OccurredAt` DATETIME(6) NOT NULL,
    `Remarks` VARCHAR(500) NULL,
    `PayloadJson` LONGTEXT NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_logistics_bill_audit_Org_Ent` (`OrganizationId`, `EntityType`, `EntityId`, `OccurredAt`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TABLE IF EXISTS `logistics_billing_audit_logs`;
DROP TABLE IF EXISTS `logistics_transporter_payment_allocations`;
DROP TABLE IF EXISTS `logistics_transporter_payments`;
DROP TABLE IF EXISTS `logistics_customer_payment_allocations`;
DROP TABLE IF EXISTS `logistics_customer_payments`;
DROP TABLE IF EXISTS `logistics_invoice_items`;

DROP INDEX `IX_logistics_inv_adj_Org_Type_Wf` ON `logistics_invoice_adjustments`;

ALTER TABLE `logistics_invoices`
    DROP COLUMN `BookingId`,
    DROP COLUMN `TripId`,
    DROP COLUMN `ShipmentId`,
    DROP COLUMN `LrNumber`,
    DROP COLUMN `CustomerPoNumber`,
    DROP COLUMN `BillingAddress`,
    DROP COLUMN `CustomerGstin`,
    DROP COLUMN `CompanyGstin`,
    DROP COLUMN `PlaceOfSupplyState`,
    DROP COLUMN `GstSupplyType`,
    DROP COLUMN `TaxConfigId`,
    DROP COLUMN `TaxableAmount`,
    DROP COLUMN `CgstRate`,
    DROP COLUMN `SgstRate`,
    DROP COLUMN `IgstRate`,
    DROP COLUMN `CgstAmount`,
    DROP COLUMN `SgstAmount`,
    DROP COLUMN `IgstAmount`,
    DROP COLUMN `PaidAmount`,
    DROP COLUMN `OutstandingAmount`,
    DROP COLUMN `PaymentTermsDays`,
    DROP COLUMN `SubmittedBy`,
    DROP COLUMN `SubmittedAt`,
    DROP COLUMN `ApprovedBy`,
    DROP COLUMN `ApprovedAt`,
    DROP COLUMN `RejectedBy`,
    DROP COLUMN `RejectedAt`,
    DROP COLUMN `RejectionReason`,
    DROP COLUMN `PostedAt`,
    DROP COLUMN `CancelledAt`,
    DROP COLUMN `CancelledBy`;

ALTER TABLE `logistics_invoice_adjustments`
    DROP COLUMN `NoteNumber`,
    DROP COLUMN `CustomerId`,
    DROP COLUMN `BranchId`,
    DROP COLUMN `TaxableAmount`,
    DROP COLUMN `CgstAmount`,
    DROP COLUMN `SgstAmount`,
    DROP COLUMN `IgstAmount`,
    DROP COLUMN `TaxAmount`,
    DROP COLUMN `TotalAmount`,
    DROP COLUMN `ApprovalStatus`,
    DROP COLUMN `Status`,
    DROP COLUMN `SubmittedBy`,
    DROP COLUMN `SubmittedAt`,
    DROP COLUMN `ApprovedBy`,
    DROP COLUMN `ApprovedAt`,
    DROP COLUMN `PostedAt`;

ALTER TABLE `logistics_transporter_settlements`
    DROP COLUMN `ShipmentId`,
    DROP COLUMN `VehicleId`,
    DROP COLUMN `DriverProfileId`,
    DROP COLUMN `VendorBillNumber`,
    DROP COLUMN `LrNumber`,
    DROP COLUMN `DueDate`,
    DROP COLUMN `AdditionalCharges`,
    DROP COLUMN `TaxAmount`,
    DROP COLUMN `TotalPayable`,
    DROP COLUMN `OutstandingAmount`,
    DROP COLUMN `ApprovalStatus`,
    DROP COLUMN `SubmittedBy`,
    DROP COLUMN `SubmittedAt`,
    DROP COLUMN `ApprovedBy`,
    DROP COLUMN `ApprovedAt`,
    DROP COLUMN `RejectedBy`,
    DROP COLUMN `RejectedAt`,
    DROP COLUMN `RejectionReason`,
    DROP COLUMN `PostedAt`,
    DROP COLUMN `CancelledAt`;
");
        }
    }
}
