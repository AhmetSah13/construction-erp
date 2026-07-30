using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable(
            "Projects",
            table => table.HasCheckConstraint(
                "CK_Projects_ExpectedEndDate_NotBeforeStartDate",
                @"""ExpectedEndDate"" IS NULL OR ""StartDate"" IS NULL OR ""ExpectedEndDate"" >= ""StartDate"""));

        builder.HasKey(project => project.Id);

        builder.Property(project => project.Id).ValueGeneratedNever();

        builder.Property(project => project.Code)
            .IsRequired()
            .HasMaxLength(Project.CodeMaxLength);

        builder.Property(project => project.NormalizedCode)
            .IsRequired()
            .HasMaxLength(Project.CodeMaxLength);

        builder.Property(project => project.Name)
            .IsRequired()
            .HasMaxLength(Project.NameMaxLength);

        builder.Property(project => project.Location).HasMaxLength(Project.LocationMaxLength);

        // Stored as text rather than as an integer so that a row is readable in psql and a
        // reordered enum cannot silently change the meaning of existing data.
        builder.Property(project => project.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(project => project.IsArchived).IsRequired();
        builder.Property(project => project.CreatedAtUtc).IsRequired();
        builder.Property(project => project.UpdatedAtUtc).IsRequired();

        // Case-insensitive uniqueness of the project code, enforced by the database rather
        // than by a read-then-write check that two concurrent requests can both pass.
        builder.HasIndex(project => project.NormalizedCode)
            .IsUnique()
            .HasDatabaseName("IX_Projects_NormalizedCode");

        // The default list request filters on IsArchived and frequently narrows by Status.
        builder.HasIndex(project => new { project.IsArchived, project.Status })
            .HasDatabaseName("IX_Projects_IsArchived_Status");

        // No navigation property: a project and a party are separate aggregates. The
        // relationship is declared only so that PostgreSQL enforces referential integrity.
        builder.HasOne<Party>()
            .WithMany()
            .HasForeignKey(project => project.CustomerPartyId)
            // A party that a project points at must not disappear. There is no hard-delete
            // endpoint, and archiving is what replaces deletion (CLAUDE.md rule 16).
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(project => project.CustomerPartyId)
            .HasDatabaseName("IX_Projects_CustomerPartyId");
    }
}
