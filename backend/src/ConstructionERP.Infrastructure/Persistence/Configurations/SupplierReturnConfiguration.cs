using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class SupplierReturnConfiguration : IEntityTypeConfiguration<SupplierReturn>
{
    public void Configure(EntityTypeBuilder<SupplierReturn> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("SupplierReturns", table =>
        {
            table.HasCheckConstraint(
                "CK_SupplierReturns_Currency",
                $"\"Currency\" = '{GoodsReceipt.SupportedCurrency}'");
            table.HasCheckConstraint(
                "CK_SupplierReturns_StatusTimestamps",
                "((\"Status\" = 'Draft' AND \"PostedAtUtc\" IS NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Posted' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Reversed' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NOT NULL))");
        });

        builder.HasKey(supplierReturn => supplierReturn.Id);
        builder.Property(supplierReturn => supplierReturn.Id).ValueGeneratedNever();
        builder.Property(supplierReturn => supplierReturn.ReturnNumber)
            .HasMaxLength(SupplierReturn.ReturnNumberMaxLength)
            .IsRequired();
        builder.Property(supplierReturn => supplierReturn.ReturnDate).IsRequired();
        builder.Property(supplierReturn => supplierReturn.Currency)
            .HasMaxLength(3)
            .IsRequired();
        builder.Property(supplierReturn => supplierReturn.ExternalReference)
            .HasMaxLength(SupplierReturn.ExternalReferenceMaxLength);
        builder.Property(supplierReturn => supplierReturn.Note)
            .HasMaxLength(SupplierReturn.NoteMaxLength);
        builder.Property(supplierReturn => supplierReturn.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(supplierReturn => supplierReturn.CreatedAtUtc).IsRequired();
        builder.Property(supplierReturn => supplierReturn.UpdatedAtUtc).IsRequired();

        builder.HasIndex(supplierReturn => supplierReturn.ReturnNumber)
            .IsUnique()
            .HasDatabaseName("UX_SupplierReturns_ReturnNumber");
        builder.HasIndex(supplierReturn => new { supplierReturn.Status, supplierReturn.ReturnDate })
            .HasDatabaseName("IX_SupplierReturns_Status_ReturnDate");
        builder.HasIndex(supplierReturn => supplierReturn.GoodsReceiptId)
            .HasDatabaseName("IX_SupplierReturns_GoodsReceiptId");
        builder.HasIndex(supplierReturn => supplierReturn.SupplierPartyId)
            .HasDatabaseName("IX_SupplierReturns_SupplierPartyId");
        builder.HasIndex(supplierReturn => supplierReturn.WarehouseId)
            .HasDatabaseName("IX_SupplierReturns_WarehouseId");

        builder.HasOne<GoodsReceipt>()
            .WithMany()
            .HasForeignKey(supplierReturn => supplierReturn.GoodsReceiptId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
        builder.HasOne<Party>()
            .WithMany()
            .HasForeignKey(supplierReturn => supplierReturn.SupplierPartyId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(supplierReturn => supplierReturn.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        builder.HasMany(supplierReturn => supplierReturn.Lines)
            .WithOne()
            .HasForeignKey(line => line.SupplierReturnId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(supplierReturn => supplierReturn.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SupplierReturnLineConfiguration : IEntityTypeConfiguration<SupplierReturnLine>
{
    public void Configure(EntityTypeBuilder<SupplierReturnLine> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("SupplierReturnLines", table =>
        {
            table.HasCheckConstraint(
                "CK_SupplierReturnLines_PositiveQuantity",
                "\"Quantity\" > 0");
            table.HasCheckConstraint(
                "CK_SupplierReturnLines_PositiveUnitPrice",
                "\"UnitPrice\" > 0");

            // Null until the return posts; never negative. A credit above the source receipt
            // line's rounded total is prevented by the allocation taken under the receipt-line
            // lock, which the database cannot express as a row-local constraint.
            table.HasCheckConstraint(
                "CK_SupplierReturnLines_CreditedAmount",
                "\"CreditedAmount\" IS NULL OR \"CreditedAmount\" >= 0");
        });

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.Quantity)
            .HasPrecision(StockMovement.QuantityPrecision, StockMovement.QuantityScale)
            .IsRequired();
        builder.Property(line => line.UnitPrice)
            .HasPrecision(GoodsReceipt.UnitPricePrecision, GoodsReceipt.UnitPriceScale)
            .IsRequired();
        builder.Property(line => line.CreditedAmount)
            .HasPrecision(Money.AmountPrecision, Money.AmountScale);

        builder.HasOne<GoodsReceiptLine>()
            .WithMany()
            .HasForeignKey(line => line.GoodsReceiptLineId)
            .OnDelete(DeleteBehavior.Restrict)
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

        builder.HasIndex(line => new { line.SupplierReturnId, line.GoodsReceiptLineId })
            .IsUnique()
            .HasDatabaseName("UX_SupplierReturnLines_Return_ReceiptLine");
        builder.HasIndex(line => line.GoodsReceiptLineId)
            .HasDatabaseName("IX_SupplierReturnLines_GoodsReceiptLineId");
        builder.HasIndex(line => line.ProductId)
            .HasDatabaseName("IX_SupplierReturnLines_ProductId");
        builder.HasIndex(line => line.UnitOfMeasureId)
            .HasDatabaseName("IX_SupplierReturnLines_UnitOfMeasureId");
    }
}
