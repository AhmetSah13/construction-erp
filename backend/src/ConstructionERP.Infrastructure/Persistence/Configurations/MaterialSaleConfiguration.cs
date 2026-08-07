using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class MaterialSaleConfiguration : IEntityTypeConfiguration<MaterialSale>
{
    public void Configure(EntityTypeBuilder<MaterialSale> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("MaterialSales", table =>
        {
            table.HasCheckConstraint(
                "CK_MaterialSales_StatusTimestamps",
                "((\"Status\" = 'Draft' AND \"PostedAtUtc\" IS NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Posted' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Reversed' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NOT NULL))");
            table.HasCheckConstraint("CK_MaterialSales_CashAmount", "\"CashAmount\" >= 0");
            table.HasCheckConstraint(
                "CK_MaterialSales_ReceivableTogetherWithPosted",
                "(\"Status\" = 'Draft' AND \"CustomerReceivableId\" IS NULL) " +
                "OR (\"Status\" <> 'Draft' AND \"CustomerReceivableId\" IS NOT NULL)");
            table.HasCheckConstraint(
                "CK_MaterialSales_FinancialAccountWithCash",
                "(\"CashAmount\" > 0 AND \"FinancialAccountId\" IS NOT NULL) " +
                "OR (\"CashAmount\" = 0 AND \"FinancialAccountId\" IS NULL)");
        });

        builder.HasKey(sale => sale.Id);
        builder.Property(sale => sale.Id).ValueGeneratedNever();
        builder.Property(sale => sale.SaleNumber)
            .HasMaxLength(MaterialSale.SaleNumberMaxLength)
            .IsRequired();
        builder.Property(sale => sale.SaleDate).IsRequired();
        builder.Property(sale => sale.ExternalReference)
            .HasMaxLength(MaterialSale.ExternalReferenceMaxLength);
        builder.Property(sale => sale.Note)
            .HasMaxLength(MaterialSale.NoteMaxLength);
        builder.Property(sale => sale.CashAmount)
            .HasPrecision(Money.AmountPrecision, Money.AmountScale)
            .IsRequired();
        builder.Property(sale => sale.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(sale => sale.CreatedAtUtc).IsRequired();
        builder.Property(sale => sale.UpdatedAtUtc).IsRequired();

        builder.HasIndex(sale => sale.SaleNumber)
            .IsUnique()
            .HasDatabaseName("UX_MaterialSales_SaleNumber");
        builder.HasIndex(sale => new { sale.Status, sale.SaleDate })
            .HasDatabaseName("IX_MaterialSales_Status_SaleDate");
        builder.HasIndex(sale => sale.CustomerPartyId)
            .HasDatabaseName("IX_MaterialSales_CustomerPartyId");
        builder.HasIndex(sale => sale.ProjectId)
            .HasDatabaseName("IX_MaterialSales_ProjectId");
        builder.HasIndex(sale => sale.WarehouseId)
            .HasDatabaseName("IX_MaterialSales_WarehouseId");
        builder.HasIndex(sale => sale.CustomerReceivableId)
            .IsUnique()
            .HasFilter("\"CustomerReceivableId\" IS NOT NULL")
            .HasDatabaseName("UX_MaterialSales_CustomerReceivableId");
        builder.HasIndex(sale => sale.CustomerCollectionId)
            .IsUnique()
            .HasFilter("\"CustomerCollectionId\" IS NOT NULL")
            .HasDatabaseName("UX_MaterialSales_CustomerCollectionId");
        builder.HasIndex(sale => sale.FinancialAccountId)
            .HasDatabaseName("IX_MaterialSales_FinancialAccountId");

        builder.HasOne<Party>()
            .WithMany()
            .HasForeignKey(sale => sale.CustomerPartyId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(sale => sale.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(sale => sale.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
        builder.HasOne<CustomerReceivable>()
            .WithMany()
            .HasForeignKey(sale => sale.CustomerReceivableId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerCollection>()
            .WithMany()
            .HasForeignKey(sale => sale.CustomerCollectionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FinancialAccount>()
            .WithMany()
            .HasForeignKey(sale => sale.FinancialAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(sale => sale.Lines)
            .WithOne()
            .HasForeignKey(line => line.MaterialSaleId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(sale => sale.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class MaterialSaleLineConfiguration : IEntityTypeConfiguration<MaterialSaleLine>
{
    public void Configure(EntityTypeBuilder<MaterialSaleLine> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("MaterialSaleLines", table =>
        {
            table.HasCheckConstraint("CK_MaterialSaleLines_PositiveQuantity", "\"Quantity\" > 0");
            table.HasCheckConstraint("CK_MaterialSaleLines_PositiveUnitPrice", "\"UnitPrice\" > 0");
            table.HasCheckConstraint(
                "CK_MaterialSaleLines_UnitCost", "\"UnitCost\" IS NULL OR \"UnitCost\" > 0");
            table.HasCheckConstraint(
                "CK_MaterialSaleLines_LineCost", "\"LineCost\" IS NULL OR \"LineCost\" > 0");
            table.HasCheckConstraint(
                "CK_MaterialSaleLines_CostTogether", "(\"UnitCost\" IS NULL) = (\"LineCost\" IS NULL)");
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
            .HasPrecision(StockCostEntry.QuantityPrecision, GoodsReceipt.UnitPriceScale);
        builder.Property(line => line.LineCost)
            .HasPrecision(StockCostEntry.ValuePrecision, StockCostEntry.ValueScale);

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

        builder.HasIndex(line => line.MaterialSaleId)
            .HasDatabaseName("IX_MaterialSaleLines_MaterialSaleId");
        builder.HasIndex(line => line.ProductId)
            .HasDatabaseName("IX_MaterialSaleLines_ProductId");
        builder.HasIndex(line => line.UnitOfMeasureId)
            .HasDatabaseName("IX_MaterialSaleLines_UnitOfMeasureId");
    }
}
