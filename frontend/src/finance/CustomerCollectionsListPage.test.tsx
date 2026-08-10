import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { listParties, type Party } from '../parties/partiesApi';
import { renderWithProviders } from '../test/renderWithProviders';
import CustomerCollectionsListPage from './CustomerCollectionsListPage';
import {
  listCustomerCollections,
  postCustomerCollection,
  reverseCustomerCollection,
  type CustomerCollection,
} from './customerCollectionsApi';
import { listCustomerReceivables, type CustomerReceivable } from './customerReceivablesApi';
import { listFinancialAccounts, type FinancialAccount } from './financialAccountsApi';

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  listParties: vi.fn(),
}));
vi.mock('./customerReceivablesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./customerReceivablesApi')>()),
  listCustomerReceivables: vi.fn(),
}));
vi.mock('./financialAccountsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financialAccountsApi')>()),
  listFinancialAccounts: vi.fn(),
}));
vi.mock('./customerCollectionsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./customerCollectionsApi')>()),
  listCustomerCollections: vi.fn(),
  postCustomerCollection: vi.fn(),
  reverseCustomerCollection: vi.fn(),
}));

const customer: Party = {
  id: 'customer-1',
  displayName: 'Boğaziçi İnşaat',
  kind: 'Organization',
  roles: ['Customer'],
  taxNumber: null,
  taxOffice: null,
  email: null,
  phone: null,
  address: null,
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

const receivable: CustomerReceivable = {
  id: 'receivable-1',
  receivableNumber: 'REC-1',
  customerPartyId: customer.id,
  customerDisplayName: customer.displayName,
  projectId: null,
  projectCode: null,
  projectName: null,
  receivableDate: '2026-07-30',
  dueDate: null,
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

const bank: FinancialAccount = {
  id: 'account-1',
  code: 'BANK-1',
  name: 'Ziraat',
  type: 'Bank',
  currency: 'TRY',
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

const cash: FinancialAccount = {
  ...bank,
  id: 'account-2',
  code: 'KASA-1',
  name: 'Merkez Kasa',
  type: 'Cash',
};

const draft: CustomerCollection = {
  id: 'collection-1',
  collectionNumber: 'COL-DRAFT-1',
  customerReceivableId: receivable.id,
  receivableNumber: receivable.receivableNumber,
  customerOpeningEntryId: null,
  customerOpeningNumber: null,
  customerPartyId: customer.id,
  customerDisplayName: customer.displayName,
  financialAccountId: bank.id,
  financialAccountCode: bank.code,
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
  id: 'collection-2',
  collectionNumber: 'COL-POSTED-1',
  status: 'Posted',
  postedAtUtc: '2026-07-31T10:00:00Z',
};

const listPage = (items: readonly CustomerCollection[]) => ({
  items,
  page: 1,
  pageSize: 20,
  totalCount: items.length,
  totalPages: 1,
});

describe('CustomerCollectionsListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(listCustomerCollections).mockResolvedValue(listPage([draft]));
    vi.mocked(listCustomerReceivables).mockResolvedValue({
      items: [receivable],
      page: 1,
      pageSize: 200,
      totalCount: 1,
      totalPages: 1,
    });
    vi.mocked(listParties).mockResolvedValue({
      items: [customer],
      page: 1,
      pageSize: 200,
      totalCount: 1,
      totalPages: 1,
    });
    vi.mocked(listFinancialAccounts).mockResolvedValue({
      items: [bank, cash],
      page: 1,
      pageSize: 200,
      totalCount: 2,
      totalPages: 1,
    });
  });

  it('renders the Turkish list, columns and Kasa/Banka account labels', async () => {
    renderWithProviders(<CustomerCollectionsListPage />, { route: '/customer-collections' });

    expect(
      await screen.findByRole('heading', { name: 'Müşteri Tahsilatları' }),
    ).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Yeni Tahsilat' })).toBeInTheDocument();

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: /^Filtreler/ }));
    await waitFor(() =>
      expect(screen.getByRole('option', { name: 'BANK-1 · Ziraat (Banka)' })).toBeInTheDocument(),
    );
    expect(screen.getByRole('option', { name: 'KASA-1 · Merkez Kasa (Kasa)' })).toBeInTheDocument();

    await screen.findByText('COL-DRAFT-1');

    for (const header of [
      'Tahsilat Numarası',
      'Tarih',
      'Müşteri',
      'Alacak',
      'Finansal Hesap',
      'Tutar',
      'Durum',
      'İşlemler',
    ]) {
      expect(screen.getByRole('columnheader', { name: header })).toBeInTheDocument();
    }

    expect(screen.getByText((content) => content.includes('40.000,00'))).toBeInTheDocument();
  });

  it('links each row to its receivable by authoritative id', async () => {
    renderWithProviders(<CustomerCollectionsListPage />, { route: '/customer-collections' });

    expect(await screen.findByRole('link', { name: 'COL-DRAFT-1' })).toHaveAttribute(
      'href',
      `/customer-collections/${draft.id}`,
    );
    expect(screen.getByRole('link', { name: 'REC-1' })).toHaveAttribute(
      'href',
      `/customer-receivables/${receivable.id}`,
    );
  });

  it('passes search and all collection filters to the API', async () => {
    const user = userEvent.setup();

    renderWithProviders(<CustomerCollectionsListPage />, { route: '/customer-collections' });
    await screen.findByText('COL-DRAFT-1');

    await user.click(screen.getByRole('button', { name: /^Filtreler/ }));
    await user.type(screen.getByLabelText('Ara'), 'COL');
    await user.selectOptions(screen.getByLabelText('Alacak'), receivable.id);
    await user.selectOptions(screen.getByLabelText('Müşteri'), customer.id);
    await user.selectOptions(screen.getByLabelText('Finansal Hesap'), bank.id);
    await user.selectOptions(screen.getByLabelText('Durum'), 'Posted');
    await user.type(screen.getByLabelText('Başlangıç tarihi'), '2026-07-01');
    await user.type(screen.getByLabelText('Bitiş tarihi'), '2026-07-31');

    await waitFor(() =>
      expect(listCustomerCollections).toHaveBeenLastCalledWith(
        expect.objectContaining({
          search: 'COL',
          customerReceivableId: receivable.id,
          customerPartyId: customer.id,
          financialAccountId: bank.id,
          status: 'Posted',
          fromDate: '2026-07-01',
          toDate: '2026-07-31',
          page: 1,
        }),
      ),
    );
  });

  it('offers lifecycle-specific actions', async () => {
    const user = userEvent.setup();

    vi.mocked(listCustomerCollections).mockResolvedValue(listPage([draft, posted]));

    renderWithProviders(<CustomerCollectionsListPage />, { route: '/customer-collections' });

    await user.click(await screen.findByRole('button', { name: 'COL-DRAFT-1 işlemleri' }));
    let menu = screen.getByRole('menu');
    expect(within(menu).getByText('Düzenle')).toBeInTheDocument();
    expect(within(menu).getByText('Kesinleştir')).toBeInTheDocument();
    expect(within(menu).queryByText('Ters Çevir')).not.toBeInTheDocument();
    await user.keyboard('{Escape}');

    await user.click(screen.getByRole('button', { name: 'COL-POSTED-1 işlemleri' }));
    menu = screen.getByRole('menu');
    expect(within(menu).getByText('Ters Çevir')).toBeInTheDocument();
    expect(within(menu).queryByText('Düzenle')).not.toBeInTheDocument();
  });

  it('renders loading and empty states', async () => {
    vi.mocked(listCustomerCollections).mockImplementation(() => new Promise(() => undefined));

    const view = renderWithProviders(<CustomerCollectionsListPage />, {
      route: '/customer-collections',
    });
    expect(screen.getByText('Müşteri tahsilatları yükleniyor…')).toBeInTheDocument();
    view.unmount();

    vi.mocked(listCustomerCollections).mockResolvedValue(listPage([]));
    renderWithProviders(<CustomerCollectionsListPage />, { route: '/customer-collections' });
    expect(await screen.findByText('Tahsilat bulunamadı')).toBeInTheDocument();
  });

  it('explains the account inflow before posting a draft collection', async () => {
    const user = userEvent.setup();

    vi.mocked(postCustomerCollection).mockResolvedValue(posted);

    renderWithProviders(<CustomerCollectionsListPage />, { route: '/customer-collections' });

    await user.click(await screen.findByRole('button', { name: 'COL-DRAFT-1 işlemleri' }));
    await user.click(screen.getByRole('menuitem', { name: 'Kesinleştir' }));

    expect(
      screen.getByText(
        'Bu tahsilat kesinleştirilecek. Müşteri alacağı azalacak ve seçilen finansal hesap üzerinde giriş hareketi oluşacaktır. Kesinleşen tahsilat doğrudan düzenlenemez.',
      ),
    ).toBeInTheDocument();
    expect(postCustomerCollection).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Tahsilatı Kesinleştir' }));

    await waitFor(() =>
      expect(postCustomerCollection).toHaveBeenCalledWith(draft.id, expect.anything()),
    );
  });

  it('explains the counter-record before reversing a posted collection', async () => {
    const user = userEvent.setup();

    vi.mocked(listCustomerCollections).mockResolvedValue(listPage([posted]));
    vi.mocked(reverseCustomerCollection).mockResolvedValue({ ...posted, status: 'Reversed' });

    renderWithProviders(<CustomerCollectionsListPage />, { route: '/customer-collections' });

    await user.click(await screen.findByRole('button', { name: 'COL-POSTED-1 işlemleri' }));
    await user.click(screen.getByRole('menuitem', { name: 'Ters Çevir' }));

    expect(
      screen.getByText(
        'Bu tahsilat için eşit tutarda ters kayıt oluşturulacak. Müşteri alacağı yeniden artacak ve finansal geçmiş korunacaktır.',
      ),
    ).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Tahsilatı Ters Çevir' }));

    await waitFor(() =>
      expect(reverseCustomerCollection).toHaveBeenCalledWith(posted.id, expect.anything()),
    );
  });

  it('keeps the post dialog open and explains an overcollection conflict', async () => {
    const user = userEvent.setup();

    vi.mocked(postCustomerCollection).mockRejectedValue(
      new ApiError(409, 'Collection would exceed the receivable. Remaining amount is 60000 TRY.'),
    );

    renderWithProviders(<CustomerCollectionsListPage />, { route: '/customer-collections' });

    await user.click(await screen.findByRole('button', { name: 'COL-DRAFT-1 işlemleri' }));
    await user.click(screen.getByRole('menuitem', { name: 'Kesinleştir' }));
    await user.click(screen.getByRole('button', { name: 'Tahsilatı Kesinleştir' }));

    expect(
      await screen.findByText(
        'Tahsilat tutarı alacağın kalan tutarını aşamaz. Kalan alacak: 60000 TRY.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('alertdialog')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'İptal' }));
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
  });
});
