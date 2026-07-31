namespace ConstructionERP.Domain.Finance;

/// <summary>
/// Which pre-existing financial position an opening entry brings into the ledger.
/// </summary>
/// <remarks>
/// Financial onboarding, not statutory accounting: an opening entry states a position the
/// company already held before it started using this application (ADR-010). It is not an
/// invoice, a tax document or a general-ledger journal.
/// </remarks>
public enum FinancialOpeningEntryType
{
    /// <summary>An amount already owed to a supplier or subcontractor.</summary>
    SupplierPayable = 1,

    /// <summary>An amount already owed by a customer.</summary>
    CustomerReceivable = 2,

    /// <summary>A cash or bank account position the account already held.</summary>
    FinancialAccountBalance = 3,
}
