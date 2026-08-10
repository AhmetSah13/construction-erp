import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import CustomerCollectionDetailPage from './CustomerCollectionDetailPage';
import {
  getCustomerCollection,
  postCustomerCollection,
  reverseCustomerCollection,
  type CustomerCollection,
} from './customerCollectionsApi';
import {
  getReceivableSettlementSummary,
  type ReceivableSettlementSummary,
} from './customerReceivablesApi';

vi.mock('./customerCollectionsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./customerCollectionsApi')>()),
  getCustomerCollection: vi.fn(),
  postCustomerCollection: vi.fn(),
  reverseCustomerCollection: vi.fn(),
}));
vi.mock('./customerReceivablesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./customerReceivablesApi')>()),
  getReceivableSettlementSummary: vi.fn(),
}));

const draft: CustomerCollection = {
  id: 'collection-1',
  collectionNumber: 'COL-1',
  customerReceivableId: 'receivable-1',
  receivableNumber: 'REC-1',
  customerOpeningEntryId: null,
  customerOpeningNumber: null,
  customerPartyId: 'customer-1',
  customerDisplayName: 'Boğaziçi İnşaat',
  financialAccountId: 'account-1',
  financialAccountCode: 'BANK-1',
  collectionDate: '2026-07-31',
  description: 'Kısmi tahsilat',
  amount: 40_000,
  currency: 'TRY',
  status: 'Draft',
  reversalOfCollectionId: null,
  createdAtUtc: '2026-07-31T09:00:00Z',
  updatedAtUtc: '2026-07-31T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
};

const posted: CustomerCollection = {
  ...draft,
  status: 'Posted',
  postedAtUtc: '2026-07-31T10:00:00Z',
};

const settlement: ReceivableSettlementSummary = {
  customerReceivableId: draft.customerReceivableId!,
  receivableAmount: 100_000,
  postedCollectionAmount: 40_000,
  remainingAmount: 60_000,
  isFullyCollected: false,
  currency: 'TRY',
};

function render() {
  return renderWithProviders(<CustomerCollectionDetailPage />, {
    route: `/customer-collections/${draft.id}`,
    path: '/customer-collections/:id',
  });
}

describe('CustomerCollectionDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(getCustomerCollection).mockResolvedValue(posted);
    vi.mocked(getReceivableSettlementSummary).mockResolvedValue(settlement);
  });

  it('shows the Turkish detail, the customer from the receivable and authoritative settlement', async () => {
    render();

    expect(await screen.findByRole('heading', { name: 'COL-1' })).toBeInTheDocument();
    expect(screen.getByText('Tahsilat Detayı')).toBeInTheDocument();
    expect(screen.getByText('Tahsilat Numarası')).toBeInTheDocument();
    expect(screen.getByText('Müşteri Alacağı')).toBeInTheDocument();
    expect(screen.getByText('Finansal Hesap')).toBeInTheDocument();
    expect(screen.getByText('Tahsilat Tarihi')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Boğaziçi İnşaat' })).toBeInTheDocument();

    expect(await screen.findByText('Tahsilat sonrası kalan')).toBeInTheDocument();
    expect(screen.getByText('₺60.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺100.000,00')).toBeInTheDocument();
    expect(getReceivableSettlementSummary).toHaveBeenCalledWith(draft.customerReceivableId);
  });

  it('links the related receivable, customer and account by authoritative id', async () => {
    render();

    expect(await screen.findByRole('link', { name: 'REC-1' })).toHaveAttribute(
      'href',
      `/customer-receivables/${draft.customerReceivableId}`,
    );
    expect(screen.getByRole('link', { name: 'BANK-1' })).toHaveAttribute(
      'href',
      `/financial-accounts/${draft.financialAccountId}`,
    );
    expect(screen.getByRole('link', { name: 'İlgili alacağa git' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'İlgili finansal hesaba git' })).toBeInTheDocument();
  });

  it('posts a draft only after the confirmation is accepted', async () => {
    const user = userEvent.setup();

    vi.mocked(getCustomerCollection).mockResolvedValue(draft);
    vi.mocked(postCustomerCollection).mockResolvedValue(posted);

    render();

    await user.click(await screen.findByRole('button', { name: 'Kesinleştir' }));
    expect(
      screen.getByText(
        'Bu tahsilat kesinleştirilecek. Müşteri alacağı azalacak ve seçilen finansal hesap üzerinde giriş hareketi oluşacaktır. Kesinleşen tahsilat doğrudan düzenlenemez.',
      ),
    ).toBeInTheDocument();
    expect(postCustomerCollection).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Tahsilatı Kesinleştir' }));

    await waitFor(() => expect(postCustomerCollection).toHaveBeenCalledWith(draft.id));
  });

  it('reverses a posted collection through its own confirmation', async () => {
    const user = userEvent.setup();

    vi.mocked(reverseCustomerCollection).mockResolvedValue({ ...posted, status: 'Reversed' });

    render();

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    expect(
      screen.getByText(
        'Bu tahsilat için eşit tutarda ters kayıt oluşturulacak. Müşteri alacağı yeniden artacak ve finansal geçmiş korunacaktır.',
      ),
    ).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Tahsilatı Ters Çevir' }));

    await waitFor(() => expect(reverseCustomerCollection).toHaveBeenCalledWith(posted.id));
  });

  it('keeps the dialog open after a failed post and closes only on cancel', async () => {
    const user = userEvent.setup();

    vi.mocked(getCustomerCollection).mockResolvedValue(draft);
    vi.mocked(postCustomerCollection).mockRejectedValue(
      new ApiError(409, 'The selected financial account is archived or unavailable.'),
    );

    render();

    await user.click(await screen.findByRole('button', { name: 'Kesinleştir' }));
    await user.click(screen.getByRole('button', { name: 'Tahsilatı Kesinleştir' }));

    expect(
      await screen.findByText(
        'Arşivlenmiş finansal hesap bu işlemde kullanılamaz. Aktif bir hesap seçin.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('alertdialog')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'İptal' }));
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
  });

  it('hides post and reverse actions on a reversed collection', async () => {
    vi.mocked(getCustomerCollection).mockResolvedValue({
      ...posted,
      status: 'Reversed',
      reversedAtUtc: '2026-08-01T09:00:00Z',
    });

    render();

    await screen.findByRole('heading', { name: 'COL-1' });
    expect(screen.queryByRole('button', { name: 'Kesinleştir' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Ters Çevir' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Tahsilatı Düzenle' })).not.toBeInTheDocument();
  });
});
