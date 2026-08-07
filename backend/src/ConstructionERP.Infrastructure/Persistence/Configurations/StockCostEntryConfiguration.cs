using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class StockCostEntryConfiguration : IEntityTypeConfiguration<StockCostEntry>
{
    /// <summary>
    /// The opening-valuation sources, quoted for the check constraint that turns invariant I4a
    /// into a database rule.
    /// </summary>
    private const string OpeningValuationSources = "('OpeningValuation', 'OpeningValuationReversal')";

    public void Configure(EntityTypeBuilder<StockCostEntry> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("StockCostEntries", table =>
        {
            // I4a: an entry either values exactly one movement, or is an opening-valuation entry
            // belonging to exactly one valuation opening. Never both, never neither.
            table.HasCheckConstraint(
                "CK_StockCostEntries_SourceShape",
                $"""
                 ("Source" IN {OpeningValuationSources}
                   AND "StockMovementId" IS NULL AND "StockValuationOpeningId" IS NOT NULL)
                 OR ("Source" NOT IN {OpeningValuationSources}
                   AND "StockMovementId" IS NOT NULL AND "StockValuationOpeningId" IS NULL)
                 """);

            // Value never contradicts the direction of the quantity it accompanies. Zero is legal
            // because a sub-cent outbound line legitimately rounds away — and its later reversal
            // must be able to give back the same zero.
            table.HasCheckConstraint(
                "CK_StockCostEntries_ValueSign",
                "\"SignedCostValue\" = 0 OR sign(\"SignedQuantity\") = sign(\"SignedCostValue\")");

            table.HasCheckConstraint(
                "CK_StockCostEntries_NonZeroQuantity",
                $"\"SignedQuantity\" <> 0 AND abs(\"SignedQuantity\") <= {StockMovement.MaximumQuantity}");

            table.HasCheckConstraint(
                "CK_StockCostEntries_ReversalShape",
                """
                ("Source" IN ('Reversal', 'OpeningValuationReversal')
                  AND "ReversalOfStockCostEntryId" IS NOT NULL)
                OR ("Source" NOT IN ('Reversal', 'OpeningValuationReversal')
                  AND "ReversalOfStockCostEntryId" IS NULL)
                """);

            table.HasCheckConstraint(
                "CK_StockCostEntries_NotSelfReversal",
                "\"ReversalOfStockCostEntryId\" IS NULL OR \"ReversalOfStockCostEntryId\" <> \"Id\"");

            table.HasCheckConstraint(
                "CK_StockCostEntries_Currency",
                $"\"Currency\" = '{StockCostEntry.SupportedCurrency}'");
        });

        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).ValueGeneratedNever();
        builder.Property(entry => entry.SignedQuantity)
            .HasPrecision(StockCostEntry.QuantityPrecision, StockCostEntry.QuantityScale)
            .IsRequired();
        builder.Property(entry => entry.SignedCostValue)
            .HasPrecision(StockCostEntry.ValuePrecision, StockCostEntry.ValueScale)
            .IsRequired();
        builder.Property(entry => entry.Currency).HasMaxLength(3).IsRequired();
        builder.Property(entry => entry.Source).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(entry => entry.ValuedAtUtc).IsRequired();

        builder.HasOne<StockMovement>()
            .WithMany()
            .HasForeignKey(entry => entry.StockMovementId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockValuationOpening>()
            .WithMany()
            .HasForeignKey(entry => entry.StockValuationOpeningId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(entry => entry.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(entry => entry.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockCostEntry>()
            .WithMany()
            .HasForeignKey(entry => entry.ReversalOfStockCostEntryId)
            .OnDelete(DeleteBehavior.Restrict);

        // I4b's shape half: a movement can never acquire a second cost entry, so no posting retry
        // or concurrent path can double a value.
        builder.HasIndex(entry => entry.StockMovementId)
            .IsUnique()
            .HasFilter("\"StockMovementId\" IS NOT NULL")
            .HasDatabaseName("UX_StockCostEntries_StockMovementId");

        // I8 for value: one direct reversal per entry.
        builder.HasIndex(entry => entry.ReversalOfStockCostEntryId)
            .IsUnique()
            .HasFilter("\"ReversalOfStockCostEntryId\" IS NOT NULL")
            .HasDatabaseName("UX_StockCostEntries_ReversalOfStockCostEntryId");

        // One opening entry per pair per valuation opening. Combined with the single active Posted
        // opening (I9), this is what makes at most one active opening valuation per pair possible.
        builder.HasIndex(entry => new
            {
                entry.StockValuationOpeningId,
                entry.ProductId,
                entry.WarehouseId,
            })
            .IsUnique()
            .HasFilter("\"StockValuationOpeningId\" IS NOT NULL AND \"ReversalOfStockCostEntryId\" IS NULL")
            .HasDatabaseName("UX_StockCostEntries_Opening_Product_Warehouse");

        builder.HasIndex(entry => new
            {
                entry.ProductId,
                entry.WarehouseId,
                entry.ValuedAtUtc,
            })
            .HasDatabaseName("IX_StockCostEntries_Product_Warehouse_ValuedAtUtc");
    }
}
