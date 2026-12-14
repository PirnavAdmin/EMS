using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EmployeeManagementSystem.Data.Logistics
{
    public class LogisticsSettingsConfiguration : IEntityTypeConfiguration<LogisticsSettings>
    {
        public void Configure(EntityTypeBuilder<LogisticsSettings> builder)
        {
            builder.ToTable("logistics_settings");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.DefaultCurrency).HasMaxLength(16).IsRequired();
            builder.Property(x => x.DefaultDistanceUnit).HasMaxLength(16).IsRequired();
            builder.Property(x => x.DefaultWeightUnit).HasMaxLength(16).IsRequired();
            builder.Property(x => x.DefaultGeofenceRadiusMeters).HasPrecision(10, 2);
            builder.HasIndex(x => x.OrganizationId).IsUnique();
            builder.Property(x => x.DefaultDistanceUnit).HasColumnName("DistanceUnit");
            builder.Property(x => x.DefaultWeightUnit).HasColumnName("WeightUnit");
        }
    }

    public class NumberSequenceConfiguration : IEntityTypeConfiguration<NumberSequence>
    {
        public void Configure(EntityTypeBuilder<NumberSequence> builder)
        {
            builder.ToTable("logistics_number_sequences");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.SequenceKey).HasMaxLength(64).IsRequired();
            builder.Property(x => x.Prefix).HasMaxLength(32).IsRequired();
            builder.Property(x => x.DateFormat).HasMaxLength(16).IsRequired();
            builder.Property(x => x.ResetPeriod).HasMaxLength(16).IsRequired();
            builder.Property(x => x.LastResetPeriodKey).HasMaxLength(32);
            builder.HasIndex(x => new { x.OrganizationId, x.SequenceKey }).IsUnique();
        }
    }
}
