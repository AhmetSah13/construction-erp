using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Products");

        builder.HasKey(product => product.Id);

        builder.Property(product => product.Id).ValueGeneratedNever();

        builder.Property(product => product.Code)
            .IsRequired()
            .HasMaxLength(Product.CodeMaxLength);

        builder.Property(product => product.NormalizedCode)
            .IsRequired()
            .HasMaxLength(Product.CodeMaxLength);

        builder.Property(product => product.Name)
            .IsRequired()
            .HasMaxLength(Product.NameMaxLength);

        builder.Property(product => product.Barcode).HasMaxLength(Product.BarcodeMaxLength);

        builder.Property(product => product.IsArchived).IsRequired();
        builder.Property(product => product.CreatedAtUtc).IsRequired();
        builder.Property(product => product.UpdatedAtUtc).IsRequired();

        // Case-insensitive uniqueness of the product code, enforced by the database rather than
        // by a read-then-write check that two concurrent requests can both pass.
        builder.HasIndex(product => product.NormalizedCode)
            .IsUnique()
            .HasDatabaseName("IX_Products_NormalizedCode");

        builder.HasIndex(product => product.IsArchived)
            .HasDatabaseName("IX_Products_IsArchived");

        // No navigation property: a product and a unit of measure are separate aggregates. The
        // relationship is declared only so that PostgreSQL enforces referential integrity.
        builder.HasOne<UnitOfMeasure>()
            .WithMany()
            .HasForeignKey(product => product.BaseUnitOfMeasureId)
            // A unit of measure a product points at must not disappear. There is no hard-delete
            // endpoint, and archiving is what replaces deletion (CLAUDE.md rule 16).
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(product => product.BaseUnitOfMeasureId)
            .HasDatabaseName("IX_Products_BaseUnitOfMeasureId");
    }
}
