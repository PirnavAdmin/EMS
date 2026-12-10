using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EmployeeManagementSystem.Data.Logistics
{
    public class VehicleTypeConfiguration : IEntityTypeConfiguration<VehicleType>
    {
        public void Configure(EntityTypeBuilder<VehicleType> builder)
        {
            builder.ToTable("logistics_vehicle_types");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.CapacityKg).HasPrecision(12, 2);
            builder.Property(x => x.CapacityVolumeCbm).HasPrecision(12, 2);
            builder.Property(x => x.LengthFt).HasPrecision(8, 2);
            builder.Property(x => x.WidthFt).HasPrecision(8, 2);
            builder.Property(x => x.HeightFt).HasPrecision(8, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.TypeCode });
        }
    }

    public class MaterialCategoryConfiguration : IEntityTypeConfiguration<MaterialCategory>
    {
        public void Configure(EntityTypeBuilder<MaterialCategory> builder)
        {
            builder.ToTable("logistics_material_categories");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.CategoryCode });
        }
    }

    public class LogisticsCustomerConfiguration : IEntityTypeConfiguration<LogisticsCustomer>
    {
        public void Configure(EntityTypeBuilder<LogisticsCustomer> builder)
        {
            builder.ToTable("logistics_customers");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.CreditLimit).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.CustomerCode });
            builder.HasMany(x => x.Addresses)
                .WithOne(a => a.Customer)
                .HasForeignKey(a => a.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class LogisticsCustomerAddressConfiguration : IEntityTypeConfiguration<LogisticsCustomerAddress>
    {
        public void Configure(EntityTypeBuilder<LogisticsCustomerAddress> builder)
        {
            builder.ToTable("logistics_customer_addresses");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Latitude).HasPrecision(10, 7);
            builder.Property(x => x.Longitude).HasPrecision(10, 7);
            builder.HasIndex(x => new { x.OrganizationId, x.CustomerId });
        }
    }

    public class LogisticsLocationConfiguration : IEntityTypeConfiguration<LogisticsLocation>
    {
        public void Configure(EntityTypeBuilder<LogisticsLocation> builder)
        {
            builder.ToTable("logistics_locations");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Latitude).HasPrecision(10, 7);
            builder.Property(x => x.Longitude).HasPrecision(10, 7);
            builder.Property(x => x.GeofenceRadiusMeters).HasPrecision(10, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.LocationCode });
        }
    }

    public class LogisticsRouteConfiguration : IEntityTypeConfiguration<LogisticsRoute>
    {
        public void Configure(EntityTypeBuilder<LogisticsRoute> builder)
        {
            builder.ToTable("logistics_routes");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.TotalDistanceKm).HasPrecision(12, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.RouteCode });
            builder.HasMany(x => x.Stops)
                .WithOne(s => s.Route)
                .HasForeignKey(s => s.RouteId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class LogisticsRouteStopConfiguration : IEntityTypeConfiguration<LogisticsRouteStop>
    {
        public void Configure(EntityTypeBuilder<LogisticsRouteStop> builder)
        {
            builder.ToTable("logistics_route_stops");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.DistanceFromPreviousKm).HasPrecision(12, 2);
            builder.HasIndex(x => new { x.RouteId, x.StopOrder }).IsUnique();
        }
    }

    public class RateCardConfiguration : IEntityTypeConfiguration<RateCard>
    {
        public void Configure(EntityTypeBuilder<RateCard> builder)
        {
            builder.ToTable("logistics_rate_cards");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.BaseRate).HasPrecision(14, 2);
            builder.Property(x => x.MinimumCharge).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.RateCardCode });
            builder.HasMany(x => x.Slabs)
                .WithOne(s => s.RateCard)
                .HasForeignKey(s => s.RateCardId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class RateSlabConfiguration : IEntityTypeConfiguration<RateSlab>
    {
        public void Configure(EntityTypeBuilder<RateSlab> builder)
        {
            builder.ToTable("logistics_rate_slabs");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.FromValue).HasPrecision(14, 2);
            builder.Property(x => x.ToValue).HasPrecision(14, 2);
            builder.Property(x => x.RatePerUnit).HasPrecision(14, 4);
            builder.Property(x => x.FixedCharge).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.RateCardId });
        }
    }

    public class TaxChargeConfigConfiguration : IEntityTypeConfiguration<TaxChargeConfig>
    {
        public void Configure(EntityTypeBuilder<TaxChargeConfig> builder)
        {
            builder.ToTable("logistics_tax_charge_configs");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.RateValue).HasPrecision(14, 4);
            builder.HasIndex(x => new { x.OrganizationId, x.Code });
        }
    }

    public class RateOverrideAuditConfiguration : IEntityTypeConfiguration<RateOverrideAudit>
    {
        public void Configure(EntityTypeBuilder<RateOverrideAudit> builder)
        {
            builder.ToTable("logistics_rate_override_audits");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.QuotedAmount).HasPrecision(14, 2);
            builder.Property(x => x.OverriddenAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.OverriddenAt });
        }
    }
}
