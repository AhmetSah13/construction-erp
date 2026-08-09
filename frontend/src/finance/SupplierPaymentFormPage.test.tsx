import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import { getExpense, getExpenseSettlementSummary, listExpenses, type Expense } from './expensesApi';
import { listFinancialAccounts, type FinancialAccount } from './financialAccountsApi';
import SupplierPaymentFormPage from './SupplierPaymentFormPage';
import {
  createSupplierPayment,
  getSupplierPayment,
  updateSupplierPayment,
  type SupplierPayment,
} from './supplierPaymentsApi';

vi.mock('./expensesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./expensesApi')>()),
  listExpenses: vi.fn(),
  getExpense: vi.fn(),
  getExpenseSettlementSummary: vi.fn(),
}));
vi.mock('./financialAccountsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financialAccountsApi')>()),
  listFinancialAccounts: vi.fn(),
}));
vi.mock('./supplierPaymentsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./supplierPaymentsApi')>()),
  createSupplierPayment: vi.fn(),
  updateSupplierPayment: vi.fn(),
  getSupplierPayment: vi.fn(),
}));

const expenseId = '0198f2d0-0000-7000-8000-000000000401';
const accountId = '0198f2d0-0000-7000-8000-000000000402';
const supplierId = '0198f2d0-0000-7000-8000-000000000403';

const postedExpense: Expense = {
  id: expenseId,
  expenseNumber: 'EXP-20260730-POSTED000001',
  supplierPartyId: supplierId,
  supplierDisplayName: 'Anadolu Yapı',
  projectId: null,
  projectCode: null,
  projectName: null,
  expenseDate: '2026-07-30',
  description: 'Çimento',
  amount: 100_000,
  currency: 'TRY',
  status: 'Posted',
  reversalOfExpenseId: null,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T10:00:00Z',
  postedAtUtc: '2026-07-30T10:00:00Z',
  reversedAtUtc: null,
};
const bank: FinancialAccount = {
  id: accountId,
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
  id: `${accountId.slice(0, -1)}9`,
  code: 'CASH-1',
  name: 'Merkez Kasa',
  type: 'Cash',
};
const draft: SupplierPayment = {
  id: '0198f2d0-0000-7000-8000-000000000404',
  paymentNumber: 'PAY-20260730-DRAFT0000001',
  expenseId,
  expenseNumber: postedExpense.expenseNumber,
  supplierOpeningEntryId: null,
  supplierOpeningNumber: null,
  supplierPartyId: supplierId,
  supplierDisplayName: 'Anadolu Yapı',
  financialAccountId: accountId,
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

describe('SupplierPaymentFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(listExpenses).mockResolvedValue({
      items: [postedExpense],
      page: 1,
      pageSize: 200,
      totalCount: 1,
      totalPages: 1,
    });
    vi.mocked(getExpense).mockResolvedValue(postedExpense);
    vi.mocked(listFinancialAccounts).mockResolvedValue({
      items: [bank, cash],
      page: 1,
      pageSize: 200,
      totalCount: 2,
      totalPages: 1,
    });
    vi.mocked(getExpenseSettlementSummary).mockResolvedValue({
      expenseId,
      expenseAmount: 100_000,
      postedPaymentAmount: 40_000,
      supplierReturnCreditAmount: 0,
      remainingAmount: 60_000,
      isFullySettled: false,
      currency: 'TRY',
    });
  });

  async function fillValidForm(user: ReturnType<typeof userEvent.setup>) {
    await screen.findByRole('option', { name: /EXP-20260730-POSTED000001/ });
    await user.selectOptions(screen.getByLabelText('Gider'), expenseId);
    await screen.findByText('Kalan Borç');
    await user.selectOptions(screen.getByLabelText('Finansal Hesap'), accountId);
    await user.clear(screen.getByLabelText('Ödeme Tarihi'));
    await user.type(screen.getByLabelText('Ödeme Tarihi'), '2026-07-30');
    await user.type(screen.getByLabelText('Tutar'), '40000');
    await user.type(screen.getByLabelText('Açıklama'), 'Kısmi');
  }

  it('shows Turkish labels, Banka/Kasa options and authoritative settlement information', async () => {
    const user = userEvent.setup();
    renderWithProviders(<SupplierPaymentFormPage />, { route: '/payments/new' });
    await screen.findByRole('option', { name: /EXP-20260730-POSTED000001/ });
    await user.selectOptions(screen.getByLabelText('Gider'), expenseId);
    expect(screen.getByRole('heading', { name: 'Yeni Ödeme' })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: /BANK-1.*Banka/ })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: /CASH-1.*Kasa/ })).toBeInTheDocument();
    expect(await screen.findByText('₺100.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺40.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺60.000,00')).toBeInTheDocument();
    expect(screen.getByText('Anadolu Yapı')).toBeInTheDocument();
  });

  it('creates a partial draft payment with decimal-safe form input', async () => {
    const user = userEvent.setup();
    vi.mocked(createSupplierPayment).mockResolvedValue(draft);
    renderWithProviders(<SupplierPaymentFormPage />, { route: '/payments/new' });
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() =>
      expect(createSupplierPayment).toHaveBeenCalledWith({
        expenseId,
        // Exactly one target: the expense, with the opening target explicitly null.
        supplierOpeningEntryId: null,
        supplierPartyId: supplierId,
        financialAccountId: accountId,
        paymentDate: '2026-07-30',
        description: 'Kısmi',
        amount: 40_000,
        currency: 'TRY',
      }),
    );
    expect(await screen.findByTestId('navigated')).toBeInTheDocument();
  });

  it('validates required fields and prevents amounts above the authoritative remaining debt', async () => {
    const user = userEvent.setup();
    renderWithProviders(<SupplierPaymentFormPage />, { route: '/payments/new' });
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(await screen.findByText('Gider zorunludur.')).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Gider'), expenseId);
    await user.type(screen.getByLabelText('Tutar'), '60000.01');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(await screen.findByText('Tutar kalan borcu aşamaz (₺60.000,00).')).toBeInTheDocument();
    expect(createSupplierPayment).not.toHaveBeenCalled();
  });

  it('maps an authoritative overpayment conflict to Turkish', async () => {
    const user = userEvent.setup();
    vi.mocked(createSupplierPayment).mockRejectedValue(
      new ApiError(409, 'The remaining amount on this expense is 30000 TRY.'),
    );
    renderWithProviders(<SupplierPaymentFormPage />, { route: '/payments/new' });
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(
      await screen.findByText(/Ödeme tutarı giderin kalan borcunu aşamaz.*30000 TRY/),
    ).toBeInTheDocument();
  });

  it('loads and updates a draft while rejecting a posted edit', async () => {
    const user = userEvent.setup();
    vi.mocked(getSupplierPayment).mockResolvedValue(draft);
    vi.mocked(updateSupplierPayment).mockResolvedValue({ ...draft, description: 'Güncel' });
    const view = renderWithProviders(<SupplierPaymentFormPage />, {
      route: `/payments/${draft.id}/edit`,
      path: '/payments/:id/edit',
    });
    expect(await screen.findByRole('heading', { name: 'Ödemeyi Düzenle' })).toBeInTheDocument();
    await user.clear(screen.getByLabelText('Açıklama'));
    await user.type(screen.getByLabelText('Açıklama'), 'Güncel');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(updateSupplierPayment).toHaveBeenCalled());
    view.unmount();

    vi.mocked(getSupplierPayment).mockResolvedValue({
      ...draft,
      status: 'Posted',
      postedAtUtc: '2026-07-30T12:00:00Z',
    });
    renderWithProviders(<SupplierPaymentFormPage />, {
      route: `/payments/${draft.id}/edit`,
      path: '/payments/:id/edit',
    });
    expect(await screen.findByText('Yalnızca taslak ödemeler düzenlenebilir.')).toBeInTheDocument();
  });

  it('prevents a second submit while the first request is pending', async () => {
    const user = userEvent.setup();
    let resolveCreate: ((value: SupplierPayment) => void) | undefined;
    vi.mocked(createSupplierPayment).mockImplementation(
      () =>
        new Promise((resolve) => {
          resolveCreate = resolve;
        }),
    );
    renderWithProviders(<SupplierPaymentFormPage />, { route: '/payments/new' });
    await fillValidForm(user);
    const save = screen.getByRole('button', { name: 'Kaydet' });
    await user.click(save);
    expect(await screen.findByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: 'Kaydediliyor…' }));
    expect(createSupplierPayment).toHaveBeenCalledTimes(1);
    resolveCreate?.(draft);
  });
});
