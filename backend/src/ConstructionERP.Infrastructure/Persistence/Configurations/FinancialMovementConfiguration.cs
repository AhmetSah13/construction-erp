using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Inventory;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConstructionERP.Infrastructure.Persistence.Configurations;

internal sealed class FinancialMovementConfiguration : IEntityTypeConfiguration<FinancialMovement>
{
    public void Configure(EntityTypeBuilder<FinancialMovement> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable(
            "FinancialMovements",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_FinancialMovements_SignedAmount_NotZero",
                    @"""SignedAmount"" <> 0");

                // Classification is not allowed to drift from the kind. This is what stops an
                // account-only opening movement from ever being counted as a party payable or
                // receivable, even if a future code path forgets to set PositionType. There is
                // deliberately no database default on PositionType either.
                table.HasCheckConstraint(
                    "CK_FinancialMovements_PositionType_MatchesKind",
                    """
                    ("Kind" IN ('FinancialAccountOpeningBalance',
                                'FinancialAccountOpeningBalanceReversal'))
                        = ("PositionType" = 'Account')
                    AND ("Kind" IN ('ProjectMaterialIssueCost', 'ProjectMaterialIssueCostReversal',
                                    'ProjectMaterialReturnCredit',
                                    'ProjectMaterialReturnCreditReversal'))
                        = ("PositionType" = 'ProjectCost')
                    """);

                // A party position names its party; an account-only or project-cost position
                // never does (ADR-007 INV-06 amendment).
                table.HasCheckConstraint(
                    "CK_FinancialMovements_PartyId_MatchesPositionType",
                    """
                    ("PositionType" IN ('Account', 'ProjectCost')) = ("PartyId" IS NULL)
                    """);

                // An account-position movement must say which account it moved.
                table.HasCheckConstraint(
                    "CK_FinancialMovements_AccountPosition_RequiresAccount",
                    """
                    "PositionType" <> 'Account' OR "FinancialAccountId" IS NOT NULL
                    """);

                // A project-cost movement names neither an account nor an expense, and must name
                // the project it charges (ADR-007 INV-06 amendment).
                table.HasCheckConstraint(
                    "CK_FinancialMovements_ProjectCost_Shape",
                    """
                    "PositionType" <> 'ProjectCost'
                        OR ("FinancialAccountId" IS NULL AND "ExpenseId" IS NULL
                            AND "ProjectId" IS NOT NULL)
                    """);

                // An opening movement must name the opening entry that caused it. A settlement
                // movement may name one, because a payment or collection can settle an opening
                // payable or receivable instead of an expense or receivable (ADR-010). Every
                // other kind must leave the reference null.
                table.HasCheckConstraint(
                    "CK_FinancialMovements_OpeningEntry_MatchesKind",
                    """
                    CASE
                        WHEN "Kind" IN ('SupplierOpeningPayable', 'SupplierOpeningPayableReversal',
                                        'CustomerOpeningReceivable',
                                        'CustomerOpeningReceivableReversal',
                                        'FinancialAccountOpeningBalance',
                                        'FinancialAccountOpeningBalanceReversal')
                            THEN "FinancialOpeningEntryId" IS NOT NULL
                        WHEN "Kind" IN ('SupplierPaymentSettlement',
                                        'SupplierPaymentSettlementReversal',
                                        'CustomerCollectionSettlement',
                                        'CustomerCollectionSettlementReversal')
                            THEN TRUE
                        ELSE "FinancialOpeningEntryId" IS NULL
                    END
                    """);

                // A settlement movement carries exactly one settled source, mirroring the
                // exactly-one-target rule on the payment and collection rows themselves.
                table.HasCheckConstraint(
                    "CK_FinancialMovements_Settlement_HasOneSource",
                    """
                    ("Kind" NOT IN ('SupplierPaymentSettlement',
                                    'SupplierPaymentSettlementReversal')
                        OR (("ExpenseId" IS NOT NULL) <> ("FinancialOpeningEntryId" IS NOT NULL)))
                    AND ("Kind" NOT IN ('CustomerCollectionSettlement',
                                        'CustomerCollectionSettlementReversal')
                        OR (("CustomerReceivableId" IS NOT NULL)
                            <> ("FinancialOpeningEntryId" IS NOT NULL)))
                    """);

                // A supplier-return credit names the return that caused it, and only a return
                // credit may name one. The credit always belongs to a receipt-owned expense, so
                // the expense reference is required with it.
                table.HasCheckConstraint(
                    "CK_FinancialMovements_SupplierReturn_MatchesKind",
                    """
                    ("Kind" IN ('SupplierReturnCredit', 'SupplierReturnCreditReversal'))
                        = ("SupplierReturnId" IS NOT NULL)
                    AND ("Kind" NOT IN ('SupplierReturnCredit', 'SupplierReturnCreditReversal')
                        OR "ExpenseId" IS NOT NULL)
                    """);

                // A project material issue/return cost movement names the document that caused
                // it, and only that kind may name one — mirroring the supplier-return constraint
                // above (ADR-007 INV-06 amendment).
                table.HasCheckConstraint(
                    "CK_FinancialMovements_ProjectMaterial_MatchesKind",
                    """
                    ("Kind" IN ('ProjectMaterialIssueCost', 'ProjectMaterialIssueCostReversal'))
                        = ("ProjectMaterialIssueId" IS NOT NULL)
                    AND ("Kind" IN ('ProjectMaterialReturnCredit',
                                    'ProjectMaterialReturnCreditReversal'))
                        = ("ProjectMaterialReturnId" IS NOT NULL)
                    """);

                // A customer-return credit names the return that caused it, and only a return
                // credit may name one. The credit always belongs to a material-sale receivable,
                // so the receivable reference is required with it (ADR-011 INV-07).
                table.HasCheckConstraint(
                    "CK_FinancialMovements_CustomerReturn_MatchesKind",
                    """
                    ("Kind" IN ('CustomerReturnCredit', 'CustomerReturnCreditReversal'))
                        = ("CustomerReturnId" IS NOT NULL)
                    AND ("Kind" NOT IN ('CustomerReturnCredit', 'CustomerReturnCreditReversal')
                        OR "CustomerReceivableId" IS NOT NULL)
                    """);
            });

        builder.HasKey(movement => movement.Id);
        builder.Property(movement => movement.Id).ValueGeneratedNever();

        builder.Property(movement => movement.SignedAmount)
            .IsRequired()
            .HasPrecision(Money.AmountPrecision, Money.AmountScale);

        builder.Property(movement => movement.Currency)
            .IsRequired()
            .HasMaxLength(FinancialMovement.CurrencyMaxLength);

        builder.Property(movement => movement.Description)
            .IsRequired()
            .HasMaxLength(FinancialMovement.DescriptionMaxLength);

        builder.Property(movement => movement.Kind)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(64);

        builder.Property(movement => movement.PositionType)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(movement => movement.ValueDate).IsRequired();
        builder.Property(movement => movement.RecordedAtUtc).IsRequired();

        // Expense liability/reversal: at most one of each kind per expense document.
        builder.HasIndex(movement => new { movement.ExpenseId, movement.Kind })
            .IsUnique()
            .HasFilter(
                @"""Kind"" IN ('SupplierExpenseLiability', 'SupplierExpenseLiabilityReversal')")
            .HasDatabaseName("IX_FinancialMovements_ExpenseId_Kind_ExpenseEffects");

        // Payment settlement/reversal: at most one of each kind per payment document.
        builder.HasIndex(movement => new { movement.PaymentId, movement.Kind })
            .IsUnique()
            .HasFilter(@"""PaymentId"" IS NOT NULL")
            .HasDatabaseName("IX_FinancialMovements_PaymentId_Kind");

        builder.HasIndex(movement => new { movement.CustomerReceivableId, movement.Kind })
            .IsUnique()
            .HasFilter(@"""CustomerReceivableId"" IS NOT NULL AND ""Kind"" IN ('CustomerReceivable', 'CustomerReceivableReversal')")
            .HasDatabaseName("IX_FinancialMovements_CustomerReceivableId_Kind_ReceivableEffects");

        builder.HasIndex(movement => new { movement.CustomerCollectionId, movement.Kind })
            .IsUnique().HasFilter(@"""CustomerCollectionId"" IS NOT NULL")
            .HasDatabaseName("IX_FinancialMovements_CustomerCollectionId_Kind");

        // Exactly one *opening* movement per opening-entry row. Posting an entry twice, or
        // reversing it twice, cannot produce a second financial effect even if a caller races
        // the checks: the post movement points at the entry, the reversal movement at its
        // counter-record. Settlement movements are excluded from the filter on purpose — an
        // opening payable may be settled by many payments — and duplicate settlement effects are
        // prevented by the PaymentId and CustomerCollectionId unique indexes above.
        builder.HasIndex(movement => movement.FinancialOpeningEntryId)
            .IsUnique()
            .HasFilter(
                """
                "FinancialOpeningEntryId" IS NOT NULL
                AND "Kind" IN ('SupplierOpeningPayable', 'SupplierOpeningPayableReversal',
                               'CustomerOpeningReceivable', 'CustomerOpeningReceivableReversal',
                               'FinancialAccountOpeningBalance',
                               'FinancialAccountOpeningBalanceReversal')
                """)
            .HasDatabaseName("IX_FinancialMovements_FinancialOpeningEntryId");

        // Serves opening-settlement lookups from the account and statement queries.
        builder.HasIndex(movement => new { movement.FinancialOpeningEntryId, movement.Kind })
            .HasFilter(@"""FinancialOpeningEntryId"" IS NOT NULL")
            .HasDatabaseName("IX_FinancialMovements_FinancialOpeningEntryId_Kind");

        // Exactly one credit and at most one credit reversal per supplier return. This is the
        // final barrier behind the lifecycle checks: a duplicate or concurrent post/reversal
        // cannot append a second payable effect for the same return.
        builder.HasIndex(movement => new { movement.SupplierReturnId, movement.Kind })
            .IsUnique()
            .HasFilter(@"""SupplierReturnId"" IS NOT NULL")
            .HasDatabaseName("IX_FinancialMovements_SupplierReturnId_Kind");

        // Exactly one charge and at most one charge reversal per project material issue/return —
        // the final barrier behind the lifecycle checks, mirroring the supplier-return index.
        builder.HasIndex(movement => new { movement.ProjectMaterialIssueId, movement.Kind })
            .IsUnique()
            .HasFilter(@"""ProjectMaterialIssueId"" IS NOT NULL")
            .HasDatabaseName("IX_FinancialMovements_ProjectMaterialIssueId_Kind");

        builder.HasIndex(movement => new { movement.ProjectMaterialReturnId, movement.Kind })
            .IsUnique()
            .HasFilter(@"""ProjectMaterialReturnId"" IS NOT NULL")
            .HasDatabaseName("IX_FinancialMovements_ProjectMaterialReturnId_Kind");

        // Exactly one credit and at most one credit reversal per customer return — the final
        // barrier behind the lifecycle checks, mirroring the supplier-return index.
        builder.HasIndex(movement => new { movement.CustomerReturnId, movement.Kind })
            .IsUnique()
            .HasFilter(@"""CustomerReturnId"" IS NOT NULL")
            .HasDatabaseName("IX_FinancialMovements_CustomerReturnId_Kind");

        builder.HasIndex(movement => new { movement.PartyId, movement.ValueDate })
            .HasDatabaseName("IX_FinancialMovements_PartyId_ValueDate");

        builder.HasIndex(movement => new { movement.ProjectId, movement.ValueDate })
            .HasDatabaseName("IX_FinancialMovements_ProjectId_ValueDate");

        builder.HasIndex(movement => new { movement.FinancialAccountId, movement.ValueDate })
            .HasDatabaseName("IX_FinancialMovements_FinancialAccountId_ValueDate");

        builder.HasIndex(movement => movement.ExpenseId)
            .HasDatabaseName("IX_FinancialMovements_ExpenseId");

        // Optional at the column level only because account-position movements have no party;
        // CK_FinancialMovements_PartyId_MatchesPositionType keeps every party position pointing
        // at a real party.
        builder.HasOne<Party>()
            .WithMany()
            .HasForeignKey(movement => movement.PartyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(movement => movement.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<FinancialAccount>()
            .WithMany()
            .HasForeignKey(movement => movement.FinancialAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Expense>()
            .WithMany()
            .HasForeignKey(movement => movement.ExpenseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SupplierPayment>()
            .WithMany()
            .HasForeignKey(movement => movement.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CustomerReceivable>()
            .WithMany().HasForeignKey(movement => movement.CustomerReceivableId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CustomerCollection>()
            .WithMany().HasForeignKey(movement => movement.CustomerCollectionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<FinancialOpeningEntry>()
            .WithMany().HasForeignKey(movement => movement.FinancialOpeningEntryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SupplierReturn>()
            .WithMany().HasForeignKey(movement => movement.SupplierReturnId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProjectMaterialIssue>()
            .WithMany().HasForeignKey(movement => movement.ProjectMaterialIssueId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProjectMaterialReturn>()
            .WithMany().HasForeignKey(movement => movement.ProjectMaterialReturnId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CustomerReturn>()
            .WithMany().HasForeignKey(movement => movement.CustomerReturnId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
