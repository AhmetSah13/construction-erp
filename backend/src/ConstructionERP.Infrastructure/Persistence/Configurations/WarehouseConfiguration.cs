using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    /// <summary>
    /// The moment the initial migration's seed row is stamped with. Fixed rather than
    /// <c>DateTime.UtcNow</c>, so the generated migration is deterministic and does not appear
    /// to change every time the model is rebuilt.
    /// </summary>
    private static readonly DateTime SeedTimestampUtc = new(2026, 8, 2, 0, 0, 0, DateTimeKind.Utc);

    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Warehouses");

        builder.HasKey(warehouse => warehouse.Id);

        builder.Property(warehouse => warehouse.Id).ValueGeneratedNever();

        builder.Property(warehouse => warehouse.Code)
            .IsRequired()
            .HasMaxLength(Warehouse.CodeMaxLength);

        builder.Property(warehouse => warehouse.NormalizedCode)
            .IsRequired()
            .HasMaxLength(Warehouse.CodeMaxLength);

        builder.Property(warehouse => warehouse.Name)
            .IsRequired()
            .HasMaxLength(Warehouse.NameMaxLength);

        builder.Property(warehouse => warehouse.IsArchived).IsRequired();
        builder.Property(warehouse => warehouse.CreatedAtUtc).IsRequired();
        builder.Property(warehouse => warehouse.UpdatedAtUtc).IsRequired();

        // Case-insensitive uniqueness of the warehouse code, enforced by the database rather
        // than by a read-then-write check that two concurrent requests can both pass.
        builder.HasIndex(warehouse => warehouse.NormalizedCode)
            .IsUnique()
            .HasDatabaseName("IX_Warehouses_NormalizedCode");

        builder.HasIndex(warehouse => warehouse.IsArchived)
            .HasDatabaseName("IX_Warehouses_IsArchived");

        // ADR-011: the architecture supports multiple warehouses, but the initial setup must
        // ship with exactly one default warehouse so the system is usable from first run. A
        // fixed id/code/name keeps this seed idempotent and identical across every environment.
        builder.HasData(new
        {
            Id = Warehouse.DefaultId,
            Code = Warehouse.DefaultCode,
            NormalizedCode = Warehouse.NormalizeCode(Warehouse.DefaultCode),
            Name = Warehouse.DefaultName,
            IsArchived = false,
            CreatedAtUtc = SeedTimestampUtc,
            UpdatedAtUtc = SeedTimestampUtc,
        });
    }
}
