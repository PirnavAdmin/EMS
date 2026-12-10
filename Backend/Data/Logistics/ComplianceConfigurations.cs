using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EmployeeManagementSystem.Data.Logistics
{
    public class InspectionChecklistTemplateConfiguration : IEntityTypeConfiguration<InspectionChecklistTemplate>
    {
        public void Configure(EntityTypeBuilder<InspectionChecklistTemplate> builder)
        {
            builder.ToTable("logistics_inspection_templates");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.TemplateCode });
        }
    }

    public class VehicleInspectionConfiguration : IEntityTypeConfiguration<VehicleInspection>
    {
        public void Configure(EntityTypeBuilder<VehicleInspection> builder)
        {
            builder.ToTable("logistics_vehicle_inspections");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.OdometerKm).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.VehicleId, x.InspectionDate });
            builder.HasIndex(x => new { x.OrganizationId, x.InspectionCode });
        }
    }

    public class LogisticsIncidentConfiguration : IEntityTypeConfiguration<LogisticsIncident>
    {
        public void Configure(EntityTypeBuilder<LogisticsIncident> builder)
        {
            builder.ToTable("logistics_incidents");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.IncidentCode });
            builder.HasIndex(x => new { x.OrganizationId, x.Status });
        }
    }

    public class InsuranceClaimConfiguration : IEntityTypeConfiguration<InsuranceClaim>
    {
        public void Configure(EntityTypeBuilder<InsuranceClaim> builder)
        {
            builder.ToTable("logistics_insurance_claims");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.ClaimAmount).HasPrecision(14, 2);
            builder.Property(x => x.ApprovedAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.ClaimCode });
        }
    }

    public class SafetyViolationConfiguration : IEntityTypeConfiguration<SafetyViolation>
    {
        public void Configure(EntityTypeBuilder<SafetyViolation> builder)
        {
            builder.ToTable("logistics_safety_violations");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.PenaltyAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.ViolationCode });
        }
    }

    public class LogisticsExpiryAlertConfiguration : IEntityTypeConfiguration<LogisticsExpiryAlert>
    {
        public void Configure(EntityTypeBuilder<LogisticsExpiryAlert> builder)
        {
            builder.ToTable("logistics_expiry_alerts");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.EntityType, x.EntityId, x.AlertLevel });
        }
    }
}
