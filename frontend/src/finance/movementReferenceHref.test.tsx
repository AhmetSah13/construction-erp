import { describe, expect, it } from 'vitest';

import type { FinancialAccountMovementRow } from './financeSummariesApi';
import { movementReferenceHref } from './movementReference';

const expenseId = '0198f2d0-0000-7000-8000-000000000403';
const paymentId = '0198f2d0-0000-7000-8000-000000000501';

function row(
  overrides: Partial<FinancialAccountMovementRow> &
    Pick<FinancialAccountMovementRow, 'movementType' | 'referenceNumber'>,
): FinancialAccountMovementRow {
  return {
    movementId: '0198f2d0-0000-7000-8000-000000000402',
    date: '2026-07-30',
    description: 'Sample',
    partyId: null,
    partyDisplayName: null,
    expenseId,
    expenseNumber: 'EXP-1',
    signedAmount: -40_000,
    outflow: 40_000,
    reversedOutflow: 0,
    ...overrides,
  };
}

describe('movementReferenceHref', () => {
  it('does not invent an expense link for payment settlements without paymentId', () => {
    expect(
      movementReferenceHref(
        row({
          movementType: 'SupplierPaymentSettlement',
          referenceNumber: 'PAY-1',
        }),
      ),
    ).toBeNull();

    expect(
      movementReferenceHref(
        row({
          movementType: 'SupplierPaymentSettlementReversal',
          referenceNumber: 'PAY-1-REV',
          paymentId: null,
        }),
      ),
    ).toBeNull();
  });

  it('links payment settlements to /payments when paymentId is authoritative', () => {
    expect(
      movementReferenceHref(
        row({
          movementType: 'SupplierPaymentSettlement',
          referenceNumber: 'PAY-1',
          paymentId,
        }),
      ),
    ).toBe(`/payments/${paymentId}`);

    expect(
      movementReferenceHref(
        row({
          movementType: 'SupplierPaymentSettlementReversal',
          referenceNumber: 'PAY-1-REV',
          paymentId,
        }),
      ),
    ).toBe(`/payments/${paymentId}`);
  });

  it('links expense-liability movements to the expense detail page', () => {
    expect(
      movementReferenceHref(
        row({
          movementType: 'SupplierExpenseLiability',
          referenceNumber: 'EXP-1',
        }),
      ),
    ).toBe(`/expenses/${expenseId}`);

    expect(
      movementReferenceHref(
        row({
          movementType: 'SupplierExpenseLiabilityReversal',
          referenceNumber: 'EXP-1',
        }),
      ),
    ).toBe(`/expenses/${expenseId}`);
  });

  it('does not choose the destination from the reference-number prefix', () => {
    // A settlement row whose visible text looks like an expense number still needs paymentId.
    expect(
      movementReferenceHref(
        row({
          movementType: 'SupplierPaymentSettlement',
          referenceNumber: 'EXP-LOOKALIKE',
        }),
      ),
    ).toBeNull();
  });
});
