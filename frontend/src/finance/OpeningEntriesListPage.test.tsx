import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { listParties, type Party } from '../parties/partiesApi';
import { listProjects, type Project } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import { listFinancialAccounts, type FinancialAccount } from './financialAccountsApi';
import OpeningEntriesListPage from './OpeningEntriesListPage';
import {
  listOpeningEntries,
  postOpeningEntry,
  reverseOpeningEntry,
  type OpeningEntry,
} from './openingEntriesApi';

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  listParties: vi.fn(),
}));
vi.mock('../projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../projects/projectsApi')>()),
  listProjects: vi.fn(),
}));
vi.mock('./financialAccountsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financialAccountsApi')>()),
  listFinancialAccounts: vi.fn(),
}));
vi.mock('./openingEntriesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./openingEntriesApi')>()),
  listOpeningEntries: vi.fn(),
  postOpeningEntry: vi.fn(),
  reverseOpeningEntry: vi.fn(),
}));

const party: Party = {
  id: 'party-1',
  displayName: 'Anadolu Yapı',
  kind: 'Organization',
  roles: ['Supplier'],
  taxNumber: null,
  taxOffice: null,
  email: null,
  phone: null,
  address: null,
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

const project: Project = {
  id: 'project-1',
  code: 'SITE-1',
  name: 'Kadıköy Rezidans',
  customerPartyId: null,
  customerDisplayName: null,
  location: null,
  startDate: null,
  expectedEndDate: null,
  status: 'Active',
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

const account: FinancialAccount = {
  id: 'account-1',
  code: 'BANK-1',
  name: 'Ziraat',
  type: 'Bank',
  currency: 'TRY',
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

const supplierDraft: OpeningEntry = {
  id: 'opening-1',
  openingNumber: 'OPN-DRAFT-1',
  type: 'SupplierPayable',
  partyId: party.id,
  partyDisplayName: party.displayName,
  financialAccountId: null,
  financialAccountCode: null,
  financialAccountName: null,
  projectId: project.id,
  projectCode: project.code,
  projectName: project.name,
  openingDate: '2026-01-01',
  description: 'Devreden tedarikçi borcu',
  amount: 100_000,
  currency: 'TRY',
  status: 'Draft',
  reversalOfOpeningEntryId: null,
  createdAtUtc: '2026-07-31T09:00:00Z',
  updatedAtUtc: '2026-07-31T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
};

const supplierPosted: OpeningEntry = {
  ...supplierDraft,
  id: 'opening-2',
  openingNumber: 'OPN-SUP-POSTED',
  status: 'Posted',
  postedAtUtc: '2026-07-31T10:00:00Z',
};

const customerPosted: OpeningEntry = {
  ...supplierPosted,
  id: 'opening-3',
  openingNumber: 'OPN-CUS-POSTED',
  type: 'CustomerReceivable',
};

const accountPosted: OpeningEntry = {
  ...supplierPosted,
  id: 'opening-4',
  openingNumber: 'OPN-ACC-POSTED',
  type: 'FinancialAccountBalance',
  partyId: null,
  partyDisplayName: null,
  projectId: null,
  projectCode: null,
  projectName: null,
  financialAccountId: account.id,
  financialAccountCode: account.code,
  financialAccountName: account.name,
  amount: 50_000,
};

const reversed: OpeningEntry = {
  ...supplierPosted,
  id: 'opening-5',
  openingNumber: 'OPN-REVERSED',
  status: 'Reversed',
  reversedAtUtc: '2026-07-31T12:00:00Z',
};

const listPage = (items: readonly OpeningEntry[]) => ({
  items,
  page: 1,
  pageSize: 20,
  totalCount: items.length,
  totalPages: 1,
});

const pageOf = <T,>(items: readonly T[]) => ({
  items,
  page: 1,
  pageSize: 200,
  totalCount: items.length,
  totalPages: 1,
});

describe('OpeningEntriesListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(listOpeningEntries).mockResolvedValue(listPage([supplierDraft]));
    vi.mocked(listParties).mockResolvedValue(pageOf([party]));
    vi.mocked(listProjects).mockResolvedValue(pageOf([project]));
    vi.mocked(listFinancialAccounts).mockResolvedValue(pageOf([account]));
  });

  it('renders the Turkish list, columns and the onboarding explanation', async () => {
    renderWithProviders(<OpeningEntriesListPage />, { route: '/opening-entries' });

    expect(await screen.findByRole('heading', { name: 'Açılış Kayıtları' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Yeni Açılış Kaydı' })).toBeInTheDocument();
    expect(
      screen.getByText(
        'Açılış kayıtları, sistem kullanılmaya başlanmadan önce var olan borç, alacak ve hesap tutarlarını sisteme taşır.',
      ),
    ).toBeInTheDocument();

    await screen.findByText('OPN-DRAFT-1');

    for (const header of [
      'Açılış Numarası',
      'Açılış Tarihi',
      'Tür',
      'İlgili Cari / Hesap',
      'Proje',
      'Tutar',
      'Durum',
      'İşlemler',
    ]) {
      expect(screen.getByRole('columnheader', { name: header })).toBeInTheDocument();
    }
  });

  it('shows Turkish opening-type names and never a raw enum name', async () => {
    vi.mocked(listOpeningEntries).mockResolvedValue(
      listPage([supplierPosted, customerPosted, accountPosted]),
    );

    renderWithProviders(<OpeningEntriesListPage />, { route: '/opening-entries' });

    await screen.findByText('OPN-SUP-POSTED');
    expect(screen.getAllByText('Tedarikçi Açılış Borcu').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Müşteri Açılış Alacağı').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Kasa / Banka Açılış Tutarı').length).toBeGreaterThan(0);

    expect(
      screen.queryByText(/SupplierPayable|CustomerReceivable|FinancialAccountBalance/),
    ).toBeNull();
  });

  it('offers lifecycle-specific actions per status and opening type', async () => {
    const user = userEvent.setup();

    vi.mocked(listOpeningEntries).mockResolvedValue(
      listPage([supplierDraft, supplierPosted, customerPosted, accountPosted, reversed]),
    );

    renderWithProviders(<OpeningEntriesListPage />, { route: '/opening-entries' });

    // Draft: inspect, edit, post — never settle or reverse.
    await user.click(await screen.findByRole('button', { name: 'OPN-DRAFT-1 işlemleri' }));
    let menu = screen.getByRole('menu');
    expect(within(menu).getByText('İncele')).toBeInTheDocument();
    expect(within(menu).getByText('Düzenle')).toBeInTheDocument();
    expect(within(menu).getByText('Kesinleştir')).toBeInTheDocument();
    expect(within(menu).queryByText('Ters Çevir')).not.toBeInTheDocument();
    expect(within(menu).queryByText('Ödeme Kaydet')).not.toBeInTheDocument();
    await user.keyboard('{Escape}');

    // Posted supplier: pay, reverse — no edit.
    await user.click(screen.getByRole('button', { name: 'OPN-SUP-POSTED işlemleri' }));
    menu = screen.getByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: 'Ödeme Kaydet' })).toHaveAttribute(
      'href',
      `/payments/new?openingEntryId=${supplierPosted.id}`,
    );
    expect(within(menu).getByText('Ters Çevir')).toBeInTheDocument();
    expect(within(menu).queryByText('Düzenle')).not.toBeInTheDocument();
    await user.keyboard('{Escape}');

    // Posted customer: collect, reverse.
    await user.click(screen.getByRole('button', { name: 'OPN-CUS-POSTED işlemleri' }));
    menu = screen.getByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: 'Tahsilat Kaydet' })).toHaveAttribute(
      'href',
      `/customer-collections/new?openingEntryId=${customerPosted.id}`,
    );
    expect(within(menu).queryByText('Ödeme Kaydet')).not.toBeInTheDocument();
    await user.keyboard('{Escape}');

    // Posted account opening: inspect and reverse only — never a settlement action.
    await user.click(screen.getByRole('button', { name: 'OPN-ACC-POSTED işlemleri' }));
    menu = screen.getByRole('menu');
    expect(within(menu).getByText('İncele')).toBeInTheDocument();
    expect(within(menu).getByText('Ters Çevir')).toBeInTheDocument();
    expect(within(menu).queryByText('Ödeme Kaydet')).not.toBeInTheDocument();
    expect(within(menu).queryByText('Tahsilat Kaydet')).not.toBeInTheDocument();
    await user.keyboard('{Escape}');

    // Reversed: inspect and replace.
    await user.click(screen.getByRole('button', { name: 'OPN-REVERSED işlemleri' }));
    menu = screen.getByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: 'Yenisiyle Değiştir' })).toHaveAttribute(
      'href',
      `/opening-entries/new?replaceId=${reversed.id}`,
    );
    expect(within(menu).queryByText('Kesinleştir')).not.toBeInTheDocument();
    expect(within(menu).queryByText('Ters Çevir')).not.toBeInTheDocument();
  });

  it('passes search and every filter to the API', async () => {
    const user = userEvent.setup();

    renderWithProviders(<OpeningEntriesListPage />, { route: '/opening-entries' });
    await screen.findByText('OPN-DRAFT-1');

    await user.type(screen.getByLabelText('Ara'), 'OPN');
    await user.selectOptions(screen.getByLabelText('Açılış Türü'), 'SupplierPayable');
    await user.selectOptions(screen.getByLabelText('Cari'), party.id);
    await user.selectOptions(screen.getByLabelText('Finansal Hesap'), account.id);
    await user.selectOptions(screen.getByLabelText('Proje'), project.id);
    await user.selectOptions(screen.getByLabelText('Durum'), 'Posted');
    await user.type(screen.getByLabelText('Açılış tarihi (başlangıç)'), '2026-01-01');
    await user.type(screen.getByLabelText('Açılış tarihi (bitiş)'), '2026-01-31');

    await waitFor(() =>
      expect(listOpeningEntries).toHaveBeenLastCalledWith(
        expect.objectContaining({
          search: 'OPN',
          type: 'SupplierPayable',
          partyId: party.id,
          financialAccountId: account.id,
          projectId: project.id,
          status: 'Posted',
          fromDate: '2026-01-01',
          toDate: '2026-01-31',
          page: 1,
        }),
      ),
    );
  });

  it('renders loading, empty and error states', async () => {
    vi.mocked(listOpeningEntries).mockImplementation(() => new Promise(() => undefined));
    const loading = renderWithProviders(<OpeningEntriesListPage />, { route: '/opening-entries' });
    expect(screen.getByText('Açılış kayıtları yükleniyor…')).toBeInTheDocument();
    loading.unmount();

    vi.mocked(listOpeningEntries).mockResolvedValue(listPage([]));
    const empty = renderWithProviders(<OpeningEntriesListPage />, { route: '/opening-entries' });
    expect(await screen.findByText('Açılış kaydı bulunamadı')).toBeInTheDocument();
    empty.unmount();

    vi.mocked(listOpeningEntries).mockRejectedValue(new ApiError(500, 'Sunucu hatası'));
    renderWithProviders(<OpeningEntriesListPage />, { route: '/opening-entries' });
    expect(await screen.findByText('Açılış kayıtları yüklenemedi')).toBeInTheDocument();
  });

  it('posts a draft only after the confirmation is accepted', async () => {
    const user = userEvent.setup();

    vi.mocked(postOpeningEntry).mockResolvedValue({ ...supplierDraft, status: 'Posted' });

    renderWithProviders(<OpeningEntriesListPage />, { route: '/opening-entries' });

    await user.click(await screen.findByRole('button', { name: 'OPN-DRAFT-1 işlemleri' }));
    await user.click(screen.getByRole('menuitem', { name: 'Kesinleştir' }));

    expect(
      screen.getByText(
        'Bu açılış kaydı kesinleştirilecek ve finansal hareketlere dahil edilecektir. Kesinleşen kayıt doğrudan düzenlenemez.',
      ),
    ).toBeInTheDocument();
    expect(postOpeningEntry).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Açılış Kaydını Kesinleştir' }));

    await waitFor(() =>
      expect(postOpeningEntry).toHaveBeenCalledWith(supplierDraft.id, expect.anything()),
    );
  });

  it('uses the account wording when reversing an account opening', async () => {
    const user = userEvent.setup();

    vi.mocked(listOpeningEntries).mockResolvedValue(listPage([accountPosted]));

    renderWithProviders(<OpeningEntriesListPage />, { route: '/opening-entries' });

    await user.click(await screen.findByRole('button', { name: 'OPN-ACC-POSTED işlemleri' }));
    await user.click(screen.getByRole('menuitem', { name: 'Ters Çevir' }));

    expect(
      screen.getByText(
        'Bu hesap açılış tutarı ters çevrilecek. Sistem Bakiyesi buna göre yeniden hesaplanacaktır.',
      ),
    ).toBeInTheDocument();
  });

  it('keeps the reversal dialog open and explains an active-settlement conflict', async () => {
    const user = userEvent.setup();

    vi.mocked(listOpeningEntries).mockResolvedValue(listPage([supplierPosted]));
    vi.mocked(reverseOpeningEntry).mockRejectedValue(
      new ApiError(
        409,
        'This opening entry has active posted payments. Reverse those payments first; drafts do not block reversal.',
      ),
    );

    renderWithProviders(<OpeningEntriesListPage />, { route: '/opening-entries' });

    await user.click(await screen.findByRole('button', { name: 'OPN-SUP-POSTED işlemleri' }));
    await user.click(screen.getByRole('menuitem', { name: 'Ters Çevir' }));
    expect(
      screen.getByText(
        'Bu açılış kaydı için eşit tutarda ters kayıt oluşturulacak. Aktif ödeme veya tahsilat varsa önce bu işlemlerin ters çevrilmesi gerekir.',
      ),
    ).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Açılış Kaydını Ters Çevir' }));

    expect(
      await screen.findByText(
        'Bu açılış kaydı için kesinleşmiş ödeme bulunduğundan kayıt ters çevrilemez. Önce ilgili ödemeleri ters çevirin.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('alertdialog')).toBeInTheDocument();
  });
});
