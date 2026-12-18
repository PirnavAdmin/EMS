using System;
using EmployeeManagementSystem.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeManagementSystem.Migrations
{
    public partial class AddEmployeeInactiveDate : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            if (string.Equals(migrationBuilder.ActiveProvider, "Pomelo.EntityFrameworkCore.MySql", StringComparison.OrdinalIgnoreCase))
            {
                migrationBuilder.Sql(@"
SET @colInactiveDate = (SELECT COUNT(*) FROM information_schema.COLUMNS
                        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'employees' AND COLUMN_NAME = 'InactiveDate');
SET @sqlInactiveDate = IF(@colInactiveDate = 0,
    'ALTER TABLE `employees` ADD COLUMN `InactiveDate` DATETIME(6) NULL',
    'SELECT 1');
PREPARE s1 FROM @sqlInactiveDate; EXECUTE s1; DEALLOCATE PREPARE s1;");
            }
            else
            {
                migrationBuilder.AddColumn<DateTime>(
                    name: "InactiveDate",
                    table: "employees",
                    nullable: true);
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            if (string.Equals(migrationBuilder.ActiveProvider, "Pomelo.EntityFrameworkCore.MySql", StringComparison.OrdinalIgnoreCase))
            {
                migrationBuilder.Sql(@"
SET @colInactiveDate = (SELECT COUNT(*) FROM information_schema.COLUMNS
                        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'employees' AND COLUMN_NAME = 'InactiveDate');
SET @sqlInactiveDate = IF(@colInactiveDate > 0,
    'ALTER TABLE `employees` DROP COLUMN `InactiveDate`',
    'SELECT 1');
PREPARE s1 FROM @sqlInactiveDate; EXECUTE s1; DEALLOCATE PREPARE s1;");
            }
            else
            {
                migrationBuilder.DropColumn(
                    name: "InactiveDate",
                    table: "employees");
            }
        }
    }
}
