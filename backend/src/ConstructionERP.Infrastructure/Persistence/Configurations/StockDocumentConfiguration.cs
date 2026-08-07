using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class StockDocumentConfiguration : IEntityTypeConfiguration<StockDocument>
{
    public void Configure(EntityTypeBuilder<StockDocument> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("StockDocuments", table =>
        {
            table.HasCheckConstraint(
                "CK_StockDocuments_StatusTimestamps",
                "((\"Status\" = 'Draft' AND \"PostedAtUtc\" IS NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Posted' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Reversed' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NOT NULL))");
        });
        builder.HasKey(document => document.Id);
        builder.Property(document => document.Id).ValueGeneratedNever();
        builder.Property(document => document.DocumentNumber)
            .HasMaxLength(StockDocument.DocumentNumberMaxLength)
            .IsRequired();
        builder.Property(document => document.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(document => document.DocumentDate).IsRequired();
        builder.Property(document => document.ReasonCode).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(document => document.Note)
            .HasMaxLength(StockDocument.NoteMaxLength)
            .IsRequired();
        builder.Property(document => document.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(document => document.CreatedAtUtc).IsRequired();
        builder.Property(document => document.UpdatedAtUtc).IsRequired();

        builder.HasIndex(document => document.DocumentNumber)
            .IsUnique()
            .HasDatabaseName("UX_StockDocuments_DocumentNumber");
        builder.HasIndex(document => new { document.Type, document.Status, document.DocumentDate })
            .HasDatabaseName("IX_StockDocuments_Type_Status_DocumentDate");

        builder.Navigation(document => document.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(document => document.Lines, lines =>
        {
            lines.ToTable("StockDocumentLines", table =>
            {
                table.HasCheckConstraint(
                    "CK_StockDocumentLines_PositiveQuantity",
                    "\"Quantity\" > 0");

                // Nullable because rows written before valuation existed have no cost and are
                // never backfilled; the requirement for new documents is an application rule for
                // exactly that reason. Outbound lines never carry one — they consume the average.
                table.HasCheckConstraint(
                    "CK_StockDocumentLines_UnitCost",
                    "\"UnitCost\" IS NULL OR (\"UnitCost\" > 0 AND \"Direction\" = 'In')");
            });
            lines.WithOwner().HasForeignKey(line => line.StockDocumentId);
            lines.HasKey(line => line.Id);
            lines.Property(line => line.Id).ValueGeneratedNever();
            lines.Property(line => line.ProductId).IsRequired();
            lines.Property(line => line.WarehouseId).IsRequired();
            lines.Property(line => line.Quantity)
                .HasPrecision(StockMovement.QuantityPrecision, StockMovement.QuantityScale)
                .IsRequired();
            lines.Property(line => line.Direction)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            lines.Property(line => line.UnitCost)
                .HasPrecision(GoodsReceipt.UnitPricePrecision, GoodsReceipt.UnitPriceScale);

            lines.HasOne<Product>()
                .WithMany()
                .HasForeignKey(line => line.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
            lines.HasOne<Warehouse>()
                .WithMany()
                .HasForeignKey(line => line.WarehouseId)
                .OnDelete(DeleteBehavior.Restrict);

            lines.HasIndex(line => line.ProductId)
                .HasDatabaseName("IX_StockDocumentLines_ProductId");
            lines.HasIndex(line => line.WarehouseId)
                .HasDatabaseName("IX_StockDocumentLines_WarehouseId");
            lines.HasIndex(line => new { line.StockDocumentId, line.ProductId, line.WarehouseId })
                .HasDatabaseName("IX_StockDocumentLines_Document_Product_Warehouse");
        });
    }
}
