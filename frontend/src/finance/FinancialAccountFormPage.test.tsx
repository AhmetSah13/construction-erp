import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import FinancialAccountFormPage from './FinancialAccountFormPage';
import {
  createFinancialAccount,
  getFinancialAccount,
  updateFinancialAccount,
  type FinancialAccount,
} from './financialAccountsApi';

vi.mock('./financialAccountsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financialAccountsApi')>()),
  createFinancialAccount: vi.fn(),
  updateFinancialAccount: vi.fn(),
  getFinancialAccount: vi.fn(),
}));

const createMock = vi.mocked(createFinancialAccount);
const updateMock = vi.mocked(updateFinancialAccount);
const getMock = vi.mocked(getFinancialAccount);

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

    expect(screen.getByRole('heading', { name: 'Yeni Hesap' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Hesap kodu zorunludur.')).toBeInTheDocument();
    expect(screen.getByText('Hesap adı zorunludur.')).toBeInTheDocument();
    expect(createMock).not.toHaveBeenCalled();
  });

  it('creates a bank account and leaves the form on success', async () => {
    const user = userEvent.setup();

    createMock.mockResolvedValue(created);

    renderWithProviders(<FinancialAccountFormPage />, { route: '/financial-accounts/new' });

    await user.type(screen.getByLabelText(/Hesap Kodu/), 'BANK-1');
    await user.type(screen.getByLabelText(/Hesap Adı/), 'Ziraat');
    await user.selectOptions(screen.getByLabelText(/Hesap Türü/), 'Bank');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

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

  it('loads an existing account for edit and saves updates', async () => {
    const user = userEvent.setup();

    getMock.mockResolvedValue(created);
    updateMock.mockResolvedValue({ ...created, name: 'Ziraat Güncel' });

    renderWithProviders(<FinancialAccountFormPage />, {
      route: `/financial-accounts/${created.id}/edit`,
      path: '/financial-accounts/:id/edit',
    });

    expect(await screen.findByRole('heading', { name: 'Hesabı Düzenle' })).toBeInTheDocument();
    expect(screen.getByLabelText(/Hesap Kodu/)).toHaveValue('BANK-1');

    await user.clear(screen.getByLabelText(/Hesap Adı/));
    await user.type(screen.getByLabelText(/Hesap Adı/), 'Ziraat Güncel');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(updateMock).toHaveBeenCalledWith(created.id, {
        code: 'BANK-1',
        name: 'Ziraat Güncel',
        type: 'Bank',
        currency: 'TRY',
      });
    });
  });

  it('blocks editing an archived account', async () => {
    getMock.mockResolvedValue({ ...created, isArchived: true });

    renderWithProviders(<FinancialAccountFormPage />, {
      route: `/financial-accounts/${created.id}/edit`,
      path: '/financial-accounts/:id/edit',
    });

    expect(await screen.findByText(/arşivlendiği için artık düzenlenemez/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
  });

  it('shows a duplicate-code conflict from the API', async () => {
    const user = userEvent.setup();

    createMock.mockRejectedValue(new ApiError(409, 'An account with this code already exists.'));

    renderWithProviders(<FinancialAccountFormPage />, { route: '/financial-accounts/new' });

    await user.type(screen.getByLabelText(/Hesap Kodu/), 'BANK-1');
    await user.type(screen.getByLabelText(/Hesap Adı/), 'Ziraat');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(
      await screen.findByText('An account with this code already exists.'),
    ).toBeInTheDocument();
  });
});
