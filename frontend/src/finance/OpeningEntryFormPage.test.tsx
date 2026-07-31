import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { listParties, type Party } from '../parties/partiesApi';
import { listProjects, type Project } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import { listFinancialAccounts, type FinancialAccount } from './financialAccountsApi';
import OpeningEntryFormPage from './OpeningEntryFormPage';
import {
  createOpeningEntry,
  getOpeningEntry,
  updateOpeningEntry,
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
  getOpeningEntry: vi.fn(),
  createOpeningEntry: vi.fn(),
  updateOpeningEntry: vi.fn(),
}));

function makeParty(id: string, displayName: string, roles: Party['roles']): Party {
  return {
    id,
    displayName,
    kind: 'Organization',
    roles,
    taxNumber: null,
    taxOffice: null,
    email: null,
    phone: null,
    address: null,
    isArchived: false,
    createdAtUtc: '2026-07-30T09:00:00Z',
    updatedAtUtc: '2026-07-30T09:00:00Z',
  };
}

const supplier = makeParty('supplier-1', 'Anadolu Yapı', ['Supplier']);
const subcontractor = makeParty('sub-1', 'Cemil Usta', ['Subcontractor']);
const customer = makeParty('customer-1', 'Boğaziçi İnşaat', ['Customer']);
const archivedSupplier: Party = {
  ...makeParty('supplier-2', 'Kapalı Tedarik', ['Supplier']),
  isArchived: true,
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

const archivedAccount: FinancialAccount = {
  ...account,
  id: 'account-2',
  code: 'OLD-1',
  isArchived: true,
};

const draft: OpeningEntry = {
  id: 'opening-1',
  openingNumber: 'OPN-DRAFT-1',
  type: 'SupplierPayable',
  partyId: supplier.id,
  partyDisplayName: supplier.displayName,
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

const pageOf = <T,>(items: readonly T[]) => ({
  items,
  page: 1,
  pageSize: 200,
  totalCount: items.length,
  totalPages: 1,
});

function mockPartiesByRole(): void {
  vi.mocked(listParties).mockImplementation((params) => {
    if (params.role === 'Supplier') return Promise.resolve(pageOf([supplier, archivedSupplier]));
    if (params.role === 'Subcontractor') return Promise.resolve(pageOf([subcontractor]));
    if (params.role === 'Customer') return Promise.resolve(pageOf([customer]));
    return Promise.resolve(pageOf([]));
  });
}

describe('OpeningEntryFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mockPartiesByRole();
    vi.mocked(listProjects).mockResolvedValue(pageOf([project]));
    vi.mocked(listFinancialAccounts).mockResolvedValue(pageOf([account, archivedAccount]));
    vi.mocked(createOpeningEntry).mockResolvedValue(draft);
    vi.mocked(updateOpeningEntry).mockResolvedValue(draft);
  });

  it('shows supplier and subcontractor parties for a supplier opening, and hides archived ones', async () => {
    renderWithProviders(<OpeningEntryFormPage />, { route: '/opening-entries/new' });

    expect(await screen.findByRole('heading', { name: 'Yeni Açılış Kaydı' })).toBeInTheDocument();
    expect(
      screen.getByText(
        'Açılış kayıtları, sistem kullanılmaya başlanmadan önce var olan borç, alacak ve hesap tutarlarını sisteme taşır.',
      ),
    ).toBeInTheDocument();

    const partySelect = await screen.findByLabelText('Tedarikçi / Taşeron *');
    await waitFor(() =>
      expect(within(partySelect).queryByRole('option', { name: /Anadolu Yapı/ })).not.toBeNull(),
    );
    expect(within(partySelect).getByRole('option', { name: /Cemil Usta/ })).toBeInTheDocument();
    expect(within(partySelect).queryByRole('option', { name: /Kapalı Tedarik/ })).toBeNull();
    expect(within(partySelect).queryByRole('option', { name: /Boğaziçi/ })).toBeNull();
  });

  it('swaps the target fields when the opening type changes', async () => {
    const user = userEvent.setup();

    renderWithProviders(<OpeningEntryFormPage />, { route: '/opening-entries/new' });

    await screen.findByLabelText('Tedarikçi / Taşeron *');
    expect(screen.getByLabelText('Proje')).toBeInTheDocument();
    expect(screen.queryByLabelText('Finansal Hesap *')).toBeNull();

    await user.selectOptions(screen.getByLabelText('Açılış Türü *'), 'CustomerReceivable');
    const customerSelect = await screen.findByLabelText('Müşteri *');
    await waitFor(() =>
      expect(within(customerSelect).queryByRole('option', { name: /Boğaziçi/ })).not.toBeNull(),
    );
    expect(within(customerSelect).queryByRole('option', { name: /Anadolu Yapı/ })).toBeNull();

    await user.selectOptions(screen.getByLabelText('Açılış Türü *'), 'FinancialAccountBalance');
    const accountSelect = await screen.findByLabelText('Finansal Hesap *');
    expect(within(accountSelect).getByRole('option', { name: /BANK-1/ })).toBeInTheDocument();
    expect(within(accountSelect).queryByRole('option', { name: /OLD-1/ })).toBeNull();
    // A party or project can no longer be chosen for an account opening.
    expect(screen.queryByLabelText('Tedarikçi / Taşeron *')).toBeNull();
    expect(screen.queryByLabelText('Müşteri *')).toBeNull();
    expect(screen.queryByLabelText('Proje')).toBeNull();
    expect(
      screen.getByText(
        'Negatif tutar, hesabın sistem başlangıcındaki eksi operasyonel konumunu gösterir.',
      ),
    ).toBeInTheDocument();
  });

  it('never submits a stale target id after the opening type changes', async () => {
    const user = userEvent.setup();

    renderWithProviders(<OpeningEntryFormPage />, { route: '/opening-entries/new' });

    // Pick a supplier and a project, then switch to an account opening.
    const partySelect = await screen.findByLabelText('Tedarikçi / Taşeron *');
    await waitFor(() =>
      expect(within(partySelect).queryByRole('option', { name: /Anadolu Yapı/ })).not.toBeNull(),
    );
    await user.selectOptions(partySelect, supplier.id);
    await user.selectOptions(screen.getByLabelText('Proje'), project.id);

    await user.selectOptions(screen.getByLabelText('Açılış Türü *'), 'FinancialAccountBalance');
    await user.selectOptions(await screen.findByLabelText('Finansal Hesap *'), account.id);
    await user.type(screen.getByLabelText('Tutar *'), '50000');
    await user.type(screen.getByLabelText('Açıklama *'), 'Banka açılış');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() =>
      expect(createOpeningEntry).toHaveBeenCalledWith({
        type: 'FinancialAccountBalance',
        partyId: null,
        financialAccountId: account.id,
        projectId: null,
        openingDate: expect.any(String),
        description: 'Banka açılış',
        amount: 50_000,
        currency: 'TRY',
      }),
    );
  });

  it('requires a positive amount for a party opening', async () => {
    const user = userEvent.setup();

    renderWithProviders(<OpeningEntryFormPage />, { route: '/opening-entries/new' });

    const partySelect = await screen.findByLabelText('Tedarikçi / Taşeron *');
    await waitFor(() =>
      expect(within(partySelect).queryByRole('option', { name: /Anadolu Yapı/ })).not.toBeNull(),
    );
    await user.selectOptions(partySelect, supplier.id);
    await user.type(screen.getByLabelText('Tutar *'), '-100');
    await user.type(screen.getByLabelText('Açıklama *'), 'Geçersiz');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(
      await screen.findByText(
        'En fazla iki ondalık basamaklı pozitif bir tutar girin (örnek: 100000 veya 40.50).',
      ),
    ).toBeInTheDocument();
    expect(createOpeningEntry).not.toHaveBeenCalled();
  });

  it('accepts a negative account opening but refuses zero', async () => {
    const user = userEvent.setup();

    renderWithProviders(<OpeningEntryFormPage />, { route: '/opening-entries/new' });

    await user.selectOptions(
      await screen.findByLabelText('Açılış Türü *'),
      'FinancialAccountBalance',
    );
    await user.selectOptions(await screen.findByLabelText('Finansal Hesap *'), account.id);
    await user.type(screen.getByLabelText('Açıklama *'), 'Banka açılış');

    await user.type(screen.getByLabelText('Tutar *'), '0');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(await screen.findByText('Açılış tutarı sıfır olamaz.')).toBeInTheDocument();
    expect(createOpeningEntry).not.toHaveBeenCalled();

    await user.clear(screen.getByLabelText('Tutar *'));
    await user.type(screen.getByLabelText('Tutar *'), '-25000');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() =>
      expect(createOpeningEntry).toHaveBeenCalledWith(
        expect.objectContaining({ amount: -25_000, financialAccountId: account.id }),
      ),
    );
  });

  it('loads a draft for editing and updates it', async () => {
    const user = userEvent.setup();

    vi.mocked(getOpeningEntry).mockResolvedValue(draft);

    renderWithProviders(<OpeningEntryFormPage />, {
      route: '/opening-entries/opening-1/edit',
      path: '/opening-entries/:id/edit',
    });

    expect(
      await screen.findByRole('heading', { name: 'Açılış Kaydını Düzenle' }),
    ).toBeInTheDocument();
    await waitFor(() => expect(screen.getByLabelText('Tutar *')).toHaveValue('100000'));
    // The type is fixed once the record exists.
    expect(screen.getByLabelText('Açılış Türü *')).toBeDisabled();

    await user.clear(screen.getByLabelText('Tutar *'));
    await user.type(screen.getByLabelText('Tutar *'), '75000');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() =>
      expect(updateOpeningEntry).toHaveBeenCalledWith(
        'opening-1',
        expect.objectContaining({ amount: 75_000, partyId: supplier.id }),
      ),
    );
  });

  it('refuses to edit a posted opening entry', async () => {
    vi.mocked(getOpeningEntry).mockResolvedValue({ ...draft, status: 'Posted' });

    renderWithProviders(<OpeningEntryFormPage />, {
      route: '/opening-entries/opening-1/edit',
      path: '/opening-entries/:id/edit',
    });

    expect(await screen.findByText('Açılış kaydı düzenlenemez')).toBeInTheDocument();
  });

  it('prefills a replacement from a reversed entry and creates a new record', async () => {
    const user = userEvent.setup();

    vi.mocked(getOpeningEntry).mockResolvedValue({
      ...draft,
      status: 'Reversed',
      reversedAtUtc: '2026-07-31T12:00:00Z',
    });

    renderWithProviders(<OpeningEntryFormPage />, {
      route: '/opening-entries/new?replaceId=opening-1',
      path: '/opening-entries/new',
    });

    expect(await screen.findByText('Yenisiyle Değiştir')).toBeInTheDocument();
    expect(
      screen.getByText(/Ters çevrilmiş bir açılış kaydının yerine yeni bir kayıt oluşturuyorsunuz/),
    ).toBeInTheDocument();
    await waitFor(() => expect(screen.getByLabelText('Tutar *')).toHaveValue('100000'));

    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    // A create, never an update of the reversed record.
    await waitFor(() => expect(createOpeningEntry).toHaveBeenCalled());
    expect(updateOpeningEntry).not.toHaveBeenCalled();
  });

  it('disables the submit button while a save is in flight', async () => {
    const user = userEvent.setup();

    let resolve: ((entry: OpeningEntry) => void) | undefined;
    vi.mocked(createOpeningEntry).mockImplementation(
      () => new Promise<OpeningEntry>((r) => (resolve = r)),
    );

    renderWithProviders(<OpeningEntryFormPage />, { route: '/opening-entries/new' });

    const partySelect = await screen.findByLabelText('Tedarikçi / Taşeron *');
    await waitFor(() =>
      expect(within(partySelect).queryByRole('option', { name: /Anadolu Yapı/ })).not.toBeNull(),
    );
    await user.selectOptions(partySelect, supplier.id);
    await user.type(screen.getByLabelText('Tutar *'), '100000');
    await user.type(screen.getByLabelText('Açıklama *'), 'Devreden borç');

    const submit = screen.getByRole('button', { name: 'Kaydet' });
    await user.click(submit);

    await waitFor(() =>
      expect(screen.getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled(),
    );
    await user.click(screen.getByRole('button', { name: 'Kaydediliyor…' }));
    expect(createOpeningEntry).toHaveBeenCalledTimes(1);

    resolve?.(draft);
  });

  it('explains the active-account-opening conflict returned by the API', async () => {
    const user = userEvent.setup();

    vi.mocked(createOpeningEntry).mockRejectedValue(
      new ApiError(
        409,
        'This financial account already has an active posted opening balance in this currency. Reverse the existing opening before posting a new one.',
      ),
    );

    renderWithProviders(<OpeningEntryFormPage />, { route: '/opening-entries/new' });

    await user.selectOptions(
      await screen.findByLabelText('Açılış Türü *'),
      'FinancialAccountBalance',
    );
    await user.selectOptions(await screen.findByLabelText('Finansal Hesap *'), account.id);
    await user.type(screen.getByLabelText('Tutar *'), '50000');
    await user.type(screen.getByLabelText('Açıklama *'), 'İkinci açılış');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(
      await screen.findByText(
        'Bu finansal hesap için aktif bir açılış kaydı zaten bulunuyor. Önce mevcut kaydı ters çevirin, ardından yeni açılış kaydını oluşturun.',
      ),
    ).toBeInTheDocument();
  });
});
