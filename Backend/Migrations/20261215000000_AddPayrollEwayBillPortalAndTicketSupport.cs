using EmployeeManagementSystem.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeManagementSystem.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261215000000_AddPayrollEwayBillPortalAndTicketSupport")]
    public partial class AddPayrollEwayBillPortalAndTicketSupport : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS `logistics_payroll_transfer_logs` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `DriverProfileId` INT NOT NULL,
    `EmployeeId` VARCHAR(64) NOT NULL,
    `SourceType` VARCHAR(40) NOT NULL DEFAULT 'DRIVER_SETTLEMENT',
    `SourceId` INT NOT NULL,
    `TransferType` VARCHAR(24) NOT NULL DEFAULT 'EARNING',
    `Amount` DECIMAL(14,2) NOT NULL DEFAULT 0.00,
    `PayrollMonth` VARCHAR(24) NOT NULL,
    `PayrollYear` INT NOT NULL,
    `PayrollPeriod` VARCHAR(16) NOT NULL,
    `Status` VARCHAR(24) NOT NULL DEFAULT 'PENDING',
    `ReferenceNumber` VARCHAR(64) NOT NULL,
    `PaySlipId` INT NULL,
    `AttemptCount` INT NOT NULL DEFAULT 0,
    `LastAttemptAt` DATETIME(6) NULL,
    `TransferredAt` DATETIME(6) NULL,
    `FailureReason` VARCHAR(500) NULL,
    `Notes` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    UNIQUE INDEX `UX_logistics_payroll_transfer_idempotency` (`OrganizationId`, `EmployeeId`, `SourceType`, `SourceId`, `TransferType`, `PayrollPeriod`),
    UNIQUE INDEX `UX_logistics_payroll_transfer_ref` (`OrganizationId`, `ReferenceNumber`),
    INDEX `IX_logistics_payroll_transfer_period` (`OrganizationId`, `PayrollPeriod`, `Status`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_eway_bills` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `DocumentType` VARCHAR(32) NOT NULL DEFAULT 'INVOICE',
    `DocumentId` INT NOT NULL,
    `BookingId` INT NULL,
    `TripId` INT NULL,
    `ShipmentId` INT NULL,
    `InvoiceId` INT NULL,
    `Provider` VARCHAR(64) NOT NULL DEFAULT 'MOCK',
    `RequestReference` VARCHAR(64) NOT NULL,
    `EwayBillNumber` VARCHAR(64) NULL,
    `Status` VARCHAR(32) NOT NULL DEFAULT 'PENDING',
    `GeneratedAt` DATETIME(6) NULL,
    `ValidFrom` DATETIME(6) NULL,
    `ValidUntil` DATETIME(6) NULL,
    `RetryCount` INT NOT NULL DEFAULT 0,
    `MaxRetries` INT NOT NULL DEFAULT 3,
    `LastAttemptAt` DATETIME(6) NULL,
    `LastStatusCode` INT NULL,
    `FailureCode` VARCHAR(64) NULL,
    `FailureReason` VARCHAR(500) NULL,
    `SanitizedRequestSummary` VARCHAR(1000) NULL,
    `SanitizedResponseSummary` VARCHAR(1000) NULL,
    `CancelledAt` DATETIME(6) NULL,
    `CancellationReason` VARCHAR(300) NULL,
    PRIMARY KEY (`Id`),
    UNIQUE INDEX `UX_logistics_eway_req_ref` (`OrganizationId`, `RequestReference`),
    UNIQUE INDEX `UX_logistics_eway_num` (`OrganizationId`, `EwayBillNumber`),
    INDEX `IX_logistics_eway_doc` (`OrganizationId`, `DocumentType`, `DocumentId`, `Status`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `logistics_customer_portal_users` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    `CustomerId` INT NOT NULL,
    `Email` VARCHAR(150) NOT NULL,
    `PasswordHash` VARCHAR(255) NOT NULL,
    `FullName` VARCHAR(150) NOT NULL,
    `Phone` VARCHAR(32) NULL,
    `LastLoginAt` DATETIME(6) NULL,
    PRIMARY KEY (`Id`),
    UNIQUE INDEX `UX_logistics_portal_user_org_email` (`OrganizationId`, `Email`),
    INDEX `IX_logistics_portal_user_org_cust` (`OrganizationId`, `CustomerId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

SET @colSource = (SELECT COUNT(*) FROM information_schema.COLUMNS
                  WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'tickets' AND COLUMN_NAME = 'Source');
SET @sqlSource = IF(@colSource = 0,
    'ALTER TABLE `tickets` ADD COLUMN `Source` VARCHAR(32) NOT NULL DEFAULT ''INTERNAL''',
    'SELECT 1');
PREPARE stmtSource FROM @sqlSource; EXECUTE stmtSource; DEALLOCATE PREPARE stmtSource;

SET @colCategory = (SELECT COUNT(*) FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'tickets' AND COLUMN_NAME = 'Category');
SET @sqlCategory = IF(@colCategory = 0,
    'ALTER TABLE `tickets` ADD COLUMN `Category` VARCHAR(64) NULL',
    'SELECT 1');
PREPARE stmtCategory FROM @sqlCategory; EXECUTE stmtCategory; DEALLOCATE PREPARE stmtCategory;

SET @colCustomerId = (SELECT COUNT(*) FROM information_schema.COLUMNS
                      WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'tickets' AND COLUMN_NAME = 'CustomerId');
SET @sqlCustomerId = IF(@colCustomerId = 0,
    'ALTER TABLE `tickets` ADD COLUMN `CustomerId` INT NULL',
    'SELECT 1');
PREPARE stmtCustomerId FROM @sqlCustomerId; EXECUTE stmtCustomerId; DEALLOCATE PREPARE stmtCustomerId;

SET @colReqName = (SELECT COUNT(*) FROM information_schema.COLUMNS
                   WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'tickets' AND COLUMN_NAME = 'RequesterName');
SET @sqlReqName = IF(@colReqName = 0,
    'ALTER TABLE `tickets` ADD COLUMN `RequesterName` VARCHAR(150) NULL',
    'SELECT 1');
PREPARE stmtReqName FROM @sqlReqName; EXECUTE stmtReqName; DEALLOCATE PREPARE stmtReqName;

SET @colReqEmail = (SELECT COUNT(*) FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'tickets' AND COLUMN_NAME = 'RequesterEmail');
SET @sqlReqEmail = IF(@colReqEmail = 0,
    'ALTER TABLE `tickets` ADD COLUMN `RequesterEmail` VARCHAR(150) NULL',
    'SELECT 1');
PREPARE stmtReqEmail FROM @sqlReqEmail; EXECUTE stmtReqEmail; DEALLOCATE PREPARE stmtReqEmail;
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TABLE IF EXISTS `logistics_customer_portal_users`;
DROP TABLE IF EXISTS `logistics_eway_bills`;
DROP TABLE IF EXISTS `logistics_payroll_transfer_logs`;

SET @colSource = (SELECT COUNT(*) FROM information_schema.COLUMNS
                  WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'tickets' AND COLUMN_NAME = 'Source');
SET @sqlSource = IF(@colSource > 0,
    'ALTER TABLE `tickets` DROP COLUMN `Source`',
    'SELECT 1');
PREPARE stmtSource FROM @sqlSource; EXECUTE stmtSource; DEALLOCATE PREPARE stmtSource;

SET @colCategory = (SELECT COUNT(*) FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'tickets' AND COLUMN_NAME = 'Category');
SET @sqlCategory = IF(@colCategory > 0,
    'ALTER TABLE `tickets` DROP COLUMN `Category`',
    'SELECT 1');
PREPARE stmtCategory FROM @sqlCategory; EXECUTE stmtCategory; DEALLOCATE PREPARE stmtCategory;

SET @colCustomerId = (SELECT COUNT(*) FROM information_schema.COLUMNS
                      WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'tickets' AND COLUMN_NAME = 'CustomerId');
SET @sqlCustomerId = IF(@colCustomerId > 0,
    'ALTER TABLE `tickets` DROP COLUMN `CustomerId`',
    'SELECT 1');
PREPARE stmtCustomerId FROM @sqlCustomerId; EXECUTE stmtCustomerId; DEALLOCATE PREPARE stmtCustomerId;

SET @colReqName = (SELECT COUNT(*) FROM information_schema.COLUMNS
                   WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'tickets' AND COLUMN_NAME = 'RequesterName');
SET @sqlReqName = IF(@colReqName > 0,
    'ALTER TABLE `tickets` DROP COLUMN `RequesterName`',
    'SELECT 1');
PREPARE stmtReqName FROM @sqlReqName; EXECUTE stmtReqName; DEALLOCATE PREPARE stmtReqName;

SET @colReqEmail = (SELECT COUNT(*) FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'tickets' AND COLUMN_NAME = 'RequesterEmail');
SET @sqlReqEmail = IF(@colReqEmail > 0,
    'ALTER TABLE `tickets` DROP COLUMN `RequesterEmail`',
    'SELECT 1');
PREPARE stmtReqEmail FROM @sqlReqEmail; EXECUTE stmtReqEmail; DEALLOCATE PREPARE stmtReqEmail;
");
        }
    }
}
