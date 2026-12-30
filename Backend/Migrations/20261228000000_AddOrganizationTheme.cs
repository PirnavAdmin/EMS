using System;
using EmployeeManagementSystem.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeManagementSystem.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261228000000_AddOrganizationTheme")]
    public partial class AddOrganizationTheme : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            if (string.Equals(migrationBuilder.ActiveProvider, "Pomelo.EntityFrameworkCore.MySql", StringComparison.OrdinalIgnoreCase))
            {
                migrationBuilder.Sql(@"
SET @colTheme = (SELECT COUNT(*) FROM information_schema.COLUMNS
                 WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'organizations' AND COLUMN_NAME = 'Theme');
SET @sqlTheme = IF(@colTheme = 0,
    'ALTER TABLE `organizations` ADD COLUMN `Theme` VARCHAR(20) NOT NULL DEFAULT ''light''',
    'SELECT 1');
PREPARE s1 FROM @sqlTheme; EXECUTE s1; DEALLOCATE PREPARE s1;");
            }
            else
            {
                migrationBuilder.AddColumn<string>(
                    name: "Theme",
                    table: "organizations",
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
SET @colTheme = (SELECT COUNT(*) FROM information_schema.COLUMNS
                 WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'organizations' AND COLUMN_NAME = 'Theme');
SET @sqlTheme = IF(@colTheme > 0,
    'ALTER TABLE `organizations` DROP COLUMN `Theme`',
    'SELECT 1');
PREPARE s1 FROM @sqlTheme; EXECUTE s1; DEALLOCATE PREPARE s1;");
            }
            else
            {
                migrationBuilder.DropColumn(
                    name: "Theme",
                    table: "organizations");
            }
        }
    }
}
