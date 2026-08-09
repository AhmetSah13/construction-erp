using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class StockValuationOpeningConfiguration
    : IEntityTypeConfiguration<StockValuationOpening>
{
    public void Configure(EntityTypeBuilder<StockValuationOpening> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("StockValuationOpenings", table =>
        {
            table.HasCheckConstraint(
                "CK_StockValuationOpenings_StatusTimestamps",
                "((\"Status\" = 'Draft' AND \"PostedAtUtc\" IS NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Posted' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Reversed' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NOT NULL))");
            table.HasCheckConstraint(
                "CK_StockValuationOpenings_Currency",
                $"\"Currency\" = '{StockValuationOpening.SupportedCurrency}'");
        });

        builder.HasKey(opening => opening.Id);
        builder.Property(opening => opening.Id).ValueGeneratedNever();
        builder.Property(opening => opening.DocumentNumber)
            .HasMaxLength(StockValuationOpening.DocumentNumberMaxLength)
            .IsRequired();
        builder.Property(opening => opening.DocumentDate).IsRequired();
        builder.Property(opening => opening.Currency).HasMaxLength(3).IsRequired();
        builder.Property(opening => opening.Note).HasMaxLength(StockValuationOpening.NoteMaxLength);
        builder.Property(opening => opening.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(opening => opening.CreatedAtUtc).IsRequired();
        builder.Property(opening => opening.UpdatedAtUtc).IsRequired();

        builder.HasIndex(opening => opening.DocumentNumber)
            .IsUnique()
            .HasDatabaseName("UX_StockValuationOpenings_DocumentNumber");
        builder.HasIndex(opening => opening.Status)
            .HasDatabaseName("IX_StockValuationOpenings_Status");

        builder.Navigation(opening => opening.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(opening => opening.Lines, lines =>
        {
            lines.ToTable("StockValuationOpeningLines", table =>
            {
                table.HasCheckConstraint(
                    "CK_StockValuationOpeningLines_PositiveUnitCost",
                    "\"OpeningUnitCost\" > 0");

                // Both audit facts are written together at post time, or neither exists.
                table.HasCheckConstraint(
                    "CK_StockValuationOpeningLines_Valuation",
                    """
                    ("ValuedQuantity" IS NULL AND "Value" IS NULL)
                    OR ("ValuedQuantity" > 0 AND "Value" > 0)
                    """);
            });
            lines.WithOwner().HasForeignKey(line => line.StockValuationOpeningId);
            lines.HasKey(line => line.Id);
            lines.Property(line => line.Id).ValueGeneratedNever();
            lines.Property(line => line.ProductId).IsRequired();
            lines.Property(line => line.WarehouseId).IsRequired();
            lines.Property(line => line.OpeningUnitCost)
                .HasPrecision(GoodsReceipt.UnitPricePrecision, GoodsReceipt.UnitPriceScale)
                .IsRequired();
            lines.Property(line => line.ValuedQuantity)
                .HasPrecision(StockCostEntry.QuantityPrecision, StockCostEntry.QuantityScale);
            lines.Property(line => line.Value)
                .HasPrecision(StockCostEntry.ValuePrecision, StockCostEntry.ValueScale);

            lines.HasOne<Product>()
                .WithMany()
                .HasForeignKey(line => line.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
            lines.HasOne<Warehouse>()
                .WithMany()
                .HasForeignKey(line => line.WarehouseId)
                .OnDelete(DeleteBehavior.Restrict);

            lines.HasIndex(line => line.WarehouseId)
                .HasDatabaseName("IX_StockValuationOpeningLines_WarehouseId");
            lines.HasIndex(line => new
                {
                    line.StockValuationOpeningId,
                    line.ProductId,
                    line.WarehouseId,
                })
                .IsUnique()
                .HasDatabaseName("UX_StockValuationOpeningLines_Document_Product_Warehouse");
        });
    }
}
