using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class CustomerReturnConfiguration : IEntityTypeConfiguration<CustomerReturn>
{
    public void Configure(EntityTypeBuilder<CustomerReturn> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("CustomerReturns", table =>
        {
            table.HasCheckConstraint(
                "CK_CustomerReturns_StatusTimestamps",
                "((\"Status\" = 'Draft' AND \"PostedAtUtc\" IS NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Posted' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Reversed' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NOT NULL))");
        });

        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.ReturnNumber)
            .HasMaxLength(CustomerReturn.ReturnNumberMaxLength)
            .IsRequired();
        builder.Property(item => item.ReturnDate).IsRequired();
        builder.Property(item => item.Note)
            .HasMaxLength(CustomerReturn.NoteMaxLength);
        builder.Property(item => item.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(item => item.CreatedAtUtc).IsRequired();
        builder.Property(item => item.UpdatedAtUtc).IsRequired();

        builder.HasIndex(item => item.ReturnNumber)
            .IsUnique()
            .HasDatabaseName("UX_CustomerReturns_ReturnNumber");
        builder.HasIndex(item => new { item.Status, item.ReturnDate })
            .HasDatabaseName("IX_CustomerReturns_Status_ReturnDate");
        builder.HasIndex(item => item.MaterialSaleId)
            .HasDatabaseName("IX_CustomerReturns_MaterialSaleId");
        builder.HasIndex(item => item.CustomerPartyId)
            .HasDatabaseName("IX_CustomerReturns_CustomerPartyId");
        builder.HasIndex(item => item.WarehouseId)
            .HasDatabaseName("IX_CustomerReturns_WarehouseId");

        builder.HasOne<MaterialSale>()
            .WithMany()
            .HasForeignKey(item => item.MaterialSaleId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
        builder.HasOne<Party>()
            .WithMany()
            .HasForeignKey(item => item.CustomerPartyId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(item => item.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        builder.HasMany(item => item.Lines)
            .WithOne()
            .HasForeignKey(line => line.CustomerReturnId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class CustomerReturnLineConfiguration : IEntityTypeConfiguration<CustomerReturnLine>
{
    public void Configure(EntityTypeBuilder<CustomerReturnLine> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("CustomerReturnLines", table =>
        {
            table.HasCheckConstraint("CK_CustomerReturnLines_PositiveQuantity", "\"Quantity\" > 0");
            table.HasCheckConstraint("CK_CustomerReturnLines_PositiveUnitPrice", "\"UnitPrice\" > 0");
            table.HasCheckConstraint("CK_CustomerReturnLines_PositiveUnitCost", "\"UnitCost\" > 0");

            // Null until the return posts; never negative. A credit above what the source sale
            // line's rounded total (or frozen line cost) allows is prevented by the allocation
            // taken under the sale-line lock, which the database cannot express row-locally.
            table.HasCheckConstraint(
                "CK_CustomerReturnLines_CreditedAmount",
                "\"CreditedAmount\" IS NULL OR \"CreditedAmount\" >= 0");
            table.HasCheckConstraint(
                "CK_CustomerReturnLines_CreditedCost",
                "\"CreditedCost\" IS NULL OR \"CreditedCost\" >= 0");
            table.HasCheckConstraint(
                "CK_CustomerReturnLines_CreditedTogether",
                "(\"CreditedAmount\" IS NULL) = (\"CreditedCost\" IS NULL)");
        });

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.Quantity)
            .HasPrecision(StockMovement.QuantityPrecision, StockMovement.QuantityScale)
            .IsRequired();
        builder.Property(line => line.UnitPrice)
            .HasPrecision(GoodsReceipt.UnitPricePrecision, GoodsReceipt.UnitPriceScale)
            .IsRequired();
        builder.Property(line => line.UnitCost)
            .HasPrecision(StockCostEntry.QuantityPrecision, GoodsReceipt.UnitPriceScale)
            .IsRequired();
        builder.Property(line => line.CreditedAmount)
            .HasPrecision(Money.AmountPrecision, Money.AmountScale);
        builder.Property(line => line.CreditedCost)
            .HasPrecision(StockCostEntry.ValuePrecision, StockCostEntry.ValueScale);

        builder.HasOne<MaterialSaleLine>()
            .WithMany()
            .HasForeignKey(line => line.MaterialSaleLineId)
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

        builder.HasIndex(line => new { line.CustomerReturnId, line.MaterialSaleLineId })
            .IsUnique()
            .HasDatabaseName("UX_CustomerReturnLines_Return_SaleLine");
        builder.HasIndex(line => line.MaterialSaleLineId)
            .HasDatabaseName("IX_CustomerReturnLines_MaterialSaleLineId");
        builder.HasIndex(line => line.ProductId)
            .HasDatabaseName("IX_CustomerReturnLines_ProductId");
        builder.HasIndex(line => line.UnitOfMeasureId)
            .HasDatabaseName("IX_CustomerReturnLines_UnitOfMeasureId");
    }
}
