namespace ConstructionERP.Domain.Finance;

/// <summary>The operational position a movement affects.</summary>
/// <remarks>
/// <para>
/// <see cref="Payable"/> and <see cref="Receivable"/> are party current-account positions and
/// are what the supplier and customer statements sum. <see cref="Account"/> exists so that a
/// movement whose only subject is a cash or bank account — an opening balance and its reversal
/// — is never mistaken for something a party owes or is owed (ADR-010).
/// </para>
/// <para>
/// A supplier payment and a customer collection touch an account too, but they settle a party
/// position, so they keep their <see cref="Payable"/> or <see cref="Receivable"/>
/// classification. Account totals are selected by <c>FinancialAccountId</c>, not by this enum.
/// </para>
/// </remarks>
public enum FinancialPositionType
{
    /// <summary>What the company owes a party.</summary>
    Payable,

    /// <summary>What a party owes the company.</summary>
    Receivable,

    /// <summary>A cash or bank account position with no party current-account effect.</summary>
    Account,

    /// <summary>
    /// A project's material cost position: no party, no account, no expense. Project material
    /// issue and return are internal cost events with no counterparty (ADR-007 INV-06 amendment).
    /// </summary>
    ProjectCost,
}
