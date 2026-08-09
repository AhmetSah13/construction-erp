using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class UnitOfMeasureConfiguration : IEntityTypeConfiguration<UnitOfMeasure>
{
    public void Configure(EntityTypeBuilder<UnitOfMeasure> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("UnitsOfMeasure");

        builder.HasKey(unitOfMeasure => unitOfMeasure.Id);

        builder.Property(unitOfMeasure => unitOfMeasure.Id).ValueGeneratedNever();

        builder.Property(unitOfMeasure => unitOfMeasure.Code)
            .IsRequired()
            .HasMaxLength(UnitOfMeasure.CodeMaxLength);

        builder.Property(unitOfMeasure => unitOfMeasure.NormalizedCode)
            .IsRequired()
            .HasMaxLength(UnitOfMeasure.CodeMaxLength);

        builder.Property(unitOfMeasure => unitOfMeasure.Name)
            .IsRequired()
            .HasMaxLength(UnitOfMeasure.NameMaxLength);

        builder.Property(unitOfMeasure => unitOfMeasure.QuantityScale)
            .IsRequired();

        builder.Property(unitOfMeasure => unitOfMeasure.IsArchived).IsRequired();
        builder.Property(unitOfMeasure => unitOfMeasure.CreatedAtUtc).IsRequired();
        builder.Property(unitOfMeasure => unitOfMeasure.UpdatedAtUtc).IsRequired();

        // Case-insensitive uniqueness of the unit code, enforced by the database rather than by
        // a read-then-write check that two concurrent requests can both pass.
        builder.HasIndex(unitOfMeasure => unitOfMeasure.NormalizedCode)
            .IsUnique()
            .HasDatabaseName("IX_UnitsOfMeasure_NormalizedCode");

        builder.HasIndex(unitOfMeasure => unitOfMeasure.IsArchived)
            .HasDatabaseName("IX_UnitsOfMeasure_IsArchived");

        builder.ToTable(table => table.HasCheckConstraint(
            "CK_UnitsOfMeasure_QuantityScale",
            $"\"QuantityScale\" BETWEEN {UnitOfMeasure.MinQuantityScale} AND {UnitOfMeasure.MaxQuantityScale}"));
    }
}
