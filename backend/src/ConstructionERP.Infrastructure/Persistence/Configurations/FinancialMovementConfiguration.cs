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
                    $@"""SignedAmount"" <> 0");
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

        builder.Property(movement => movement.ValueDate).IsRequired();
        builder.Property(movement => movement.RecordedAtUtc).IsRequired();

        // One liability (or its reversal) per source expense document of that kind.
        builder.HasIndex(movement => new { movement.ExpenseId, movement.Kind })
            .IsUnique()
            .HasDatabaseName("IX_FinancialMovements_ExpenseId_Kind");

        builder.HasIndex(movement => new { movement.PartyId, movement.ValueDate })
            .HasDatabaseName("IX_FinancialMovements_PartyId_ValueDate");

        builder.HasIndex(movement => new { movement.ProjectId, movement.ValueDate })
            .HasDatabaseName("IX_FinancialMovements_ProjectId_ValueDate");

        builder.HasOne<Party>()
            .WithMany()
            .HasForeignKey(movement => movement.PartyId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(movement => movement.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Expense>()
            .WithMany()
            .HasForeignKey(movement => movement.ExpenseId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
