using ConstructionERP.Domain.Parties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class PartyConfiguration : IEntityTypeConfiguration<Party>
{
    public void Configure(EntityTypeBuilder<Party> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Parties");

        builder.HasKey(party => party.Id);

        builder.Property(party => party.Id).ValueGeneratedNever();

        builder.Property(party => party.DisplayName)
            .IsRequired()
            .HasMaxLength(Party.DisplayNameMaxLength);

        // Stored as text rather than as an integer so that a row is readable in psql and a
        // reordered enum cannot silently change the meaning of existing data.
        builder.Property(party => party.Kind)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(party => party.TaxNumber).HasMaxLength(Party.TaxNumberMaxLength);
        builder.Property(party => party.TaxOffice).HasMaxLength(Party.TaxOfficeMaxLength);
        builder.Property(party => party.Email).HasMaxLength(Party.EmailMaxLength);
        builder.Property(party => party.Phone).HasMaxLength(Party.PhoneMaxLength);
        builder.Property(party => party.Address).HasMaxLength(Party.AddressMaxLength);

        builder.Property(party => party.IsArchived).IsRequired();
        builder.Property(party => party.CreatedAtUtc).IsRequired();
        builder.Property(party => party.UpdatedAtUtc).IsRequired();

        // Every list request filters on IsArchived and orders by DisplayName, so the composite
        // index serves both halves of the default query.
        builder.HasIndex(party => new { party.IsArchived, party.DisplayName })
            .HasDatabaseName("IX_Parties_IsArchived_DisplayName");

        builder.HasMany(party => party.RoleAssignments)
            .WithOne()
            .HasForeignKey(assignment => assignment.PartyId)
            .OnDelete(DeleteBehavior.Cascade);

        // The collection is exposed as IReadOnlyCollection, so Entity Framework Core has to
        // read and write the backing field rather than the property.
        builder.Metadata
            .FindNavigation(nameof(Party.RoleAssignments))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);

        // Computed from the assignments; not a column.
        builder.Ignore(party => party.Roles);
        builder.Ignore(party => party.IsAssignable);
    }
}

internal sealed class PartyRoleAssignmentConfiguration : IEntityTypeConfiguration<PartyRoleAssignment>
{
    public void Configure(EntityTypeBuilder<PartyRoleAssignment> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("PartyRoles");

        // The composite primary key is what makes a duplicate role impossible in the database
        // as well as in the entity.
        builder.HasKey(assignment => new { assignment.PartyId, assignment.Role });

        builder.Property(assignment => assignment.Role)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        // "Every supplier" is a common query and has no other supporting index, because the
        // primary key is led by PartyId.
        builder.HasIndex(assignment => assignment.Role)
            .HasDatabaseName("IX_PartyRoles_Role");
    }
}
