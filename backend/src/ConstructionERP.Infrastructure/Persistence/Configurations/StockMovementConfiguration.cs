using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("StockMovements", table =>
        {
            table.HasCheckConstraint(
                "CK_StockMovements_NonZeroQuantity",
                $"\"SignedQuantity\" <> 0 AND abs(\"SignedQuantity\") <= {StockMovement.MaximumQuantity}");
            table.HasCheckConstraint(
                "CK_StockMovements_ReversalShape",
                "((\"Kind\" = 'Reversal' AND \"ReversalOfStockMovementId\" IS NOT NULL) " +
                "OR (\"Kind\" <> 'Reversal' AND \"ReversalOfStockMovementId\" IS NULL))");
            table.HasCheckConstraint(
                "CK_StockMovements_NotSelfReversal",
                "\"ReversalOfStockMovementId\" IS NULL OR \"ReversalOfStockMovementId\" <> \"Id\"");
        });

        builder.HasKey(movement => movement.Id);
        builder.Property(movement => movement.Id).ValueGeneratedNever();
        builder.Property(movement => movement.SignedQuantity)
            .HasPrecision(StockMovement.QuantityPrecision, StockMovement.QuantityScale)
            .IsRequired();
        builder.Property(movement => movement.Kind).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(movement => movement.SourceType).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(movement => movement.SourceLeg).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(movement => movement.DocumentDate).IsRequired();
        builder.Property(movement => movement.PostedAtUtc).IsRequired();
        builder.Property(movement => movement.CreatedAtUtc).IsRequired();

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(movement => movement.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UnitOfMeasure>()
            .WithMany()
            .HasForeignKey(movement => movement.UnitOfMeasureId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(movement => movement.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockMovement>()
            .WithMany()
            .HasForeignKey(movement => movement.ReversalOfStockMovementId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(movement => new
            {
                movement.SourceType,
                movement.SourceDocumentId,
                movement.SourceLineId,
                movement.SourceLeg,
            })
            .IsUnique()
            .HasDatabaseName("UX_StockMovements_Source");

        builder.HasIndex(movement => movement.ReversalOfStockMovementId)
            .IsUnique()
            .HasFilter("\"ReversalOfStockMovementId\" IS NOT NULL")
            .HasDatabaseName("UX_StockMovements_ReversalOfStockMovementId");

        builder.HasIndex(movement => new
            {
                movement.ProductId,
                movement.WarehouseId,
                movement.PostedAtUtc,
            })
            .HasDatabaseName("IX_StockMovements_Product_Warehouse_PostedAtUtc");

        builder.HasIndex(movement => movement.UnitOfMeasureId)
            .HasDatabaseName("IX_StockMovements_UnitOfMeasureId");
    }
}
