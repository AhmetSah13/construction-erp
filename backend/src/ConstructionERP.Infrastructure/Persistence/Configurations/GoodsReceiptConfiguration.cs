using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class GoodsReceiptConfiguration : IEntityTypeConfiguration<GoodsReceipt>
{
    public void Configure(EntityTypeBuilder<GoodsReceipt> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("GoodsReceipts", table =>
        {
            table.HasCheckConstraint(
                "CK_GoodsReceipts_Currency",
                $"\"Currency\" = '{GoodsReceipt.SupportedCurrency}'");
            table.HasCheckConstraint(
                "CK_GoodsReceipts_StatusTimestamps",
                "((\"Status\" = 'Draft' AND \"PostedAtUtc\" IS NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Posted' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Reversed' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NOT NULL))");
        });

        builder.HasKey(receipt => receipt.Id);
        builder.Property(receipt => receipt.Id).ValueGeneratedNever();
        builder.Property(receipt => receipt.ReceiptNumber)
            .HasMaxLength(GoodsReceipt.ReceiptNumberMaxLength)
            .IsRequired();
        builder.Property(receipt => receipt.ReceiptDate).IsRequired();
        builder.Property(receipt => receipt.Currency)
            .HasMaxLength(3)
            .IsRequired();
        builder.Property(receipt => receipt.ExternalInvoiceNumber)
            .HasMaxLength(GoodsReceipt.ExternalReferenceMaxLength);
        builder.Property(receipt => receipt.ExternalDispatchNumber)
            .HasMaxLength(GoodsReceipt.ExternalReferenceMaxLength);
        builder.Property(receipt => receipt.ExternalOrderReference)
            .HasMaxLength(GoodsReceipt.ExternalReferenceMaxLength);
        builder.Property(receipt => receipt.Note)
            .HasMaxLength(GoodsReceipt.NoteMaxLength);
        builder.Property(receipt => receipt.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(receipt => receipt.CreatedAtUtc).IsRequired();
        builder.Property(receipt => receipt.UpdatedAtUtc).IsRequired();

        builder.HasIndex(receipt => receipt.ReceiptNumber)
            .IsUnique()
            .HasDatabaseName("UX_GoodsReceipts_ReceiptNumber");
        builder.HasIndex(receipt => new { receipt.Status, receipt.ReceiptDate })
            .HasDatabaseName("IX_GoodsReceipts_Status_ReceiptDate");
        builder.HasIndex(receipt => receipt.SupplierPartyId)
            .HasDatabaseName("IX_GoodsReceipts_SupplierPartyId");
        builder.HasIndex(receipt => receipt.WarehouseId)
            .HasDatabaseName("IX_GoodsReceipts_WarehouseId");
        builder.HasIndex(receipt => receipt.ExpenseId)
            .IsUnique()
            .HasFilter(@"""ExpenseId"" IS NOT NULL")
            .HasDatabaseName("UX_GoodsReceipts_ExpenseId");

        builder.HasOne<Party>()
            .WithMany()
            .HasForeignKey(receipt => receipt.SupplierPartyId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(receipt => receipt.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
        builder.HasOne<ConstructionERP.Domain.Finance.Expense>()
            .WithMany()
            .HasForeignKey(receipt => receipt.ExpenseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(receipt => receipt.Lines)
            .WithOne()
            .HasForeignKey(line => line.GoodsReceiptId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(receipt => receipt.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class GoodsReceiptLineConfiguration : IEntityTypeConfiguration<GoodsReceiptLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("GoodsReceiptLines", table =>
        {
            table.HasCheckConstraint(
                "CK_GoodsReceiptLines_PositiveQuantity",
                "\"Quantity\" > 0");
            table.HasCheckConstraint(
                "CK_GoodsReceiptLines_PositiveUnitPrice",
                "\"UnitPrice\" > 0");
        });

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.Quantity)
            .HasPrecision(StockMovement.QuantityPrecision, StockMovement.QuantityScale)
            .IsRequired();
        builder.Property(line => line.UnitPrice)
            .HasPrecision(GoodsReceipt.UnitPricePrecision, GoodsReceipt.UnitPriceScale)
            .IsRequired();

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(line => line.ProductId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
        builder.HasOne<UnitOfMeasure>()
            .WithMany()
            .HasForeignKey(line => line.UnitOfMeasureId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        builder.HasIndex(line => line.GoodsReceiptId)
            .HasDatabaseName("IX_GoodsReceiptLines_GoodsReceiptId");
        builder.HasIndex(line => line.ProductId)
            .HasDatabaseName("IX_GoodsReceiptLines_ProductId");
        builder.HasIndex(line => line.UnitOfMeasureId)
            .HasDatabaseName("IX_GoodsReceiptLines_UnitOfMeasureId");
    }
}
