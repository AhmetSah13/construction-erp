using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class ProjectMaterialReturnConfiguration
    : IEntityTypeConfiguration<ProjectMaterialReturn>
{
    public void Configure(EntityTypeBuilder<ProjectMaterialReturn> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ProjectMaterialReturns", table =>
        {
            table.HasCheckConstraint(
                "CK_ProjectMaterialReturns_StatusTimestamps",
                "((\"Status\" = 'Draft' AND \"PostedAtUtc\" IS NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Posted' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Reversed' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NOT NULL))");
        });

        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.ReturnNumber)
            .HasMaxLength(ProjectMaterialReturn.ReturnNumberMaxLength)
            .IsRequired();
        builder.Property(item => item.ReturnDate).IsRequired();
        builder.Property(item => item.Note)
            .HasMaxLength(ProjectMaterialReturn.NoteMaxLength);
        builder.Property(item => item.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(item => item.CreatedAtUtc).IsRequired();
        builder.Property(item => item.UpdatedAtUtc).IsRequired();

        builder.HasIndex(item => item.ReturnNumber)
            .IsUnique()
            .HasDatabaseName("UX_ProjectMaterialReturns_ReturnNumber");
        builder.HasIndex(item => new { item.Status, item.ReturnDate })
            .HasDatabaseName("IX_ProjectMaterialReturns_Status_ReturnDate");
        builder.HasIndex(item => item.ProjectMaterialIssueId)
            .HasDatabaseName("IX_ProjectMaterialReturns_ProjectMaterialIssueId");
        builder.HasIndex(item => item.ProjectId)
            .HasDatabaseName("IX_ProjectMaterialReturns_ProjectId");
        builder.HasIndex(item => item.WarehouseId)
            .HasDatabaseName("IX_ProjectMaterialReturns_WarehouseId");

        builder.HasOne<ProjectMaterialIssue>()
            .WithMany()
            .HasForeignKey(item => item.ProjectMaterialIssueId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(item => item.ProjectId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(item => item.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        builder.HasMany(item => item.Lines)
            .WithOne()
            .HasForeignKey(line => line.ProjectMaterialReturnId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ProjectMaterialReturnLineConfiguration
    : IEntityTypeConfiguration<ProjectMaterialReturnLine>
{
    public void Configure(EntityTypeBuilder<ProjectMaterialReturnLine> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ProjectMaterialReturnLines", table =>
        {
            table.HasCheckConstraint(
                "CK_ProjectMaterialReturnLines_PositiveQuantity",
                "\"Quantity\" > 0");
            table.HasCheckConstraint(
                "CK_ProjectMaterialReturnLines_PositiveUnitCost",
                "\"UnitCost\" > 0");

            // Null until the return posts; never negative. A credit above the source issue
            // line's frozen LineCost is prevented by the allocation taken under the issue-line
            // lock, which the database cannot express as a row-local constraint.
            table.HasCheckConstraint(
                "CK_ProjectMaterialReturnLines_CreditedCost",
                "\"CreditedCost\" IS NULL OR \"CreditedCost\" >= 0");
        });

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.Quantity)
            .HasPrecision(StockMovement.QuantityPrecision, StockMovement.QuantityScale)
            .IsRequired();
        builder.Property(line => line.UnitCost)
            .HasPrecision(StockCostEntry.QuantityPrecision, GoodsReceipt.UnitPriceScale)
            .IsRequired();
        builder.Property(line => line.CreditedCost)
            .HasPrecision(StockCostEntry.ValuePrecision, StockCostEntry.ValueScale);

        builder.HasOne<ProjectMaterialIssueLine>()
            .WithMany()
            .HasForeignKey(line => line.ProjectMaterialIssueLineId)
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

        builder.HasIndex(line => new { line.ProjectMaterialReturnId, line.ProjectMaterialIssueLineId })
            .IsUnique()
            .HasDatabaseName("UX_ProjectMaterialReturnLines_Return_IssueLine");
        builder.HasIndex(line => line.ProjectMaterialIssueLineId)
            .HasDatabaseName("IX_ProjectMaterialReturnLines_ProjectMaterialIssueLineId");
        builder.HasIndex(line => line.ProductId)
            .HasDatabaseName("IX_ProjectMaterialReturnLines_ProductId");
        builder.HasIndex(line => line.UnitOfMeasureId)
            .HasDatabaseName("IX_ProjectMaterialReturnLines_UnitOfMeasureId");
    }
}
