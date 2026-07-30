namespace ConstructionERP.Domain.Finance;

/// <summary>
/// Why a financial movement exists. The type, together with the signed amount, is what later
/// balance queries will sum — not a mutable column on Party or Project.
/// </summary>
public enum FinancialMovementKind
{
    /// <summary>A posted expense increased what the company owes a supplier.</summary>
    SupplierExpenseLiability = 1,

    /// <summary>A reversal cancelled a previously posted supplier expense liability.</summary>
    SupplierExpenseLiabilityReversal = 2,
}
