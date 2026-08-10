import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { listParties } from '../parties/partiesApi';
import { listProjects } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import ExpenseFormPage from './ExpenseFormPage';
import { createExpense, getExpense, updateExpense, type Expense } from './expensesApi';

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
const updateMock = vi.mocked(updateExpense);
const getMock = vi.mocked(getExpense);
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
  sourceType: 'Manual',
  sourceDocumentId: null,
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

    expect(await screen.findByRole('heading', { name: 'Yeni Gider' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Tedarikçi zorunludur.')).toBeInTheDocument();
    expect(screen.getByText('Açıklama zorunludur.')).toBeInTheDocument();
    expect(screen.getByText('Tutar zorunludur.')).toBeInTheDocument();
    expect(createMock).not.toHaveBeenCalled();
  });

  it('creates a draft expense with a decimal-safe amount', async () => {
    const user = userEvent.setup();

    createMock.mockResolvedValue(created);

    renderWithProviders(<ExpenseFormPage />, { route: '/expenses/new' });

    await screen.findByRole('option', { name: /Anadolu Yapı/ });
    await user.selectOptions(screen.getByLabelText(/Tedarikçi/), supplierId);
    await user.clear(screen.getByLabelText(/Gider Tarihi/));
    await user.type(screen.getByLabelText(/Gider Tarihi/), '2026-07-30');
    await user.type(screen.getByLabelText(/^Tutar/), '100000.00');
    await user.type(screen.getByLabelText(/Açıklama/), 'Cement');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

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

  it('loads a draft for edit and saves updates', async () => {
    const user = userEvent.setup();

    getMock.mockResolvedValue(created);
    updateMock.mockResolvedValue({ ...created, description: 'Cement bag' });

    renderWithProviders(<ExpenseFormPage />, {
      route: `/expenses/${created.id}/edit`,
      path: '/expenses/:id/edit',
    });

    expect(await screen.findByRole('heading', { name: 'Gideri Düzenle' })).toBeInTheDocument();
    await user.clear(screen.getByLabelText(/Açıklama/));
    await user.type(screen.getByLabelText(/Açıklama/), 'Cement bag');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(updateMock).toHaveBeenCalledWith(
        created.id,
        expect.objectContaining({ description: 'Cement bag', amount: 100_000 }),
      );
    });
  });

  it('blocks editing a posted expense', async () => {
    getMock.mockResolvedValue({ ...created, status: 'Posted' });

    renderWithProviders(<ExpenseFormPage />, {
      route: `/expenses/${created.id}/edit`,
      path: '/expenses/:id/edit',
    });

    expect(await screen.findByText(/Yalnızca taslak giderler düzenlenebilir/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
  });

  it('prevents a second submit while the first is in flight', async () => {
    const user = userEvent.setup();
    let resolveCreate: ((value: Expense) => void) | undefined;

    createMock.mockImplementation(
      () =>
        new Promise<Expense>((resolve) => {
          resolveCreate = resolve;
        }),
    );

    renderWithProviders(<ExpenseFormPage />, { route: '/expenses/new' });

    await screen.findByRole('option', { name: /Anadolu Yapı/ });
    await user.selectOptions(screen.getByLabelText(/Tedarikçi/), supplierId);
    await user.clear(screen.getByLabelText(/Gider Tarihi/));
    await user.type(screen.getByLabelText(/Gider Tarihi/), '2026-07-30');
    await user.type(screen.getByLabelText(/^Tutar/), '100000');
    await user.type(screen.getByLabelText(/Açıklama/), 'Cement');

    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(await screen.findByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: 'Kaydediliyor…' }));

    expect(createMock).toHaveBeenCalledTimes(1);
    resolveCreate?.(created);
  });

  it('shows backend validation errors', async () => {
    const user = userEvent.setup();

    createMock.mockRejectedValue(
      new ApiError(400, 'One or more validation errors occurred.', {
        Amount: ['Amount must be greater than zero.'],
      }),
    );

    renderWithProviders(<ExpenseFormPage />, { route: '/expenses/new' });

    await screen.findByRole('option', { name: /Anadolu Yapı/ });
    await user.selectOptions(screen.getByLabelText(/Tedarikçi/), supplierId);
    await user.clear(screen.getByLabelText(/Gider Tarihi/));
    await user.type(screen.getByLabelText(/Gider Tarihi/), '2026-07-30');
    await user.type(screen.getByLabelText(/^Tutar/), '100000');
    await user.type(screen.getByLabelText(/Açıklama/), 'Cement');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText(/Amount must be greater than zero/)).toBeInTheDocument();
  });
});
