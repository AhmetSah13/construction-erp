import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import SupplierPaymentDetailPage from './SupplierPaymentDetailPage';
import {
  getSupplierPayment,
  postSupplierPayment,
  reverseSupplierPayment,
  type SupplierPayment,
} from './supplierPaymentsApi';

vi.mock('./supplierPaymentsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./supplierPaymentsApi')>()),
  getSupplierPayment: vi.fn(),
  postSupplierPayment: vi.fn(),
  reverseSupplierPayment: vi.fn(),
}));

const paymentId = '0198f2d0-0000-7000-8000-000000000501';
const draft: SupplierPayment = {
  id: paymentId,
  paymentNumber: 'PAY-20260730-DRAFT000001',
  expenseId: '0198f2d0-0000-7000-8000-000000000502',
  expenseNumber: 'EXP-20260730-POSTED000001',
  supplierOpeningEntryId: null,
  supplierOpeningNumber: null,
  supplierPartyId: '0198f2d0-0000-7000-8000-000000000503',
  supplierDisplayName: 'Anadolu Yapı',
  financialAccountId: '0198f2d0-0000-7000-8000-000000000504',
  financialAccountCode: 'BANK-1',
  paymentDate: '2026-07-30',
  description: 'Kısmi',
  amount: 40_000,
  currency: 'TRY',
  status: 'Draft',
  reversalOfPaymentId: null,
  createdAtUtc: '2026-07-30T11:00:00Z',
  updatedAtUtc: '2026-07-30T11:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
};
const posted: SupplierPayment = {
  ...draft,
  paymentNumber: 'PAY-20260730-POSTED000001',
  status: 'Posted',
  postedAtUtc: '2026-07-30T11:30:00Z',
};

describe('SupplierPaymentDetailPage', () => {
  beforeEach(() => vi.resetAllMocks());

  it('shows Turkish details and authoritative related entity links', async () => {
    vi.mocked(getSupplierPayment).mockResolvedValue(posted);
    renderWithProviders(<SupplierPaymentDetailPage />, {
      route: `/payments/${paymentId}`,
      path: '/payments/:id',
    });
    expect(await screen.findByText('Ödeme Detayı')).toBeInTheDocument();
    expect(screen.getAllByText('Kesinleşti')).toHaveLength(2);
    expect(screen.getByRole('link', { name: 'İlgili gidere git' })).toHaveAttribute(
      'href',
      `/expenses/${posted.expenseId}`,
    );
    expect(screen.getByRole('link', { name: 'İlgili tedarikçiye git' })).toHaveAttribute(
      'href',
      `/parties/${posted.supplierPartyId}`,
    );
    expect(screen.getByRole('link', { name: 'İlgili finansal hesaba git' })).toHaveAttribute(
      'href',
      `/financial-accounts/${posted.financialAccountId}`,
    );
    expect(screen.queryByRole('link', { name: 'Ödemeyi Düzenle' })).not.toBeInTheDocument();
  });

  it('posts a draft after the required confirmation', async () => {
    const user = userEvent.setup();
    vi.mocked(getSupplierPayment).mockResolvedValue(draft);
    vi.mocked(postSupplierPayment).mockResolvedValue(posted);
    renderWithProviders(<SupplierPaymentDetailPage />, {
      route: `/payments/${paymentId}`,
      path: '/payments/:id',
    });
    await user.click(await screen.findByRole('button', { name: 'Kesinleştir' }));
    const dialog = screen.getByRole('alertdialog');
    expect(within(dialog).getByText(/Tedarikçi borcu azalacak/)).toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'Ödemeyi Kesinleştir' }));
    await waitFor(() => expect(postSupplierPayment).toHaveBeenCalledWith(paymentId));
  });

  it('reverses a posted payment after confirmation', async () => {
    const user = userEvent.setup();
    vi.mocked(getSupplierPayment).mockResolvedValue(posted);
    vi.mocked(reverseSupplierPayment).mockResolvedValue({
      ...posted,
      status: 'Reversed',
      reversedAtUtc: '2026-07-30T12:00:00Z',
    });
    renderWithProviders(<SupplierPaymentDetailPage />, {
      route: `/payments/${paymentId}`,
      path: '/payments/:id',
    });
    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    const dialog = screen.getByRole('alertdialog');
    expect(within(dialog).getByText(/Tedarikçi borcu yeniden artacak/)).toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'Ödemeyi Ters Çevir' }));
    await waitFor(() => expect(reverseSupplierPayment).toHaveBeenCalledWith(paymentId));
  });

  it('keeps the reverse dialog open after an API failure and prevents duplicate submission', async () => {
    const user = userEvent.setup();
    vi.mocked(getSupplierPayment).mockResolvedValue(posted);
    let rejectReverse: ((reason: unknown) => void) | undefined;
    vi.mocked(reverseSupplierPayment).mockImplementation(
      () =>
        new Promise((_resolve, reject) => {
          rejectReverse = reject;
        }),
    );
    renderWithProviders(<SupplierPaymentDetailPage />, {
      route: `/payments/${paymentId}`,
      path: '/payments/:id',
    });
    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    const confirm = screen.getByRole('button', { name: 'Ödemeyi Ters Çevir' });
    await user.click(confirm);
    expect(await screen.findByRole('button', { name: 'Ters çevriliyor…' })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: 'Ters çevriliyor…' }));
    expect(reverseSupplierPayment).toHaveBeenCalledTimes(1);
    rejectReverse?.(new ApiError(409, 'This payment has already been reversed.'));
    expect(await screen.findByText('Bu kayıt zaten ters çevrilmiş.')).toBeInTheDocument();
    expect(screen.getByRole('alertdialog')).toBeInTheDocument();
  });
});
