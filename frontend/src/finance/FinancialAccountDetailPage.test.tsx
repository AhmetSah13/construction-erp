import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import FinancialAccountDetailPage from './FinancialAccountDetailPage';
import {
  getFinancialAccountSummary,
  listFinancialAccountMovements,
  type FinancialAccountMovementList,
  type FinancialAccountSummary,
} from './financeSummariesApi';
import {
  archiveFinancialAccount,
  getFinancialAccount,
  type FinancialAccount,
} from './financialAccountsApi';

vi.mock('./financialAccountsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financialAccountsApi')>()),
  getFinancialAccount: vi.fn(),
  archiveFinancialAccount: vi.fn(),
}));

vi.mock('./financeSummariesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financeSummariesApi')>()),
  getFinancialAccountSummary: vi.fn(),
  listFinancialAccountMovements: vi.fn(),
}));

const getMock = vi.mocked(getFinancialAccount);
const archiveMock = vi.mocked(archiveFinancialAccount);
const summaryMock = vi.mocked(getFinancialAccountSummary);
const movementsMock = vi.mocked(listFinancialAccountMovements);

const account: FinancialAccount = {
  id: '0198f2d0-0000-7000-8000-000000000301',
  code: 'BANK-1',
  name: 'Ziraat',
  type: 'Bank',
  currency: 'TRY',
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

const summary: FinancialAccountSummary = {
  financialAccountId: account.id,
  code: account.code,
  name: account.name,
  currency: 'TRY',
  totalInflow: 0,
  totalReversedInflow: 0,
  totalOutflow: 40_000,
  totalReversedOutflow: 0,
  netMovementAmount: -40_000,
  openingBalanceAmount: 50_000,
  derivedSystemBalance: 10_000,
};

const movements: FinancialAccountMovementList = {
  financialAccountId: account.id,
  currency: 'TRY',
  fromDate: null,
  toDate: null,
  rows: {
    items: [
      {
        movementId: '0198f2d0-0000-7000-8000-000000000302',
        date: '2026-07-30',
        movementType: 'SupplierPaymentSettlement',
        referenceNumber: 'PAY-1',
        description: 'Partial cement',
        partyId: '0198f2d0-0000-7000-8000-000000000303',
        partyDisplayName: 'Anadolu Yapı',
        expenseId: '0198f2d0-0000-7000-8000-000000000304',
        expenseNumber: 'EXP-1',
        signedAmount: -40_000,
        inflow: 0,
        reversedInflow: 0,
        outflow: 40_000,
        reversedOutflow: 0,
      },
    ],
    page: 1,
    pageSize: 20,
    totalCount: 1,
    totalPages: 1,
  },
};

describe('FinancialAccountDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    summaryMock.mockResolvedValue(summary);
    movementsMock.mockResolvedValue(movements);
  });

  it('shows account details, activity summary and movements in Turkish', async () => {
    getMock.mockResolvedValue(account);

    renderWithProviders(<FinancialAccountDetailPage />, {
      route: `/financial-accounts/${account.id}`,
      path: '/financial-accounts/:id',
    });

    expect(await screen.findByRole('heading', { name: /BANK-1 · Ziraat/ })).toBeInTheDocument();
    expect(screen.getByText('Hesap Detayı')).toBeInTheDocument();
    expect(screen.getAllByText('Banka').length).toBeGreaterThan(0);
    expect(screen.getByText('Aktif')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Düzenle' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Arşivle' })).toBeInTheDocument();

    expect(await screen.findByRole('heading', { name: 'Hareket Özeti' })).toBeInTheDocument();
    expect(
      screen.getByText(/Banka tarafından doğrulanmış veya mutabakat yapılmış bakiye değildir/i),
    ).toBeInTheDocument();
    expect(screen.getByText('Toplam Çıkış')).toBeInTheDocument();
    expect(screen.getByText('Ters Çevrilen Çıkış')).toBeInTheDocument();
    // Renamed in the onboarding package: the figure excludes the opening balance,
    // and Sistem Bakiyesi is the one that includes it.
    expect(screen.getByText('Net Operasyonel Hareket')).toBeInTheDocument();
    expect(screen.getByText('Açılış Bakiyesi')).toBeInTheDocument();
    expect(screen.getByText('Sistem Bakiyesi')).toBeInTheDocument();
    expect(await screen.findByText('Çıkış ₺40.000,00')).toBeInTheDocument();
    // The operational net and the derived balance are distinct figures.
    expect(screen.getByText('-₺40.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺50.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺10.000,00')).toBeInTheDocument();

    expect(screen.getByRole('heading', { name: 'Hesap Hareketleri' })).toBeInTheDocument();
    expect(screen.getByText('Tedarikçi Ödemesi')).toBeInTheDocument();
    expect(screen.getByText('Partial cement')).toBeInTheDocument();
  });

  it('archives only after confirmation and does not offer restore', async () => {
    const user = userEvent.setup();

    getMock.mockResolvedValue(account);
    archiveMock.mockResolvedValue({ ...account, isArchived: true });

    renderWithProviders(<FinancialAccountDetailPage />, {
      route: `/financial-accounts/${account.id}`,
      path: '/financial-accounts/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Arşivle' }));
    expect(archiveMock).not.toHaveBeenCalled();
    expect(
      screen.getByText(/Bu finansal hesap arşivlenecek. Yeni ödemelerde kullanılamaz/),
    ).toBeInTheDocument();

    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Arşivle' }),
    );

    await waitFor(() => {
      expect(archiveMock).toHaveBeenCalledWith(account.id);
    });
  });

  it('hides edit and archive when the account is already archived', async () => {
    getMock.mockResolvedValue({ ...account, isArchived: true });

    renderWithProviders(<FinancialAccountDetailPage />, {
      route: `/financial-accounts/${account.id}`,
      path: '/financial-accounts/:id',
    });

    expect(await screen.findAllByText('Arşivlendi')).not.toHaveLength(0);
    expect(screen.queryByRole('link', { name: 'Düzenle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Arşivle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Geri Yükle' })).not.toBeInTheDocument();
  });

  it('reports a failed load', async () => {
    getMock.mockRejectedValue(new ApiError(404, 'Account was not found.'));

    renderWithProviders(<FinancialAccountDetailPage />, {
      route: `/financial-accounts/${account.id}`,
      path: '/financial-accounts/:id',
    });

    expect(await screen.findByText('Account was not found.')).toBeInTheDocument();
  });
});
