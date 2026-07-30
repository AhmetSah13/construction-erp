import { screen, waitFor } from '@testing-library/react';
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
  remainingAmount: 60_000,
  isFullySettled: false,
  currency: 'TRY',
};

const activePayment: SupplierPayment = {
  id: '0198f2d0-0000-7000-8000-000000000303',
  paymentNumber: 'PAY-20260730-PARTIAL00001',
  expenseId,
  expenseNumber: postedExpense.expenseNumber,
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

    await user.click(await screen.findByRole('button', { name: 'Post' }));
    await user.click(screen.getByRole('button', { name: 'Yes, post' }));

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(expenseId);
    });
  });

  it('shows the settlement summary for a partially paid expense', async () => {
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

    expect(await screen.findByRole('heading', { name: 'Settlement' })).toBeInTheDocument();
    expect(await screen.findByText('₺60.000,00')).toBeInTheDocument();
    expect(screen.getByText('No')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: activePayment.paymentNumber })).toBeInTheDocument();
  });

  it('surfaces a conflict when reversing an expense that still has active payments', async () => {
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

    await user.click(await screen.findByRole('button', { name: 'Reverse' }));
    await user.click(screen.getByRole('button', { name: 'Yes, reverse' }));

    expect(
      await screen.findByText(/Reverse those payments before reversing the expense/),
    ).toBeInTheDocument();
  });
});
