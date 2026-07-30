import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import FinancialAccountFormPage from './FinancialAccountFormPage';
import { createFinancialAccount, type FinancialAccount } from './financialAccountsApi';

vi.mock('./financialAccountsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financialAccountsApi')>()),
  createFinancialAccount: vi.fn(),
  updateFinancialAccount: vi.fn(),
  getFinancialAccount: vi.fn(),
}));

const createMock = vi.mocked(createFinancialAccount);

const created: FinancialAccount = {
  id: '0198f2d0-0000-7000-8000-000000000101',
  code: 'BANK-1',
  name: 'Ziraat',
  type: 'Bank',
  currency: 'TRY',
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

describe('FinancialAccountFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('refuses to submit without a code and a name', async () => {
    const user = userEvent.setup();

    renderWithProviders(<FinancialAccountFormPage />, { route: '/financial-accounts/new' });

    await user.click(screen.getByRole('button', { name: 'Save account' }));

    expect(await screen.findByText('Code is required.')).toBeInTheDocument();
    expect(screen.getByText('Name is required.')).toBeInTheDocument();
    expect(createMock).not.toHaveBeenCalled();
  });

  it('creates a bank account and leaves the form on success', async () => {
    const user = userEvent.setup();

    createMock.mockResolvedValue(created);

    renderWithProviders(<FinancialAccountFormPage />, { route: '/financial-accounts/new' });

    await user.type(screen.getByLabelText('Code'), 'BANK-1');
    await user.type(screen.getByLabelText('Name'), 'Ziraat');
    await user.selectOptions(screen.getByLabelText('Type'), 'Bank');
    await user.click(screen.getByRole('button', { name: 'Save account' }));

    await waitFor(() => {
      expect(createMock).toHaveBeenCalledWith({
        code: 'BANK-1',
        name: 'Ziraat',
        type: 'Bank',
        currency: 'TRY',
      });
    });

    expect(await screen.findByTestId('navigated')).toBeInTheDocument();
  });

  it('shows a duplicate-code conflict from the API', async () => {
    const user = userEvent.setup();

    createMock.mockRejectedValue(new ApiError(409, 'An account with this code already exists.'));

    renderWithProviders(<FinancialAccountFormPage />, { route: '/financial-accounts/new' });

    await user.type(screen.getByLabelText('Code'), 'BANK-1');
    await user.type(screen.getByLabelText('Name'), 'Ziraat');
    await user.click(screen.getByRole('button', { name: 'Save account' }));

    expect(
      await screen.findByText('An account with this code already exists.'),
    ).toBeInTheDocument();
  });
});
