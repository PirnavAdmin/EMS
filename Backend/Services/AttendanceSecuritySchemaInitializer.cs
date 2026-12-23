using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data;
using EmployeeManagementSystem.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MySqlConnector;

namespace EmployeeManagementSystem.Services
{
    public class AttendanceSecuritySchemaInitializer : IAttendanceSecuritySchemaInitializer
    {
        private readonly AppDbContext _context;
        private readonly MasterDbContext _masterDb;
        private readonly ITenantProvider _tenantProvider;
        private readonly IConfiguration _configuration;

        private static readonly ConcurrentDictionary<string, bool> InitializedSchemas = new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> SchemaLocks = new(StringComparer.OrdinalIgnoreCase);

        public AttendanceSecuritySchemaInitializer(
            AppDbContext context,
            MasterDbContext masterDb,
            ITenantProvider tenantProvider,
            IConfiguration configuration)
        {
            _context = context;
            _masterDb = masterDb;
            _tenantProvider = tenantProvider;
            _configuration = configuration;
        }

        public async Task EnsureSchemaAsync(CancellationToken cancellationToken = default)
        {
            // Non-MySQL providers (e.g., SQLite / InMemory in tests) manage schema via EnsureCreated/migrations.
            if (!_context.Database.IsMySql())
                return;

            var connStr = _context.Database.GetConnectionString();
            if (string.IsNullOrWhiteSpace(connStr))
                connStr = _tenantProvider.GetTenantConnectionString();

            if (string.IsNullOrWhiteSpace(connStr))
                return;

            await EnsureSchemaForConnectionAsync(connStr, cancellationToken);
        }

        public async Task EnsureAllTenantsSchemaAsync(CancellationToken cancellationToken = default)
        {
            var masterConn = _configuration.GetConnectionString("MasterConnection");
            if (!string.IsNullOrWhiteSpace(masterConn))
            {
                await EnsureSchemaForConnectionAsync(masterConn, cancellationToken);
            }

            var organizations = await _masterDb.Organizations
                .AsNoTracking()
                .Where(o => !o.IsDeleted && !string.IsNullOrWhiteSpace(o.DatabaseName))
                .ToListAsync(cancellationToken);

            var masterBuilder = new MySqlConnectionStringBuilder(masterConn ?? string.Empty);

            foreach (var org in organizations)
            {
                var builder = new MySqlConnectionStringBuilder
                {
                    Server = !string.IsNullOrWhiteSpace(org.DbHost) ? org.DbHost : masterBuilder.Server,
                    Port = org.DbPort > 0 ? (uint)org.DbPort : (masterBuilder.Port > 0 ? masterBuilder.Port : 3306u),
                    Database = org.DatabaseName,
                    UserID = !string.IsNullOrWhiteSpace(org.DbUser) ? org.DbUser : masterBuilder.UserID,
                    Password = !string.IsNullOrWhiteSpace(org.DbPassword) ? org.DbPassword : masterBuilder.Password,
                    SslMode = MySqlSslMode.None,
                    AllowPublicKeyRetrieval = true,
                    AllowUserVariables = true,
                    ConnectionTimeout = 15
                };

                try
                {
                    await EnsureSchemaForConnectionAsync(builder.ConnectionString, cancellationToken);
                }
                catch
                {
                    // On-demand EnsureSchemaAsync retries per request if a tenant DB is temporarily unreachable.
                }
            }
        }

        private static async Task EnsureSchemaForConnectionAsync(string connectionString, CancellationToken cancellationToken)
        {
            var builder = new MySqlConnectionStringBuilder(connectionString);
            var schemaKey = $"{builder.Server}:{builder.Port}/{builder.Database}";

            if (InitializedSchemas.ContainsKey(schemaKey))
                return;

            var semaphore = SchemaLocks.GetOrAdd(schemaKey, _ => new SemaphoreSlim(1, 1));
            await semaphore.WaitAsync(cancellationToken);

            try
            {
                if (InitializedSchemas.ContainsKey(schemaKey))
                    return;

                await using var connection = new MySqlConnection(connectionString);
                await connection.OpenAsync(cancellationToken);

                await using (var empCheck = new MySqlCommand("SHOW TABLES LIKE 'employees';", connection))
                {
                    if (await empCheck.ExecuteScalarAsync(cancellationToken) == null)
                    {
                        InitializedSchemas[schemaKey] = true;
                        return;
                    }
                }

                const string createAttemptsSql = @"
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
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;";

                const string createEventsSql = @"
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
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;";

                const string createGeofencesSql = @"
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
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;";

                const string createPoliciesSql = @"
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
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;";

                foreach (var sql in new[] { createAttemptsSql, createEventsSql, createGeofencesSql, createPoliciesSql })
                {
                    await using var cmd = new MySqlCommand(sql, connection);
                    await cmd.ExecuteNonQueryAsync(cancellationToken);
                }

                await EnsureAttendanceAdditiveColumnsAsync(connection, cancellationToken);

                InitializedSchemas[schemaKey] = true;
            }
            finally
            {
                semaphore.Release();
            }
        }

        private static async Task EnsureAttendanceAdditiveColumnsAsync(MySqlConnection connection, CancellationToken cancellationToken)
        {
            var statements = new[]
            {
                ("CheckInSecurityAttemptId", "ALTER TABLE `attendance` ADD COLUMN `CheckInSecurityAttemptId` CHAR(36) NULL;"),
                ("CheckOutSecurityAttemptId", "ALTER TABLE `attendance` ADD COLUMN `CheckOutSecurityAttemptId` CHAR(36) NULL;"),
                ("SecurityValidationStatus", "ALTER TABLE `attendance` ADD COLUMN `SecurityValidationStatus` VARCHAR(50) NULL;"),
                ("IdempotencyKey", "ALTER TABLE `attendance` ADD COLUMN `IdempotencyKey` VARCHAR(128) NULL;")
            };

            foreach (var (colName, alterSql) in statements)
            {
                const string checkSql = @"
SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'attendance' AND COLUMN_NAME = @col;";
                await using var checkCmd = new MySqlCommand(checkSql, connection);
                checkCmd.Parameters.AddWithValue("@col", colName);
                var exists = Convert.ToInt64(await checkCmd.ExecuteScalarAsync(cancellationToken)) > 0;
                if (!exists)
                {
                    await using var alterCmd = new MySqlCommand(alterSql, connection);
                    await alterCmd.ExecuteNonQueryAsync(cancellationToken);
                }
            }
        }
    }
}
