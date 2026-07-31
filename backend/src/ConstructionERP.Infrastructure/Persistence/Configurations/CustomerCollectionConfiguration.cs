using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class CustomerCollectionConfiguration : IEntityTypeConfiguration<CustomerCollection>
{
    public void Configure(EntityTypeBuilder<CustomerCollection> b)
    {
        b.ToTable("CustomerCollections", t => t.HasCheckConstraint("CK_CustomerCollections_Amount_Positive", @"""Amount"" > 0"));
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.CollectionNumber).IsRequired().HasMaxLength(CustomerCollection.CollectionNumberMaxLength);
        b.Property(x => x.Description).HasMaxLength(CustomerCollection.DescriptionMaxLength);
        b.Property(x => x.Amount).HasPrecision(Money.AmountPrecision, Money.AmountScale);
        b.Property(x => x.Currency).IsRequired().HasMaxLength(CustomerCollection.CurrencyMaxLength);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        b.HasIndex(x => x.CollectionNumber).IsUnique(); b.HasIndex(x => new { x.Status, x.CollectionDate });
        b.HasIndex(x => x.CustomerReceivableId); b.HasIndex(x => x.CustomerPartyId);
        b.HasIndex(x => x.FinancialAccountId); b.HasIndex(x => x.ReversalOfCollectionId);
        b.HasOne<CustomerReceivable>().WithMany().HasForeignKey(x => x.CustomerReceivableId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Party>().WithMany().HasForeignKey(x => x.CustomerPartyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => x.FinancialAccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CustomerCollection>().WithMany().HasForeignKey(x => x.ReversalOfCollectionId).OnDelete(DeleteBehavior.Restrict);
    }
}
