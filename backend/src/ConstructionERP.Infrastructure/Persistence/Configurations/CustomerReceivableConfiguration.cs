using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class CustomerReceivableConfiguration : IEntityTypeConfiguration<CustomerReceivable>
{
    public void Configure(EntityTypeBuilder<CustomerReceivable> b)
    {
        b.ToTable("CustomerReceivables", t => t.HasCheckConstraint("CK_CustomerReceivables_Amount_Positive", @"""Amount"" > 0"));
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.ReceivableNumber).IsRequired().HasMaxLength(CustomerReceivable.ReceivableNumberMaxLength);
        b.Property(x => x.Description).IsRequired().HasMaxLength(CustomerReceivable.DescriptionMaxLength);
        b.Property(x => x.Amount).HasPrecision(Money.AmountPrecision, Money.AmountScale);
        b.Property(x => x.Currency).IsRequired().HasMaxLength(CustomerReceivable.CurrencyMaxLength);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        b.Property(x => x.SourceType).HasConversion<string>().HasMaxLength(32).IsRequired();
        b.HasIndex(x => x.ReceivableNumber).IsUnique();
        b.HasIndex(x => x.SourceDocumentId)
            .HasDatabaseName("IX_CustomerReceivables_SourceDocumentId");
        b.HasIndex(x => new { x.Status, x.ReceivableDate }); b.HasIndex(x => x.DueDate);
        b.HasIndex(x => x.CustomerPartyId); b.HasIndex(x => x.ProjectId);
        b.HasIndex(x => x.ReversalOfReceivableId)
            .IsUnique()
            .HasFilter(@"""ReversalOfReceivableId"" IS NOT NULL")
            .HasDatabaseName("IX_CustomerReceivables_ReversalOfReceivableId");
        b.HasOne<Party>().WithMany().HasForeignKey(x => x.CustomerPartyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CustomerReceivable>().WithMany().HasForeignKey(x => x.ReversalOfReceivableId).OnDelete(DeleteBehavior.Restrict);
    }
}
