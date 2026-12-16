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
            builder.Property(x => x.OriginalFileName).HasColumnName("FileName");
            builder.Ignore(x => x.IsActive);
            builder.Ignore(x => x.VerifiedBy);
            builder.Ignore(x => x.VerifiedAt);
            builder.Ignore(x => x.RejectionReason);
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
            builder.Property(x => x.IsPrimary).HasColumnName("IsPrimaryDriver");
            builder.Property(x => x.Status).HasColumnName("AssignmentStatus");
            builder.Property(x => x.Notes).HasColumnName("Remarks");
        }
    }

    public class DriverDutyLogConfiguration : IEntityTypeConfiguration<DriverDutyLog>
    {
        public void Configure(EntityTypeBuilder<DriverDutyLog> builder)
        {
            builder.ToTable("logistics_driver_duty_logs");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.DriverProfileId, x.Status });
            builder.Property(x => x.DutyStartAt).HasColumnName("DutyStartUtc");
            builder.Property(x => x.DutyEndAt).HasColumnName("DutyEndUtc");
            builder.Property(x => x.ShiftType).HasColumnName("DutyType");
            builder.Property(x => x.Notes).HasColumnName("Remarks");
        }
    }
}
