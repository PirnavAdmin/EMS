using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
    public class FaceVerificationSchemaInitializer : IFaceVerificationSchemaInitializer
    {
        private readonly AppDbContext _context;
        private readonly MasterDbContext _masterDb;
        private readonly ITenantProvider _tenantProvider;
        private readonly IConfiguration _configuration;

        private static readonly ConcurrentDictionary<string, bool> InitializedSchemas = new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> SchemaLocks = new(StringComparer.OrdinalIgnoreCase);

        public FaceVerificationSchemaInitializer(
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
            var connStr = _context.Database.GetConnectionString();
            if (string.IsNullOrWhiteSpace(connStr))
            {
                connStr = _tenantProvider.GetTenantConnectionString();
            }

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
                    // Do not crash startup if a single tenant database is offline; on-demand EnsureSchemaAsync will retry per request.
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

                // Ensure employees table exists in this database before creating face recognition tables
                await using (var empCheck = new MySqlCommand("SHOW TABLES LIKE 'employees';", connection))
                {
                    var empTable = await empCheck.ExecuteScalarAsync(cancellationToken);
                    if (empTable == null)
                    {
                        InitializedSchemas[schemaKey] = true;
                        return;
                    }
                }

                await EnsureEmployeeInactiveDateColumnAsync(connection, cancellationToken);
                await EnsureAutoHalfDayLeaveSchemaAsync(connection, cancellationToken);

                var createProfilesSql = @"
CREATE TABLE IF NOT EXISTS `employeefaceprofiles` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `EmployeeId` VARCHAR(255) NOT NULL,
    `OrganizationId` INT NOT NULL DEFAULT 0,
    `FaceReferenceKey` VARCHAR(500) NULL,
    `IsRegistered` TINYINT(1) NOT NULL DEFAULT 0,
    `Status` VARCHAR(50) NOT NULL DEFAULT 'Pending',
    `ConsentAcceptedAt` DATETIME(6) NULL,
    `ConsentVersion` VARCHAR(50) NULL,
    `RegisteredAt` DATETIME(6) NULL,
    `LastVerifiedAt` DATETIME(6) NULL,
    `ReRegistrationRequestedAt` DATETIME(6) NULL,
    `ReRegistrationRequestedBy` VARCHAR(150) NULL,
    `RevokedAt` DATETIME(6) NULL,
    `RevokedBy` VARCHAR(150) NULL,
    `RevocationReason` VARCHAR(500) NULL,
    `ClearedAt` DATETIME(6) NULL,
    `ClearedBy` VARCHAR(150) NULL,
    `ClearReason` VARCHAR(500) NULL,
    `FailureCount` INT NOT NULL DEFAULT 0,
    `AllowAlternativeAttendance` TINYINT(1) NOT NULL DEFAULT 0,
    `AlternativeAttendanceReason` VARCHAR(500) NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    `UpdatedAt` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    UNIQUE INDEX `IX_employeefaceprofiles_EmployeeId_OrganizationId` (`EmployeeId`, `OrganizationId`),
    INDEX `IX_employeefaceprofiles_EmployeeId` (`EmployeeId`),
    INDEX `IX_employeefaceprofiles_OrganizationId` (`OrganizationId`),
    INDEX `IX_employeefaceprofiles_Status` (`Status`),
    CONSTRAINT `FK_employeefaceprofiles_employees_EmployeeId`
        FOREIGN KEY (`EmployeeId`) REFERENCES `employees` (`Employee_Id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;";

                var createSessionsSql = @"
CREATE TABLE IF NOT EXISTS `faceverificationsessions` (
    `Id` CHAR(36) NOT NULL,
    `EmployeeId` VARCHAR(255) NOT NULL,
    `OrganizationId` INT NOT NULL DEFAULT 0,
    `AwsSessionId` VARCHAR(128) NOT NULL,
    `AttendanceType` VARCHAR(32) NOT NULL,
    `BlinkVerified` TINYINT(1) NOT NULL DEFAULT 0,
    `BlinkCount` INT NOT NULL DEFAULT 0,
    `LivenessStatus` VARCHAR(50) NOT NULL DEFAULT 'Created',
    `LivenessConfidence` DECIMAL(5,2) NULL,
    `ReferenceImageKey` VARCHAR(500) NULL,
    `FaceMatchScore` DECIMAL(5,2) NULL,
    `VerificationStatus` VARCHAR(50) NOT NULL DEFAULT 'Pending',
    `ContinuationExtended` TINYINT(1) NOT NULL DEFAULT 0,
    `FailureReason` VARCHAR(500) NULL,
    `ExpiresAt` DATETIME(6) NOT NULL,
    `ConsumedAt` DATETIME(6) NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    UNIQUE INDEX `IX_faceverificationsessions_AwsSessionId` (`AwsSessionId`),
    INDEX `IX_faceverificationsessions_EmployeeId_OrganizationId_VerificationStatus` (`EmployeeId`, `OrganizationId`, `VerificationStatus`),
    INDEX `IX_faceverificationsessions_ExpiresAt` (`ExpiresAt`),
    CONSTRAINT `FK_faceverificationsessions_employees_EmployeeId`
        FOREIGN KEY (`EmployeeId`) REFERENCES `employees` (`Employee_Id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;";

                var createLogsSql = @"
CREATE TABLE IF NOT EXISTS `faceverificationlogs` (
    `Id` BIGINT NOT NULL AUTO_INCREMENT,
    `EmployeeId` VARCHAR(255) NOT NULL,
    `OrganizationId` INT NOT NULL DEFAULT 0,
    `VerificationSessionId` CHAR(36) NULL,
    `AttendanceType` VARCHAR(32) NOT NULL,
    `MatchStatus` VARCHAR(50) NOT NULL,
    `MatchScore` DECIMAL(5,2) NULL,
    `LivenessStatus` VARCHAR(50) NOT NULL,
    `BlinkStatus` VARCHAR(50) NOT NULL,
    `FailureReason` VARCHAR(500) NULL,
    `IpAddress` VARCHAR(100) NULL,
    `UserAgent` VARCHAR(500) NULL,
    `VerifiedAt` DATETIME(6) NULL,
    `CreatedAt` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_faceverificationlogs_EmployeeId_OrganizationId_CreatedAt` (`EmployeeId`, `OrganizationId`, `CreatedAt`),
    INDEX `IX_faceverificationlogs_EmployeeId_OrganizationId_VerifiedAt` (`EmployeeId`, `OrganizationId`, `VerifiedAt`),
    INDEX `IX_faceverificationlogs_VerificationSessionId` (`VerificationSessionId`),
    INDEX `IX_faceverificationlogs_CreatedAt` (`CreatedAt`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;";

                await ExecuteNonQueryIgnoreConstraintFallbackAsync(connection, createProfilesSql, cancellationToken);
                await ExecuteNonQueryIgnoreConstraintFallbackAsync(connection, createSessionsSql, cancellationToken);

                await using (var logsCmd = new MySqlCommand(createLogsSql, connection))
                {
                    await logsCmd.ExecuteNonQueryAsync(cancellationToken);
                }

                await EnsureFaceProfileClearColumnsAsync(connection, cancellationToken);
                await EnsureAttendanceColumnsAsync(connection, cancellationToken);
                await EnsureFaceIdentityModulesAndAdminDefaultsAsync(connection, cancellationToken);

                InitializedSchemas[schemaKey] = true;
            }
            finally
            {
                semaphore.Release();
            }
        }

        private static async Task EnsureAutoHalfDayLeaveSchemaAsync(
            MySqlConnection connection,
            CancellationToken cancellationToken)
        {
            const string createTransactionsSql = @"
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
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;";

            await using (var createCmd = new MySqlCommand(createTransactionsSql, connection))
            {
                await createCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            // Locate EmployeeMonthlyLeaveBalance regardless of table-name casing (Linux vs Windows MySQL).
            string? monthlyBalanceTable = null;
            await using (var tblCmd = new MySqlCommand(
                @"SELECT TABLE_NAME FROM information_schema.TABLES
                  WHERE TABLE_SCHEMA = DATABASE()
                    AND LOWER(TABLE_NAME) = 'employeemonthlyleavebalance'
                  LIMIT 1;",
                connection))
            {
                var found = await tblCmd.ExecuteScalarAsync(cancellationToken);
                if (found != null && found != DBNull.Value)
                {
                    monthlyBalanceTable = Convert.ToString(found);
                }
            }

            if (string.IsNullOrWhiteSpace(monthlyBalanceTable))
                return;

            var colTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            await using (var colCmd = new MySqlCommand(
                @"SELECT COLUMN_NAME, DATA_TYPE FROM information_schema.COLUMNS
                  WHERE TABLE_SCHEMA = DATABASE()
                    AND TABLE_NAME = @tbl;",
                connection))
            {
                colCmd.Parameters.AddWithValue("@tbl", monthlyBalanceTable);
                await using var reader = await colCmd.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    colTypes[reader.GetString(0)] = reader.GetString(1);
                }
            }

            var decimalColumns = new (string Name, string DefaultValue)[]
            {
                ("MonthlyCredit", "1.00"),
                ("CarryForward", "0.00"),
                ("AvailableLeaves", "1.00"),
                ("UsedLeaves", "0.00"),
                ("LopLeaves", "0.00"),
                ("RemainingLeaves", "1.00")
            };

            var alterClauses = new List<string>();
            foreach (var (colName, defaultValue) in decimalColumns)
            {
                if (colTypes.TryGetValue(colName, out var dataType) &&
                    !string.Equals(dataType, "decimal", StringComparison.OrdinalIgnoreCase))
                {
                    alterClauses.Add($"MODIFY COLUMN `{colName}` DECIMAL(10,2) NOT NULL DEFAULT {defaultValue}");
                }
            }

            if (alterClauses.Count > 0)
            {
                var alterSql = $"ALTER TABLE `{monthlyBalanceTable}` {string.Join(", ", alterClauses)};";
                await using var alterCmd = new MySqlCommand(alterSql, connection);
                await alterCmd.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        private static async Task ExecuteNonQueryIgnoreConstraintFallbackAsync(
            MySqlConnection connection,
            string sqlWithFk,
            CancellationToken cancellationToken)
        {
            try
            {
                await using var cmd = new MySqlCommand(sqlWithFk, connection);
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (MySqlException)
            {
                // Fallback when legacy tenant database lacks index on employees.Employee_Id
                var fallbackSql = System.Text.RegularExpressions.Regex.Replace(
                    sqlWithFk,
                    @",\s*CONSTRAINT\s+`[^`]+`\s+FOREIGN KEY[^)]+\)\s+REFERENCES[^)]+\)\s+ON DELETE\s+\w+",
                    string.Empty,
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                await using var fallbackCmd = new MySqlCommand(fallbackSql, connection);
                await fallbackCmd.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        private static async Task EnsureAttendanceColumnsAsync(MySqlConnection connection, CancellationToken cancellationToken)
        {
            var existingCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var checkCmd = new MySqlCommand(
                "SELECT COLUMN_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'attendance';",
                connection))
            await using (var reader = await checkCmd.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    existingCols.Add(reader.GetString(0));
                }
            }

            if (existingCols.Count == 0)
                return;

            var columnsToAdd = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "CheckInVerificationId", "CHAR(36) NULL" },
                { "CheckOutVerificationId", "CHAR(36) NULL" }
            };

            foreach (var (colName, colDef) in columnsToAdd)
            {
                if (!existingCols.Contains(colName))
                {
                    await using var alterCmd = new MySqlCommand(
                        $"ALTER TABLE `attendance` ADD COLUMN `{colName}` {colDef};",
                        connection);
                    await alterCmd.ExecuteNonQueryAsync(cancellationToken);
                }
            }

            var existingIndexes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var idxCheck = new MySqlCommand(
                "SELECT INDEX_NAME FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'attendance';",
                connection))
            await using (var reader = await idxCheck.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    existingIndexes.Add(reader.GetString(0));
                }
            }

            if (!existingIndexes.Contains("IX_attendance_CheckInVerificationId"))
            {
                await using var cmd = new MySqlCommand(
                    "CREATE INDEX `IX_attendance_CheckInVerificationId` ON `attendance` (`CheckInVerificationId`);",
                    connection);
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            if (!existingIndexes.Contains("IX_attendance_CheckOutVerificationId"))
            {
                await using var cmd = new MySqlCommand(
                    "CREATE INDEX `IX_attendance_CheckOutVerificationId` ON `attendance` (`CheckOutVerificationId`);",
                    connection);
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            if (!existingIndexes.Contains("IX_attendance_Employee_Id_Attendance_Date"))
            {
                await using var cmd = new MySqlCommand(
                    "CREATE INDEX `IX_attendance_Employee_Id_Attendance_Date` ON `attendance` (`Employee_Id`, `Attendance_Date`);",
                    connection);
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            if (!existingIndexes.Contains("IX_attendance_Employee_Id_Check_Out_Attendance_Date"))
            {
                await using var cmd = new MySqlCommand(
                    "CREATE INDEX `IX_attendance_Employee_Id_Check_Out_Attendance_Date` ON `attendance` (`Employee_Id`, `Check_Out`, `Attendance_Date`);",
                    connection);
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            var existingLogIndexes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var logIdxCheck = new MySqlCommand(
                "SELECT INDEX_NAME FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'faceverificationlogs';",
                connection))
            await using (var reader = await logIdxCheck.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    existingLogIndexes.Add(reader.GetString(0));
                }
            }

            if (existingLogIndexes.Count > 0 && !existingLogIndexes.Contains("IX_faceverificationlogs_EmployeeId_OrganizationId_VerifiedAt"))
            {
                await using var cmd = new MySqlCommand(
                    "CREATE INDEX `IX_faceverificationlogs_EmployeeId_OrganizationId_VerifiedAt` ON `faceverificationlogs` (`EmployeeId`, `OrganizationId`, `VerifiedAt`);",
                    connection);
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        private static async Task EnsureEmployeeInactiveDateColumnAsync(MySqlConnection connection, CancellationToken cancellationToken)
        {
            await using var checkCmd = new MySqlCommand(
                "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'employees' AND COLUMN_NAME = 'InactiveDate';",
                connection);
            var count = Convert.ToInt32(await checkCmd.ExecuteScalarAsync(cancellationToken));
            if (count == 0)
            {
                await using var alterCmd = new MySqlCommand(
                    "ALTER TABLE `employees` ADD COLUMN `InactiveDate` DATETIME(6) NULL;",
                    connection);
                await alterCmd.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        private static async Task EnsureFaceProfileClearColumnsAsync(MySqlConnection connection, CancellationToken cancellationToken)
        {
            var existingCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var checkCmd = new MySqlCommand(
                "SELECT COLUMN_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'employeefaceprofiles';",
                connection))
            await using (var reader = await checkCmd.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    existingCols.Add(reader.GetString(0));
                }
            }

            if (existingCols.Count == 0)
                return;

            var columnsToAdd = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "ClearedAt", "DATETIME(6) NULL" },
                { "ClearedBy", "VARCHAR(150) NULL" },
                { "ClearReason", "VARCHAR(500) NULL" }
            };

            foreach (var (colName, colDef) in columnsToAdd)
            {
                if (!existingCols.Contains(colName))
                {
                    await using var alterCmd = new MySqlCommand(
                        $"ALTER TABLE `employeefaceprofiles` ADD COLUMN `{colName}` {colDef};",
                        connection);
                    await alterCmd.ExecuteNonQueryAsync(cancellationToken);
                }
            }
        }

        private static async Task<bool> TableExistsAsync(MySqlConnection connection, string tableName, CancellationToken cancellationToken)
        {
            await using var cmd = new MySqlCommand("SHOW TABLES LIKE @tableName;", connection);
            cmd.Parameters.AddWithValue("@tableName", tableName);
            var scalar = await cmd.ExecuteScalarAsync(cancellationToken);
            return scalar != null && scalar != DBNull.Value;
        }

        private static async Task EnsureFaceIdentityModulesAndAdminDefaultsAsync(MySqlConnection connection, CancellationToken cancellationToken)
        {
            if (!await TableExistsAsync(connection, "modules", cancellationToken))
                return;

            // Safely remove deprecated Clear Face / Revoke Face Face-Identity permissions by ModuleId if present,
            // checking table existence first so master and tenant databases both succeed cleanly.
            var deprecatedIds = new List<int>();
            await using (var findDepCmd = new MySqlCommand(
                @"SELECT `ModuleId` FROM `modules`
                  WHERE LOWER(TRIM(`ModuleName`)) IN ('face identity - clear face', 'face identity - revoke face');",
                connection))
            await using (var reader = await findDepCmd.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    deprecatedIds.Add(reader.GetInt32(0));
                }
            }

            if (deprecatedIds.Count > 0)
            {
                var idList = string.Join(",", deprecatedIds);
                foreach (var childTable in new[] { "adminpermissions", "rolepermissions", "userpermissions" })
                {
                    if (await TableExistsAsync(connection, childTable, cancellationToken))
                    {
                        await using var delChildCmd = new MySqlCommand(
                            $"DELETE FROM `{childTable}` WHERE `ModuleId` IN ({idList});",
                            connection);
                        await delChildCmd.ExecuteNonQueryAsync(cancellationToken);
                    }
                }

                await using var delModCmd = new MySqlCommand(
                    $"DELETE FROM `modules` WHERE `ModuleId` IN ({idList});",
                    connection);
                await delModCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            var faceModuleNames = new[]
            {
                "Face Identity",
                "Face Identity - View Registered Faces",
                "Face Identity - Register Face",
                "Face Identity - Re-register Face",
                "Face Identity - View Verification History"
            };

            var moduleIds = new List<int>();
            foreach (var moduleName in faceModuleNames)
            {
                int? existingId = null;
                await using (var findCmd = new MySqlCommand(
                    "SELECT `ModuleId` FROM `modules` WHERE LOWER(TRIM(`ModuleName`)) = LOWER(@name) LIMIT 1;",
                    connection))
                {
                    findCmd.Parameters.AddWithValue("@name", moduleName);
                    var scalar = await findCmd.ExecuteScalarAsync(cancellationToken);
                    if (scalar != null && scalar != DBNull.Value)
                    {
                        existingId = Convert.ToInt32(scalar);
                    }
                }

                if (!existingId.HasValue)
                {
                    await using var nextIdCmd = new MySqlCommand(
                        "SELECT COALESCE(MAX(`ModuleId`), 80) + 1 FROM `modules`;",
                        connection);
                    var nextId = Convert.ToInt32(await nextIdCmd.ExecuteScalarAsync(cancellationToken));

                    await using var insertCmd = new MySqlCommand(
                        "INSERT INTO `modules` (`ModuleId`, `ModuleName`, `Type`) VALUES (@id, @name, 'Admin');",
                        connection);
                    insertCmd.Parameters.AddWithValue("@id", nextId);
                    insertCmd.Parameters.AddWithValue("@name", moduleName);
                    await insertCmd.ExecuteNonQueryAsync(cancellationToken);
                    existingId = nextId;
                }

                moduleIds.Add(existingId.Value);
            }

            // Grant missing Face Identity permissions only to Admins who already have Attendance or Face Identity access,
            // preserving existing Admin permissions and allowing SuperAdmin to customize/revoke anytime.
            if (!await TableExistsAsync(connection, "adminpermissions", cancellationToken))
                return;

            var eligibleAdminIds = new List<int>();
            await using (var adminCmd = new MySqlCommand(
                @"SELECT DISTINCT ap.`AdminId`
                  FROM `adminpermissions` ap
                  INNER JOIN `modules` m ON m.`ModuleId` = ap.`ModuleId`
                  WHERE ap.`CanAccess` = 1
                    AND LOWER(TRIM(m.`ModuleName`)) IN ('attendance', 'face identity');",
                connection))
            await using (var reader = await adminCmd.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    eligibleAdminIds.Add(reader.GetInt32(0));
                }
            }

            foreach (var adminId in eligibleAdminIds)
            {
                foreach (var moduleId in moduleIds)
                {
                    await using var seedCmd = new MySqlCommand(
                        @"INSERT INTO `adminpermissions` (`AdminId`, `ModuleId`, `CanView`, `CanAdd`, `CanEdit`, `CanDelete`, `CanAccess`)
                          SELECT @adminId, @moduleId, 1, 1, 1, 1, 1
                          WHERE NOT EXISTS (
                              SELECT 1 FROM `adminpermissions` WHERE `AdminId` = @adminId AND `ModuleId` = @moduleId
                          );",
                        connection);
                    seedCmd.Parameters.AddWithValue("@adminId", adminId);
                    seedCmd.Parameters.AddWithValue("@moduleId", moduleId);
                    await seedCmd.ExecuteNonQueryAsync(cancellationToken);
                }
            }
        }
    }
}
