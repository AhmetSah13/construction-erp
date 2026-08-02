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

    /// <summary>A posted operational receivable increased what a customer owes.</summary>
    CustomerReceivable = 5,

    /// <summary>A receivable reversal cancelled the customer amount owed.</summary>
    CustomerReceivableReversal = 6,

    /// <summary>A posted customer collection reduced the customer amount owed.</summary>
    CustomerCollectionSettlement = 7,

    /// <summary>A collection reversal restored the customer amount owed.</summary>
    CustomerCollectionSettlementReversal = 8,

    /// <summary>
    /// A posted opening entry brought a pre-existing supplier liability into the ledger.
    /// </summary>
    SupplierOpeningPayable = 9,

    /// <summary>An opening reversal cancelled that pre-existing supplier liability.</summary>
    SupplierOpeningPayableReversal = 10,

    /// <summary>
    /// A posted opening entry brought a pre-existing customer receivable into the ledger.
    /// </summary>
    CustomerOpeningReceivable = 11,

    /// <summary>An opening reversal cancelled that pre-existing customer receivable.</summary>
    CustomerOpeningReceivableReversal = 12,

    /// <summary>
    /// A posted opening entry brought a pre-existing cash or bank account position into the
    /// ledger. The amount is signed: an account may begin overdrawn.
    /// </summary>
    FinancialAccountOpeningBalance = 13,

    /// <summary>An opening reversal cancelled that pre-existing account position.</summary>
    FinancialAccountOpeningBalanceReversal = 14,

    /// <summary>
    /// A posted supplier return reduced the payable raised by the goods receipt it returns
    /// against. The credit belongs to that receipt's expense; it is not a refund.
    /// </summary>
    SupplierReturnCredit = 15,

    /// <summary>A supplier-return reversal restored the previously credited payable.</summary>
    SupplierReturnCreditReversal = 16,
}
