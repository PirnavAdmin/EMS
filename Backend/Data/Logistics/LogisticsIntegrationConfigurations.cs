using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EmployeeManagementSystem.Data.Logistics
{
    public class PayrollTransferLogConfiguration : IEntityTypeConfiguration<PayrollTransferLog>
    {
        public void Configure(EntityTypeBuilder<PayrollTransferLog> builder)
        {
            builder.ToTable("logistics_payroll_transfer_logs");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.EmployeeId).HasMaxLength(64).IsRequired();
            builder.Property(x => x.SourceType).HasMaxLength(40).IsRequired();
            builder.Property(x => x.TransferType).HasMaxLength(24).IsRequired();
            builder.Property(x => x.Amount).HasPrecision(14, 2);
            builder.Property(x => x.PayrollMonth).HasMaxLength(24).IsRequired();
            builder.Property(x => x.PayrollPeriod).HasMaxLength(16).IsRequired();
            builder.Property(x => x.Status).HasMaxLength(24).IsRequired();
            builder.Property(x => x.ReferenceNumber).HasMaxLength(64).IsRequired();
            builder.Property(x => x.FailureReason).HasMaxLength(500);
            builder.Property(x => x.Notes).HasMaxLength(500);

            // Idempotency unique key: one transfer per (Org, Employee, SourceType, SourceId, TransferType, Period)
            builder.HasIndex(x => new { x.OrganizationId, x.EmployeeId, x.SourceType, x.SourceId, x.TransferType, x.PayrollPeriod })
                .IsUnique()
                .HasDatabaseName("UX_logistics_payroll_transfer_idempotency");

            builder.HasIndex(x => new { x.OrganizationId, x.ReferenceNumber })
                .IsUnique()
                .HasDatabaseName("UX_logistics_payroll_transfer_ref");

            builder.HasIndex(x => new { x.OrganizationId, x.PayrollPeriod, x.Status });
        }
    }

    public class EwayBillRecordConfiguration : IEntityTypeConfiguration<EwayBillRecord>
    {
        public void Configure(EntityTypeBuilder<EwayBillRecord> builder)
        {
            builder.ToTable("logistics_eway_bills");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.DocumentType).HasMaxLength(32).IsRequired();
            builder.Property(x => x.Provider).HasMaxLength(64).IsRequired();
            builder.Property(x => x.RequestReference).HasMaxLength(64).IsRequired();
            builder.Property(x => x.EwayBillNumber).HasMaxLength(64);
            builder.Property(x => x.Status).HasMaxLength(32).IsRequired();
            builder.Property(x => x.FailureCode).HasMaxLength(64);
            builder.Property(x => x.FailureReason).HasMaxLength(500);
            builder.Property(x => x.SanitizedRequestSummary).HasMaxLength(1000);
            builder.Property(x => x.SanitizedResponseSummary).HasMaxLength(1000);
            builder.Property(x => x.CancellationReason).HasMaxLength(300);

            builder.HasIndex(x => new { x.OrganizationId, x.RequestReference }).IsUnique();
            builder.HasIndex(x => new { x.OrganizationId, x.EwayBillNumber }).IsUnique();
            builder.HasIndex(x => new { x.OrganizationId, x.DocumentType, x.DocumentId, x.Status });
        }
    }

    public class CustomerPortalUserConfiguration : IEntityTypeConfiguration<CustomerPortalUser>
    {
        public void Configure(EntityTypeBuilder<CustomerPortalUser> builder)
        {
            builder.ToTable("logistics_customer_portal_users");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Email).HasMaxLength(150).IsRequired();
            builder.Property(x => x.PasswordHash).HasMaxLength(255).IsRequired();
            builder.Property(x => x.FullName).HasMaxLength(150).IsRequired();
            builder.Property(x => x.Phone).HasMaxLength(32);

            builder.HasIndex(x => new { x.OrganizationId, x.Email }).IsUnique();
            builder.HasIndex(x => new { x.OrganizationId, x.CustomerId });
        }
    }
}
