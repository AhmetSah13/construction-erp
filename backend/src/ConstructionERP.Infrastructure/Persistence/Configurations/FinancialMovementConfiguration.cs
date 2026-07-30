using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class FinancialMovementConfiguration : IEntityTypeConfiguration<FinancialMovement>
{
    public void Configure(EntityTypeBuilder<FinancialMovement> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable(
            "FinancialMovements",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_FinancialMovements_SignedAmount_NotZero",
                    @"""SignedAmount"" <> 0");
            });

        builder.HasKey(movement => movement.Id);
        builder.Property(movement => movement.Id).ValueGeneratedNever();

        builder.Property(movement => movement.SignedAmount)
            .IsRequired()
            .HasPrecision(Money.AmountPrecision, Money.AmountScale);

        builder.Property(movement => movement.Currency)
            .IsRequired()
            .HasMaxLength(FinancialMovement.CurrencyMaxLength);

        builder.Property(movement => movement.Description)
            .IsRequired()
            .HasMaxLength(FinancialMovement.DescriptionMaxLength);

        builder.Property(movement => movement.Kind)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(64);

        builder.Property(movement => movement.PositionType)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(movement => movement.ValueDate).IsRequired();
        builder.Property(movement => movement.RecordedAtUtc).IsRequired();

        // Expense liability/reversal: at most one of each kind per expense document.
        builder.HasIndex(movement => new { movement.ExpenseId, movement.Kind })
            .IsUnique()
            .HasFilter(
                @"""Kind"" IN ('SupplierExpenseLiability', 'SupplierExpenseLiabilityReversal')")
            .HasDatabaseName("IX_FinancialMovements_ExpenseId_Kind_ExpenseEffects");

        // Payment settlement/reversal: at most one of each kind per payment document.
        builder.HasIndex(movement => new { movement.PaymentId, movement.Kind })
            .IsUnique()
            .HasFilter(@"""PaymentId"" IS NOT NULL")
            .HasDatabaseName("IX_FinancialMovements_PaymentId_Kind");

        builder.HasIndex(movement => new { movement.CustomerReceivableId, movement.Kind })
            .IsUnique()
            .HasFilter(@"""CustomerReceivableId"" IS NOT NULL AND ""Kind"" IN ('CustomerReceivable', 'CustomerReceivableReversal')")
            .HasDatabaseName("IX_FinancialMovements_CustomerReceivableId_Kind_ReceivableEffects");

        builder.HasIndex(movement => new { movement.CustomerCollectionId, movement.Kind })
            .IsUnique().HasFilter(@"""CustomerCollectionId"" IS NOT NULL")
            .HasDatabaseName("IX_FinancialMovements_CustomerCollectionId_Kind");

        builder.HasIndex(movement => new { movement.PartyId, movement.ValueDate })
            .HasDatabaseName("IX_FinancialMovements_PartyId_ValueDate");

        builder.HasIndex(movement => new { movement.ProjectId, movement.ValueDate })
            .HasDatabaseName("IX_FinancialMovements_ProjectId_ValueDate");

        builder.HasIndex(movement => new { movement.FinancialAccountId, movement.ValueDate })
            .HasDatabaseName("IX_FinancialMovements_FinancialAccountId_ValueDate");

        builder.HasIndex(movement => movement.ExpenseId)
            .HasDatabaseName("IX_FinancialMovements_ExpenseId");

        builder.HasOne<Party>()
            .WithMany()
            .HasForeignKey(movement => movement.PartyId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(movement => movement.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<FinancialAccount>()
            .WithMany()
            .HasForeignKey(movement => movement.FinancialAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Expense>()
            .WithMany()
            .HasForeignKey(movement => movement.ExpenseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SupplierPayment>()
            .WithMany()
            .HasForeignKey(movement => movement.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CustomerReceivable>()
            .WithMany().HasForeignKey(movement => movement.CustomerReceivableId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CustomerCollection>()
            .WithMany().HasForeignKey(movement => movement.CustomerCollectionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
