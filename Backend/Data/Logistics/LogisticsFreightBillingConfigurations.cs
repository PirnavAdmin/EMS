using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EmployeeManagementSystem.Data.Logistics
{
    public class LogisticsInvoiceItemConfiguration : IEntityTypeConfiguration<LogisticsInvoiceItem>
    {
        public void Configure(EntityTypeBuilder<LogisticsInvoiceItem> builder)
        {
            builder.ToTable("logistics_invoice_items");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Quantity).HasPrecision(12, 3);
            builder.Property(x => x.Rate).HasPrecision(14, 2);
            builder.Property(x => x.TaxRate).HasPrecision(8, 4);
            builder.Property(x => x.CgstRate).HasPrecision(8, 4);
            builder.Property(x => x.SgstRate).HasPrecision(8, 4);
            builder.Property(x => x.IgstRate).HasPrecision(8, 4);
            builder.Property(x => x.TaxableAmount).HasPrecision(14, 2);
            builder.Property(x => x.CgstAmount).HasPrecision(14, 2);
            builder.Property(x => x.SgstAmount).HasPrecision(14, 2);
            builder.Property(x => x.IgstAmount).HasPrecision(14, 2);
            builder.Property(x => x.TaxAmount).HasPrecision(14, 2);
            builder.Property(x => x.TotalAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.InvoiceId });
            builder.HasIndex(x => new { x.OrganizationId, x.ShipmentId });
            builder.HasIndex(x => new { x.OrganizationId, x.TripId });

            builder.HasOne(x => x.Shipment)
                .WithMany()
                .HasForeignKey(x => x.ShipmentId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Trip)
                .WithMany()
                .HasForeignKey(x => x.TripId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class LogisticsCustomerPaymentConfiguration : IEntityTypeConfiguration<LogisticsCustomerPayment>
    {
        public void Configure(EntityTypeBuilder<LogisticsCustomerPayment> builder)
        {
            builder.ToTable("logistics_customer_payments");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.AmountReceived).HasPrecision(14, 2);
            builder.Property(x => x.AllocatedAmount).HasPrecision(14, 2);
            builder.Property(x => x.UnallocatedAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.ReceiptNumber });
            builder.HasIndex(x => new { x.OrganizationId, x.CustomerId, x.PaymentDate });
            builder.HasIndex(x => new { x.OrganizationId, x.TransactionReference });

            builder.HasOne(x => x.Customer)
                .WithMany()
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasMany(x => x.Allocations)
                .WithOne(a => a.CustomerPayment)
                .HasForeignKey(a => a.CustomerPaymentId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class LogisticsCustomerPaymentAllocationConfiguration : IEntityTypeConfiguration<LogisticsCustomerPaymentAllocation>
    {
        public void Configure(EntityTypeBuilder<LogisticsCustomerPaymentAllocation> builder)
        {
            builder.ToTable("logistics_customer_payment_allocations");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.AllocatedAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.CustomerPaymentId });
            builder.HasIndex(x => new { x.OrganizationId, x.InvoiceId });

            builder.HasOne(x => x.Invoice)
                .WithMany()
                .HasForeignKey(x => x.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class LogisticsTransporterPaymentConfiguration : IEntityTypeConfiguration<LogisticsTransporterPayment>
    {
        public void Configure(EntityTypeBuilder<LogisticsTransporterPayment> builder)
        {
            builder.ToTable("logistics_transporter_payments");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.AmountPaid).HasPrecision(14, 2);
            builder.Property(x => x.AllocatedAmount).HasPrecision(14, 2);
            builder.Property(x => x.UnallocatedAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.VoucherNumber });
            builder.HasIndex(x => new { x.OrganizationId, x.TransporterId, x.PaymentDate });
            builder.HasIndex(x => new { x.OrganizationId, x.TransactionReference });

            builder.HasOne(x => x.Transporter)
                .WithMany()
                .HasForeignKey(x => x.TransporterId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasMany(x => x.Allocations)
                .WithOne(a => a.TransporterPayment)
                .HasForeignKey(a => a.TransporterPaymentId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class LogisticsTransporterPaymentAllocationConfiguration : IEntityTypeConfiguration<LogisticsTransporterPaymentAllocation>
    {
        public void Configure(EntityTypeBuilder<LogisticsTransporterPaymentAllocation> builder)
        {
            builder.ToTable("logistics_transporter_payment_allocations");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.AllocatedAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.TransporterPaymentId });
            builder.HasIndex(x => new { x.OrganizationId, x.TransporterBillId });

            builder.HasOne(x => x.TransporterBill)
                .WithMany()
                .HasForeignKey(x => x.TransporterBillId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class LogisticsBillingAuditLogConfiguration : IEntityTypeConfiguration<LogisticsBillingAuditLog>
    {
        public void Configure(EntityTypeBuilder<LogisticsBillingAuditLog> builder)
        {
            builder.ToTable("logistics_billing_audit_logs");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.EntityType, x.EntityId, x.OccurredAt });
        }
    }
}
