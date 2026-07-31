import { describe, expect, it } from 'vitest';

import type { FinancialAccountMovementRow } from './financeSummariesApi';
import { movementReferenceHref } from './movementReference';

const expenseId = '0198f2d0-0000-7000-8000-000000000403';
const supplierPaymentId = '0198f2d0-0000-7000-8000-000000000501';
const customerReceivableId = '0198f2d0-0000-7000-8000-000000000601';
const customerCollectionId = '0198f2d0-0000-7000-8000-000000000701';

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
    inflow: 0,
    reversedInflow: 0,
    outflow: 40_000,
    reversedOutflow: 0,
    ...overrides,
  };
}

describe('movementReferenceHref', () => {
  it('does not invent an expense link for payment settlements without supplierPaymentId', () => {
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
          supplierPaymentId: null,
        }),
      ),
    ).toBeNull();
  });

  it('links payment settlements to /payments when supplierPaymentId is authoritative', () => {
    expect(
      movementReferenceHref(
        row({
          movementType: 'SupplierPaymentSettlement',
          referenceNumber: 'PAY-1',
          supplierPaymentId,
        }),
      ),
    ).toBe(`/payments/${supplierPaymentId}`);

    expect(
      movementReferenceHref(
        row({
          movementType: 'SupplierPaymentSettlementReversal',
          referenceNumber: 'PAY-1-REV',
          supplierPaymentId,
        }),
      ),
    ).toBe(`/payments/${supplierPaymentId}`);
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

  it('links customer collections to /customer-collections by authoritative id', () => {
    expect(
      movementReferenceHref(
        row({
          movementType: 'CustomerCollectionSettlement',
          referenceNumber: 'COL-1',
          customerCollectionId,
        }),
      ),
    ).toBe(`/customer-collections/${customerCollectionId}`);

    expect(
      movementReferenceHref(
        row({
          movementType: 'CustomerCollectionSettlementReversal',
          referenceNumber: 'COL-1-REV',
          customerCollectionId,
        }),
      ),
    ).toBe(`/customer-collections/${customerCollectionId}`);
  });

  it('links customer receivable movements to /customer-receivables by authoritative id', () => {
    expect(
      movementReferenceHref(
        row({
          movementType: 'CustomerReceivable',
          referenceNumber: 'REC-1',
          customerReceivableId,
        }),
      ),
    ).toBe(`/customer-receivables/${customerReceivableId}`);
  });

  it('renders plain text when the authoritative customer id is absent', () => {
    expect(
      movementReferenceHref(
        row({
          movementType: 'CustomerCollectionSettlement',
          referenceNumber: 'COL-1',
        }),
      ),
    ).toBeNull();

    expect(
      movementReferenceHref(
        row({
          movementType: 'CustomerReceivable',
          referenceNumber: 'REC-1',
          customerReceivableId: null,
        }),
      ),
    ).toBeNull();
  });

  it('does not choose the destination from the reference-number prefix', () => {
    // A settlement row whose visible text looks like an expense number still needs
    // supplierPaymentId, and a collection row is never resolved via expenseId.
    expect(
      movementReferenceHref(
        row({
          movementType: 'SupplierPaymentSettlement',
          referenceNumber: 'EXP-LOOKALIKE',
        }),
      ),
    ).toBeNull();

    expect(
      movementReferenceHref(
        row({
          movementType: 'CustomerCollectionSettlement',
          referenceNumber: 'PAY-LOOKALIKE',
          expenseId,
        }),
      ),
    ).toBeNull();
  });
});
