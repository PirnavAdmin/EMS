using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagementSystem.Data.Logistics
{
    public class LogisticsOpsDbContext : DbContext
    {
        public LogisticsOpsDbContext(DbContextOptions<LogisticsOpsDbContext> options)
            : base(options)
        {
        }

        public DbSet<LogisticsDriverProfile> DriverProfiles => Set<LogisticsDriverProfile>();
        public DbSet<LogisticsVehicle> Vehicles => Set<LogisticsVehicle>();
        public DbSet<LogisticsCustomer> Customers => Set<LogisticsCustomer>();
        public DbSet<LogisticsLocation> Locations => Set<LogisticsLocation>();
        public DbSet<LogisticsRoute> Routes => Set<LogisticsRoute>();
        public DbSet<LogisticsRouteStop> RouteStops => Set<LogisticsRouteStop>();
        public DbSet<LogisticsRateCard> RateCards => Set<LogisticsRateCard>();
        public DbSet<LogisticsRateCardSlab> RateCardSlabs => Set<LogisticsRateCardSlab>();

        // Batch 2 (Steps 3-6)
        public DbSet<Booking> Bookings => Set<Booking>();
        public DbSet<BookingItem> BookingItems => Set<BookingItem>();
        public DbSet<BulkImportBatch> BulkImportBatches => Set<BulkImportBatch>();
        public DbSet<BulkImportRowError> BulkImportRowErrors => Set<BulkImportRowError>();
        public DbSet<Consignment> Consignments => Set<Consignment>();
        public DbSet<LogisticsLrSequence> LrSequences => Set<LogisticsLrSequence>();
        public DbSet<Trip> Trips => Set<Trip>();
        public DbSet<TripStop> TripStops => Set<TripStop>();
        public DbSet<TripConsignment> TripConsignments => Set<TripConsignment>();
        public DbSet<TripStatusHistory> TripStatusHistories => Set<TripStatusHistory>();
        public DbSet<PreTripInspection> PreTripInspections => Set<PreTripInspection>();

        // Batch 3 (Steps 7-9)
        public DbSet<TripGpsPoint> TripGpsPoints => Set<TripGpsPoint>();
        public DbSet<TripLiveTrackingState> TripLiveTrackingStates => Set<TripLiveTrackingState>();
        public DbSet<Geofence> Geofences => Set<Geofence>();
        public DbSet<GeofenceEvent> GeofenceEvents => Set<GeofenceEvent>();
        public DbSet<ProofOfDelivery> ProofsOfDelivery => Set<ProofOfDelivery>();
        public DbSet<PodItem> PodItems => Set<PodItem>();
        public DbSet<PodMedia> PodMedia => Set<PodMedia>();
        public DbSet<PodOtpChallenge> PodOtpChallenges => Set<PodOtpChallenge>();
        public DbSet<DeliveryException> DeliveryExceptions => Set<DeliveryException>();
        public DbSet<OfflineSyncOperation> OfflineSyncOperations => Set<OfflineSyncOperation>();

        // Batch 4 (Steps 10-12)
        public DbSet<LogisticsWarehouse> Warehouses => Set<LogisticsWarehouse>();
        public DbSet<WarehouseZone> WarehouseZones => Set<WarehouseZone>();
        public DbSet<WarehouseRack> WarehouseRacks => Set<WarehouseRack>();
        public DbSet<WarehouseBin> WarehouseBins => Set<WarehouseBin>();
        public DbSet<LogisticsItemMaster> Items => Set<LogisticsItemMaster>();
        public DbSet<LogisticsDocumentSequence> DocumentSequences => Set<LogisticsDocumentSequence>();
        public DbSet<GoodsReceiptNote> GoodsReceiptNotes => Set<GoodsReceiptNote>();
        public DbSet<GoodsReceiptNoteLine> GoodsReceiptNoteLines => Set<GoodsReceiptNoteLine>();
        public DbSet<StockBalance> StockBalances => Set<StockBalance>();
        public DbSet<StockLedgerEntry> StockLedgerEntries => Set<StockLedgerEntry>();
        public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
        public DbSet<StockAdjustmentLine> StockAdjustmentLines => Set<StockAdjustmentLine>();
        public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
        public DbSet<StockTransferLine> StockTransferLines => Set<StockTransferLine>();
        public DbSet<PickList> PickLists => Set<PickList>();
        public DbSet<PickListLine> PickListLines => Set<PickListLine>();
        public DbSet<PackingRecord> PackingRecords => Set<PackingRecord>();
        public DbSet<PackingRecordLine> PackingRecordLines => Set<PackingRecordLine>();
        public DbSet<OutwardDispatch> OutwardDispatches => Set<OutwardDispatch>();
        public DbSet<OutwardDispatchLine> OutwardDispatchLines => Set<OutwardDispatchLine>();
        public DbSet<StockAuditSession> StockAuditSessions => Set<StockAuditSession>();
        public DbSet<StockAuditLine> StockAuditLines => Set<StockAuditLine>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            ConfigureDriverProfile(modelBuilder);
            ConfigureVehicle(modelBuilder);
            ConfigureCustomer(modelBuilder);
            ConfigureLocation(modelBuilder);
            ConfigureRoute(modelBuilder);
            ConfigureRateCard(modelBuilder);

            ConfigureBookingAndBulkImport(modelBuilder);
            ConfigureConsignmentAndLrSequence(modelBuilder);
            ConfigureTripWorkflow(modelBuilder);
            ConfigureLiveTracking(modelBuilder);
            ConfigurePodAndSync(modelBuilder);
            ConfigureWarehouseAndInbound(modelBuilder);
            ConfigureInventoryControl(modelBuilder);
        }

        private static void ConfigureDriverProfile(ModelBuilder modelBuilder)
        {
            var entity = modelBuilder.Entity<LogisticsDriverProfile>();
            entity.ToTable("logistics_driver_profiles");
            entity.HasKey(e => e.Id);
            entity.HasAlternateKey(e => new { e.OrganizationId, e.Id });

            entity.HasIndex(e => new { e.OrganizationId, e.DriverCode }).IsUnique();
            entity.HasIndex(e => new { e.OrganizationId, e.HrmsEmployeeId }).IsUnique();
            entity.HasIndex(e => new { e.OrganizationId, e.OperationalStatus, e.IsDeleted });
        }

        private static void ConfigureVehicle(ModelBuilder modelBuilder)
        {
            var entity = modelBuilder.Entity<LogisticsVehicle>();
            entity.ToTable("logistics_vehicles");
            entity.HasKey(e => e.Id);
            entity.HasAlternateKey(e => new { e.OrganizationId, e.Id });

            entity.HasIndex(e => new { e.OrganizationId, e.RegistrationNumber }).IsUnique();
            entity.HasIndex(e => new { e.OrganizationId, e.OperationalStatus, e.IsDeleted });
        }

        private static void ConfigureCustomer(ModelBuilder modelBuilder)
        {
            var entity = modelBuilder.Entity<LogisticsCustomer>();
            entity.ToTable("logistics_customers");
            entity.HasKey(e => e.Id);
            entity.HasAlternateKey(e => new { e.OrganizationId, e.Id });

            entity.HasIndex(e => new { e.OrganizationId, e.CustomerCode }).IsUnique();
            entity.HasIndex(e => new { e.OrganizationId, e.IsActive, e.IsDeleted });
        }

        private static void ConfigureLocation(ModelBuilder modelBuilder)
        {
            var entity = modelBuilder.Entity<LogisticsLocation>();
            entity.ToTable("logistics_locations");
            entity.HasKey(e => e.Id);
            entity.HasAlternateKey(e => new { e.OrganizationId, e.Id });

            entity.Property(e => e.Latitude).HasPrecision(9, 6);
            entity.Property(e => e.Longitude).HasPrecision(9, 6);

            entity.HasIndex(e => new { e.OrganizationId, e.LocationCode }).IsUnique();
            entity.HasIndex(e => new { e.OrganizationId, e.LocationType, e.IsDeleted });
        }

        private static void ConfigureRoute(ModelBuilder modelBuilder)
        {
            var route = modelBuilder.Entity<LogisticsRoute>();
            route.ToTable("logistics_routes");
            route.HasKey(e => e.Id);
            route.HasAlternateKey(e => new { e.OrganizationId, e.Id });

            route.Property(e => e.TotalDistanceKm).HasPrecision(10, 2);

            route.HasIndex(e => new { e.OrganizationId, e.RouteCode }).IsUnique();
            route.HasIndex(e => new { e.OrganizationId, e.IsActive, e.IsDeleted });

            route.HasOne(r => r.OriginLocation)
                .WithMany()
                .HasForeignKey(r => new { r.OrganizationId, r.OriginLocationId })
                .HasPrincipalKey(l => new { l.OrganizationId, l.Id })
                .OnDelete(DeleteBehavior.Restrict);

            route.HasOne(r => r.DestinationLocation)
                .WithMany()
                .HasForeignKey(r => new { r.OrganizationId, r.DestinationLocationId })
                .HasPrincipalKey(l => new { l.OrganizationId, l.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var stop = modelBuilder.Entity<LogisticsRouteStop>();
            stop.ToTable("logistics_route_stops");
            stop.HasKey(e => e.Id);
            stop.Ignore(e => e.OrganizationId);

            stop.HasIndex(e => new { e.RouteId, e.StopOrder }).IsUnique();

            stop.HasOne(s => s.Route)
                .WithMany(r => r.Stops)
                .HasForeignKey(s => s.RouteId)
                .HasPrincipalKey(r => r.Id)
                .OnDelete(DeleteBehavior.Restrict);

            stop.HasOne(s => s.Location)
                .WithMany()
                .HasForeignKey(s => s.LocationId)
                .HasPrincipalKey(l => l.Id)
                .OnDelete(DeleteBehavior.Restrict);
        }

        private static void ConfigureRateCard(ModelBuilder modelBuilder)
        {
            var card = modelBuilder.Entity<LogisticsRateCard>();
            card.ToTable("logistics_rate_cards");
            card.HasKey(e => e.Id);
            card.HasAlternateKey(e => new { e.OrganizationId, e.Id });

            card.Property(e => e.MinCharge).HasPrecision(18, 2);

            card.HasIndex(e => new { e.OrganizationId, e.RateCardCode }).IsUnique();
            card.HasIndex(e => new { e.OrganizationId, e.IsActive, e.IsDeleted, e.EffectiveFromUtc });

            card.HasOne(rc => rc.Customer)
                .WithMany()
                .HasForeignKey(rc => new { rc.OrganizationId, rc.CustomerId })
                .HasPrincipalKey(c => new { c.OrganizationId, c.Id })
                .OnDelete(DeleteBehavior.Restrict);

            card.HasOne(rc => rc.Route)
                .WithMany()
                .HasForeignKey(rc => new { rc.OrganizationId, rc.RouteId })
                .HasPrincipalKey(r => new { r.OrganizationId, r.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var slab = modelBuilder.Entity<LogisticsRateCardSlab>();
            slab.ToTable("logistics_rate_slabs");
            slab.HasKey(e => e.Id);

            slab.Property(e => e.MinWeightKg).HasPrecision(12, 3);
            slab.Property(e => e.MaxWeightKg).HasPrecision(12, 3);
            slab.Property(e => e.FlatAmount).HasPrecision(18, 2);

            slab.HasIndex(e => new { e.RateCardId, e.MinWeightKg }).IsUnique();

            slab.HasOne(s => s.RateCard)
                .WithMany(rc => rc.Slabs)
                .HasForeignKey(s => s.RateCardId)
                .HasPrincipalKey(rc => rc.Id)
                .OnDelete(DeleteBehavior.Restrict);
        }

        private static void ConfigureBookingAndBulkImport(ModelBuilder modelBuilder)
        {
            var batch = modelBuilder.Entity<BulkImportBatch>();
            batch.ToTable("logistics_bulk_import_batches");
            batch.HasKey(e => e.Id);
            batch.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            batch.HasIndex(e => new { e.OrganizationId, e.ClientBatchId }).IsUnique();
            batch.HasIndex(e => new { e.OrganizationId, e.Status, e.CreatedAtUtc });

            var rowError = modelBuilder.Entity<BulkImportRowError>();
            rowError.ToTable("logistics_bulk_import_row_errors");
            rowError.HasKey(e => e.Id);
            rowError.HasIndex(e => new { e.OrganizationId, e.BulkImportBatchId, e.RowNumber });
            rowError.HasOne(e => e.BulkImportBatch)
                .WithMany(b => b.RowErrors)
                .HasForeignKey(e => new { e.OrganizationId, e.BulkImportBatchId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var booking = modelBuilder.Entity<Booking>();
            booking.ToTable("logistics_bookings");
            booking.HasKey(e => e.Id);
            booking.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            booking.Property(e => e.TotalWeightKg).HasPrecision(12, 3);
            booking.Property(e => e.TotalVolumeCbm).HasPrecision(12, 3);
            booking.Property(e => e.MatchedMinWeightKgSnapshot).HasPrecision(12, 3);
            booking.Property(e => e.MatchedMaxWeightKgSnapshot).HasPrecision(12, 3);
            booking.Property(e => e.TierFlatAmountSnapshot).HasPrecision(18, 2);
            booking.Property(e => e.MinChargeSnapshot).HasPrecision(18, 2);
            booking.Property(e => e.CalculatedFreightAmount).HasPrecision(18, 2);

            booking.HasIndex(e => new { e.OrganizationId, e.BookingNumber }).IsUnique();
            booking.HasIndex(e => new { e.OrganizationId, e.ExternalReference }).IsUnique();
            booking.HasIndex(e => new { e.OrganizationId, e.Status, e.IsDeleted });

            booking.HasOne(b => b.Customer)
                .WithMany()
                .HasForeignKey(b => new { b.OrganizationId, b.CustomerId })
                .HasPrincipalKey(c => new { c.OrganizationId, c.Id })
                .OnDelete(DeleteBehavior.Restrict);

            booking.HasOne(b => b.Route)
                .WithMany()
                .HasForeignKey(b => new { b.OrganizationId, b.RouteId })
                .HasPrincipalKey(r => new { r.OrganizationId, r.Id })
                .OnDelete(DeleteBehavior.Restrict);

            booking.HasOne(b => b.PickupLocation)
                .WithMany()
                .HasForeignKey(b => new { b.OrganizationId, b.PickupLocationId })
                .HasPrincipalKey(l => new { l.OrganizationId, l.Id })
                .OnDelete(DeleteBehavior.Restrict);

            booking.HasOne(b => b.DeliveryLocation)
                .WithMany()
                .HasForeignKey(b => new { b.OrganizationId, b.DeliveryLocationId })
                .HasPrincipalKey(l => new { l.OrganizationId, l.Id })
                .OnDelete(DeleteBehavior.Restrict);

            booking.HasOne(b => b.RateCard)
                .WithMany()
                .HasForeignKey(b => new { b.OrganizationId, b.RateCardId })
                .HasPrincipalKey(rc => new { rc.OrganizationId, rc.Id })
                .OnDelete(DeleteBehavior.Restrict);

            booking.HasOne(b => b.BulkImportBatch)
                .WithMany()
                .HasForeignKey(b => new { b.OrganizationId, b.BulkImportBatchId })
                .HasPrincipalKey(bi => new { bi.OrganizationId, bi.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var item = modelBuilder.Entity<BookingItem>();
            item.ToTable("logistics_booking_items");
            item.HasKey(e => e.Id);
            item.Property(e => e.WeightKg).HasPrecision(12, 3);
            item.Property(e => e.VolumeCbm).HasPrecision(12, 3);
            item.Property(e => e.DeclaredValue).HasPrecision(18, 2);
            item.HasIndex(e => new { e.OrganizationId, e.BookingId, e.LineNumber }).IsUnique();
            item.HasOne(i => i.Booking)
                .WithMany(b => b.Items)
                .HasForeignKey(i => new { i.OrganizationId, i.BookingId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);
        }

        private static void ConfigureConsignmentAndLrSequence(ModelBuilder modelBuilder)
        {
            var seq = modelBuilder.Entity<LogisticsLrSequence>();
            seq.ToTable("logistics_lr_sequences");
            seq.HasKey(e => e.Id);
            seq.HasIndex(e => new { e.OrganizationId, e.SequenceYear }).IsUnique();

            var consignment = modelBuilder.Entity<Consignment>();
            consignment.ToTable("logistics_consignments");
            consignment.HasKey(e => e.Id);
            consignment.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            consignment.Property(e => e.TotalWeightKg).HasPrecision(12, 3);
            consignment.Property(e => e.FreightAmount).HasPrecision(18, 2);

            consignment.HasIndex(e => new { e.OrganizationId, e.LrNumber }).IsUnique();
            consignment.HasIndex(e => new { e.OrganizationId, e.BookingId }).IsUnique();
            consignment.HasIndex(e => new { e.OrganizationId, e.Status, e.IsDeleted });

            consignment.HasOne(c => c.Booking)
                .WithMany()
                .HasForeignKey(c => new { c.OrganizationId, c.BookingId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);
        }

        private static void ConfigureTripWorkflow(ModelBuilder modelBuilder)
        {
            var trip = modelBuilder.Entity<Trip>();
            trip.ToTable("logistics_trips");
            trip.HasKey(e => e.Id);
            trip.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            trip.Property(e => e.RowVersion).IsConcurrencyToken();
            trip.HasIndex(e => new { e.OrganizationId, e.TripNumber }).IsUnique();
            trip.HasIndex(e => new { e.OrganizationId, e.Status, e.IsDeleted });

            trip.HasOne(t => t.Route)
                .WithMany()
                .HasForeignKey(t => new { t.OrganizationId, t.RouteId })
                .HasPrincipalKey(r => new { r.OrganizationId, r.Id })
                .OnDelete(DeleteBehavior.Restrict);

            trip.HasOne(t => t.Vehicle)
                .WithMany()
                .HasForeignKey(t => new { t.OrganizationId, t.VehicleId })
                .HasPrincipalKey(v => new { v.OrganizationId, v.Id })
                .OnDelete(DeleteBehavior.Restrict);

            trip.HasOne(t => t.DriverProfile)
                .WithMany()
                .HasForeignKey(t => new { t.OrganizationId, t.DriverProfileId })
                .HasPrincipalKey(d => new { d.OrganizationId, d.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var stop = modelBuilder.Entity<TripStop>();
            stop.ToTable("logistics_trip_stops");
            stop.HasKey(e => e.Id);
            stop.Property(e => e.RowVersion).IsConcurrencyToken();
            stop.HasIndex(e => new { e.OrganizationId, e.TripId, e.StopOrder }).IsUnique();
            stop.HasOne(s => s.Trip)
                .WithMany(t => t.Stops)
                .HasForeignKey(s => new { s.OrganizationId, s.TripId })
                .HasPrincipalKey(t => new { t.OrganizationId, t.Id })
                .OnDelete(DeleteBehavior.Restrict);
            stop.HasOne(s => s.Location)
                .WithMany()
                .HasForeignKey(s => new { s.OrganizationId, s.LocationId })
                .HasPrincipalKey(l => new { l.OrganizationId, l.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var tc = modelBuilder.Entity<TripConsignment>();
            tc.ToTable("logistics_trip_consignments");
            tc.HasKey(e => e.Id);
            tc.HasIndex(e => new { e.OrganizationId, e.TripId, e.ConsignmentId }).IsUnique();
            tc.HasOne(x => x.Trip)
                .WithMany(t => t.Consignments)
                .HasForeignKey(x => new { x.OrganizationId, x.TripId })
                .HasPrincipalKey(t => new { t.OrganizationId, t.Id })
                .OnDelete(DeleteBehavior.Restrict);
            tc.HasOne(x => x.Consignment)
                .WithMany()
                .HasForeignKey(x => new { x.OrganizationId, x.ConsignmentId })
                .HasPrincipalKey(c => new { c.OrganizationId, c.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var history = modelBuilder.Entity<TripStatusHistory>();
            history.ToTable("logistics_trip_status_histories");
            history.HasKey(e => e.Id);
            history.HasIndex(e => new { e.OrganizationId, e.TripId, e.ChangedAtUtc });
            history.HasOne(h => h.Trip)
                .WithMany(t => t.StatusHistory)
                .HasForeignKey(h => new { h.OrganizationId, h.TripId })
                .HasPrincipalKey(t => new { t.OrganizationId, t.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var inspection = modelBuilder.Entity<PreTripInspection>();
            inspection.ToTable("logistics_pre_trip_inspections");
            inspection.HasKey(e => e.Id);
            inspection.Property(e => e.OdometerReadingKm).HasPrecision(12, 2);
            inspection.HasIndex(e => new { e.OrganizationId, e.TripId, e.InspectedAtUtc });
            inspection.HasOne(i => i.Trip)
                .WithMany(t => t.PreTripInspections)
                .HasForeignKey(i => new { i.OrganizationId, i.TripId })
                .HasPrincipalKey(t => new { t.OrganizationId, t.Id })
                .OnDelete(DeleteBehavior.Restrict);
            inspection.HasOne(i => i.DriverProfile)
                .WithMany()
                .HasForeignKey(i => new { i.OrganizationId, i.DriverProfileId })
                .HasPrincipalKey(d => new { d.OrganizationId, d.Id })
                .OnDelete(DeleteBehavior.Restrict);
            inspection.HasOne(i => i.Vehicle)
                .WithMany()
                .HasForeignKey(i => new { i.OrganizationId, i.VehicleId })
                .HasPrincipalKey(v => new { v.OrganizationId, v.Id })
                .OnDelete(DeleteBehavior.Restrict);
        }

        private static void ConfigureLiveTracking(ModelBuilder modelBuilder)
        {
            var gps = modelBuilder.Entity<TripGpsPoint>();
            gps.ToTable("logistics_trip_gps_points");
            gps.HasKey(e => e.Id);
            gps.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            gps.Property(e => e.Latitude).HasPrecision(9, 6);
            gps.Property(e => e.Longitude).HasPrecision(9, 6);
            gps.Property(e => e.SpeedKmh).HasPrecision(6, 2);
            gps.Property(e => e.HeadingDegrees).HasPrecision(5, 2);
            gps.Property(e => e.AccuracyMeters).HasPrecision(7, 2);
            gps.HasIndex(e => new { e.OrganizationId, e.ClientOperationId }).IsUnique();
            gps.HasIndex(e => new { e.OrganizationId, e.TripId, e.RecordedAtUtc });
            gps.HasOne(g => g.Trip)
                .WithMany()
                .HasForeignKey(g => new { g.OrganizationId, g.TripId })
                .HasPrincipalKey(t => new { t.OrganizationId, t.Id })
                .OnDelete(DeleteBehavior.Restrict);
            gps.HasOne(g => g.DriverProfile)
                .WithMany()
                .HasForeignKey(g => new { g.OrganizationId, g.DriverProfileId })
                .HasPrincipalKey(d => new { d.OrganizationId, d.Id })
                .OnDelete(DeleteBehavior.Restrict);
            gps.HasOne(g => g.Vehicle)
                .WithMany()
                .HasForeignKey(g => new { g.OrganizationId, g.VehicleId })
                .HasPrincipalKey(v => new { v.OrganizationId, v.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var state = modelBuilder.Entity<TripLiveTrackingState>();
            state.ToTable("logistics_trip_tracking_states");
            state.HasKey(e => e.Id);
            state.Property(e => e.LatestLatitude).HasPrecision(9, 6);
            state.Property(e => e.LatestLongitude).HasPrecision(9, 6);
            state.Property(e => e.LatestSpeedKmh).HasPrecision(6, 2);
            state.Property(e => e.RowVersion).IsConcurrencyToken();
            state.HasIndex(e => new { e.OrganizationId, e.TripId }).IsUnique();
            state.HasIndex(e => new { e.OrganizationId, e.TrackingStatus, e.LatestRecordedAtUtc });
            state.HasOne(s => s.Trip)
                .WithMany()
                .HasForeignKey(s => new { s.OrganizationId, s.TripId })
                .HasPrincipalKey(t => new { t.OrganizationId, t.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var gf = modelBuilder.Entity<Geofence>();
            gf.ToTable("logistics_geofences");
            gf.HasKey(e => e.Id);
            gf.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            gf.Property(e => e.CenterLatitude).HasPrecision(9, 6);
            gf.Property(e => e.CenterLongitude).HasPrecision(9, 6);
            gf.Property(e => e.RadiusMeters).HasPrecision(10, 2);
            gf.HasIndex(e => new { e.OrganizationId, e.IsActive, e.IsDeleted });
            gf.HasOne(g => g.Location)
                .WithMany()
                .HasForeignKey(g => new { g.OrganizationId, g.LocationId })
                .HasPrincipalKey(l => new { l.OrganizationId, l.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var gfe = modelBuilder.Entity<GeofenceEvent>();
            gfe.ToTable("logistics_geofence_events");
            gfe.HasKey(e => e.Id);
            gfe.Property(e => e.DistanceMeters).HasPrecision(10, 2);
            gfe.HasIndex(e => new { e.OrganizationId, e.TripId, e.GeofenceId, e.GpsPointId, e.EventType }).IsUnique();
            gfe.HasIndex(e => new { e.OrganizationId, e.TripId, e.OccurredAtUtc });
            gfe.HasOne(e => e.Trip)
                .WithMany()
                .HasForeignKey(e => new { e.OrganizationId, e.TripId })
                .HasPrincipalKey(t => new { t.OrganizationId, t.Id })
                .OnDelete(DeleteBehavior.Restrict);
            gfe.HasOne(e => e.Geofence)
                .WithMany()
                .HasForeignKey(e => new { e.OrganizationId, e.GeofenceId })
                .HasPrincipalKey(g => new { g.OrganizationId, g.Id })
                .OnDelete(DeleteBehavior.Restrict);
            gfe.HasOne(e => e.GpsPoint)
                .WithMany()
                .HasForeignKey(e => new { e.OrganizationId, e.GpsPointId })
                .HasPrincipalKey(p => new { p.OrganizationId, p.Id })
                .OnDelete(DeleteBehavior.Restrict);
        }

        private static void ConfigurePodAndSync(ModelBuilder modelBuilder)
        {
            var otp = modelBuilder.Entity<PodOtpChallenge>();
            otp.ToTable("logistics_pod_otp_challenges");
            otp.HasKey(e => e.Id);
            otp.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            otp.HasIndex(e => new { e.OrganizationId, e.ConsignmentId, e.Status });
            otp.HasOne(o => o.Trip)
                .WithMany()
                .HasForeignKey(o => new { o.OrganizationId, o.TripId })
                .HasPrincipalKey(t => new { t.OrganizationId, t.Id })
                .OnDelete(DeleteBehavior.Restrict);
            otp.HasOne(o => o.Consignment)
                .WithMany()
                .HasForeignKey(o => new { o.OrganizationId, o.ConsignmentId })
                .HasPrincipalKey(c => new { c.OrganizationId, c.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var pod = modelBuilder.Entity<ProofOfDelivery>();
            pod.ToTable("logistics_proofs_of_delivery");
            pod.HasKey(e => e.Id);
            pod.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            pod.Property(e => e.DeliveredLatitude).HasPrecision(9, 6);
            pod.Property(e => e.DeliveredLongitude).HasPrecision(9, 6);
            pod.Property(e => e.RowVersion).IsConcurrencyToken();
            pod.HasIndex(e => new { e.OrganizationId, e.ClientOperationId }).IsUnique();
            pod.HasIndex(e => new { e.OrganizationId, e.ConsignmentId }).IsUnique();
            pod.HasOne(p => p.Trip)
                .WithMany()
                .HasForeignKey(p => new { p.OrganizationId, p.TripId })
                .HasPrincipalKey(t => new { t.OrganizationId, t.Id })
                .OnDelete(DeleteBehavior.Restrict);
            pod.HasOne(p => p.Consignment)
                .WithMany()
                .HasForeignKey(p => new { p.OrganizationId, p.ConsignmentId })
                .HasPrincipalKey(c => new { c.OrganizationId, c.Id })
                .OnDelete(DeleteBehavior.Restrict);
            pod.HasOne(p => p.TripStop)
                .WithMany()
                .HasForeignKey(p => new { p.OrganizationId, p.TripStopId })
                .HasPrincipalKey(s => new { s.OrganizationId, s.Id })
                .OnDelete(DeleteBehavior.Restrict);
            pod.HasOne(p => p.RecordedByDriverProfile)
                .WithMany()
                .HasForeignKey(p => new { p.OrganizationId, p.RecordedByDriverProfileId })
                .HasPrincipalKey(d => new { d.OrganizationId, d.Id })
                .OnDelete(DeleteBehavior.Restrict);
            pod.HasOne(p => p.PodOtpChallenge)
                .WithMany()
                .HasForeignKey(p => new { p.OrganizationId, p.PodOtpChallengeId })
                .HasPrincipalKey(o => new { o.OrganizationId, o.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var podItem = modelBuilder.Entity<PodItem>();
            podItem.ToTable("logistics_pod_items");
            podItem.HasKey(e => e.Id);
            podItem.Property(e => e.ExpectedQuantity).HasPrecision(12, 3);
            podItem.Property(e => e.DeliveredQuantity).HasPrecision(12, 3);
            podItem.Property(e => e.ShortQuantity).HasPrecision(12, 3);
            podItem.Property(e => e.DamagedQuantity).HasPrecision(12, 3);
            podItem.Property(e => e.MissingQuantity).HasPrecision(12, 3);
            podItem.HasOne(i => i.ProofOfDelivery)
                .WithMany(p => p.Items)
                .HasForeignKey(i => new { i.OrganizationId, i.ProofOfDeliveryId })
                .HasPrincipalKey(p => new { p.OrganizationId, p.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var podMedia = modelBuilder.Entity<PodMedia>();
            podMedia.ToTable("logistics_pod_media");
            podMedia.HasKey(e => e.Id);
            podMedia.HasIndex(e => new { e.OrganizationId, e.ProofOfDeliveryId });
            podMedia.HasOne(m => m.ProofOfDelivery)
                .WithMany(p => p.Media)
                .HasForeignKey(m => new { m.OrganizationId, m.ProofOfDeliveryId })
                .HasPrincipalKey(p => new { p.OrganizationId, p.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var ex = modelBuilder.Entity<DeliveryException>();
            ex.ToTable("logistics_delivery_exceptions");
            ex.HasKey(e => e.Id);
            ex.Property(e => e.RowVersion).IsConcurrencyToken();
            ex.HasIndex(e => new { e.OrganizationId, e.ClientOperationId }).IsUnique();
            ex.HasIndex(e => new { e.OrganizationId, e.TripId, e.ConsignmentId });
            ex.HasOne(e => e.Trip)
                .WithMany()
                .HasForeignKey(e => new { e.OrganizationId, e.TripId })
                .HasPrincipalKey(t => new { t.OrganizationId, t.Id })
                .OnDelete(DeleteBehavior.Restrict);
            ex.HasOne(e => e.Consignment)
                .WithMany()
                .HasForeignKey(e => new { e.OrganizationId, e.ConsignmentId })
                .HasPrincipalKey(c => new { c.OrganizationId, c.Id })
                .OnDelete(DeleteBehavior.Restrict);
            ex.HasOne(e => e.ProofOfDelivery)
                .WithMany()
                .HasForeignKey(e => new { e.OrganizationId, e.ProofOfDeliveryId })
                .HasPrincipalKey(p => new { p.OrganizationId, p.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var sync = modelBuilder.Entity<OfflineSyncOperation>();
            sync.ToTable("logistics_offline_sync_operations");
            sync.HasKey(e => e.Id);
            sync.HasIndex(e => new { e.OrganizationId, e.ClientOperationId }).IsUnique();
            sync.HasIndex(e => new { e.OrganizationId, e.DriverProfileId, e.ProcessedAtUtc });
            sync.HasOne(s => s.DriverProfile)
                .WithMany()
                .HasForeignKey(s => new { s.OrganizationId, s.DriverProfileId })
                .HasPrincipalKey(d => new { d.OrganizationId, d.Id })
                .OnDelete(DeleteBehavior.Restrict);
        }

        private static void ConfigureWarehouseAndInbound(ModelBuilder modelBuilder)
        {
            var wh = modelBuilder.Entity<LogisticsWarehouse>();
            wh.ToTable("logistics_warehouses");
            wh.HasKey(e => e.Id);
            wh.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            wh.Property(e => e.RowVersion).IsConcurrencyToken();
            wh.HasIndex(e => new { e.OrganizationId, e.WarehouseCode }).IsUnique();
            wh.HasOne(w => w.Location)
                .WithMany()
                .HasForeignKey(w => new { w.OrganizationId, w.LocationId })
                .HasPrincipalKey(l => new { l.OrganizationId, l.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var zone = modelBuilder.Entity<WarehouseZone>();
            zone.ToTable("logistics_warehouse_zones");
            zone.HasKey(e => e.Id);
            zone.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            zone.HasIndex(e => new { e.OrganizationId, e.WarehouseId, e.ZoneCode }).IsUnique();
            zone.HasOne(z => z.Warehouse)
                .WithMany(w => w.Zones)
                .HasForeignKey(z => new { z.OrganizationId, z.WarehouseId })
                .HasPrincipalKey(w => new { w.OrganizationId, w.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var rack = modelBuilder.Entity<WarehouseRack>();
            rack.ToTable("logistics_warehouse_racks");
            rack.HasKey(e => e.Id);
            rack.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            rack.HasIndex(e => new { e.OrganizationId, e.ZoneId, e.RackCode }).IsUnique();
            rack.HasOne(r => r.Zone)
                .WithMany(z => z.Racks)
                .HasForeignKey(r => new { r.OrganizationId, r.ZoneId })
                .HasPrincipalKey(z => new { z.OrganizationId, z.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var bin = modelBuilder.Entity<WarehouseBin>();
            bin.ToTable("logistics_warehouse_bins");
            bin.HasKey(e => e.Id);
            bin.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            bin.HasIndex(e => new { e.OrganizationId, e.WarehouseId, e.BinCode }).IsUnique();
            bin.HasOne(b => b.Warehouse)
                .WithMany()
                .HasForeignKey(b => new { b.OrganizationId, b.WarehouseId })
                .HasPrincipalKey(w => new { w.OrganizationId, w.Id })
                .OnDelete(DeleteBehavior.Restrict);
            bin.HasOne(b => b.Rack)
                .WithMany(r => r.Bins)
                .HasForeignKey(b => new { b.OrganizationId, b.RackId })
                .HasPrincipalKey(r => new { r.OrganizationId, r.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var item = modelBuilder.Entity<LogisticsItemMaster>();
            item.ToTable("logistics_items");
            item.HasKey(e => e.Id);
            item.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            item.HasIndex(e => new { e.OrganizationId, e.ItemCode }).IsUnique();

            var seq = modelBuilder.Entity<LogisticsDocumentSequence>();
            seq.ToTable("logistics_document_sequences");
            seq.HasKey(e => e.Id);
            seq.HasIndex(e => new { e.OrganizationId, e.DocumentType, e.SequenceYear }).IsUnique();

            var grn = modelBuilder.Entity<GoodsReceiptNote>();
            grn.ToTable("logistics_grns");
            grn.HasKey(e => e.Id);
            grn.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            grn.Property(e => e.RowVersion).IsConcurrencyToken();
            grn.HasIndex(e => new { e.OrganizationId, e.GrnNumber }).IsUnique();
            grn.HasIndex(e => new { e.OrganizationId, e.ClientOperationId }).IsUnique();
            grn.HasOne(g => g.Warehouse)
                .WithMany()
                .HasForeignKey(g => new { g.OrganizationId, g.WarehouseId })
                .HasPrincipalKey(w => new { w.OrganizationId, w.Id })
                .OnDelete(DeleteBehavior.Restrict);
            grn.HasOne(g => g.Booking)
                .WithMany()
                .HasForeignKey(g => new { g.OrganizationId, g.BookingId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);
            grn.HasOne(g => g.Consignment)
                .WithMany()
                .HasForeignKey(g => new { g.OrganizationId, g.ConsignmentId })
                .HasPrincipalKey(c => new { c.OrganizationId, c.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var grnLine = modelBuilder.Entity<GoodsReceiptNoteLine>();
            grnLine.ToTable("logistics_grn_lines");
            grnLine.HasKey(e => e.Id);
            grnLine.Property(e => e.ReceivedQuantity).HasPrecision(14, 3);
            grnLine.Property(e => e.AcceptedQuantity).HasPrecision(14, 3);
            grnLine.Property(e => e.DamagedQuantity).HasPrecision(14, 3);
            grnLine.Property(e => e.RejectedQuantity).HasPrecision(14, 3);
            grnLine.HasOne(l => l.Grn)
                .WithMany(g => g.Lines)
                .HasForeignKey(l => new { l.OrganizationId, l.GrnId })
                .HasPrincipalKey(g => new { g.OrganizationId, g.Id })
                .OnDelete(DeleteBehavior.Restrict);
            grnLine.HasOne(l => l.Item)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.ItemId })
                .HasPrincipalKey(i => new { i.OrganizationId, i.Id })
                .OnDelete(DeleteBehavior.Restrict);
            grnLine.HasOne(l => l.Bin)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.BinId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var bal = modelBuilder.Entity<StockBalance>();
            bal.ToTable("logistics_stock_balances");
            bal.HasKey(e => e.Id);
            bal.Property(e => e.AvailableQuantity).HasPrecision(14, 3);
            bal.Property(e => e.ReservedQuantity).HasPrecision(14, 3);
            bal.Property(e => e.InTransitQuantity).HasPrecision(14, 3);
            bal.Property(e => e.RowVersion).IsConcurrencyToken();
            bal.HasIndex(e => new { e.OrganizationId, e.WarehouseId, e.BinId, e.ItemId }).IsUnique();
            bal.HasOne(b => b.Warehouse)
                .WithMany()
                .HasForeignKey(b => new { b.OrganizationId, b.WarehouseId })
                .HasPrincipalKey(w => new { w.OrganizationId, w.Id })
                .OnDelete(DeleteBehavior.Restrict);
            bal.HasOne(b => b.Bin)
                .WithMany()
                .HasForeignKey(b => new { b.OrganizationId, b.BinId })
                .HasPrincipalKey(x => new { x.OrganizationId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            bal.HasOne(b => b.Item)
                .WithMany()
                .HasForeignKey(b => new { b.OrganizationId, b.ItemId })
                .HasPrincipalKey(i => new { i.OrganizationId, i.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var led = modelBuilder.Entity<StockLedgerEntry>();
            led.ToTable("logistics_stock_ledger");
            led.HasKey(e => e.Id);
            led.Property(e => e.QuantityDelta).HasPrecision(14, 3);
            led.Property(e => e.ReservedDelta).HasPrecision(14, 3);
            led.Property(e => e.InTransitDelta).HasPrecision(14, 3);
            led.Property(e => e.BalanceAfterAvailable).HasPrecision(14, 3);
            led.HasIndex(e => new { e.OrganizationId, e.WarehouseId, e.ItemId, e.CreatedAtUtc });
            led.HasOne(l => l.Warehouse)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.WarehouseId })
                .HasPrincipalKey(w => new { w.OrganizationId, w.Id })
                .OnDelete(DeleteBehavior.Restrict);
            led.HasOne(l => l.Bin)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.BinId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);
            led.HasOne(l => l.Item)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.ItemId })
                .HasPrincipalKey(i => new { i.OrganizationId, i.Id })
                .OnDelete(DeleteBehavior.Restrict);
        }

        private static void ConfigureInventoryControl(ModelBuilder modelBuilder)
        {
            var adj = modelBuilder.Entity<StockAdjustment>();
            adj.ToTable("logistics_stock_adjustments");
            adj.HasKey(e => e.Id);
            adj.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            adj.Property(e => e.RowVersion).IsConcurrencyToken();
            adj.HasIndex(e => new { e.OrganizationId, e.AdjustmentNumber }).IsUnique();
            adj.HasIndex(e => new { e.OrganizationId, e.ClientOperationId }).IsUnique();
            adj.HasOne(a => a.Warehouse)
                .WithMany()
                .HasForeignKey(a => new { a.OrganizationId, a.WarehouseId })
                .HasPrincipalKey(w => new { w.OrganizationId, w.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var adjLine = modelBuilder.Entity<StockAdjustmentLine>();
            adjLine.ToTable("logistics_stock_adjustment_lines");
            adjLine.HasKey(e => e.Id);
            adjLine.Property(e => e.QuantityDelta).HasPrecision(14, 3);
            adjLine.HasOne(l => l.Adjustment)
                .WithMany(a => a.Lines)
                .HasForeignKey(l => new { l.OrganizationId, l.AdjustmentId })
                .HasPrincipalKey(a => new { a.OrganizationId, a.Id })
                .OnDelete(DeleteBehavior.Restrict);
            adjLine.HasOne(l => l.Item)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.ItemId })
                .HasPrincipalKey(i => new { i.OrganizationId, i.Id })
                .OnDelete(DeleteBehavior.Restrict);
            adjLine.HasOne(l => l.Bin)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.BinId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var trf = modelBuilder.Entity<StockTransfer>();
            trf.ToTable("logistics_stock_transfers");
            trf.HasKey(e => e.Id);
            trf.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            trf.Property(e => e.RowVersion).IsConcurrencyToken();
            trf.HasIndex(e => new { e.OrganizationId, e.TransferNumber }).IsUnique();
            trf.HasIndex(e => new { e.OrganizationId, e.ClientOperationId }).IsUnique();
            trf.HasOne(t => t.SourceWarehouse)
                .WithMany()
                .HasForeignKey(t => new { t.OrganizationId, t.SourceWarehouseId })
                .HasPrincipalKey(w => new { w.OrganizationId, w.Id })
                .OnDelete(DeleteBehavior.Restrict);
            trf.HasOne(t => t.DestinationWarehouse)
                .WithMany()
                .HasForeignKey(t => new { t.OrganizationId, t.DestinationWarehouseId })
                .HasPrincipalKey(w => new { w.OrganizationId, w.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var trfLine = modelBuilder.Entity<StockTransferLine>();
            trfLine.ToTable("logistics_stock_transfer_lines");
            trfLine.HasKey(e => e.Id);
            trfLine.Property(e => e.Quantity).HasPrecision(14, 3);
            trfLine.HasOne(l => l.Transfer)
                .WithMany(t => t.Lines)
                .HasForeignKey(l => new { l.OrganizationId, l.TransferId })
                .HasPrincipalKey(t => new { t.OrganizationId, t.Id })
                .OnDelete(DeleteBehavior.Restrict);
            trfLine.HasOne(l => l.Item)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.ItemId })
                .HasPrincipalKey(i => new { i.OrganizationId, i.Id })
                .OnDelete(DeleteBehavior.Restrict);
            trfLine.HasOne(l => l.SourceBin)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.SourceBinId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);
            trfLine.HasOne(l => l.DestinationBin)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.DestinationBinId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var pick = modelBuilder.Entity<PickList>();
            pick.ToTable("logistics_pick_lists");
            pick.HasKey(e => e.Id);
            pick.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            pick.Property(e => e.RowVersion).IsConcurrencyToken();
            pick.HasIndex(e => new { e.OrganizationId, e.PickListNumber }).IsUnique();
            pick.HasIndex(e => new { e.OrganizationId, e.ClientOperationId }).IsUnique();
            pick.HasOne(p => p.Warehouse)
                .WithMany()
                .HasForeignKey(p => new { p.OrganizationId, p.WarehouseId })
                .HasPrincipalKey(w => new { w.OrganizationId, w.Id })
                .OnDelete(DeleteBehavior.Restrict);
            pick.HasOne(p => p.Booking)
                .WithMany()
                .HasForeignKey(p => new { p.OrganizationId, p.BookingId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);
            pick.HasOne(p => p.Consignment)
                .WithMany()
                .HasForeignKey(p => new { p.OrganizationId, p.ConsignmentId })
                .HasPrincipalKey(c => new { c.OrganizationId, c.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var pickLine = modelBuilder.Entity<PickListLine>();
            pickLine.ToTable("logistics_pick_list_lines");
            pickLine.HasKey(e => e.Id);
            pickLine.Property(e => e.RequestedQuantity).HasPrecision(14, 3);
            pickLine.Property(e => e.PickedQuantity).HasPrecision(14, 3);
            pickLine.Property(e => e.ShortQuantity).HasPrecision(14, 3);
            pickLine.HasOne(l => l.PickList)
                .WithMany(p => p.Lines)
                .HasForeignKey(l => new { l.OrganizationId, l.PickListId })
                .HasPrincipalKey(p => new { p.OrganizationId, p.Id })
                .OnDelete(DeleteBehavior.Restrict);
            pickLine.HasOne(l => l.Item)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.ItemId })
                .HasPrincipalKey(i => new { i.OrganizationId, i.Id })
                .OnDelete(DeleteBehavior.Restrict);
            pickLine.HasOne(l => l.Bin)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.BinId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var pack = modelBuilder.Entity<PackingRecord>();
            pack.ToTable("logistics_packing_records");
            pack.HasKey(e => e.Id);
            pack.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            pack.Property(e => e.RowVersion).IsConcurrencyToken();
            pack.HasIndex(e => new { e.OrganizationId, e.PackingNumber }).IsUnique();
            pack.HasIndex(e => new { e.OrganizationId, e.PickListId }).IsUnique();
            pack.HasIndex(e => new { e.OrganizationId, e.ClientOperationId }).IsUnique();
            pack.HasOne(p => p.Warehouse)
                .WithMany()
                .HasForeignKey(p => new { p.OrganizationId, p.WarehouseId })
                .HasPrincipalKey(w => new { w.OrganizationId, w.Id })
                .OnDelete(DeleteBehavior.Restrict);
            pack.HasOne(p => p.PickList)
                .WithMany()
                .HasForeignKey(p => new { p.OrganizationId, p.PickListId })
                .HasPrincipalKey(x => new { x.OrganizationId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var packLine = modelBuilder.Entity<PackingRecordLine>();
            packLine.ToTable("logistics_packing_lines");
            packLine.HasKey(e => e.Id);
            packLine.Property(e => e.PackedQuantity).HasPrecision(14, 3);
            packLine.HasOne(l => l.PackingRecord)
                .WithMany(p => p.Lines)
                .HasForeignKey(l => new { l.OrganizationId, l.PackingRecordId })
                .HasPrincipalKey(p => new { p.OrganizationId, p.Id })
                .OnDelete(DeleteBehavior.Restrict);
            packLine.HasOne(l => l.Item)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.ItemId })
                .HasPrincipalKey(i => new { i.OrganizationId, i.Id })
                .OnDelete(DeleteBehavior.Restrict);
            packLine.HasOne(l => l.Bin)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.BinId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var outw = modelBuilder.Entity<OutwardDispatch>();
            outw.ToTable("logistics_outwards");
            outw.HasKey(e => e.Id);
            outw.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            outw.Property(e => e.RowVersion).IsConcurrencyToken();
            outw.HasIndex(e => new { e.OrganizationId, e.OutwardNumber }).IsUnique();
            outw.HasIndex(e => new { e.OrganizationId, e.GatePassNumber }).IsUnique();
            outw.HasIndex(e => new { e.OrganizationId, e.PackingRecordId }).IsUnique();
            outw.HasIndex(e => new { e.OrganizationId, e.ClientOperationId }).IsUnique();
            outw.HasOne(o => o.Warehouse)
                .WithMany()
                .HasForeignKey(o => new { o.OrganizationId, o.WarehouseId })
                .HasPrincipalKey(w => new { w.OrganizationId, w.Id })
                .OnDelete(DeleteBehavior.Restrict);
            outw.HasOne(o => o.PackingRecord)
                .WithMany()
                .HasForeignKey(o => new { o.OrganizationId, o.PackingRecordId })
                .HasPrincipalKey(p => new { p.OrganizationId, p.Id })
                .OnDelete(DeleteBehavior.Restrict);
            outw.HasOne(o => o.Booking)
                .WithMany()
                .HasForeignKey(o => new { o.OrganizationId, o.BookingId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);
            outw.HasOne(o => o.Consignment)
                .WithMany()
                .HasForeignKey(o => new { o.OrganizationId, o.ConsignmentId })
                .HasPrincipalKey(c => new { c.OrganizationId, c.Id })
                .OnDelete(DeleteBehavior.Restrict);
            outw.HasOne(o => o.Trip)
                .WithMany()
                .HasForeignKey(o => new { o.OrganizationId, o.TripId })
                .HasPrincipalKey(t => new { t.OrganizationId, t.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var outwLine = modelBuilder.Entity<OutwardDispatchLine>();
            outwLine.ToTable("logistics_outward_lines");
            outwLine.HasKey(e => e.Id);
            outwLine.Property(e => e.DispatchedQuantity).HasPrecision(14, 3);
            outwLine.HasOne(l => l.OutwardDispatch)
                .WithMany(o => o.Lines)
                .HasForeignKey(l => new { l.OrganizationId, l.OutwardDispatchId })
                .HasPrincipalKey(o => new { o.OrganizationId, o.Id })
                .OnDelete(DeleteBehavior.Restrict);
            outwLine.HasOne(l => l.Item)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.ItemId })
                .HasPrincipalKey(i => new { i.OrganizationId, i.Id })
                .OnDelete(DeleteBehavior.Restrict);
            outwLine.HasOne(l => l.Bin)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.BinId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var audit = modelBuilder.Entity<StockAuditSession>();
            audit.ToTable("logistics_stock_audits");
            audit.HasKey(e => e.Id);
            audit.HasAlternateKey(e => new { e.OrganizationId, e.Id });
            audit.Property(e => e.RowVersion).IsConcurrencyToken();
            audit.HasIndex(e => new { e.OrganizationId, e.AuditNumber }).IsUnique();
            audit.HasIndex(e => new { e.OrganizationId, e.ClientOperationId }).IsUnique();
            audit.HasOne(a => a.Warehouse)
                .WithMany()
                .HasForeignKey(a => new { a.OrganizationId, a.WarehouseId })
                .HasPrincipalKey(w => new { w.OrganizationId, w.Id })
                .OnDelete(DeleteBehavior.Restrict);

            var auditLine = modelBuilder.Entity<StockAuditLine>();
            auditLine.ToTable("logistics_stock_audit_lines");
            auditLine.HasKey(e => e.Id);
            auditLine.Property(e => e.SystemQuantity).HasPrecision(14, 3);
            auditLine.Property(e => e.CountedQuantity).HasPrecision(14, 3);
            auditLine.Property(e => e.VarianceQuantity).HasPrecision(14, 3);
            auditLine.HasOne(l => l.AuditSession)
                .WithMany(a => a.Lines)
                .HasForeignKey(l => new { l.OrganizationId, l.AuditSessionId })
                .HasPrincipalKey(a => new { a.OrganizationId, a.Id })
                .OnDelete(DeleteBehavior.Restrict);
            auditLine.HasOne(l => l.Item)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.ItemId })
                .HasPrincipalKey(i => new { i.OrganizationId, i.Id })
                .OnDelete(DeleteBehavior.Restrict);
            auditLine.HasOne(l => l.Bin)
                .WithMany()
                .HasForeignKey(l => new { l.OrganizationId, l.BinId })
                .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
