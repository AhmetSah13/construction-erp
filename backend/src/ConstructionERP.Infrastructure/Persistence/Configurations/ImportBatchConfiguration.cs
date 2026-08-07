using ConstructionERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class ImportBatchConfiguration : IEntityTypeConfiguration<ImportBatch>
{
    public void Configure(EntityTypeBuilder<ImportBatch> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ImportBatches");
        builder.HasKey(batch => batch.Id);
        builder.Property(batch => batch.Id).ValueGeneratedNever();
        builder.Property(batch => batch.Kind).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(batch => batch.ContentHash)
            .HasMaxLength(ImportBatch.ContentHashLength)
            .IsFixedLength()
            .IsRequired();
        builder.Property(batch => batch.FileName)
            .HasMaxLength(ImportBatch.FileNameMaxLength)
            .IsRequired();
        builder.Property(batch => batch.RowCount).IsRequired();
        builder.Property(batch => batch.CreatedCount).IsRequired();
        builder.Property(batch => batch.AlreadyImportedCount).IsRequired();
        builder.Property(batch => batch.ResultSummary)
            .HasMaxLength(ImportBatch.ResultSummaryMaxLength)
            .IsRequired();
        builder.Property(batch => batch.CreatedAtUtc).IsRequired();

        // The idempotency guard the application relies on: the same content run through the
        // same import template resolves to the same batch, so a repeat upload is recognised
        // rather than reapplied.
        builder.HasIndex(batch => new { batch.Kind, batch.ContentHash })
            .IsUnique()
            .HasDatabaseName("UX_ImportBatches_Kind_ContentHash");

        builder.HasOne<StockDocument>()
            .WithMany()
            .HasForeignKey(batch => batch.StockDocumentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
