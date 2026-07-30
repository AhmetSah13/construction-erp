import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import { getExpenseSettlementSummary, listExpenses, type Expense } from './expensesApi';
import { listFinancialAccounts, type FinancialAccount } from './financialAccountsApi';
import SupplierPaymentFormPage from './SupplierPaymentFormPage';
import { createSupplierPayment, type SupplierPayment } from './supplierPaymentsApi';

vi.mock('./expensesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./expensesApi')>()),
  listExpenses: vi.fn(),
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

const listExpensesMock = vi.mocked(listExpenses);
const settlementMock = vi.mocked(getExpenseSettlementSummary);
const listAccountsMock = vi.mocked(listFinancialAccounts);
const createMock = vi.mocked(createSupplierPayment);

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
  description: 'Cement',
  amount: 100_000,
  currency: 'TRY',
  status: 'Posted',
  reversalOfExpenseId: null,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T10:00:00Z',
  postedAtUtc: '2026-07-30T10:00:00Z',
  reversedAtUtc: null,
};

const account: FinancialAccount = {
  id: accountId,
  code: 'BANK-1',
  name: 'Ziraat',
  type: 'Bank',
  currency: 'TRY',
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

const created: SupplierPayment = {
  id: '0198f2d0-0000-7000-8000-000000000404',
  paymentNumber: 'PAY-20260730-DRAFT0000001',
  expenseId,
  expenseNumber: postedExpense.expenseNumber,
  supplierPartyId: supplierId,
  supplierDisplayName: 'Anadolu Yapı',
  financialAccountId: accountId,
  financialAccountCode: 'BANK-1',
  paymentDate: '2026-07-30',
  description: 'Partial',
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

    listExpensesMock.mockResolvedValue({
      items: [postedExpense],
      page: 1,
      pageSize: 200,
      totalCount: 1,
      totalPages: 1,
    });
    listAccountsMock.mockResolvedValue({
      items: [account],
      page: 1,
      pageSize: 200,
      totalCount: 1,
      totalPages: 1,
    });
    settlementMock.mockResolvedValue({
      expenseId,
      expenseAmount: 100_000,
      postedPaymentAmount: 0,
      remainingAmount: 100_000,
      isFullySettled: false,
      currency: 'TRY',
    });
  });

  it('creates a draft payment against a posted expense', async () => {
    const user = userEvent.setup();

    createMock.mockResolvedValue(created);

    renderWithProviders(<SupplierPaymentFormPage />, { route: '/payments/new' });

    await screen.findByRole('option', { name: /EXP-20260730-POSTED000001/ });
    await user.selectOptions(screen.getByLabelText('Posted expense'), expenseId);
    await user.selectOptions(screen.getByLabelText('Financial account'), accountId);
    await user.clear(screen.getByLabelText('Payment date'));
    await user.type(screen.getByLabelText('Payment date'), '2026-07-30');
    await user.type(screen.getByLabelText('Amount (TRY)'), '40000');
    await user.type(screen.getByLabelText('Description'), 'Partial');
    await user.click(screen.getByRole('button', { name: 'Save payment' }));

    await waitFor(() => {
      expect(createMock).toHaveBeenCalledWith({
        expenseId,
        supplierPartyId: supplierId,
        financialAccountId: accountId,
        paymentDate: '2026-07-30',
        description: 'Partial',
        amount: 40_000,
        currency: 'TRY',
      });
    });

    expect(await screen.findByTestId('navigated')).toBeInTheDocument();
  });

  it('displays an overpayment conflict from the API', async () => {
    const user = userEvent.setup();

    createMock.mockRejectedValue(
      new ApiError(409, 'The remaining amount on this expense is 100000 TRY.'),
    );

    renderWithProviders(<SupplierPaymentFormPage />, { route: '/payments/new' });

    await screen.findByRole('option', { name: /EXP-20260730-POSTED000001/ });
    await user.selectOptions(screen.getByLabelText('Posted expense'), expenseId);
    await user.selectOptions(screen.getByLabelText('Financial account'), accountId);
    await user.type(screen.getByLabelText('Amount (TRY)'), '150000');
    await user.click(screen.getByRole('button', { name: 'Save payment' }));

    expect(
      await screen.findByText('The remaining amount on this expense is 100000 TRY.'),
    ).toBeInTheDocument();
  });
});
