import type { FinancialAccountMovementRow } from './financeSummariesApi';

function id(value: string | null | undefined): string | null {
  return value != null && value !== '' ? value : null;
}

/**
 * Destination for the movement reference, based on movement type and the
 * authoritative related ids the API returned.
 *
 * The reference *number* never decides the destination: a settlement row whose
 * visible text starts with "EXP-" is still a payment, and a row missing the id
 * its route needs is rendered as plain text rather than pointed somewhere it
 * might not belong.
 */
export function movementReferenceHref(row: FinancialAccountMovementRow): string | null {
  switch (row.movementType) {
    case 'SupplierPaymentSettlement':
    case 'SupplierPaymentSettlementReversal': {
      const paymentId = id(row.supplierPaymentId);

      return paymentId === null ? null : `/payments/${paymentId}`;
    }
    // An account opening has no party, no expense and no receivable; the opening
    // entry is the only authoritative record behind it.
    case 'FinancialAccountOpeningBalance':
    case 'FinancialAccountOpeningBalanceReversal':
    case 'SupplierOpeningPayable':
    case 'SupplierOpeningPayableReversal':
    case 'CustomerOpeningReceivable':
    case 'CustomerOpeningReceivableReversal': {
      const openingEntryId = id(row.financialOpeningEntryId);

      return openingEntryId === null ? null : `/opening-entries/${openingEntryId}`;
    }
    case 'SupplierExpenseLiability':
    case 'SupplierExpenseLiabilityReversal': {
      const expenseId = id(row.expenseId);

      return expenseId === null ? null : `/expenses/${expenseId}`;
    }
    case 'CustomerCollectionSettlement':
    case 'CustomerCollectionSettlementReversal': {
      const collectionId = id(row.customerCollectionId);

      return collectionId === null ? null : `/customer-collections/${collectionId}`;
    }
    case 'CustomerReceivable':
    case 'CustomerReceivableReversal': {
      const receivableId = id(row.customerReceivableId);

      return receivableId === null ? null : `/customer-receivables/${receivableId}`;
    }
    // These kinds settle a party or project position, never a cash/bank account, so
    // they cannot appear in a financial account's own activity feed; kept here only
    // so the switch stays exhaustive against the full FinancialMovementKind union.
    case 'SupplierReturnCredit':
    case 'SupplierReturnCreditReversal':
    case 'ProjectMaterialIssueCost':
    case 'ProjectMaterialIssueCostReversal':
    case 'ProjectMaterialReturnCredit':
    case 'ProjectMaterialReturnCreditReversal':
    case 'CustomerReturnCredit':
    case 'CustomerReturnCreditReversal':
      return null;
  }
}
