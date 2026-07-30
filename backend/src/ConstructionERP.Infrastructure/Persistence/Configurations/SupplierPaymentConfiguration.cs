using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class SupplierPaymentConfiguration : IEntityTypeConfiguration<SupplierPayment>
{
    public void Configure(EntityTypeBuilder<SupplierPayment> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable(
            "SupplierPayments",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_SupplierPayments_Amount_Positive",
                    @"""Amount"" > 0");
            });

        builder.HasKey(payment => payment.Id);
        builder.Property(payment => payment.Id).ValueGeneratedNever();

        builder.Property(payment => payment.PaymentNumber)
            .IsRequired()
            .HasMaxLength(SupplierPayment.PaymentNumberMaxLength);

        builder.Property(payment => payment.Description)
            .HasMaxLength(SupplierPayment.DescriptionMaxLength);

        builder.Property(payment => payment.Amount)
            .IsRequired()
            .HasPrecision(Money.AmountPrecision, Money.AmountScale);

        builder.Property(payment => payment.Currency)
            .IsRequired()
            .HasMaxLength(SupplierPayment.CurrencyMaxLength);

        builder.Property(payment => payment.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(payment => payment.PaymentDate).IsRequired();
        builder.Property(payment => payment.CreatedAtUtc).IsRequired();
        builder.Property(payment => payment.UpdatedAtUtc).IsRequired();

        builder.HasIndex(payment => payment.PaymentNumber)
            .IsUnique()
            .HasDatabaseName("IX_SupplierPayments_PaymentNumber");

        builder.HasIndex(payment => new { payment.Status, payment.PaymentDate })
            .HasDatabaseName("IX_SupplierPayments_Status_PaymentDate");

        builder.HasIndex(payment => payment.ExpenseId)
            .HasDatabaseName("IX_SupplierPayments_ExpenseId");

        builder.HasIndex(payment => payment.SupplierPartyId)
            .HasDatabaseName("IX_SupplierPayments_SupplierPartyId");

        builder.HasIndex(payment => payment.FinancialAccountId)
            .HasDatabaseName("IX_SupplierPayments_FinancialAccountId");

        builder.HasOne<Expense>()
            .WithMany()
            .HasForeignKey(payment => payment.ExpenseId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        builder.HasOne<Party>()
            .WithMany()
            .HasForeignKey(payment => payment.SupplierPartyId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        builder.HasOne<FinancialAccount>()
            .WithMany()
            .HasForeignKey(payment => payment.FinancialAccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        builder.HasOne<SupplierPayment>()
            .WithMany()
            .HasForeignKey(payment => payment.ReversalOfPaymentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
