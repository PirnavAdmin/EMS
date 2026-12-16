using System;
using System.IO;
using System.Threading.Tasks;
using EmployeeManagementSystem.Data.Logistics;
using EmployeeManagementSystem.Interfaces.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MySqlConnector;

namespace EmployeeManagementSystem.Tests.Logistics
{
    internal static class MySqlIntegrationFixture
    {
        public const string ApprovedTestDatabase = "ems_logistics_test";

        public static string BuildVerifiedTestConnectionString()
        {
            var envConn = Environment.GetEnvironmentVariable("EMS_LOGISTICS_TEST_CONN");
            string rawConn;

            if (!string.IsNullOrWhiteSpace(envConn))
            {
                rawConn = envConn;
            }
            else
            {
                var appSettingsPath = Path.GetFullPath(
                    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Backend", "appsettings.json"));
                if (!File.Exists(appSettingsPath))
                {
                    throw new FileNotFoundException("Could not locate Backend/appsettings.json for test connection template.", appSettingsPath);
                }

                var config = new ConfigurationBuilder()
                    .AddJsonFile(appSettingsPath, optional: false)
                    .Build();

                rawConn = config.GetConnectionString("MasterConnection")
                    ?? throw new InvalidOperationException("MasterConnection is not configured.");
            }

            var builder = new MySqlConnectionStringBuilder(rawConn)
            {
                Database = ApprovedTestDatabase
            };

            if (!string.Equals(builder.Database, ApprovedTestDatabase, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Safety abort: target database '{builder.Database}' is not '{ApprovedTestDatabase}'.");
            }

            return builder.ConnectionString;
        }

        public static async Task<LogisticsOpsDbContext> CreateVerifiedDbContextAsync(int organizationId = 9001, string orgCode = "TEST9001")
        {
            var connStr = BuildVerifiedTestConnectionString();
            var factory = new LogisticsOpsDbContextFactory();
            var db = factory.CreateDbContext(new LogisticsTenantContext(
                organizationId,
                orgCode,
                ApprovedTestDatabase,
                connStr));

            await db.Database.OpenConnectionAsync();
            try
            {
                using var cmd = db.Database.GetDbConnection().CreateCommand();
                cmd.CommandText = "SELECT DATABASE();";
                var actualDb = (await cmd.ExecuteScalarAsync())?.ToString();
                if (!string.Equals(actualDb, ApprovedTestDatabase, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Safety abort: connected to '{actualDb}' instead of '{ApprovedTestDatabase}'.");
                }
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }

            return db;
        }

        public static async Task CleanupOrganizationDataAsync(LogisticsOpsDbContext db, int organizationId)
        {
            // Delete only synthetic records for the specified test OrganizationId in reverse FK order
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_stock_audit_lines WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_stock_audits WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_outward_lines WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_outwards WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_packing_lines WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_packing_records WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_pick_list_lines WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_pick_lists WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_stock_transfer_lines WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_stock_transfers WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_stock_adjustment_lines WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_stock_adjustments WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_stock_ledger WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_stock_balances WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_grn_lines WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_grns WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_document_sequences WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_items WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_warehouse_bins WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_warehouse_racks WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_warehouse_zones WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_warehouses WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_offline_sync_operations WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_delivery_exceptions WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_pod_media WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_pod_items WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_proofs_of_delivery WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_pod_otp_challenges WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_geofence_events WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_geofences WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_trip_tracking_states WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_trip_gps_points WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_pre_trip_inspections WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_trip_status_histories WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_trip_consignments WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_trip_stops WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_trips WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_consignments WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_lr_sequences WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_booking_items WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_bookings WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_bulk_import_row_errors WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_bulk_import_batches WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_rate_card_slabs WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_rate_cards WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_route_stops WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_routes WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_locations WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_customers WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_vehicles WHERE OrganizationId = {organizationId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM logistics_driver_profiles WHERE OrganizationId = {organizationId}");
        }
    }
}
