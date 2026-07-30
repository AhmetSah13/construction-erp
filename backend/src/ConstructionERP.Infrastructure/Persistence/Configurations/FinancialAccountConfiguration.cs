using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Parties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class FinancialAccountConfiguration : IEntityTypeConfiguration<FinancialAccount>
{
    public void Configure(EntityTypeBuilder<FinancialAccount> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("FinancialAccounts");

        builder.HasKey(account => account.Id);
        builder.Property(account => account.Id).ValueGeneratedNever();

        builder.Property(account => account.Code)
            .IsRequired()
            .HasMaxLength(FinancialAccount.CodeMaxLength);

        builder.Property(account => account.NormalizedCode)
            .IsRequired()
            .HasMaxLength(FinancialAccount.CodeMaxLength);

        builder.Property(account => account.Name)
            .IsRequired()
            .HasMaxLength(FinancialAccount.NameMaxLength);

        builder.Property(account => account.Type)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(16);

        builder.Property(account => account.Currency)
            .IsRequired()
            .HasMaxLength(FinancialAccount.CurrencyMaxLength);

        builder.Property(account => account.IsArchived).IsRequired();
        builder.Property(account => account.CreatedAtUtc).IsRequired();
        builder.Property(account => account.UpdatedAtUtc).IsRequired();

        builder.HasIndex(account => account.NormalizedCode)
            .IsUnique()
            .HasDatabaseName("IX_FinancialAccounts_NormalizedCode");

        builder.HasIndex(account => new { account.IsArchived, account.Type })
            .HasDatabaseName("IX_FinancialAccounts_IsArchived_Type");
    }
}
