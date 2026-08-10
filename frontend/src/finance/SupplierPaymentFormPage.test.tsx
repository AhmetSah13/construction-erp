import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { listGoodsReceipts, type GoodsReceipt } from '../inventory/goodsReceiptsApi';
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
  sourceType: 'Manual',
  sourceDocumentId: null,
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
const receiptExpenseId = '0198f2d0-0000-7000-8000-000000000501';
const receiptId = '0198f2d0-0000-7000-8000-000000000502';

/** A posted delivery. Its `expenseId` is the payable id a payment must target. */
const postedReceipt = {
  id: receiptId,
  receiptNumber: 'GRN-20260801-000000000001',
  supplierPartyId: supplierId,
  supplierDisplayName: 'Akçay Yapı',
  warehouseId: '0198f2d0-0000-7000-8000-000000000503',
  warehouseCode: 'ANA-DEPO',
  warehouseName: 'Ana Depo',
  receiptDate: '2026-08-01',
  currency: 'TRY',
  externalInvoiceNumber: null,
  externalDispatchNumber: null,
  externalOrderReference: null,
  note: null,
  status: 'Posted',
  totalAmount: 129_500,
  expenseId: receiptExpenseId,
  createdAtUtc: '2026-08-01T09:00:00Z',
  updatedAtUtc: '2026-08-01T09:00:00Z',
  postedAtUtc: '2026-08-01T09:00:00Z',
  reversedAtUtc: null,
  lines: [],
} satisfies GoodsReceipt;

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
    vi.mocked(listGoodsReceipts).mockResolvedValue({
      items: [postedReceipt],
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
    await screen.findByRole('option', { name: /Anadolu Yapı.*2026-07-30/ });
    await user.selectOptions(screen.getByLabelText('Ödenecek borç *'), expenseId);
    await screen.findByText('Kalan Borç');
    await user.selectOptions(screen.getByLabelText('Ödemenin çıktığı hesap *'), accountId);
    await user.clear(screen.getByLabelText('Ödeme Tarihi *'));
    await user.type(screen.getByLabelText('Ödeme Tarihi *'), '2026-07-30');
    await user.type(screen.getByLabelText('Tutar *'), '40000');
    await user.type(screen.getByLabelText('Açıklama'), 'Kısmi');
  }

  it('shows Turkish labels, Banka/Kasa options and authoritative settlement information', async () => {
    const user = userEvent.setup();
    renderWithProviders(<SupplierPaymentFormPage />, { route: '/payments/new' });
    await screen.findByRole('option', { name: /Anadolu Yapı.*2026-07-30/ });
    await user.selectOptions(screen.getByLabelText('Ödenecek borç *'), expenseId);
    expect(screen.getByRole('heading', { name: 'Yeni Ödeme' })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: /BANK-1.*Banka/ })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: /CASH-1.*Kasa/ })).toBeInTheDocument();
    expect(await screen.findByText('₺100.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺40.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺60.000,00')).toBeInTheDocument();
    expect(screen.getByText('Anadolu Yapı')).toBeInTheDocument();
  });

  /**
   * `GET /api/expenses` is scoped to manually entered expenses, so a delivery's
   * own debt only reaches this form because the page also asks for posted goods
   * receipts. Without it, "Yeni Ödeme" cannot pay for materials at all.
   */
  it('offers posted goods receipts as payables, grouped apart from manual expenses', async () => {
    const user = userEvent.setup();
    renderWithProviders(<SupplierPaymentFormPage />, { route: '/payments/new' });

    const receiptOption = await screen.findByRole('option', {
      name: /Akçay Yapı.*2026-08-01.*₺129\.500,00/,
    });

    // The value submitted is the receipt's own expense id, which is the
    // authoritative payable the API expects — never the receipt id.
    expect(receiptOption).toHaveValue(receiptExpenseId);
    expect(
      screen.getByRole('group', { name: 'Mal girişleri' }),
    ).toContainElement(receiptOption);
    expect(screen.getByRole('group', { name: 'Elle girilen giderler' })).toBeInTheDocument();

    await user.selectOptions(screen.getByLabelText('Ödenecek borç *'), receiptExpenseId);
    await waitFor(() => expect(getExpense).toHaveBeenCalledWith(receiptExpenseId));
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
    expect(await screen.findByText('Ödenecek borcu seçin.')).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Ödenecek borç *'), expenseId);
    await user.type(screen.getByLabelText('Tutar *'), '60000.01');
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
