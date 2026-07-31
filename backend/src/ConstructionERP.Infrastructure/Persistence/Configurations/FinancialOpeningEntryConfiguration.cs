using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class FinancialOpeningEntryConfiguration
    : IEntityTypeConfiguration<FinancialOpeningEntry>
{
    /// <summary>
    /// The one active posted opening a financial account may hold per currency. Drafts, reversed
    /// originals and reversal counter-records are all excluded, so correcting an opening is
    /// exactly "reverse, then post a replacement".
    /// </summary>
    internal const string ActiveAccountOpeningIndexName =
        "IX_FinancialOpeningEntries_ActiveAccountOpening";

    internal const string ActiveAccountOpeningFilter =
        @"""Type"" = 'FinancialAccountBalance' AND ""Status"" = 'Posted' "
        + @"AND ""ReversalOfOpeningEntryId"" IS NULL";

    public void Configure(EntityTypeBuilder<FinancialOpeningEntry> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable(
            "FinancialOpeningEntries",
            table =>
            {
                // Party openings state a debt, so they are positive.
                table.HasCheckConstraint(
                    "CK_FinancialOpeningEntries_Amount_PositiveForPartyOpenings",
                    """
                    "Type" NOT IN ('SupplierPayable', 'CustomerReceivable') OR "Amount" > 0
                    """);

                // Account openings are signed — an account may begin overdrawn — but never zero.
                table.HasCheckConstraint(
                    "CK_FinancialOpeningEntries_Amount_NonZeroForAccountOpenings",
                    """
                    "Type" <> 'FinancialAccountBalance' OR "Amount" <> 0
                    """);

                // The target combination is part of the type, so the database enforces it too.
                table.HasCheckConstraint(
                    "CK_FinancialOpeningEntries_TargetMatchesType",
                    """
                    ("Type" IN ('SupplierPayable', 'CustomerReceivable')
                        AND "PartyId" IS NOT NULL AND "FinancialAccountId" IS NULL)
                    OR ("Type" = 'FinancialAccountBalance'
                        AND "FinancialAccountId" IS NOT NULL AND "PartyId" IS NULL
                        AND "ProjectId" IS NULL)
                    """);
            });

        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).ValueGeneratedNever();

        builder.Property(entry => entry.OpeningNumber)
            .IsRequired()
            .HasMaxLength(FinancialOpeningEntry.OpeningNumberMaxLength);

        builder.Property(entry => entry.Description)
            .IsRequired()
            .HasMaxLength(FinancialOpeningEntry.DescriptionMaxLength);

        builder.Property(entry => entry.Amount)
            .IsRequired()
            .HasPrecision(Money.AmountPrecision, Money.AmountScale);

        builder.Property(entry => entry.Currency)
            .IsRequired()
            .HasMaxLength(FinancialOpeningEntry.CurrencyMaxLength);

        // Stored as names: an integer column would silently change meaning if a member moved,
        // and the filtered indexes below read the values directly.
        builder.Property(entry => entry.Type)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(entry => entry.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(entry => entry.OpeningDate).IsRequired();
        builder.Property(entry => entry.CreatedAtUtc).IsRequired();
        builder.Property(entry => entry.UpdatedAtUtc).IsRequired();

        builder.HasIndex(entry => entry.OpeningNumber).IsUnique();

        // An entry may be reversed once: at most one counter-record may point at it.
        builder.HasIndex(entry => entry.ReversalOfOpeningEntryId)
            .IsUnique()
            .HasFilter(@"""ReversalOfOpeningEntryId"" IS NOT NULL")
            .HasDatabaseName("IX_FinancialOpeningEntries_ReversalOfOpeningEntryId");

        builder.HasIndex(entry => new { entry.FinancialAccountId, entry.Currency })
            .IsUnique()
            .HasFilter(ActiveAccountOpeningFilter)
            .HasDatabaseName(ActiveAccountOpeningIndexName);

        // List and statement filters.
        builder.HasIndex(entry => new { entry.Type, entry.Status, entry.OpeningDate });
        builder.HasIndex(entry => new { entry.PartyId, entry.OpeningDate });
        builder.HasIndex(entry => new { entry.FinancialAccountId, entry.OpeningDate });
        builder.HasIndex(entry => entry.ProjectId);

        builder.HasOne<Party>()
            .WithMany()
            .HasForeignKey(entry => entry.PartyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<FinancialAccount>()
            .WithMany()
            .HasForeignKey(entry => entry.FinancialAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(entry => entry.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<FinancialOpeningEntry>()
            .WithMany()
            .HasForeignKey(entry => entry.ReversalOfOpeningEntryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
