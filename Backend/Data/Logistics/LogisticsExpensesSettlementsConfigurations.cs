using EmployeeManagementSystem.Models.Logistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EmployeeManagementSystem.Data.Logistics
{
    public class LogisticsExpenseCategoryConfiguration : IEntityTypeConfiguration<LogisticsExpenseCategory>
    {
        public void Configure(EntityTypeBuilder<LogisticsExpenseCategory> builder)
        {
            builder.ToTable("logistics_expense_categories");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.DefaultApprovalLimit).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.CategoryCode });
            builder.HasIndex(x => new { x.OrganizationId, x.IsDeleted, x.IsActive });
        }
    }

    public class DriverAdvanceConfiguration : IEntityTypeConfiguration<DriverAdvance>
    {
        public void Configure(EntityTypeBuilder<DriverAdvance> builder)
        {
            builder.ToTable("logistics_driver_advances");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.RequestedAmount).HasPrecision(14, 2);
            builder.Property(x => x.ApprovedAmount).HasPrecision(14, 2);
            builder.Property(x => x.IssuedAmount).HasPrecision(14, 2);
            builder.Property(x => x.AdjustedAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.AdvanceNumber });
            builder.HasIndex(x => new { x.OrganizationId, x.DriverProfileId, x.AdvanceDate });
            builder.HasIndex(x => new { x.OrganizationId, x.TripId, x.Status });
            builder.HasIndex(x => new { x.OrganizationId, x.BranchId });

            builder.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.DriverProfile).WithMany().HasForeignKey(x => x.DriverProfileId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class AdvanceAdjustmentConfiguration : IEntityTypeConfiguration<AdvanceAdjustment>
    {
        public void Configure(EntityTypeBuilder<AdvanceAdjustment> builder)
        {
            builder.ToTable("logistics_advance_adjustments");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.AdjustmentAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.DriverAdvanceId });
            builder.HasIndex(x => new { x.OrganizationId, x.TripExpenseId });
            builder.HasIndex(x => new { x.OrganizationId, x.SettlementId });

            builder.HasOne(x => x.DriverAdvance)
                .WithMany(a => a.Adjustments)
                .HasForeignKey(x => x.DriverAdvanceId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.TripExpense)
                .WithMany()
                .HasForeignKey(x => x.TripExpenseId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.Settlement)
                .WithMany()
                .HasForeignKey(x => x.SettlementId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class DriverSettlementConfiguration : IEntityTypeConfiguration<DriverSettlement>
    {
        public void Configure(EntityTypeBuilder<DriverSettlement> builder)
        {
            builder.ToTable("logistics_driver_settlements");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.TotalApprovedExpenses).HasPrecision(14, 2);
            builder.Property(x => x.CompanyPaidExpenses).HasPrecision(14, 2);
            builder.Property(x => x.TotalAdvancesIssued).HasPrecision(14, 2);
            builder.Property(x => x.TotalAdvanceAdjustments).HasPrecision(14, 2);
            builder.Property(x => x.OtherRecoveries).HasPrecision(14, 2);
            builder.Property(x => x.AdditionalPayables).HasPrecision(14, 2);
            builder.Property(x => x.NetPayable).HasPrecision(14, 2);
            builder.Property(x => x.NetRecoverable).HasPrecision(14, 2);
            builder.Property(x => x.PaidAmount).HasPrecision(14, 2);
            builder.Property(x => x.RecoveredAmount).HasPrecision(14, 2);
            builder.Property(x => x.OutstandingPayable).HasPrecision(14, 2);
            builder.Property(x => x.OutstandingRecoverable).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.SettlementNumber });
            builder.HasIndex(x => new { x.OrganizationId, x.DriverProfileId, x.SettlementDate });
            builder.HasIndex(x => new { x.OrganizationId, x.TripId, x.SettlementStatus });
            builder.HasIndex(x => new { x.OrganizationId, x.BranchId });

            builder.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.DriverProfile).WithMany().HasForeignKey(x => x.DriverProfileId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class DriverSettlementDetailConfiguration : IEntityTypeConfiguration<DriverSettlementDetail>
    {
        public void Configure(EntityTypeBuilder<DriverSettlementDetail> builder)
        {
            builder.ToTable("logistics_driver_settlement_details");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.DebitAmount).HasPrecision(14, 2);
            builder.Property(x => x.CreditAmount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.SettlementId });

            builder.HasOne(x => x.Settlement)
                .WithMany(s => s.Details)
                .HasForeignKey(x => x.SettlementId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class SettlementPaymentConfiguration : IEntityTypeConfiguration<SettlementPayment>
    {
        public void Configure(EntityTypeBuilder<SettlementPayment> builder)
        {
            builder.ToTable("logistics_settlement_payments");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Amount).HasPrecision(14, 2);
            builder.HasIndex(x => new { x.OrganizationId, x.PaymentNumber });
            builder.HasIndex(x => new { x.OrganizationId, x.SettlementId, x.Status });
            builder.HasIndex(x => new { x.OrganizationId, x.DriverProfileId, x.PaymentDate });
            builder.HasIndex(x => new { x.OrganizationId, x.TransactionReference });

            builder.HasOne(x => x.Settlement)
                .WithMany(s => s.Payments)
                .HasForeignKey(x => x.SettlementId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(x => x.DriverProfile)
                .WithMany()
                .HasForeignKey(x => x.DriverProfileId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class ExpenseApprovalHistoryConfiguration : IEntityTypeConfiguration<ExpenseApprovalHistory>
    {
        public void Configure(EntityTypeBuilder<ExpenseApprovalHistory> builder)
        {
            builder.ToTable("logistics_expense_approval_histories");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.ExpenseId, x.ActionAt });

            builder.HasOne(x => x.Expense)
                .WithMany()
                .HasForeignKey(x => x.ExpenseId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class SettlementApprovalHistoryConfiguration : IEntityTypeConfiguration<SettlementApprovalHistory>
    {
        public void Configure(EntityTypeBuilder<SettlementApprovalHistory> builder)
        {
            builder.ToTable("logistics_settlement_approval_histories");
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OrganizationId, x.SettlementId, x.ActionAt });

            builder.HasOne(x => x.Settlement)
                .WithMany()
                .HasForeignKey(x => x.SettlementId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
