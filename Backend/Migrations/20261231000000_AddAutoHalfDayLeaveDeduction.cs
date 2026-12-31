using System;
using EmployeeManagementSystem.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeManagementSystem.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261231000000_AddAutoHalfDayLeaveDeduction")]
    public partial class AddAutoHalfDayLeaveDeduction : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            if (string.Equals(migrationBuilder.ActiveProvider, "Pomelo.EntityFrameworkCore.MySql", StringComparison.OrdinalIgnoreCase))
            {
                migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS `leavebalancetransactions` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NULL,
    `BranchId` VARCHAR(100) NULL,
    `EmployeeId` VARCHAR(255) NOT NULL,
    `AttendanceId` INT NULL,
    `AttendanceDate` DATETIME(6) NOT NULL,
    `LeaveYear` INT NOT NULL,
    `LeaveMonth` INT NOT NULL,
    `LeaveCategory` VARCHAR(100) NULL,
    `TransactionType` VARCHAR(32) NOT NULL,
    `Days` DECIMAL(5,2) NOT NULL,
    `PaidDaysDeducted` DECIMAL(5,2) NOT NULL,
    `LopDaysDeducted` DECIMAL(5,2) NOT NULL,
    `BalanceBefore` DECIMAL(10,2) NOT NULL,
    `BalanceAfter` DECIMAL(10,2) NOT NULL,
    `Source` VARCHAR(64) NOT NULL,
    `ReversalOfTransactionId` INT NULL,
    `IsReversed` TINYINT(1) NOT NULL DEFAULT 0,
    `Reason` VARCHAR(500) NULL,
    `IdempotencyKey` VARCHAR(160) NOT NULL,
    `CreatedBy` VARCHAR(255) NULL,
    `CreatedAtUtc` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    UNIQUE INDEX `IX_leavebalancetransactions_IdempotencyKey` (`IdempotencyKey`),
    INDEX `IX_leavebalancetransactions_Org_Emp_Date_Source` (`OrganizationId`, `EmployeeId`, `AttendanceDate`, `Source`),
    INDEX `IX_leavebalancetransactions_Emp_Year_Month` (`EmployeeId`, `LeaveYear`, `LeaveMonth`),
    INDEX `IX_leavebalancetransactions_AttendanceId` (`AttendanceId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

SET @tblExists = (SELECT COUNT(*) FROM information_schema.TABLES
                  WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'EmployeeMonthlyLeaveBalance');
SET @sqlAlter = IF(@tblExists > 0,
    'ALTER TABLE `EmployeeMonthlyLeaveBalance`
        MODIFY COLUMN `MonthlyCredit` DECIMAL(10,2) NOT NULL DEFAULT 1.00,
        MODIFY COLUMN `CarryForward` DECIMAL(10,2) NOT NULL DEFAULT 0.00,
        MODIFY COLUMN `AvailableLeaves` DECIMAL(10,2) NOT NULL DEFAULT 1.00,
        MODIFY COLUMN `UsedLeaves` DECIMAL(10,2) NOT NULL DEFAULT 0.00,
        MODIFY COLUMN `LopLeaves` DECIMAL(10,2) NOT NULL DEFAULT 0.00,
        MODIFY COLUMN `RemainingLeaves` DECIMAL(10,2) NOT NULL DEFAULT 1.00',
    'SELECT 1');
PREPARE s1 FROM @sqlAlter; EXECUTE s1; DEALLOCATE PREPARE s1;");
            }
            else
            {
                migrationBuilder.CreateTable(
                    name: "leavebalancetransactions",
                    columns: table => new
                    {
                        Id = table.Column<int>(type: "INTEGER", nullable: false)
                            .Annotation("Sqlite:Autoincrement", true),
                        OrganizationId = table.Column<int>(nullable: true),
                        BranchId = table.Column<string>(maxLength: 100, nullable: true),
                        EmployeeId = table.Column<string>(maxLength: 255, nullable: false),
                        AttendanceId = table.Column<int>(nullable: true),
                        AttendanceDate = table.Column<DateTime>(nullable: false),
                        LeaveYear = table.Column<int>(nullable: false),
                        LeaveMonth = table.Column<int>(nullable: false),
                        LeaveCategory = table.Column<string>(maxLength: 100, nullable: true),
                        TransactionType = table.Column<string>(maxLength: 32, nullable: false),
                        Days = table.Column<decimal>(type: "decimal(5,2)", nullable: false),
                        PaidDaysDeducted = table.Column<decimal>(type: "decimal(5,2)", nullable: false),
                        LopDaysDeducted = table.Column<decimal>(type: "decimal(5,2)", nullable: false),
                        BalanceBefore = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                        BalanceAfter = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                        Source = table.Column<string>(maxLength: 64, nullable: false),
                        ReversalOfTransactionId = table.Column<int>(nullable: true),
                        IsReversed = table.Column<bool>(nullable: false, defaultValue: false),
                        Reason = table.Column<string>(maxLength: 500, nullable: true),
                        IdempotencyKey = table.Column<string>(maxLength: 160, nullable: false),
                        CreatedBy = table.Column<string>(maxLength: 255, nullable: true),
                        CreatedAtUtc = table.Column<DateTime>(nullable: false)
                    },
                    constraints: table =>
                    {
                        table.PrimaryKey("PK_leavebalancetransactions", x => x.Id);
                    });

                migrationBuilder.CreateIndex(
                    name: "IX_leavebalancetransactions_IdempotencyKey",
                    table: "leavebalancetransactions",
                    column: "IdempotencyKey",
                    unique: true);

                migrationBuilder.CreateIndex(
                    name: "IX_leavebalancetransactions_OrganizationId_EmployeeId_AttendanceDate_Source",
                    table: "leavebalancetransactions",
                    columns: new[] { "OrganizationId", "EmployeeId", "AttendanceDate", "Source" });

                migrationBuilder.CreateIndex(
                    name: "IX_leavebalancetransactions_EmployeeId_LeaveYear_LeaveMonth",
                    table: "leavebalancetransactions",
                    columns: new[] { "EmployeeId", "LeaveYear", "LeaveMonth" });

                migrationBuilder.CreateIndex(
                    name: "IX_leavebalancetransactions_AttendanceId",
                    table: "leavebalancetransactions",
                    column: "AttendanceId");
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Non-destructive rollback note: dropping historical ledger table is skipped in automated prod rollbacks.
            migrationBuilder.DropTable(name: "leavebalancetransactions");
        }
    }
}
