namespace ConstructionERP.Domain.Finance;

/// <summary>
/// Why a financial movement exists. The type, together with the signed amount, is what later
/// balance queries will sum — not a mutable column on Party, Project or FinancialAccount.
/// </summary>
public enum FinancialMovementKind
{
    /// <summary>A posted expense increased what the company owes a supplier.</summary>
    SupplierExpenseLiability = 1,

    /// <summary>A reversal cancelled a previously posted supplier expense liability.</summary>
    SupplierExpenseLiabilityReversal = 2,

    /// <summary>
    /// A posted supplier payment reduced what the company owes (and recorded a cash/bank outflow).
    /// </summary>
    SupplierPaymentSettlement = 3,

    /// <summary>A payment reversal restored the previously settled liability.</summary>
    SupplierPaymentSettlementReversal = 4,
}
