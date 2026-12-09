using EmployeeManagementSystem.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeManagementSystem.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261208000000_OptimizeAttendanceAndFaceIndexes")]
    public partial class OptimizeAttendanceAndFaceIndexes : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
SET @idx1 = (SELECT COUNT(*) FROM information_schema.STATISTICS
             WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'attendance'
               AND INDEX_NAME = 'IX_attendance_Employee_Id_Check_Out_Attendance_Date');
SET @sql1 = IF(@idx1 = 0,
    'CREATE INDEX `IX_attendance_Employee_Id_Check_Out_Attendance_Date` ON `attendance` (`Employee_Id`, `Check_Out`, `Attendance_Date`)',
    'SELECT 1');
PREPARE stmt1 FROM @sql1; EXECUTE stmt1; DEALLOCATE PREPARE stmt1;

SET @idx2 = (SELECT COUNT(*) FROM information_schema.STATISTICS
             WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'faceverificationlogs'
               AND INDEX_NAME = 'IX_faceverificationlogs_EmployeeId_OrganizationId_VerifiedAt');
SET @sql2 = IF(@idx2 = 0,
    'CREATE INDEX `IX_faceverificationlogs_EmployeeId_OrganizationId_VerifiedAt` ON `faceverificationlogs` (`EmployeeId`, `OrganizationId`, `VerifiedAt`)',
    'SELECT 1');
PREPARE stmt2 FROM @sql2; EXECUTE stmt2; DEALLOCATE PREPARE stmt2;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
SET @idx1 = (SELECT COUNT(*) FROM information_schema.STATISTICS
             WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'attendance'
               AND INDEX_NAME = 'IX_attendance_Employee_Id_Check_Out_Attendance_Date');
SET @sql1 = IF(@idx1 > 0,
    'DROP INDEX `IX_attendance_Employee_Id_Check_Out_Attendance_Date` ON `attendance`',
    'SELECT 1');
PREPARE stmt1 FROM @sql1; EXECUTE stmt1; DEALLOCATE PREPARE stmt1;

SET @idx2 = (SELECT COUNT(*) FROM information_schema.STATISTICS
             WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'faceverificationlogs'
               AND INDEX_NAME = 'IX_faceverificationlogs_EmployeeId_OrganizationId_VerifiedAt');
SET @sql2 = IF(@idx2 > 0,
    'DROP INDEX `IX_faceverificationlogs_EmployeeId_OrganizationId_VerifiedAt` ON `faceverificationlogs`',
    'SELECT 1');
PREPARE stmt2 FROM @sql2; EXECUTE stmt2; DEALLOCATE PREPARE stmt2;");
        }
    }
}
