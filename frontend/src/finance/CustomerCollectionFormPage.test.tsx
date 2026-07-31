import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import CustomerCollectionFormPage from './CustomerCollectionFormPage';
import {
  createCustomerCollection,
  getCustomerCollection,
  updateCustomerCollection,
  type CustomerCollection,
} from './customerCollectionsApi';
import {
  getCustomerReceivable,
  getReceivableSettlementSummary,
  listCustomerReceivables,
  type CustomerReceivable,
  type ReceivableSettlementSummary,
} from './customerReceivablesApi';
import { listFinancialAccounts, type FinancialAccount } from './financialAccountsApi';

vi.mock('./customerReceivablesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./customerReceivablesApi')>()),
  listCustomerReceivables: vi.fn(),
  getCustomerReceivable: vi.fn(),
  getReceivableSettlementSummary: vi.fn(),
}));
vi.mock('./financialAccountsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financialAccountsApi')>()),
  listFinancialAccounts: vi.fn(),
}));
vi.mock('./customerCollectionsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./customerCollectionsApi')>()),
  getCustomerCollection: vi.fn(),
  createCustomerCollection: vi.fn(),
  updateCustomerCollection: vi.fn(),
}));

const receivable: CustomerReceivable = {
  id: 'receivable-1',
  receivableNumber: 'REC-1',
  customerPartyId: 'customer-1',
  customerDisplayName: 'Boğaziçi İnşaat',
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

const draftReceivable: CustomerReceivable = {
  ...receivable,
  id: 'receivable-2',
  receivableNumber: 'REC-DRAFT',
  status: 'Draft',
  postedAtUtc: null,
};

const reversedReceivable: CustomerReceivable = {
  ...receivable,
  id: 'receivable-3',
  receivableNumber: 'REC-REVERSED',
  status: 'Reversed',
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

const archivedAccount: FinancialAccount = {
  ...bank,
  id: 'account-3',
  code: 'ESKI-1',
  name: 'Kapatılmış Hesap',
  isArchived: true,
};

const settlement: ReceivableSettlementSummary = {
  customerReceivableId: receivable.id,
  receivableAmount: 100_000,
  postedCollectionAmount: 40_000,
  remainingAmount: 60_000,
  isFullyCollected: false,
  currency: 'TRY',
};

const created: CustomerCollection = {
  id: 'collection-1',
  collectionNumber: 'COL-1',
  customerReceivableId: receivable.id,
  receivableNumber: receivable.receivableNumber,
  customerOpeningEntryId: null,
  customerOpeningNumber: null,
  customerPartyId: receivable.customerPartyId,
  customerDisplayName: receivable.customerDisplayName,
  financialAccountId: bank.id,
  financialAccountCode: bank.code,
  collectionDate: '2026-07-31',
  description: null,
  amount: 40_000,
  currency: 'TRY',
  status: 'Draft',
  reversalOfCollectionId: null,
  createdAtUtc: '2026-07-31T09:00:00Z',
  updatedAtUtc: '2026-07-31T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
};

function renderNew(receivableId = receivable.id) {
  return renderWithProviders(<CustomerCollectionFormPage />, {
    route: `/customer-collections/new?receivableId=${receivableId}`,
    path: '/customer-collections/new',
  });
}

describe('CustomerCollectionFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(listCustomerReceivables).mockResolvedValue({
      items: [receivable, draftReceivable, reversedReceivable],
      page: 1,
      pageSize: 200,
      totalCount: 3,
      totalPages: 1,
    });
    vi.mocked(getCustomerReceivable).mockResolvedValue(receivable);
    vi.mocked(getReceivableSettlementSummary).mockResolvedValue(settlement);
    vi.mocked(listFinancialAccounts).mockResolvedValue({
      items: [bank, cash, archivedAccount],
      page: 1,
      pageSize: 200,
      totalCount: 3,
      totalPages: 1,
    });
  });

  it('lists only collectible receivables and active Kasa/Banka accounts', async () => {
    renderNew();

    expect(await screen.findByRole('heading', { name: 'Yeni Tahsilat' })).toBeInTheDocument();
    expect(screen.getByText('Tahsilat Bilgileri')).toBeInTheDocument();
    expect(screen.getByText('Tutar ve Açıklama')).toBeInTheDocument();

    await waitFor(() =>
      expect(
        screen.getByRole('option', { name: 'REC-1 · Boğaziçi İnşaat · ₺100.000,00' }),
      ).toBeInTheDocument(),
    );
    expect(screen.queryByRole('option', { name: /REC-DRAFT/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('option', { name: /REC-REVERSED/ })).not.toBeInTheDocument();

    expect(screen.getByRole('option', { name: 'BANK-1 · Ziraat (Banka)' })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: 'KASA-1 · Merkez Kasa (Kasa)' })).toBeInTheDocument();
    expect(screen.queryByRole('option', { name: /ESKI-1/ })).not.toBeInTheDocument();
  });

  it('shows the customer and the authoritative settlement figures for the selected receivable', async () => {
    renderNew();

    expect(await screen.findByText('Alacak ve Müşteri Özeti')).toBeInTheDocument();
    expect(screen.getByText('Boğaziçi İnşaat')).toBeInTheDocument();
    expect(screen.getByText('Alacak Tutarı')).toBeInTheDocument();
    expect(screen.getByText('Tahsil Edilen')).toBeInTheDocument();
    expect(screen.getByText('Kalan Alacak')).toBeInTheDocument();
    expect(screen.getByText('₺100.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺40.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺60.000,00')).toBeInTheDocument();
  });

  it('offers the remaining amount as a convenience without replacing server validation', async () => {
    const user = userEvent.setup();

    renderNew();

    await user.click(await screen.findByRole('button', { name: 'Kalan tutarı kullan' }));

    expect(screen.getByLabelText('Tutar')).toHaveValue('60000');
  });

  it('warns before sending an amount above the remaining receivable', async () => {
    const user = userEvent.setup();

    renderNew();

    await screen.findByText('Alacak ve Müşteri Özeti');
    await user.selectOptions(screen.getByLabelText('Finansal Hesap'), bank.id);
    await user.type(screen.getByLabelText('Tutar'), '70000');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(
      await screen.findByText('Tahsilat tutarı kalan alacağı aşamaz (₺60.000,00).'),
    ).toBeInTheDocument();
    expect(createCustomerCollection).not.toHaveBeenCalled();
  });

  it('creates a partial collection carrying the receivable customer', async () => {
    const user = userEvent.setup();

    vi.mocked(createCustomerCollection).mockResolvedValue(created);

    renderNew();

    await screen.findByText('Alacak ve Müşteri Özeti');
    await user.selectOptions(screen.getByLabelText('Finansal Hesap'), bank.id);
    await user.clear(screen.getByLabelText('Tahsilat Tarihi'));
    await user.type(screen.getByLabelText('Tahsilat Tarihi'), '2026-07-31');
    await user.type(screen.getByLabelText('Tutar'), '40000');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() =>
      expect(createCustomerCollection).toHaveBeenCalledWith({
        customerReceivableId: receivable.id,
        // Exactly one target: the receivable, with the opening target explicitly null.
        customerOpeningEntryId: null,
        customerPartyId: receivable.customerPartyId,
        financialAccountId: bank.id,
        collectionDate: '2026-07-31',
        description: null,
        amount: 40_000,
        currency: 'TRY',
      }),
    );
  });

  it('requires the receivable and the account', async () => {
    const user = userEvent.setup();

    renderWithProviders(<CustomerCollectionFormPage />, {
      route: '/customer-collections/new',
      path: '/customer-collections/new',
    });

    await screen.findByLabelText('Müşteri Alacağı');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Müşteri alacağı zorunludur.')).toBeInTheDocument();
    expect(screen.getByText('Finansal hesap zorunludur.')).toBeInTheDocument();
    expect(createCustomerCollection).not.toHaveBeenCalled();
  });

  it('does not submit twice while the first save is still in flight', async () => {
    const user = userEvent.setup();

    let resolveSave: ((value: CustomerCollection) => void) | undefined;
    vi.mocked(createCustomerCollection).mockReturnValue(
      new Promise<CustomerCollection>((resolve) => {
        resolveSave = resolve;
      }),
    );

    renderNew();

    await screen.findByText('Alacak ve Müşteri Özeti');
    await user.selectOptions(screen.getByLabelText('Finansal Hesap'), bank.id);
    await user.type(screen.getByLabelText('Tutar'), '40000');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() =>
      expect(screen.getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled(),
    );
    await user.click(screen.getByRole('button', { name: 'Kaydediliyor…' }));

    expect(createCustomerCollection).toHaveBeenCalledTimes(1);

    resolveSave?.(created);
    await waitFor(() => expect(screen.getByTestId('navigated')).toBeInTheDocument());
  });

  it('surfaces a server overcollection rejection in Turkish and stays on the form', async () => {
    const user = userEvent.setup();

    // The client-side guidance passes, but the server remains the authority.
    vi.mocked(getReceivableSettlementSummary).mockResolvedValue({
      ...settlement,
      remainingAmount: 100_000,
    });
    vi.mocked(createCustomerCollection).mockRejectedValue(
      new ApiError(409, 'Collection would exceed the receivable. Remaining amount is 60000 TRY.'),
    );

    renderNew();

    await screen.findByText('Alacak ve Müşteri Özeti');
    await user.selectOptions(screen.getByLabelText('Finansal Hesap'), bank.id);
    await user.type(screen.getByLabelText('Tutar'), '70000');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(
      await screen.findByText(
        'Tahsilat tutarı alacağın kalan tutarını aşamaz. Kalan alacak: 60000 TRY.',
      ),
    ).toBeInTheDocument();
    expect(screen.queryByTestId('navigated')).not.toBeInTheDocument();
  });

  it('loads a draft for editing with the receivable locked, and refuses a posted one', async () => {
    vi.mocked(getCustomerCollection).mockResolvedValue(created);
    vi.mocked(updateCustomerCollection).mockResolvedValue(created);

    const view = renderWithProviders(<CustomerCollectionFormPage />, {
      route: `/customer-collections/${created.id}/edit`,
      path: '/customer-collections/:id/edit',
    });

    expect(await screen.findByRole('heading', { name: 'Tahsilatı Düzenle' })).toBeInTheDocument();
    await waitFor(() => expect(screen.getByLabelText('Tutar')).toHaveValue('40000'));
    expect(screen.getByLabelText('Müşteri Alacağı')).toBeDisabled();

    view.unmount();

    vi.mocked(getCustomerCollection).mockResolvedValue({ ...created, status: 'Posted' });

    renderWithProviders(<CustomerCollectionFormPage />, {
      route: `/customer-collections/${created.id}/edit`,
      path: '/customer-collections/:id/edit',
    });

    expect(
      await screen.findByText('Yalnızca taslak tahsilatlar düzenlenebilir.'),
    ).toBeInTheDocument();
  });
});
