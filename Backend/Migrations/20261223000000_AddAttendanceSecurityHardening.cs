using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeManagementSystem.Migrations
{
    public partial class AddAttendanceSecurityHardening : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            if (string.Equals(migrationBuilder.ActiveProvider, "Pomelo.EntityFrameworkCore.MySql", StringComparison.OrdinalIgnoreCase))
            {
                migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS `attendancesecurityattempts` (
    `Id` CHAR(36) NOT NULL,
    `EmployeeId` VARCHAR(255) NOT NULL,
    `OrganizationId` INT NOT NULL DEFAULT 0,
    `OrganizationCode` VARCHAR(100) NOT NULL DEFAULT '',
    `AttendanceType` VARCHAR(32) NOT NULL,
    `Platform` VARCHAR(32) NOT NULL,
    `ChallengeNonce` VARCHAR(128) NOT NULL,
    `ChallengeCreatedAt` DATETIME(6) NOT NULL,
    `ChallengeExpiresAt` DATETIME(6) NOT NULL,
    `RequestHashExpected` VARCHAR(128) NULL,
    `AuthorizationTokenHash` VARCHAR(128) NULL,
    `AuthorizationIssuedAt` DATETIME(6) NULL,
    `AuthorizationExpiresAt` DATETIME(6) NULL,
    `AuthorizationConsumedAt` DATETIME(6) NULL,
    `Status` VARCHAR(50) NOT NULL DEFAULT 'ChallengeIssued',
    `PolicyModeEvaluated` VARCHAR(32) NOT NULL DEFAULT 'AUDIT_ONLY',
    `AttendanceMode` VARCHAR(50) NOT NULL DEFAULT 'Office',
    `DeviceIdHash` VARCHAR(128) NULL,
    `AppPackageName` VARCHAR(150) NULL,
    `AppVersion` VARCHAR(64) NULL,
    `AppRecognitionVerdict` VARCHAR(64) NULL,
    `DeviceRecognitionVerdicts` VARCHAR(250) NULL,
    `IntegrityStatus` VARCHAR(50) NOT NULL DEFAULT 'Pending',
    `LocationStatus` VARCHAR(50) NOT NULL DEFAULT 'Pending',
    `RiskLevel` VARCHAR(32) NOT NULL DEFAULT 'Low',
    `RiskSignals` VARCHAR(1000) NULL,
    `Latitude` DECIMAL(10,7) NULL,
    `Longitude` DECIMAL(10,7) NULL,
    `AccuracyMeters` DECIMAL(10,2) NULL,
    `LocationTimestampUtc` DATETIME(6) NULL,
    `ClientMockReported` TINYINT(1) NULL,
    `MatchedGeofenceId` INT NULL,
    `DistanceFromGeofenceMeters` DECIMAL(12,2) NULL,
    `ClientIpAddress` VARCHAR(100) NULL,
    `VpnOrProxySignal` TINYINT(1) NOT NULL DEFAULT 0,
    `IdempotencyKey` VARCHAR(128) NULL,
    `ContinuationExtended` TINYINT(1) NOT NULL DEFAULT 0,
    `FaceVerificationSessionId` CHAR(36) NULL,
    `CommittedAttendanceId` INT NULL,
    `FailureCode` VARCHAR(100) NULL,
    `FailureReason` VARCHAR(500) NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    UNIQUE INDEX `IX_attendancesecurityattempts_ChallengeNonce` (`ChallengeNonce`),
    UNIQUE INDEX `IX_attendancesecurityattempts_AuthorizationTokenHash` (`AuthorizationTokenHash`),
    INDEX `IX_attendancesecurityattempts_Lookup` (`EmployeeId`, `OrganizationId`, `AttendanceType`, `Status`),
    INDEX `IX_attendancesecurityattempts_ChallengeExpiresAt` (`ChallengeExpiresAt`),
    INDEX `IX_attendancesecurityattempts_AuthorizationExpiresAt` (`AuthorizationExpiresAt`),
    UNIQUE INDEX `IX_attendancesecurityattempts_Idempotency` (`EmployeeId`, `OrganizationId`, `IdempotencyKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `attendancesecurityevents` (
    `Id` BIGINT NOT NULL AUTO_INCREMENT,
    `AttemptId` CHAR(36) NULL,
    `EmployeeId` VARCHAR(255) NOT NULL,
    `OrganizationId` INT NOT NULL DEFAULT 0,
    `EventType` VARCHAR(64) NOT NULL,
    `Platform` VARCHAR(32) NOT NULL,
    `RiskCategory` VARCHAR(50) NOT NULL,
    `Decision` VARCHAR(32) NOT NULL,
    `ReasonCode` VARCHAR(100) NULL,
    `Details` VARCHAR(1000) NULL,
    `ClientIpAddress` VARCHAR(100) NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_attendancesecurityevents_Org_CreatedAt` (`OrganizationId`, `CreatedAt`),
    INDEX `IX_attendancesecurityevents_Emp_Org_CreatedAt` (`EmployeeId`, `OrganizationId`, `CreatedAt`),
    INDEX `IX_attendancesecurityevents_AttemptId` (`AttemptId`),
    INDEX `IX_attendancesecurityevents_EventType` (`EventType`),
    INDEX `IX_attendancesecurityevents_ReasonCode` (`ReasonCode`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `attendancegeofences` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL DEFAULT 0,
    `BranchId` INT NULL,
    `Name` VARCHAR(150) NOT NULL,
    `Latitude` DECIMAL(10,7) NOT NULL,
    `Longitude` DECIMAL(10,7) NOT NULL,
    `RadiusMeters` INT NOT NULL DEFAULT 150,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `CreatedBy` VARCHAR(150) NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_attendancegeofences_Org_Active` (`OrganizationId`, `IsActive`),
    INDEX `IX_attendancegeofences_Org_Branch` (`OrganizationId`, `BranchId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `employeeattendancepolicies` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `OrganizationId` INT NOT NULL DEFAULT 0,
    `EmployeeId` VARCHAR(255) NOT NULL,
    `AttendanceMode` VARCHAR(32) NOT NULL DEFAULT 'Office',
    `ApprovedGeofenceId` INT NULL,
    `RequireStrictOfficeGeofence` TINYINT(1) NULL,
    `Reason` VARCHAR(500) NULL,
    `ApprovedBy` VARCHAR(150) NULL,
    `EffectiveFrom` DATETIME(6) NULL,
    `EffectiveTo` DATETIME(6) NULL,
    `IsActive` TINYINT(1) NOT NULL DEFAULT 1,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_employeeattendancepolicies_Emp_Org_Active` (`EmployeeId`, `OrganizationId`, `IsActive`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

SET @c1 = (SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'attendance' AND COLUMN_NAME = 'CheckInSecurityAttemptId');
SET @s1 = IF(@c1 = 0, 'ALTER TABLE `attendance` ADD COLUMN `CheckInSecurityAttemptId` CHAR(36) NULL', 'SELECT 1');
PREPARE st1 FROM @s1; EXECUTE st1; DEALLOCATE PREPARE st1;

SET @c2 = (SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'attendance' AND COLUMN_NAME = 'CheckOutSecurityAttemptId');
SET @s2 = IF(@c2 = 0, 'ALTER TABLE `attendance` ADD COLUMN `CheckOutSecurityAttemptId` CHAR(36) NULL', 'SELECT 1');
PREPARE st2 FROM @s2; EXECUTE st2; DEALLOCATE PREPARE st2;

SET @c3 = (SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'attendance' AND COLUMN_NAME = 'SecurityValidationStatus');
SET @s3 = IF(@c3 = 0, 'ALTER TABLE `attendance` ADD COLUMN `SecurityValidationStatus` VARCHAR(50) NULL', 'SELECT 1');
PREPARE st3 FROM @s3; EXECUTE st3; DEALLOCATE PREPARE st3;

SET @c4 = (SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'attendance' AND COLUMN_NAME = 'IdempotencyKey');
SET @s4 = IF(@c4 = 0, 'ALTER TABLE `attendance` ADD COLUMN `IdempotencyKey` VARCHAR(128) NULL', 'SELECT 1');
PREPARE st4 FROM @s4; EXECUTE st4; DEALLOCATE PREPARE st4;
");
                return;
            }

            migrationBuilder.AddColumn<Guid>(
                name: "CheckInSecurityAttemptId",
                table: "attendance",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CheckOutSecurityAttemptId",
                table: "attendance",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SecurityValidationStatus",
                table: "attendance",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                table: "attendance",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "attendancesecurityattempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(nullable: false),
                    EmployeeId = table.Column<string>(maxLength: 255, nullable: false),
                    OrganizationId = table.Column<int>(nullable: false),
                    OrganizationCode = table.Column<string>(maxLength: 100, nullable: false),
                    AttendanceType = table.Column<string>(maxLength: 32, nullable: false),
                    Platform = table.Column<string>(maxLength: 32, nullable: false),
                    ChallengeNonce = table.Column<string>(maxLength: 128, nullable: false),
                    ChallengeCreatedAt = table.Column<DateTime>(nullable: false),
                    ChallengeExpiresAt = table.Column<DateTime>(nullable: false),
                    RequestHashExpected = table.Column<string>(maxLength: 128, nullable: true),
                    AuthorizationTokenHash = table.Column<string>(maxLength: 128, nullable: true),
                    AuthorizationIssuedAt = table.Column<DateTime>(nullable: true),
                    AuthorizationExpiresAt = table.Column<DateTime>(nullable: true),
                    AuthorizationConsumedAt = table.Column<DateTime>(nullable: true),
                    Status = table.Column<string>(maxLength: 50, nullable: false),
                    PolicyModeEvaluated = table.Column<string>(maxLength: 32, nullable: false),
                    AttendanceMode = table.Column<string>(maxLength: 50, nullable: false),
                    DeviceIdHash = table.Column<string>(maxLength: 128, nullable: true),
                    AppPackageName = table.Column<string>(maxLength: 150, nullable: true),
                    AppVersion = table.Column<string>(maxLength: 64, nullable: true),
                    AppRecognitionVerdict = table.Column<string>(maxLength: 64, nullable: true),
                    DeviceRecognitionVerdicts = table.Column<string>(maxLength: 250, nullable: true),
                    IntegrityStatus = table.Column<string>(maxLength: 50, nullable: false),
                    LocationStatus = table.Column<string>(maxLength: 50, nullable: false),
                    RiskLevel = table.Column<string>(maxLength: 32, nullable: false),
                    RiskSignals = table.Column<string>(maxLength: 1000, nullable: true),
                    Latitude = table.Column<decimal>(nullable: true),
                    Longitude = table.Column<decimal>(nullable: true),
                    AccuracyMeters = table.Column<decimal>(nullable: true),
                    LocationTimestampUtc = table.Column<DateTime>(nullable: true),
                    ClientMockReported = table.Column<bool>(nullable: true),
                    MatchedGeofenceId = table.Column<int>(nullable: true),
                    DistanceFromGeofenceMeters = table.Column<decimal>(nullable: true),
                    ClientIpAddress = table.Column<string>(maxLength: 100, nullable: true),
                    VpnOrProxySignal = table.Column<bool>(nullable: false),
                    IdempotencyKey = table.Column<string>(maxLength: 128, nullable: true),
                    ContinuationExtended = table.Column<bool>(nullable: false),
                    FaceVerificationSessionId = table.Column<Guid>(nullable: true),
                    CommittedAttendanceId = table.Column<int>(nullable: true),
                    FailureCode = table.Column<string>(maxLength: 100, nullable: true),
                    FailureReason = table.Column<string>(maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(nullable: false),
                    UpdatedAt = table.Column<DateTime>(nullable: false)
                },
                constraints: table => { table.PrimaryKey("PK_attendancesecurityattempts", x => x.Id); });

            migrationBuilder.CreateTable(
                name: "attendancesecurityevents",
                columns: table => new
                {
                    Id = table.Column<long>(nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    AttemptId = table.Column<Guid>(nullable: true),
                    EmployeeId = table.Column<string>(maxLength: 255, nullable: false),
                    OrganizationId = table.Column<int>(nullable: false),
                    EventType = table.Column<string>(maxLength: 64, nullable: false),
                    Platform = table.Column<string>(maxLength: 32, nullable: false),
                    RiskCategory = table.Column<string>(maxLength: 50, nullable: false),
                    Decision = table.Column<string>(maxLength: 32, nullable: false),
                    ReasonCode = table.Column<string>(maxLength: 100, nullable: true),
                    Details = table.Column<string>(maxLength: 1000, nullable: true),
                    ClientIpAddress = table.Column<string>(maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(nullable: false)
                },
                constraints: table => { table.PrimaryKey("PK_attendancesecurityevents", x => x.Id); });

            migrationBuilder.CreateTable(
                name: "attendancegeofences",
                columns: table => new
                {
                    Id = table.Column<int>(nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    OrganizationId = table.Column<int>(nullable: false),
                    BranchId = table.Column<int>(nullable: true),
                    Name = table.Column<string>(maxLength: 150, nullable: false),
                    Latitude = table.Column<decimal>(nullable: false),
                    Longitude = table.Column<decimal>(nullable: false),
                    RadiusMeters = table.Column<int>(nullable: false),
                    IsActive = table.Column<bool>(nullable: false),
                    CreatedBy = table.Column<string>(maxLength: 150, nullable: true),
                    CreatedAt = table.Column<DateTime>(nullable: false),
                    UpdatedAt = table.Column<DateTime>(nullable: false)
                },
                constraints: table => { table.PrimaryKey("PK_attendancegeofences", x => x.Id); });

            migrationBuilder.CreateTable(
                name: "employeeattendancepolicies",
                columns: table => new
                {
                    Id = table.Column<int>(nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    OrganizationId = table.Column<int>(nullable: false),
                    EmployeeId = table.Column<string>(maxLength: 255, nullable: false),
                    AttendanceMode = table.Column<string>(maxLength: 32, nullable: false),
                    ApprovedGeofenceId = table.Column<int>(nullable: true),
                    RequireStrictOfficeGeofence = table.Column<bool>(nullable: true),
                    Reason = table.Column<string>(maxLength: 500, nullable: true),
                    ApprovedBy = table.Column<string>(maxLength: 150, nullable: true),
                    EffectiveFrom = table.Column<DateTime>(nullable: true),
                    EffectiveTo = table.Column<DateTime>(nullable: true),
                    IsActive = table.Column<bool>(nullable: false),
                    CreatedAt = table.Column<DateTime>(nullable: false),
                    UpdatedAt = table.Column<DateTime>(nullable: false)
                },
                constraints: table => { table.PrimaryKey("PK_employeeattendancepolicies", x => x.Id); });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentionally non-destructive: retain security audit trail and additive columns safely in production.
        }
    }
}
