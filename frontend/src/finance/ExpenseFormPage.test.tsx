import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { listParties } from '../parties/partiesApi';
import { listProjects } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import ExpenseFormPage from './ExpenseFormPage';
import { createExpense, type Expense } from './expensesApi';

vi.mock('./expensesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./expensesApi')>()),
  createExpense: vi.fn(),
  updateExpense: vi.fn(),
  getExpense: vi.fn(),
}));

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  listParties: vi.fn(),
}));

vi.mock('../projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../projects/projectsApi')>()),
  listProjects: vi.fn(),
}));

const createMock = vi.mocked(createExpense);
const listPartiesMock = vi.mocked(listParties);
const listProjectsMock = vi.mocked(listProjects);

const supplierId = '0198f2d0-0000-7000-8000-000000000201';

const created: Expense = {
  id: '0198f2d0-0000-7000-8000-000000000202',
  expenseNumber: 'EXP-20260730-ABCDEF123456',
  supplierPartyId: supplierId,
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

describe('ExpenseFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();

    listPartiesMock.mockResolvedValue({
      items: [
        {
          id: supplierId,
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
        },
      ],
      page: 1,
      pageSize: 200,
      totalCount: 1,
      totalPages: 1,
    });

    listProjectsMock.mockResolvedValue({
      items: [],
      page: 1,
      pageSize: 200,
      totalCount: 0,
      totalPages: 0,
    });
  });

  it('validates required fields and amount shape before calling the API', async () => {
    const user = userEvent.setup();

    renderWithProviders(<ExpenseFormPage />, { route: '/expenses/new' });

    await user.click(screen.getByRole('button', { name: 'Save expense' }));

    expect(await screen.findByText('Supplier is required.')).toBeInTheDocument();
    expect(screen.getByText('Description is required.')).toBeInTheDocument();
    expect(screen.getByText('Amount is required.')).toBeInTheDocument();
    expect(createMock).not.toHaveBeenCalled();
  });

  it('creates a draft expense with a decimal-safe amount', async () => {
    const user = userEvent.setup();

    createMock.mockResolvedValue(created);

    renderWithProviders(<ExpenseFormPage />, { route: '/expenses/new' });

    await screen.findByRole('option', { name: 'Anadolu Yapı' });
    await user.selectOptions(screen.getByLabelText('Supplier'), supplierId);
    await user.clear(screen.getByLabelText('Expense date'));
    await user.type(screen.getByLabelText('Expense date'), '2026-07-30');
    await user.type(screen.getByLabelText('Amount (TRY)'), '100000.00');
    await user.type(screen.getByLabelText('Description'), 'Cement');
    await user.click(screen.getByRole('button', { name: 'Save expense' }));

    await waitFor(() => {
      expect(createMock).toHaveBeenCalledWith({
        supplierPartyId: supplierId,
        projectId: null,
        expenseDate: '2026-07-30',
        description: 'Cement',
        amount: 100_000,
        currency: 'TRY',
      });
    });

    expect(await screen.findByTestId('navigated')).toBeInTheDocument();
  });
});
