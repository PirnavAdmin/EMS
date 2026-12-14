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
            builder.Property(x => x.Name).HasColumnName("TypeName");
            builder.Property(x => x.CapacityVolumeCbm).HasColumnName("VolumeCbm");
            builder.Property(x => x.FuelType).HasColumnName("DefaultFuelType");
        }
    }

    public class MaterialCategoryConfiguration : IEntityTypeConfiguration<MaterialCategory>
    {
        public void Configure(EntityTypeBuilder<MaterialCategory> builder)
        {
            builder.ToTable("logistics_material_categories");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.CategoryCode });
            builder.Property(x => x.Name).HasColumnName("CategoryName");
            builder.Property(x => x.RequiresTemperatureControl).HasColumnName("RequiresColdChain");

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
            builder.Property(x => x.ContactName).HasColumnName("ContactPerson");
            builder.Property(x => x.PostalCode).HasColumnName("Pincode");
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
            builder.Property(x => x.PostalCode).HasColumnName("Pincode");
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
            builder.Property(x => x.RateCardCode).HasColumnName("RateCode");
            builder.Property(x => x.RateCardName).HasColumnName("RateName");
            builder.Property(x => x.PricingModel).HasColumnName("RateType");
            builder.Property(x => x.BaseRate).HasColumnName("BaseAmount");
            builder.Property(x => x.MinimumCharge).HasColumnName("MinChargeAmount");
            builder.Property(x => x.Currency).HasColumnName("CurrencyCode");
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
            builder.Property(x => x.RatePerUnit).HasColumnName("UnitRate");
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
            builder.Property(x => x.Code).HasColumnName("ChargeCode");
            builder.Property(x => x.Name).HasColumnName("ChargeName");
            builder.Property(x => x.ChargeType).HasColumnName("ChargeCategory");
            builder.Property(x => x.CalculationMode).HasColumnName("CalculationType");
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
            builder.Property(x => x.ReferenceType).HasColumnName("ReferenceEntity");
            builder.Property(x => x.QuotedAmount).HasColumnName("OriginalAmount");
            builder.Property(x => x.ReferenceType)
    .HasColumnName("ReferenceEntity");

            builder.Property(x => x.QuotedAmount)
                .HasColumnName("OriginalAmount");

            builder.Property(x => x.OverriddenBy)
                .HasColumnName("OverriddenByEmail");
        }
    }
}
