using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// Readable statement labels for movement kinds.
/// </summary>
/// <remarks>
/// Statement rows still carry the raw <see cref="FinancialMovementKind"/> so that callers can
/// branch on it, but a statement is read by people: "Opening balance" is what belongs in the
/// row, not <c>SupplierOpeningPayable</c>.
/// </remarks>
public static class FinancialMovementLabels
{
    public static string For(FinancialMovementKind kind) => kind switch
    {
        FinancialMovementKind.SupplierExpenseLiability => "Expense",
        FinancialMovementKind.SupplierExpenseLiabilityReversal => "Expense reversal",
        FinancialMovementKind.SupplierPaymentSettlement => "Payment",
        FinancialMovementKind.SupplierPaymentSettlementReversal => "Payment reversal",
        FinancialMovementKind.CustomerReceivable => "Receivable",
        FinancialMovementKind.CustomerReceivableReversal => "Receivable reversal",
        FinancialMovementKind.CustomerCollectionSettlement => "Collection",
        FinancialMovementKind.CustomerCollectionSettlementReversal => "Collection reversal",
        FinancialMovementKind.SupplierOpeningPayable => "Opening balance",
        FinancialMovementKind.SupplierOpeningPayableReversal => "Opening balance reversal",
        FinancialMovementKind.CustomerOpeningReceivable => "Opening balance",
        FinancialMovementKind.CustomerOpeningReceivableReversal => "Opening balance reversal",
        FinancialMovementKind.FinancialAccountOpeningBalance => "Opening balance",
        FinancialMovementKind.FinancialAccountOpeningBalanceReversal => "Opening balance reversal",
        FinancialMovementKind.SupplierReturnCredit => "Supplier return",
        FinancialMovementKind.SupplierReturnCreditReversal => "Supplier return reversal",
        _ => kind.ToString(),
    };
}
