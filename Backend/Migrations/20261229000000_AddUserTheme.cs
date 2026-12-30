using System;
using EmployeeManagementSystem.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeManagementSystem.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261229000000_AddUserTheme")]
    public partial class AddUserTheme : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            if (string.Equals(migrationBuilder.ActiveProvider, "Pomelo.EntityFrameworkCore.MySql", StringComparison.OrdinalIgnoreCase))
            {
                migrationBuilder.Sql(@"
SET @colAdminTheme = (SELECT COUNT(*) FROM information_schema.COLUMNS
                      WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'admins' AND COLUMN_NAME = 'Theme');
SET @sqlAdminTheme = IF(@colAdminTheme = 0,
    'ALTER TABLE `admins` ADD COLUMN `Theme` VARCHAR(20) NOT NULL DEFAULT ''light''',
    'SELECT 1');
PREPARE s1 FROM @sqlAdminTheme; EXECUTE s1; DEALLOCATE PREPARE s1;

SET @colEmpTheme = (SELECT COUNT(*) FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'employees' AND COLUMN_NAME = 'Theme');
SET @sqlEmpTheme = IF(@colEmpTheme = 0,
    'ALTER TABLE `employees` ADD COLUMN `Theme` VARCHAR(20) NOT NULL DEFAULT ''light''',
    'SELECT 1');
PREPARE s2 FROM @sqlEmpTheme; EXECUTE s2; DEALLOCATE PREPARE s2;");
            }
            else
            {
                migrationBuilder.AddColumn<string>(
                    name: "Theme",
                    table: "admins",
                    type: "varchar(20)",
                    maxLength: 20,
                    nullable: false,
                    defaultValue: "light");

                migrationBuilder.AddColumn<string>(
                    name: "Theme",
                    table: "employees",
                    type: "varchar(20)",
                    maxLength: 20,
                    nullable: false,
                    defaultValue: "light");
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            if (string.Equals(migrationBuilder.ActiveProvider, "Pomelo.EntityFrameworkCore.MySql", StringComparison.OrdinalIgnoreCase))
            {
                migrationBuilder.Sql(@"
SET @colAdminTheme = (SELECT COUNT(*) FROM information_schema.COLUMNS
                      WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'admins' AND COLUMN_NAME = 'Theme');
SET @sqlAdminTheme = IF(@colAdminTheme > 0,
    'ALTER TABLE `admins` DROP COLUMN `Theme`',
    'SELECT 1');
PREPARE s1 FROM @sqlAdminTheme; EXECUTE s1; DEALLOCATE PREPARE s1;

SET @colEmpTheme = (SELECT COUNT(*) FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'employees' AND COLUMN_NAME = 'Theme');
SET @sqlEmpTheme = IF(@colEmpTheme > 0,
    'ALTER TABLE `employees` DROP COLUMN `Theme`',
    'SELECT 1');
PREPARE s2 FROM @sqlEmpTheme; EXECUTE s2; DEALLOCATE PREPARE s2;");
            }
            else
            {
                migrationBuilder.DropColumn(
                    name: "Theme",
                    table: "admins");

                migrationBuilder.DropColumn(
                    name: "Theme",
                    table: "employees");
            }
        }
    }
}
