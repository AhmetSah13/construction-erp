import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import CustomerReceivableDetailPage from './CustomerReceivableDetailPage';
import { listCustomerCollections, type CustomerCollection } from './customerCollectionsApi';
import {
  getCustomerReceivable,
  getReceivableSettlementSummary,
  postCustomerReceivable,
  reverseCustomerReceivable,
  type CustomerReceivable,
  type ReceivableSettlementSummary,
} from './customerReceivablesApi';
import { getReceivableStatement, type ReceivableStatement } from './financeSummariesApi';

vi.mock('./customerReceivablesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./customerReceivablesApi')>()),
  getCustomerReceivable: vi.fn(),
  getReceivableSettlementSummary: vi.fn(),
  postCustomerReceivable: vi.fn(),
  reverseCustomerReceivable: vi.fn(),
}));
vi.mock('./customerCollectionsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./customerCollectionsApi')>()),
  listCustomerCollections: vi.fn(),
}));
vi.mock('./financeSummariesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financeSummariesApi')>()),
  getReceivableStatement: vi.fn(),
}));

const posted: CustomerReceivable = {
  id: 'receivable-1',
  receivableNumber: 'REC-1',
  customerPartyId: 'customer-1',
  customerDisplayName: 'Boğaziçi İnşaat',
  projectId: 'project-1',
  projectCode: 'SITE-1',
  projectName: 'Kadıköy Rezidans',
  receivableDate: '2026-07-30',
  dueDate: '2026-08-30',
  description: 'Hakediş 1',
  amount: 100_000,
  currency: 'TRY',
  status: 'Posted',
  reversalOfReceivableId: null,
  createdAtUtc: '2026-07-30T10:00:00Z',
  updatedAtUtc: '2026-07-30T10:00:00Z',
  postedAtUtc: '2026-07-30T11:00:00Z',
  reversedAtUtc: null,
};

const settlement: ReceivableSettlementSummary = {
  customerReceivableId: posted.id,
  receivableAmount: 100_000,
  postedCollectionAmount: 40_000,
  remainingAmount: 60_000,
  isFullyCollected: false,
  currency: 'TRY',
};

const partyStatement: ReceivableStatement = {
  partyId: posted.customerPartyId,
  partyDisplayName: posted.customerDisplayName!,
  currency: 'TRY',
  fromDate: null,
  toDate: null,
  projectId: null,
  openingBalance: 0,
  totalReceivableIncrease: 100_000,
  totalCollections: 40_000,
  closingBalance: 60_000,
  rows: { items: [], page: 1, pageSize: 1, totalCount: 0, totalPages: 0 },
};

const postedCollection: CustomerCollection = {
  id: 'collection-1',
  collectionNumber: 'COL-1',
  customerReceivableId: posted.id,
  receivableNumber: posted.receivableNumber,
  customerOpeningEntryId: null,
  customerOpeningNumber: null,
  customerPartyId: posted.customerPartyId,
  customerDisplayName: posted.customerDisplayName,
  financialAccountId: 'account-1',
  financialAccountCode: 'BANK-1',
  collectionDate: '2026-07-31',
  description: 'Kısmi tahsilat',
  amount: 40_000,
  currency: 'TRY',
  status: 'Posted',
  reversalOfCollectionId: null,
  createdAtUtc: '2026-07-31T09:00:00Z',
  updatedAtUtc: '2026-07-31T09:00:00Z',
  postedAtUtc: '2026-07-31T10:00:00Z',
  reversedAtUtc: null,
};

const collectionsPage = (items: readonly CustomerCollection[]) => ({
  items,
  page: 1,
  pageSize: 50,
  totalCount: items.length,
  totalPages: 1,
});

function render() {
  return renderWithProviders(<CustomerReceivableDetailPage />, {
    route: `/customer-receivables/${posted.id}`,
    path: '/customer-receivables/:id',
  });
}

describe('CustomerReceivableDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(getCustomerReceivable).mockResolvedValue(posted);
    vi.mocked(getReceivableSettlementSummary).mockResolvedValue(settlement);
    vi.mocked(getReceivableStatement).mockResolvedValue(partyStatement);
    vi.mocked(listCustomerCollections).mockResolvedValue(collectionsPage([]));
  });

  it('shows the authoritative settlement summary rather than a locally computed one', async () => {
    render();

    expect(await screen.findByRole('heading', { name: 'Boğaziçi İnşaat' })).toBeInTheDocument();
    expect(screen.getByText('Müşteri Alacağı · REC-1')).toBeInTheDocument();
    expect(
      screen.getByText(
        'Bu kayıt operasyonel müşteri alacağını temsil eder; fatura veya yasal muhasebe belgesi değildir.',
      ),
    ).toBeInTheDocument();

    expect(await screen.findByText('Alacak Tutarı')).toBeInTheDocument();
    expect(screen.getByText('Tahsil Edilen')).toBeInTheDocument();
    expect(screen.getByText('Tahsilat sonrası kalan (iadeler hariç)')).toBeInTheDocument();
    expect(screen.getAllByText('₺60.000,00').length).toBeGreaterThanOrEqual(1);
    expect(screen.getByText('Güncel cari alacak')).toBeInTheDocument();
    expect(screen.getByText(/Müşteri iadeleri cari alacak bakiyesine ayrıca yansır/)).toBeInTheDocument();
    expect(screen.getByText('Kısmen veya henüz tahsil edilmedi')).toBeInTheDocument();
    expect(getReceivableSettlementSummary).toHaveBeenCalledWith(posted.id);
    expect(getReceivableStatement).toHaveBeenCalledWith(posted.customerPartyId, { pageSize: 1 });
  });

  it('marks a fully collected receivable', async () => {
    vi.mocked(getReceivableSettlementSummary).mockResolvedValue({
      ...settlement,
      postedCollectionAmount: 100_000,
      remainingAmount: 0,
      isFullyCollected: true,
    });

    render();

    expect(await screen.findByText('Tamamen Tahsil Edildi')).toBeInTheDocument();
  });

  it('links related collections by their authoritative CustomerCollectionId', async () => {
    vi.mocked(listCustomerCollections).mockResolvedValue(collectionsPage([postedCollection]));

    render();

    expect(await screen.findByRole('link', { name: 'COL-1' })).toHaveAttribute(
      'href',
      `/customer-collections/${postedCollection.id}`,
    );
    expect(screen.getByRole('columnheader', { name: 'Tahsilat Numarası' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Finansal Hesap' })).toBeInTheDocument();
    expect(screen.getByText('BANK-1')).toBeInTheDocument();
    expect(screen.getByText('31.07.2026')).toBeInTheDocument();
  });

  it('shows an empty state when no collection has been recorded yet', async () => {
    render();

    expect(await screen.findByText('Tahsilat yok')).toBeInTheDocument();
  });

  it('warns that an active posted collection blocks reversal', async () => {
    vi.mocked(listCustomerCollections).mockResolvedValue(collectionsPage([postedCollection]));

    render();

    expect(
      await screen.findByText(
        'Bu alacak için kesinleşmiş tahsilat bulunduğundan kayıt ters çevrilemez. Önce ilgili tahsilatları ters çevirin.',
      ),
    ).toBeInTheDocument();
  });

  it('does not warn when only a draft collection exists', async () => {
    vi.mocked(listCustomerCollections).mockResolvedValue(
      collectionsPage([{ ...postedCollection, status: 'Draft', postedAtUtc: null }]),
    );

    render();

    await screen.findByRole('link', { name: 'COL-1' });
    expect(screen.queryByText(/kayıt ters çevrilemez/)).not.toBeInTheDocument();
  });

  it('posts a draft only after the confirmation is accepted', async () => {
    const user = userEvent.setup();

    vi.mocked(getCustomerReceivable).mockResolvedValue({
      ...posted,
      status: 'Draft',
      postedAtUtc: null,
    });
    vi.mocked(postCustomerReceivable).mockResolvedValue(posted);

    render();

    await user.click(await screen.findByRole('button', { name: 'Kesinleştir' }));
    expect(
      screen.getByText(
        'Bu alacak kesinleştirilecek ve müşteri alacağı hareketi oluşturulacak. Kesinleşen kayıt doğrudan düzenlenemez.',
      ),
    ).toBeInTheDocument();
    expect(postCustomerReceivable).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Alacağı Kesinleştir' }));

    await waitFor(() => expect(postCustomerReceivable).toHaveBeenCalledWith(posted.id));
  });

  it('reverses a posted receivable through its own confirmation', async () => {
    const user = userEvent.setup();

    vi.mocked(reverseCustomerReceivable).mockResolvedValue({ ...posted, status: 'Reversed' });

    render();

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    expect(
      screen.getByText(
        'Bu alacak için eşit tutarda ters kayıt oluşturulacak. Orijinal kayıt silinmeyecek ve finansal geçmiş korunacaktır.',
      ),
    ).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Alacağı Ters Çevir' }));

    await waitFor(() => expect(reverseCustomerReceivable).toHaveBeenCalledWith(posted.id));
  });

  it('keeps the reversal dialog open after a blocked reversal', async () => {
    const user = userEvent.setup();

    vi.mocked(reverseCustomerReceivable).mockRejectedValue(
      new ApiError(
        409,
        'This receivable has active posted collections. Reverse those collections first; drafts do not block reversal.',
      ),
    );

    render();

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    await user.click(screen.getByRole('button', { name: 'Alacağı Ters Çevir' }));

    const dialog = await screen.findByRole('alertdialog');
    expect(dialog).toBeInTheDocument();
    expect(
      await screen.findAllByText(
        'Bu alacak için kesinleşmiş tahsilat bulunduğundan kayıt ters çevrilemez. Önce ilgili tahsilatları ters çevirin.',
      ),
    ).not.toHaveLength(0);

    await user.click(screen.getByRole('button', { name: 'İptal' }));
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
  });

  it('offers a collection shortcut only while the receivable is collectible', async () => {
    render();

    expect(await screen.findByRole('link', { name: 'Tahsilat Kaydet' })).toHaveAttribute(
      'href',
      `/customer-collections/new?receivableId=${posted.id}`,
    );
  });

  it('hides post, reverse and collect actions on a reversed receivable', async () => {
    vi.mocked(getCustomerReceivable).mockResolvedValue({
      ...posted,
      status: 'Reversed',
      reversedAtUtc: '2026-08-01T09:00:00Z',
    });

    render();

    await screen.findByRole('heading', { name: 'Boğaziçi İnşaat' });
    expect(screen.queryByRole('button', { name: 'Kesinleştir' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Ters Çevir' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Tahsilat Kaydet' })).not.toBeInTheDocument();
  });
});
