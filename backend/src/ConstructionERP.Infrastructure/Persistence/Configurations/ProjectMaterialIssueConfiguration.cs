using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class ProjectMaterialIssueConfiguration : IEntityTypeConfiguration<ProjectMaterialIssue>
{
    public void Configure(EntityTypeBuilder<ProjectMaterialIssue> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ProjectMaterialIssues", table =>
        {
            table.HasCheckConstraint(
                "CK_ProjectMaterialIssues_StatusTimestamps",
                "((\"Status\" = 'Draft' AND \"PostedAtUtc\" IS NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Posted' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NULL) " +
                "OR (\"Status\" = 'Reversed' AND \"PostedAtUtc\" IS NOT NULL AND \"ReversedAtUtc\" IS NOT NULL))");
        });

        builder.HasKey(issue => issue.Id);
        builder.Property(issue => issue.Id).ValueGeneratedNever();
        builder.Property(issue => issue.IssueNumber)
            .HasMaxLength(ProjectMaterialIssue.IssueNumberMaxLength)
            .IsRequired();
        builder.Property(issue => issue.IssueDate).IsRequired();
        builder.Property(issue => issue.Note)
            .HasMaxLength(ProjectMaterialIssue.NoteMaxLength);
        builder.Property(issue => issue.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(issue => issue.CreatedAtUtc).IsRequired();
        builder.Property(issue => issue.UpdatedAtUtc).IsRequired();

        builder.HasIndex(issue => issue.IssueNumber)
            .IsUnique()
            .HasDatabaseName("UX_ProjectMaterialIssues_IssueNumber");
        builder.HasIndex(issue => new { issue.Status, issue.IssueDate })
            .HasDatabaseName("IX_ProjectMaterialIssues_Status_IssueDate");
        builder.HasIndex(issue => issue.ProjectId)
            .HasDatabaseName("IX_ProjectMaterialIssues_ProjectId");
        builder.HasIndex(issue => issue.WarehouseId)
            .HasDatabaseName("IX_ProjectMaterialIssues_WarehouseId");

        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(issue => issue.ProjectId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(issue => issue.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        builder.HasMany(issue => issue.Lines)
            .WithOne()
            .HasForeignKey(line => line.ProjectMaterialIssueId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(issue => issue.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ProjectMaterialIssueLineConfiguration
    : IEntityTypeConfiguration<ProjectMaterialIssueLine>
{
    public void Configure(EntityTypeBuilder<ProjectMaterialIssueLine> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ProjectMaterialIssueLines", table =>
        {
            table.HasCheckConstraint(
                "CK_ProjectMaterialIssueLines_PositiveQuantity",
                "\"Quantity\" > 0");

            // Null while Draft; positive once posted. The line freezes exactly once, which
            // ProjectMaterialIssueLine.Freeze enforces in the domain — the database only rules
            // out a negative or zero frozen figure.
            table.HasCheckConstraint(
                "CK_ProjectMaterialIssueLines_UnitCost",
                "\"UnitCost\" IS NULL OR \"UnitCost\" > 0");
            table.HasCheckConstraint(
                "CK_ProjectMaterialIssueLines_LineCost",
                "\"LineCost\" IS NULL OR \"LineCost\" > 0");
            table.HasCheckConstraint(
                "CK_ProjectMaterialIssueLines_CostTogether",
                "(\"UnitCost\" IS NULL) = (\"LineCost\" IS NULL)");
        });

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.Quantity)
            .HasPrecision(StockMovement.QuantityPrecision, StockMovement.QuantityScale)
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

        builder.HasIndex(line => line.ProjectMaterialIssueId)
            .HasDatabaseName("IX_ProjectMaterialIssueLines_ProjectMaterialIssueId");
        builder.HasIndex(line => line.ProductId)
            .HasDatabaseName("IX_ProjectMaterialIssueLines_ProductId");
        builder.HasIndex(line => line.UnitOfMeasureId)
            .HasDatabaseName("IX_ProjectMaterialIssueLines_UnitOfMeasureId");
    }
}
