using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EmployeeManagementSystem.Data.Logistics
{
    public class TransporterConfiguration : IEntityTypeConfiguration<Transporter>
    {
        public void Configure(EntityTypeBuilder<Transporter> builder)
        {
            builder.ToTable("logistics_transporters");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.TransporterCode });
            builder.HasIndex(x => new { x.OrganizationId, x.IsDeleted, x.IsActive });
        }
    }

    public class LogisticsBookingConfiguration : IEntityTypeConfiguration<LogisticsBooking>
    {
        public void Configure(EntityTypeBuilder<LogisticsBooking> builder)
        {
            builder.ToTable("logistics_bookings");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.WeightKg).HasPrecision(12, 2);
            builder.Property(x => x.VolumeCbm).HasPrecision(12, 2);
            builder.Property(x => x.QuotedAmount).HasPrecision(14, 2);
            builder.Property(x => x.AgreedFreightAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.BookingNumber });
            builder.HasIndex(x => new { x.OrganizationId, x.BookingDate, x.BookingStatus });
            builder.HasIndex(x => new { x.OrganizationId, x.CustomerId });
            builder.HasIndex(x => new { x.OrganizationId, x.BranchId });
            builder.HasOne(x => x.Customer)
                .WithMany()
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class LogisticsTripConfiguration : IEntityTypeConfiguration<LogisticsTrip>
    {
        public void Configure(EntityTypeBuilder<LogisticsTrip> builder)
        {
            builder.ToTable("logistics_trips");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.PlannedDistanceKm).HasPrecision(12, 2);
            builder.Property(x => x.ActualDistanceKm).HasPrecision(12, 2);
            builder.Property(x => x.StartOdometerKm).HasPrecision(14, 2);
            builder.Property(x => x.EndOdometerKm).HasPrecision(14, 2);
            builder.Property(x => x.TransporterFreightAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.TripNumber });
            builder.HasIndex(x => new { x.OrganizationId, x.TripDate, x.TripStatus });
            builder.HasIndex(x => new { x.OrganizationId, x.VehicleId, x.TripDate });
            builder.HasIndex(x => new { x.OrganizationId, x.DriverProfileId, x.TripDate });
            builder.HasIndex(x => new { x.OrganizationId, x.TransporterId, x.TripDate });
            builder.HasIndex(x => new { x.OrganizationId, x.BranchId });

            builder.HasOne(x => x.Vehicle)
                .WithMany()
                .HasForeignKey(x => x.VehicleId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.DriverProfile)
                .WithMany()
                .HasForeignKey(x => x.DriverProfileId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Transporter)
                .WithMany()
                .HasForeignKey(x => x.TransporterId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Booking)
                .WithMany()
                .HasForeignKey(x => x.BookingId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasMany(x => x.Expenses)
                .WithOne(e => e.Trip)
                .HasForeignKey(e => e.TripId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class LogisticsShipmentConfiguration : IEntityTypeConfiguration<LogisticsShipment>
    {
        public void Configure(EntityTypeBuilder<LogisticsShipment> builder)
        {
            builder.ToTable("logistics_shipments");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.WeightKg).HasPrecision(12, 2);
            builder.Property(x => x.FreightAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.ShipmentNumber });
            builder.HasIndex(x => new { x.OrganizationId, x.BookingDate, x.ShipmentStatus });
            builder.HasIndex(x => new { x.OrganizationId, x.CustomerId, x.BookingDate });
            builder.HasIndex(x => new { x.OrganizationId, x.BranchId, x.BookingDate });
            builder.HasIndex(x => new { x.OrganizationId, x.TripId });
            builder.HasIndex(x => new { x.OrganizationId, x.VehicleId });
            builder.HasIndex(x => new { x.OrganizationId, x.DriverProfileId });
            builder.HasIndex(x => new { x.OrganizationId, x.TransporterId });

            builder.HasOne(x => x.Customer)
                .WithMany()
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Booking)
                .WithMany()
                .HasForeignKey(x => x.BookingId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Trip)
                .WithMany()
                .HasForeignKey(x => x.TripId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Vehicle)
                .WithMany()
                .HasForeignKey(x => x.VehicleId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.DriverProfile)
                .WithMany()
                .HasForeignKey(x => x.DriverProfileId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Transporter)
                .WithMany()
                .HasForeignKey(x => x.TransporterId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasMany(x => x.StatusHistory)
                .WithOne(h => h.Shipment)
                .HasForeignKey(h => h.ShipmentId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasMany(x => x.DeliveryRecords)
                .WithOne(d => d.Shipment)
                .HasForeignKey(d => d.ShipmentId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class ShipmentStatusHistoryConfiguration : IEntityTypeConfiguration<ShipmentStatusHistory>
    {
        public void Configure(EntityTypeBuilder<ShipmentStatusHistory> builder)
        {
            builder.ToTable("logistics_shipment_status_history");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.ShipmentId, x.ChangedAt });
        }
    }

    public class DeliveryRecordConfiguration : IEntityTypeConfiguration<DeliveryRecord>
    {
        public void Configure(EntityTypeBuilder<DeliveryRecord> builder)
        {
            builder.ToTable("logistics_delivery_records");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.ShipmentId });
            builder.HasIndex(x => new { x.OrganizationId, x.DeliveredAt, x.DeliveryOutcome });
            builder.HasOne(x => x.Trip)
                .WithMany()
                .HasForeignKey(x => x.TripId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
