using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable(
            "Expenses",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_Expenses_Amount_Positive",
                    $@"""Amount"" > 0");
                table.HasCheckConstraint(
                    "CK_Expenses_SourceIdentity",
                    "((\"SourceType\" = 'Manual' AND \"SourceDocumentId\" IS NULL) " +
                    "OR (\"SourceType\" <> 'Manual' AND \"SourceDocumentId\" IS NOT NULL))");
            });

        builder.HasKey(expense => expense.Id);
        builder.Property(expense => expense.Id).ValueGeneratedNever();

        builder.Property(expense => expense.ExpenseNumber)
            .IsRequired()
            .HasMaxLength(Expense.ExpenseNumberMaxLength);

        builder.Property(expense => expense.Description)
            .IsRequired()
            .HasMaxLength(Expense.DescriptionMaxLength);

        builder.Property(expense => expense.Amount)
            .IsRequired()
            .HasPrecision(Money.AmountPrecision, Money.AmountScale);

        builder.Property(expense => expense.Currency)
            .IsRequired()
            .HasMaxLength(Expense.CurrencyMaxLength);

        builder.Property(expense => expense.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(expense => expense.SourceType)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(40);

        builder.Property(expense => expense.ExpenseDate).IsRequired();
        builder.Property(expense => expense.CreatedAtUtc).IsRequired();
        builder.Property(expense => expense.UpdatedAtUtc).IsRequired();

        builder.HasIndex(expense => expense.ExpenseNumber)
            .IsUnique()
            .HasDatabaseName("IX_Expenses_ExpenseNumber");

        builder.HasIndex(expense => new { expense.Status, expense.ExpenseDate })
            .HasDatabaseName("IX_Expenses_Status_ExpenseDate");

        builder.HasIndex(expense => expense.SupplierPartyId)
            .HasDatabaseName("IX_Expenses_SupplierPartyId");

        builder.HasIndex(expense => expense.ProjectId)
            .HasDatabaseName("IX_Expenses_ProjectId");

        // An expense may be reversed once: at most one counter-record may point at it. The
        // service and the repository both check this, but only the index survives a race
        // between two concurrent reversals (ADR-007, ADR-008).
        builder.HasIndex(expense => expense.ReversalOfExpenseId)
            .IsUnique()
            .HasFilter(@"""ReversalOfExpenseId"" IS NOT NULL")
            .HasDatabaseName("IX_Expenses_ReversalOfExpenseId");

        builder.HasIndex(expense => new { expense.SourceType, expense.SourceDocumentId })
            .IsUnique()
            .HasFilter(@"""SourceDocumentId"" IS NOT NULL")
            .HasDatabaseName("UX_Expenses_SourceType_SourceDocumentId");

        builder.HasOne<Party>()
            .WithMany()
            .HasForeignKey(expense => expense.SupplierPartyId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(expense => expense.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Expense>()
            .WithMany()
            .HasForeignKey(expense => expense.ReversalOfExpenseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
