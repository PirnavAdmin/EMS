using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EmployeeManagementSystem.Data.Logistics
{
    public class DriverProfileConfiguration : IEntityTypeConfiguration<DriverProfile>
    {
        public void Configure(EntityTypeBuilder<DriverProfile> builder)
        {
            builder.ToTable("logistics_driver_profiles");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.EmployeeId });
            builder.HasIndex(x => new { x.OrganizationId, x.DriverCode });
            builder.HasMany(x => x.Licences).WithOne(l => l.DriverProfile).HasForeignKey(l => l.DriverProfileId).OnDelete(DeleteBehavior.Cascade);
            builder.HasMany(x => x.VehicleAssignments).WithOne(a => a.DriverProfile).HasForeignKey(a => a.DriverProfileId).OnDelete(DeleteBehavior.Cascade);
            builder.HasMany(x => x.DutyLogs).WithOne(d => d.DriverProfile).HasForeignKey(d => d.DriverProfileId).OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class DriverLicenceConfiguration : IEntityTypeConfiguration<DriverLicence>
    {
        public void Configure(EntityTypeBuilder<DriverLicence> builder)
        {
            builder.ToTable("logistics_driver_licences");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.DriverProfileId, x.ExpiryDate });
        }
    }

    public class DriverVehicleAssignmentConfiguration : IEntityTypeConfiguration<DriverVehicleAssignment>
    {
        public void Configure(EntityTypeBuilder<DriverVehicleAssignment> builder)
        {
            builder.ToTable("logistics_driver_vehicle_assignments");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.DriverProfileId, x.Status });
            builder.HasIndex(x => new { x.OrganizationId, x.VehicleId, x.Status });
        }
    }

    public class DriverDutyLogConfiguration : IEntityTypeConfiguration<DriverDutyLog>
    {
        public void Configure(EntityTypeBuilder<DriverDutyLog> builder)
        {
            builder.ToTable("logistics_driver_duty_logs");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.DriverProfileId, x.Status });
        }
    }
}
