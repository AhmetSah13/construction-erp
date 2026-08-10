import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import ExpenseDetailPage from './ExpenseDetailPage';
import {
  getExpense,
  getExpenseSettlementSummary,
  postExpense,
  reverseExpense,
  type Expense,
  type ExpenseSettlementSummary,
} from './expensesApi';
import { listSupplierPayments, type SupplierPayment } from './supplierPaymentsApi';

vi.mock('./expensesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./expensesApi')>()),
  getExpense: vi.fn(),
  getExpenseSettlementSummary: vi.fn(),
  postExpense: vi.fn(),
  reverseExpense: vi.fn(),
}));

vi.mock('./supplierPaymentsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./supplierPaymentsApi')>()),
  listSupplierPayments: vi.fn(),
}));

const getExpenseMock = vi.mocked(getExpense);
const settlementMock = vi.mocked(getExpenseSettlementSummary);
const postMock = vi.mocked(postExpense);
const reverseMock = vi.mocked(reverseExpense);
const listPaymentsMock = vi.mocked(listSupplierPayments);

const expenseId = '0198f2d0-0000-7000-8000-000000000301';

const draftExpense: Expense = {
  id: expenseId,
  expenseNumber: 'EXP-20260730-DRAFT0000001',
  supplierPartyId: '0198f2d0-0000-7000-8000-000000000302',
  supplierDisplayName: 'Anadolu Yapı',
  projectId: null,
  projectCode: null,
  projectName: null,
  expenseDate: '2026-07-30',
  description: 'Cement',
  amount: 100_000,
  currency: 'TRY',
  status: 'Draft',
  sourceType: 'Manual',
  sourceDocumentId: null,
  reversalOfExpenseId: null,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
};

const postedExpense: Expense = {
  ...draftExpense,
  status: 'Posted',
  postedAtUtc: '2026-07-30T10:00:00Z',
};

const partialSettlement: ExpenseSettlementSummary = {
  expenseId,
  expenseAmount: 100_000,
  postedPaymentAmount: 40_000,
  supplierReturnCreditAmount: 0,
  remainingAmount: 60_000,
  isFullySettled: false,
  currency: 'TRY',
};

const fullSettlement: ExpenseSettlementSummary = {
  expenseId,
  expenseAmount: 100_000,
  postedPaymentAmount: 100_000,
  supplierReturnCreditAmount: 0,
  remainingAmount: 0,
  isFullySettled: true,
  currency: 'TRY',
};

const activePayment: SupplierPayment = {
  id: '0198f2d0-0000-7000-8000-000000000303',
  paymentNumber: 'PAY-20260730-PARTIAL00001',
  expenseId,
  expenseNumber: postedExpense.expenseNumber,
  supplierOpeningEntryId: null,
  supplierOpeningNumber: null,
  supplierPartyId: postedExpense.supplierPartyId,
  supplierDisplayName: 'Anadolu Yapı',
  financialAccountId: '0198f2d0-0000-7000-8000-000000000304',
  financialAccountCode: 'BANK-1',
  paymentDate: '2026-07-30',
  description: 'Partial',
  amount: 40_000,
  currency: 'TRY',
  status: 'Posted',
  reversalOfPaymentId: null,
  createdAtUtc: '2026-07-30T11:00:00Z',
  updatedAtUtc: '2026-07-30T11:00:00Z',
  postedAtUtc: '2026-07-30T11:00:00Z',
  reversedAtUtc: null,
};

describe('ExpenseDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listPaymentsMock.mockResolvedValue({
      items: [],
      page: 1,
      pageSize: 50,
      totalCount: 0,
      totalPages: 0,
    });
  });

  it('posts a draft expense after confirmation', async () => {
    const user = userEvent.setup();

    getExpenseMock.mockResolvedValue(draftExpense);
    postMock.mockResolvedValue(postedExpense);

    renderWithProviders(<ExpenseDetailPage />, {
      route: `/expenses/${expenseId}`,
      path: '/expenses/:id',
    });

    expect(await screen.findByText('Gider Detayı')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Düzenle' })).toBeInTheDocument();

    await user.click(await screen.findByRole('button', { name: 'Kesinleştir' }));
    expect(postMock).not.toHaveBeenCalled();
    expect(screen.getByText(/tedarikçiye borç hareketi oluşturulacak/)).toBeInTheDocument();

    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Gideri Kesinleştir' }),
    );

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(expenseId);
    });
  });

  it('shows the settlement summary and related payment links for a partially paid expense', async () => {
    getExpenseMock.mockResolvedValue(postedExpense);
    settlementMock.mockResolvedValue(partialSettlement);
    listPaymentsMock.mockResolvedValue({
      items: [activePayment],
      page: 1,
      pageSize: 50,
      totalCount: 1,
      totalPages: 1,
    });

    renderWithProviders(<ExpenseDetailPage />, {
      route: `/expenses/${expenseId}`,
      path: '/expenses/:id',
    });

    expect(await screen.findByRole('heading', { name: 'Ödeme Özeti' })).toBeInTheDocument();
    expect(
      screen.getByText(/Ödemeler tedarikçi borcunu azaltır; giderin proje maliyetini değiştirmez/),
    ).toBeInTheDocument();
    expect(await screen.findByText('Gider Tutarı')).toBeInTheDocument();
    expect(screen.getByText('Ödenen Tutar')).toBeInTheDocument();
    expect(screen.getByText('Kalan Borç')).toBeInTheDocument();
    expect(await screen.findByText('₺60.000,00')).toBeInTheDocument();
    expect(screen.getByText('Kısmen veya henüz ödenmedi')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'İlgili Tedarikçi Ödemeleri' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: activePayment.paymentNumber })).toHaveAttribute(
      'href',
      `/payments/${activePayment.id}`,
    );
    expect(screen.queryByRole('link', { name: 'Düzenle' })).not.toBeInTheDocument();
  });

  it('shows fully settled presentation', async () => {
    getExpenseMock.mockResolvedValue(postedExpense);
    settlementMock.mockResolvedValue(fullSettlement);

    renderWithProviders(<ExpenseDetailPage />, {
      route: `/expenses/${expenseId}`,
      path: '/expenses/:id',
    });

    expect(await screen.findByText('Tamamen Ödendi')).toBeInTheDocument();
    expect(screen.getByText('₺0,00')).toBeInTheDocument();
  });

  it('surfaces a Turkish conflict when reversing an expense that still has active payments', async () => {
    const user = userEvent.setup();

    getExpenseMock.mockResolvedValue(postedExpense);
    settlementMock.mockResolvedValue(partialSettlement);
    listPaymentsMock.mockResolvedValue({
      items: [activePayment],
      page: 1,
      pageSize: 50,
      totalCount: 1,
      totalPages: 1,
    });
    reverseMock.mockRejectedValue(
      new ApiError(
        409,
        'This expense has posted supplier payments. Reverse those payments before reversing the expense. Draft payments do not block reversal.',
      ),
    );

    renderWithProviders(<ExpenseDetailPage />, {
      route: `/expenses/${expenseId}`,
      path: '/expenses/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    expect(screen.getByText(/eşit tutarda ters kayıt oluşturulacak/)).toBeInTheDocument();

    const dialog = screen.getByRole('alertdialog');
    await user.click(within(dialog).getByRole('button', { name: 'Ters Çevir' }));

    expect(
      await within(dialog).findByText(
        'Bu gider için kesinleşmiş ödeme bulunduğundan gider ters çevrilemez. Önce ilgili ödemeleri ters çevirin.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('alertdialog')).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Ters Çevir' })).toBeEnabled();
    expect(within(dialog).getByRole('button', { name: 'İptal' })).toBeEnabled();
  });

  it('closes the confirmation dialog after a successful reverse', async () => {
    const user = userEvent.setup();

    getExpenseMock.mockResolvedValue(postedExpense);
    settlementMock.mockResolvedValue({
      ...partialSettlement,
      postedPaymentAmount: 0,
      remainingAmount: 100_000,
    });
    reverseMock.mockResolvedValue({
      ...postedExpense,
      status: 'Reversed',
      reversedAtUtc: '2026-07-30T12:00:00Z',
    });

    renderWithProviders(<ExpenseDetailPage />, {
      route: `/expenses/${expenseId}`,
      path: '/expenses/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Ters Çevir' }),
    );

    await waitFor(() => {
      expect(reverseMock).toHaveBeenCalledWith(expenseId);
    });
    await waitFor(() => {
      expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
    });
  });

  it('does not submit reverse twice while the request is pending', async () => {
    const user = userEvent.setup();
    let resolveReverse: ((value: Expense) => void) | undefined;

    getExpenseMock.mockResolvedValue(postedExpense);
    settlementMock.mockResolvedValue({
      ...partialSettlement,
      postedPaymentAmount: 0,
      remainingAmount: 100_000,
    });
    reverseMock.mockImplementation(
      () =>
        new Promise<Expense>((resolve) => {
          resolveReverse = resolve;
        }),
    );

    renderWithProviders(<ExpenseDetailPage />, {
      route: `/expenses/${expenseId}`,
      path: '/expenses/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    const dialog = screen.getByRole('alertdialog');
    await user.click(within(dialog).getByRole('button', { name: 'Ters Çevir' }));

    expect(await within(dialog).findByRole('button', { name: 'Ters çevriliyor…' })).toBeDisabled();
    await user.click(within(dialog).getByRole('button', { name: 'Ters çevriliyor…' }));
    expect(reverseMock).toHaveBeenCalledTimes(1);

    resolveReverse?.({
      ...postedExpense,
      status: 'Reversed',
      reversedAtUtc: '2026-07-30T12:00:00Z',
    });
  });

  it('shows an empty state when there are no related payments', async () => {
    getExpenseMock.mockResolvedValue(postedExpense);
    settlementMock.mockResolvedValue({
      ...partialSettlement,
      postedPaymentAmount: 0,
      remainingAmount: 100_000,
    });

    renderWithProviders(<ExpenseDetailPage />, {
      route: `/expenses/${expenseId}`,
      path: '/expenses/:id',
    });

    expect(await screen.findByText('Ödeme yok')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ödeme Kaydet' })).toBeInTheDocument();
  });
});
