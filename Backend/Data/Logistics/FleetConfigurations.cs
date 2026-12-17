using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EmployeeManagementSystem.Data.Logistics
{
    public class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
    {
        public void Configure(EntityTypeBuilder<Vehicle> builder)
        {
            builder.ToTable("logistics_vehicles");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.OdometerKm).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.RegistrationNumber });
            builder.HasIndex(x => new { x.OrganizationId, x.VehicleCode });
            builder.HasMany(x => x.Documents).WithOne(d => d.Vehicle).HasForeignKey(d => d.VehicleId).OnDelete(DeleteBehavior.Cascade);
            builder.HasMany(x => x.MaintenanceRecords).WithOne(m => m.Vehicle).HasForeignKey(m => m.VehicleId).OnDelete(DeleteBehavior.Cascade);
            builder.HasMany(x => x.FuelLogs).WithOne(f => f.Vehicle).HasForeignKey(f => f.VehicleId).OnDelete(DeleteBehavior.Cascade);
            builder.Property(x => x.ModelYear).HasColumnName("ManufactureYear");
            builder.Property(x => x.VinChassisNumber).HasColumnName("ChassisNumber");
        }
    }

    public class VehicleDocumentConfiguration : IEntityTypeConfiguration<VehicleDocument>
    {
        public void Configure(EntityTypeBuilder<VehicleDocument> builder)
        {
            builder.ToTable("logistics_vehicle_documents");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.VehicleId, x.ExpiryDate });
            builder.Property(x => x.OriginalFileName).HasColumnName("FileName");
            builder.Property(x => x.RejectionReason).HasColumnName("Remarks");
            builder.Ignore(x => x.IsActive);
            builder.Ignore(x => x.VerifiedBy);
        }
    }

    public class VehicleMaintenanceConfiguration : IEntityTypeConfiguration<VehicleMaintenance>
    {
        public void Configure(EntityTypeBuilder<VehicleMaintenance> builder)
        {
            builder.ToTable("logistics_vehicle_maintenance");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.MaintenanceCode).HasMaxLength(64).IsRequired();
            builder.Property(x => x.OdometerAtServiceKm).HasPrecision(14, 2);
            builder.Property(x => x.EstimatedCost).HasPrecision(14, 2);
            builder.Property(x => x.ActualCost).HasPrecision(14, 2);
            builder.Property(x => x.NextServiceDueOdometerKm).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.MaintenanceCode });
            builder.HasIndex(x => new { x.OrganizationId, x.VehicleId, x.Status });
            builder.Property(x => x.ServiceProvider).HasColumnName("VendorName");
            builder.Property(x => x.Description).HasColumnName("WorkSummary");
            builder.Property(x => x.StartDate).HasColumnName("StartedAt");
            builder.Property(x => x.NextServiceDueOdometerKm).HasColumnName("NextServiceDueKm");
            builder.Ignore(x => x.IsActive);
            builder.Ignore(x => x.Notes);
        }
    }

    public class FuelLogConfiguration : IEntityTypeConfiguration<FuelLog>
    {
        public void Configure(EntityTypeBuilder<FuelLog> builder)
        {
            builder.ToTable("logistics_fuel_logs");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.QuantityLiters).HasPrecision(12, 3);
            builder.Property(x => x.PricePerLiter).HasPrecision(12, 2);
            builder.Property(x => x.TotalCost).HasPrecision(14, 2);
            builder.Property(x => x.PreviousOdometerKm).HasPrecision(14, 2);
            builder.Property(x => x.OdometerKm).HasPrecision(14, 2);
            builder.Property(x => x.DistanceCoveredKm).HasPrecision(14, 2);
            builder.Property(x => x.CalculatedMileageKmPerL).HasPrecision(10, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.VehicleId, x.FuelDate });
            builder.Property(x => x.FuelStation).HasColumnName("FuelStationName");
            builder.Property(x => x.QuantityLiters).HasColumnName("Liters");
            builder.Property(x => x.PricePerLiter).HasColumnName("CostPerLiter");
            builder.Property(x => x.ReceiptReference).HasColumnName("ReceiptNumber");
            builder.Property(x => x.Notes).HasColumnName("Remarks");
            builder.Property(x => x.FuelType).HasMaxLength(32).IsRequired();
        }
    }
}
