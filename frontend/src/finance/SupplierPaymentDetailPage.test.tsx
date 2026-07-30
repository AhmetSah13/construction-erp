import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { renderWithProviders } from '../test/renderWithProviders';
import SupplierPaymentDetailPage from './SupplierPaymentDetailPage';
import {
  getSupplierPayment,
  reverseSupplierPayment,
  type SupplierPayment,
} from './supplierPaymentsApi';

vi.mock('./supplierPaymentsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./supplierPaymentsApi')>()),
  getSupplierPayment: vi.fn(),
  postSupplierPayment: vi.fn(),
  reverseSupplierPayment: vi.fn(),
}));

const getMock = vi.mocked(getSupplierPayment);
const reverseMock = vi.mocked(reverseSupplierPayment);

const paymentId = '0198f2d0-0000-7000-8000-000000000501';

const posted: SupplierPayment = {
  id: paymentId,
  paymentNumber: 'PAY-20260730-POSTED000001',
  expenseId: '0198f2d0-0000-7000-8000-000000000502',
  expenseNumber: 'EXP-20260730-POSTED000001',
  supplierPartyId: '0198f2d0-0000-7000-8000-000000000503',
  supplierDisplayName: 'Anadolu Yapı',
  financialAccountId: '0198f2d0-0000-7000-8000-000000000504',
  financialAccountCode: 'BANK-1',
  paymentDate: '2026-07-30',
  description: 'Partial',
  amount: 40_000,
  currency: 'TRY',
  status: 'Posted',
  reversalOfPaymentId: null,
  createdAtUtc: '2026-07-30T11:00:00Z',
  updatedAtUtc: '2026-07-30T11:30:00Z',
  postedAtUtc: '2026-07-30T11:30:00Z',
  reversedAtUtc: null,
};

describe('SupplierPaymentDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('reverses a posted payment after confirmation', async () => {
    const user = userEvent.setup();

    getMock.mockResolvedValue(posted);
    reverseMock.mockResolvedValue({
      ...posted,
      status: 'Reversed',
      reversedAtUtc: '2026-07-30T12:00:00Z',
    });

    renderWithProviders(<SupplierPaymentDetailPage />, {
      route: `/payments/${paymentId}`,
      path: '/payments/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Reverse' }));
    await user.click(screen.getByRole('button', { name: 'Yes, reverse' }));

    await waitFor(() => {
      expect(reverseMock).toHaveBeenCalledWith(paymentId);
    });
  });
});
