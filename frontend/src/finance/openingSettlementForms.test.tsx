import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import CustomerCollectionFormPage from './CustomerCollectionFormPage';
import {
  createCustomerCollection,
  getCustomerCollection,
  type CustomerCollection,
} from './customerCollectionsApi';
import {
  getCustomerReceivable,
  getReceivableSettlementSummary,
  listCustomerReceivables,
} from './customerReceivablesApi';
import { listGoodsReceipts } from '../inventory/goodsReceiptsApi';
import { getExpense, getExpenseSettlementSummary, listExpenses } from './expensesApi';
import { listFinancialAccounts, type FinancialAccount } from './financialAccountsApi';
import {
  getOpeningEntry,
  getOpeningEntrySettlementSummary,
  type OpeningEntry,
  type OpeningEntrySettlementSummary,
} from './openingEntriesApi';
import SupplierPaymentFormPage from './SupplierPaymentFormPage';
import {
  createSupplierPayment,
  getSupplierPayment,
  type SupplierPayment,
} from './supplierPaymentsApi';

vi.mock('../inventory/goodsReceiptsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../inventory/goodsReceiptsApi')>()),
  listGoodsReceipts: vi.fn(),
}));
vi.mock('./expensesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./expensesApi')>()),
  listExpenses: vi.fn(),
  getExpense: vi.fn(),
  getExpenseSettlementSummary: vi.fn(),
}));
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
vi.mock('./openingEntriesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./openingEntriesApi')>()),
  getOpeningEntry: vi.fn(),
  getOpeningEntrySettlementSummary: vi.fn(),
}));
vi.mock('./supplierPaymentsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./supplierPaymentsApi')>()),
  createSupplierPayment: vi.fn(),
  getSupplierPayment: vi.fn(),
}));
vi.mock('./customerCollectionsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./customerCollectionsApi')>()),
  createCustomerCollection: vi.fn(),
  getCustomerCollection: vi.fn(),
}));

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

const supplierOpening: OpeningEntry = {
  id: 'opening-sup',
  openingNumber: 'OPN-SUP-1',
  type: 'SupplierPayable',
  partyId: 'party-supplier',
  partyDisplayName: 'Anadolu Yapı',
  financialAccountId: null,
  financialAccountCode: null,
  financialAccountName: null,
  projectId: null,
  projectCode: null,
  projectName: null,
  openingDate: '2026-01-01',
  description: 'Devreden tedarikçi borcu',
  amount: 100_000,
  currency: 'TRY',
  status: 'Posted',
  reversalOfOpeningEntryId: null,
  createdAtUtc: '2026-07-31T09:00:00Z',
  updatedAtUtc: '2026-07-31T10:00:00Z',
  postedAtUtc: '2026-07-31T10:00:00Z',
  reversedAtUtc: null,
};

const customerOpening: OpeningEntry = {
  ...supplierOpening,
  id: 'opening-cus',
  openingNumber: 'OPN-CUS-1',
  type: 'CustomerReceivable',
  partyId: 'party-customer',
  partyDisplayName: 'Boğaziçi İnşaat',
};

const supplierSettlement: OpeningEntrySettlementSummary = {
  financialOpeningEntryId: supplierOpening.id,
  type: 'SupplierPayable',
  openingAmount: 100_000,
  postedPaymentAmount: 40_000,
  postedCollectionAmount: 0,
  remainingAmount: 60_000,
  isFullySettled: false,
  currency: 'TRY',
};

const customerSettlement: OpeningEntrySettlementSummary = {
  ...supplierSettlement,
  financialOpeningEntryId: customerOpening.id,
  type: 'CustomerReceivable',
  postedPaymentAmount: 0,
  postedCollectionAmount: 40_000,
};

const savedPayment: SupplierPayment = {
  id: 'payment-1',
  paymentNumber: 'PAY-1',
  expenseId: null,
  expenseNumber: null,
  supplierOpeningEntryId: supplierOpening.id,
  supplierOpeningNumber: supplierOpening.openingNumber,
  supplierPartyId: supplierOpening.partyId!,
  supplierDisplayName: 'Anadolu Yapı',
  financialAccountId: account.id,
  financialAccountCode: account.code,
  paymentDate: '2026-07-31',
  description: null,
  amount: 40_000,
  currency: 'TRY',
  status: 'Draft',
  reversalOfPaymentId: null,
  createdAtUtc: '2026-07-31T09:00:00Z',
  updatedAtUtc: '2026-07-31T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
};

const savedCollection: CustomerCollection = {
  id: 'collection-1',
  collectionNumber: 'COL-1',
  customerReceivableId: null,
  receivableNumber: null,
  customerOpeningEntryId: customerOpening.id,
  customerOpeningNumber: customerOpening.openingNumber,
  customerPartyId: customerOpening.partyId!,
  customerDisplayName: 'Boğaziçi İnşaat',
  financialAccountId: account.id,
  financialAccountCode: account.code,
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

const emptyPage = { items: [], page: 1, pageSize: 200, totalCount: 0, totalPages: 1 };
const accountPage = { items: [account], page: 1, pageSize: 200, totalCount: 1, totalPages: 1 };

describe('settling an opening position through the existing forms', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(listFinancialAccounts).mockResolvedValue(accountPage);
    vi.mocked(listExpenses).mockResolvedValue(emptyPage);
    vi.mocked(listGoodsReceipts).mockResolvedValue(emptyPage);
    vi.mocked(listCustomerReceivables).mockResolvedValue(emptyPage);
    vi.mocked(createSupplierPayment).mockResolvedValue(savedPayment);
    vi.mocked(createCustomerCollection).mockResolvedValue(savedCollection);
    vi.mocked(getOpeningEntry).mockResolvedValue(supplierOpening);
    vi.mocked(getOpeningEntrySettlementSummary).mockResolvedValue(supplierSettlement);
  });

  it('pays an opening payable with exactly one authoritative target id', async () => {
    const user = userEvent.setup();

    renderWithProviders(<SupplierPaymentFormPage />, {
      route: `/payments/new?openingEntryId=${supplierOpening.id}`,
      path: '/payments/new',
    });

    // The target is displayed and fixed — never a re-pickable expense list.
    await waitFor(() =>
      expect(screen.getByLabelText('Ödenecek Açılış Kaydı')).toHaveValue(
        'OPN-SUP-1 · Tedarikçi Açılış Borcu',
      ),
    );
    expect(screen.queryByLabelText('Ödenecek borç *')).not.toBeInTheDocument();
    expect(
      screen.getByText(/Açılış borcuna yapılan ödemeler proje maliyetini değiştirmez/),
    ).toBeInTheDocument();

    // Authoritative settlement figures come from the server.
    expect(await screen.findByText('Açılış Borcu Özeti')).toBeInTheDocument();
    expect(screen.getByText((text) => text.includes('60.000,00'))).toBeInTheDocument();

    await screen.findByRole('option', { name: /BANK-1/ });
    await user.selectOptions(screen.getByLabelText('Ödemenin çıktığı hesap *'), account.id);
    await user.type(screen.getByLabelText(/^Tutar/), '40000');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() =>
      expect(createSupplierPayment).toHaveBeenCalledWith({
        expenseId: null,
        supplierOpeningEntryId: supplierOpening.id,
        supplierPartyId: supplierOpening.partyId,
        financialAccountId: account.id,
        paymentDate: expect.any(String),
        description: null,
        amount: 40_000,
        currency: 'TRY',
      }),
    );
    // Never an invented expense id.
    expect(getExpense).not.toHaveBeenCalled();
  });

  it('warns before over-paying an opening payable', async () => {
    const user = userEvent.setup();

    renderWithProviders(<SupplierPaymentFormPage />, {
      route: `/payments/new?openingEntryId=${supplierOpening.id}`,
      path: '/payments/new',
    });

    await screen.findByLabelText('Ödenecek Açılış Kaydı');
    await screen.findByRole('option', { name: /BANK-1/ });
    await user.selectOptions(screen.getByLabelText('Ödemenin çıktığı hesap *'), account.id);
    await user.type(screen.getByLabelText(/^Tutar/), '70000');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText(/Tutar kalan borcu aşamaz/)).toBeInTheDocument();
    expect(createSupplierPayment).not.toHaveBeenCalled();
  });

  it('surfaces the server over-payment conflict in Turkish', async () => {
    const user = userEvent.setup();

    vi.mocked(createSupplierPayment).mockRejectedValue(
      new ApiError(
        409,
        'Payment would overpay the opening payable. Remaining amount is 60000 TRY.',
      ),
    );

    renderWithProviders(<SupplierPaymentFormPage />, {
      route: `/payments/new?openingEntryId=${supplierOpening.id}`,
      path: '/payments/new',
    });

    await screen.findByLabelText('Ödenecek Açılış Kaydı');
    await screen.findByRole('option', { name: /BANK-1/ });
    await user.selectOptions(screen.getByLabelText('Ödemenin çıktığı hesap *'), account.id);
    await user.type(screen.getByLabelText(/^Tutar/), '40000');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(
      await screen.findByText(
        /Tutar açılış kaydının kalan tutarını aşamaz\. Kalan tutar: 60000 TRY\./,
      ),
    ).toBeInTheDocument();
  });

  it('keeps the normal expense-target payment flow unchanged', async () => {
    vi.mocked(getOpeningEntry).mockRejectedValue(new Error('should not be called'));

    renderWithProviders(<SupplierPaymentFormPage />, {
      route: '/payments/new',
      path: '/payments/new',
    });

    // Without an opening id in the URL the expense picker is what the user sees.
    expect(await screen.findByLabelText('Ödenecek borç *')).toBeInTheDocument();
    expect(screen.queryByLabelText('Ödenecek Açılış Kaydı')).not.toBeInTheDocument();
    expect(getOpeningEntry).not.toHaveBeenCalled();
    expect(getOpeningEntrySettlementSummary).not.toHaveBeenCalled();
  });

  it('collects an opening receivable with exactly one authoritative target id', async () => {
    const user = userEvent.setup();

    vi.mocked(getOpeningEntry).mockResolvedValue(customerOpening);
    vi.mocked(getOpeningEntrySettlementSummary).mockResolvedValue(customerSettlement);

    renderWithProviders(<CustomerCollectionFormPage />, {
      route: `/customer-collections/new?openingEntryId=${customerOpening.id}`,
      path: '/customer-collections/new',
    });

    await waitFor(() =>
      expect(screen.getByLabelText('Tahsil Edilecek Açılış Kaydı')).toHaveValue(
        'OPN-CUS-1 · Müşteri Açılış Alacağı',
      ),
    );
    expect(screen.queryByLabelText('Müşteri Alacağı')).not.toBeInTheDocument();
    expect(
      screen.getByText(/Açılış alacağından yapılan tahsilatlar net müşteri alacağını değiştirmez/),
    ).toBeInTheDocument();
    expect(await screen.findByText('Açılış Alacağı Özeti')).toBeInTheDocument();

    await screen.findByRole('option', { name: /BANK-1/ });
    await user.selectOptions(screen.getByLabelText('Finansal Hesap'), account.id);
    await user.type(screen.getByLabelText(/^Tutar/), '40000');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() =>
      expect(createCustomerCollection).toHaveBeenCalledWith({
        customerReceivableId: null,
        customerOpeningEntryId: customerOpening.id,
        customerPartyId: customerOpening.partyId,
        financialAccountId: account.id,
        collectionDate: expect.any(String),
        description: null,
        amount: 40_000,
        currency: 'TRY',
      }),
    );
    expect(getCustomerReceivable).not.toHaveBeenCalled();
  });

  it('keeps the normal receivable-target collection flow unchanged', async () => {
    renderWithProviders(<CustomerCollectionFormPage />, {
      route: '/customer-collections/new',
      path: '/customer-collections/new',
    });

    expect(await screen.findByLabelText('Müşteri Alacağı')).toBeInTheDocument();
    expect(screen.queryByLabelText('Tahsil Edilecek Açılış Kaydı')).not.toBeInTheDocument();
    expect(getOpeningEntry).not.toHaveBeenCalled();
  });

  it('refuses an account-balance opening as a settlement target', async () => {
    const user = userEvent.setup();

    vi.mocked(getOpeningEntry).mockResolvedValue({
      ...supplierOpening,
      type: 'FinancialAccountBalance',
    });

    renderWithProviders(<SupplierPaymentFormPage />, {
      route: `/payments/new?openingEntryId=${supplierOpening.id}`,
      path: '/payments/new',
    });

    await screen.findByLabelText('Ödenecek Açılış Kaydı');
    await screen.findByRole('option', { name: /BANK-1/ });
    await user.selectOptions(screen.getByLabelText('Ödemenin çıktığı hesap *'), account.id);
    await user.type(screen.getByLabelText(/^Tutar/), '10000');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(
      await screen.findByText(
        'Geçerli, kesinleşmiş ve ters çevrilmemiş bir Tedarikçi Açılış Borcu kaydı seçin.',
      ),
    ).toBeInTheDocument();
    expect(createSupplierPayment).not.toHaveBeenCalled();
  });

  it('edits a draft payment that already targets an opening entry', async () => {
    vi.mocked(getSupplierPayment).mockResolvedValue(savedPayment);
    vi.mocked(getExpenseSettlementSummary).mockRejectedValue(new Error('should not be called'));

    renderWithProviders(<SupplierPaymentFormPage />, {
      route: '/payments/payment-1/edit',
      path: '/payments/:id/edit',
    });

    await waitFor(() =>
      expect(screen.getByLabelText('Ödenecek Açılış Kaydı')).toHaveValue(
        'OPN-SUP-1 · Tedarikçi Açılış Borcu',
      ),
    );
    expect(screen.queryByLabelText('Ödenecek borç *')).not.toBeInTheDocument();
  });

  it('edits a draft collection that already targets an opening entry', async () => {
    vi.mocked(getOpeningEntry).mockResolvedValue(customerOpening);
    vi.mocked(getOpeningEntrySettlementSummary).mockResolvedValue(customerSettlement);
    vi.mocked(getCustomerCollection).mockResolvedValue(savedCollection);

    renderWithProviders(<CustomerCollectionFormPage />, {
      route: '/customer-collections/collection-1/edit',
      path: '/customer-collections/:id/edit',
    });

    await waitFor(() =>
      expect(screen.getByLabelText('Tahsil Edilecek Açılış Kaydı')).toHaveValue(
        'OPN-CUS-1 · Müşteri Açılış Alacağı',
      ),
    );
    expect(screen.queryByLabelText('Müşteri Alacağı')).not.toBeInTheDocument();
    expect(getReceivableSettlementSummary).not.toHaveBeenCalled();
  });
});
