using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EmployeeManagementSystem.Data.Logistics
{
    public class TripExpenseConfiguration : IEntityTypeConfiguration<TripExpense>
    {
        public void Configure(EntityTypeBuilder<TripExpense> builder)
        {
            builder.ToTable("logistics_trip_expenses");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.BaseAmount).HasPrecision(14, 2);
            builder.Property(x => x.TaxAmount).HasPrecision(14, 2);
            builder.Property(x => x.Amount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.ExpenseCode });
            builder.HasIndex(x => new { x.OrganizationId, x.TripId, x.ExpenseCategory });
            builder.HasIndex(x => new { x.OrganizationId, x.ExpenseDate, x.ApprovalStatus });
            builder.HasIndex(x => new { x.OrganizationId, x.FuelLogId });
            builder.HasIndex(x => new { x.OrganizationId, x.MaintenanceId });
            builder.HasIndex(x => new { x.OrganizationId, x.BranchId });
            builder.HasIndex(x => new { x.OrganizationId, x.DriverProfileId, x.SettlementStatus });
            builder.HasIndex(x => new { x.OrganizationId, x.ActiveSettlementId });

            builder.HasOne(x => x.Category)
                .WithMany()
                .HasForeignKey(x => x.ExpenseCategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class LogisticsInvoiceConfiguration : IEntityTypeConfiguration<LogisticsInvoice>
    {
        public void Configure(EntityTypeBuilder<LogisticsInvoice> builder)
        {
            builder.ToTable("logistics_invoices");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.SubTotal).HasPrecision(14, 2);
            builder.Property(x => x.TaxAmount).HasPrecision(14, 2);
            builder.Property(x => x.DiscountAmount).HasPrecision(14, 2);
            builder.Property(x => x.TotalAmount).HasPrecision(14, 2);
            builder.Property(x => x.TaxableAmount).HasPrecision(14, 2);
            builder.Property(x => x.CgstAmount).HasPrecision(14, 2);
            builder.Property(x => x.SgstAmount).HasPrecision(14, 2);
            builder.Property(x => x.IgstAmount).HasPrecision(14, 2);
            builder.Property(x => x.PaidAmount).HasPrecision(14, 2);
            builder.Property(x => x.OutstandingAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.InvoiceNumber });
            builder.HasIndex(x => new { x.OrganizationId, x.InvoiceDate, x.InvoiceStatus });
            builder.HasIndex(x => new { x.OrganizationId, x.CustomerId, x.PaymentStatus });
            builder.HasIndex(x => new { x.OrganizationId, x.ShipmentId });
            builder.HasIndex(x => new { x.OrganizationId, x.BranchId });

            builder.HasOne(x => x.Customer)
                .WithMany()
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Shipment)
                .WithMany()
                .HasForeignKey(x => x.ShipmentId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Trip)
                .WithMany()
                .HasForeignKey(x => x.TripId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasMany(x => x.Items)
                .WithOne(i => i.Invoice)
                .HasForeignKey(i => i.InvoiceId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasMany(x => x.Payments)
                .WithOne(p => p.Invoice)
                .HasForeignKey(p => p.InvoiceId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasMany(x => x.Adjustments)
                .WithOne(a => a.Invoice)
                .HasForeignKey(a => a.InvoiceId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class LogisticsInvoicePaymentConfiguration : IEntityTypeConfiguration<LogisticsInvoicePayment>
    {
        public void Configure(EntityTypeBuilder<LogisticsInvoicePayment> builder)
        {
            builder.ToTable("logistics_invoice_payments");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Amount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.PaymentReference });
            builder.HasIndex(x => new { x.OrganizationId, x.InvoiceId, x.PaymentStatus });
            builder.HasIndex(x => new { x.OrganizationId, x.CustomerId, x.PaymentDate });
        }
    }

    public class LogisticsInvoiceAdjustmentConfiguration : IEntityTypeConfiguration<LogisticsInvoiceAdjustment>
    {
        public void Configure(EntityTypeBuilder<LogisticsInvoiceAdjustment> builder)
        {
            builder.ToTable("logistics_invoice_adjustments");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.SubTotal).HasPrecision(14, 2);
            builder.Property(x => x.TaxRate).HasPrecision(8, 4);
            builder.Property(x => x.CgstAmount).HasPrecision(14, 2);
            builder.Property(x => x.SgstAmount).HasPrecision(14, 2);
            builder.Property(x => x.IgstAmount).HasPrecision(14, 2);
            builder.Property(x => x.TaxAmount).HasPrecision(14, 2);
            builder.Property(x => x.Amount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.AdjustmentNumber });
            builder.HasIndex(x => new { x.OrganizationId, x.InvoiceId, x.ApprovalStatus });
            builder.HasIndex(x => new { x.OrganizationId, x.AdjustmentType, x.WorkflowStatus });
        }
    }

    public class TransporterSettlementConfiguration : IEntityTypeConfiguration<TransporterSettlement>
    {
        public void Configure(EntityTypeBuilder<TransporterSettlement> builder)
        {
            builder.ToTable("logistics_transporter_settlements");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.FreightAmount).HasPrecision(14, 2);
            builder.Property(x => x.AdditionalCharges).HasPrecision(14, 2);
            builder.Property(x => x.DeductionAmount).HasPrecision(14, 2);
            builder.Property(x => x.TaxAmount).HasPrecision(14, 2);
            builder.Property(x => x.TotalPayable).HasPrecision(14, 2);
            builder.Property(x => x.PaidAmount).HasPrecision(14, 2);
            builder.Property(x => x.OutstandingAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.SettlementNumber });
            builder.HasIndex(x => new { x.OrganizationId, x.TransporterId, x.Status });
            builder.HasIndex(x => new { x.OrganizationId, x.TripId });
            builder.HasIndex(x => new { x.OrganizationId, x.BranchId });

            builder.HasOne(x => x.Transporter)
                .WithMany()
                .HasForeignKey(x => x.TransporterId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Trip)
                .WithMany()
                .HasForeignKey(x => x.TripId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Shipment)
                .WithMany()
                .HasForeignKey(x => x.ShipmentId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Vehicle)
                .WithMany()
                .HasForeignKey(x => x.VehicleId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.DriverProfile)
                .WithMany()
                .HasForeignKey(x => x.DriverProfileId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
