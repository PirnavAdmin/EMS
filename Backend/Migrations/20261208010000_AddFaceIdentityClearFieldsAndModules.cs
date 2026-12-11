using System;
using EmployeeManagementSystem.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeManagementSystem.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261208010000_AddFaceIdentityClearFieldsAndModules")]
    public partial class AddFaceIdentityClearFieldsAndModules : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
SET @colClearedAt = (SELECT COUNT(*) FROM information_schema.COLUMNS
                     WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'employeefaceprofiles' AND COLUMN_NAME = 'ClearedAt');
SET @sqlClearedAt = IF(@colClearedAt = 0,
    'ALTER TABLE `employeefaceprofiles` ADD COLUMN `ClearedAt` DATETIME(6) NULL',
    'SELECT 1');
PREPARE s1 FROM @sqlClearedAt; EXECUTE s1; DEALLOCATE PREPARE s1;

SET @colClearedBy = (SELECT COUNT(*) FROM information_schema.COLUMNS
                     WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'employeefaceprofiles' AND COLUMN_NAME = 'ClearedBy');
SET @sqlClearedBy = IF(@colClearedBy = 0,
    'ALTER TABLE `employeefaceprofiles` ADD COLUMN `ClearedBy` VARCHAR(150) NULL',
    'SELECT 1');
PREPARE s2 FROM @sqlClearedBy; EXECUTE s2; DEALLOCATE PREPARE s2;

SET @colClearReason = (SELECT COUNT(*) FROM information_schema.COLUMNS
                       WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'employeefaceprofiles' AND COLUMN_NAME = 'ClearReason');
SET @sqlClearReason = IF(@colClearReason = 0,
    'ALTER TABLE `employeefaceprofiles` ADD COLUMN `ClearReason` VARCHAR(500) NULL',
    'SELECT 1');
PREPARE s3 FROM @sqlClearReason; EXECUTE s3; DEALLOCATE PREPARE s3;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
SET @colClearedAt = (SELECT COUNT(*) FROM information_schema.COLUMNS
                     WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'employeefaceprofiles' AND COLUMN_NAME = 'ClearedAt');
SET @sqlClearedAt = IF(@colClearedAt > 0,
    'ALTER TABLE `employeefaceprofiles` DROP COLUMN `ClearedAt`',
    'SELECT 1');
PREPARE s1 FROM @sqlClearedAt; EXECUTE s1; DEALLOCATE PREPARE s1;

SET @colClearedBy = (SELECT COUNT(*) FROM information_schema.COLUMNS
                     WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'employeefaceprofiles' AND COLUMN_NAME = 'ClearedBy');
SET @sqlClearedBy = IF(@colClearedBy > 0,
    'ALTER TABLE `employeefaceprofiles` DROP COLUMN `ClearedBy`',
    'SELECT 1');
PREPARE s2 FROM @sqlClearedBy; EXECUTE s2; DEALLOCATE PREPARE s2;

SET @colClearReason = (SELECT COUNT(*) FROM information_schema.COLUMNS
                       WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'employeefaceprofiles' AND COLUMN_NAME = 'ClearReason');
SET @sqlClearReason = IF(@colClearReason > 0,
    'ALTER TABLE `employeefaceprofiles` DROP COLUMN `ClearReason`',
    'SELECT 1');
PREPARE s3 FROM @sqlClearReason; EXECUTE s3; DEALLOCATE PREPARE s3;");
        }
    }
}
