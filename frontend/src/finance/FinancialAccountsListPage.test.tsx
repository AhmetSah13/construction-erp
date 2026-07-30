import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { renderWithProviders } from '../test/renderWithProviders';
import FinancialAccountsListPage from './FinancialAccountsListPage';
import {
  archiveFinancialAccount,
  listFinancialAccounts,
  type FinancialAccount,
} from './financialAccountsApi';

vi.mock('./financialAccountsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financialAccountsApi')>()),
  listFinancialAccounts: vi.fn(),
  archiveFinancialAccount: vi.fn(),
}));

const listMock = vi.mocked(listFinancialAccounts);
const archiveMock = vi.mocked(archiveFinancialAccount);

const bank: FinancialAccount = {
  id: '0198f2d0-0000-7000-8000-000000000201',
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
  id: '0198f2d0-0000-7000-8000-000000000202',
  code: 'CASH-1',
  name: 'Merkez Kasa',
  type: 'Cash',
};

function page(items: FinancialAccount[]): PagedResult<FinancialAccount> {
  return { items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 };
}

async function openRowMenu(user: ReturnType<typeof userEvent.setup>, code: string): Promise<void> {
  await user.click(screen.getByRole('button', { name: `${code} işlemleri` }));
}

describe('FinancialAccountsListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows Turkish list labels including Cash and Bank', async () => {
    listMock.mockResolvedValue(page([bank, cash]));

    renderWithProviders(<FinancialAccountsListPage />);

    expect(await screen.findByRole('heading', { name: 'Finansal Hesaplar' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Yeni Hesap' })).toBeInTheDocument();
    expect(await screen.findByRole('link', { name: 'BANK-1' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Hesap Kodu' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Hesap Adı' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Hesap Türü' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Para Birimi' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Durum' })).toBeInTheDocument();
    expect(screen.getAllByText('Banka').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Kasa').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Aktif').length).toBeGreaterThan(0);
  });

  it('shows a loading skeleton while the list is pending', () => {
    listMock.mockReturnValue(new Promise(() => undefined));

    renderWithProviders(<FinancialAccountsListPage />);

    expect(screen.getByRole('status')).toHaveTextContent('Finansal hesaplar yükleniyor…');
  });

  it('shows an empty state instead of an empty table', async () => {
    listMock.mockResolvedValue(page([]));

    renderWithProviders(<FinancialAccountsListPage />);

    expect(await screen.findByText('Hesap bulunamadı')).toBeInTheDocument();
    expect(screen.getByText(/Bu filtreye uyan finansal hesap yok/)).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('reports a failed request', async () => {
    listMock.mockRejectedValue(new ApiError(403, 'You may not view accounts.'));

    renderWithProviders(<FinancialAccountsListPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent('You may not view accounts.');
  });

  it('passes search, type and include-archived filters to the API', async () => {
    const user = userEvent.setup();

    listMock.mockResolvedValue(page([bank]));

    renderWithProviders(<FinancialAccountsListPage />);

    await screen.findByRole('link', { name: 'BANK-1' });

    await user.type(screen.getByLabelText('Ara'), 'ziraat');
    await user.selectOptions(screen.getByLabelText('Hesap Türü'), 'Bank');
    await user.click(screen.getByLabelText('Arşivlenenleri Göster'));

    await waitFor(() => {
      expect(listMock).toHaveBeenLastCalledWith(
        expect.objectContaining({
          search: 'ziraat',
          type: 'Bank',
          includeArchived: true,
          page: 1,
        }),
      );
    });
  });

  it('archives from the action menu only after confirmation', async () => {
    const user = userEvent.setup();

    listMock.mockResolvedValue(page([bank]));
    archiveMock.mockResolvedValue({ ...bank, isArchived: true });

    renderWithProviders(<FinancialAccountsListPage />);

    await screen.findByRole('link', { name: 'BANK-1' });
    await openRowMenu(user, 'BANK-1');
    await user.click(screen.getByRole('menuitem', { name: 'Arşivle' }));

    expect(archiveMock).not.toHaveBeenCalled();
    expect(
      screen.getByText(/Bu finansal hesap arşivlenecek. Yeni ödemelerde kullanılamaz/),
    ).toBeInTheDocument();

    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Arşivle' }),
    );

    await waitFor(() => {
      expect(archiveMock.mock.calls[0]?.[0]).toBe(bank.id);
    });
  });

  it('does not offer restore or edit for an archived account', async () => {
    const user = userEvent.setup();

    listMock.mockResolvedValue(page([{ ...bank, isArchived: true }]));

    renderWithProviders(<FinancialAccountsListPage />);

    const row = (await screen.findByRole('link', { name: 'BANK-1' })).closest('tr')!;
    expect(within(row).getByText('Arşivlendi')).toBeInTheDocument();

    await openRowMenu(user, 'BANK-1');
    expect(screen.queryByRole('menuitem', { name: 'Arşivle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('menuitem', { name: 'Düzenle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('menuitem', { name: 'Geri Yükle' })).not.toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'İncele' })).toBeInTheDocument();
  });
});
