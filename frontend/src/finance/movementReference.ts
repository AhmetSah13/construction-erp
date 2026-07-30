import type { FinancialAccountMovementRow } from './financeSummariesApi';

/**
 * Destination for the movement reference, based on movement type and related IDs.
 *
 * Payment settlement rows must not link via expenseId. The account-movements API
 * does not currently return paymentId, so those references stay plain text until
 * the backend exposes it.
 */
export function movementReferenceHref(row: FinancialAccountMovementRow): string | null {
  switch (row.movementType) {
    case 'SupplierPaymentSettlement':
    case 'SupplierPaymentSettlementReversal':
      return row.paymentId != null && row.paymentId !== '' ? `/payments/${row.paymentId}` : null;
    case 'SupplierExpenseLiability':
    case 'SupplierExpenseLiabilityReversal':
      return `/expenses/${row.expenseId}`;
  }
}
