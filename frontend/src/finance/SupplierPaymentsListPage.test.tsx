import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { listParties, type Party } from '../parties/partiesApi';
import { renderWithProviders } from '../test/renderWithProviders';
import { listExpenses, type Expense } from './expensesApi';
import { listFinancialAccounts, type FinancialAccount } from './financialAccountsApi';
import SupplierPaymentsListPage from './SupplierPaymentsListPage';
import {
  listSupplierPayments,
  postSupplierPayment,
  type SupplierPayment,
} from './supplierPaymentsApi';

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  listParties: vi.fn(),
}));
vi.mock('./expensesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./expensesApi')>()),
  listExpenses: vi.fn(),
}));
vi.mock('./financialAccountsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financialAccountsApi')>()),
  listFinancialAccounts: vi.fn(),
}));
vi.mock('./supplierPaymentsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./supplierPaymentsApi')>()),
  listSupplierPayments: vi.fn(),
  postSupplierPayment: vi.fn(),
  reverseSupplierPayment: vi.fn(),
}));

const supplier: Party = {
  id: 'supplier-1',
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
};
const expense: Expense = {
  id: 'expense-1',
  expenseNumber: 'EXP-1',
  supplierPartyId: supplier.id,
  supplierDisplayName: supplier.displayName,
  projectId: null,
  projectCode: null,
  projectName: null,
  expenseDate: '2026-07-30',
  description: 'Çimento',
  amount: 100_000,
  currency: 'TRY',
  status: 'Posted',
  reversalOfExpenseId: null,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
  postedAtUtc: '2026-07-30T10:00:00Z',
  reversedAtUtc: null,
};
const account: FinancialAccount = {
  id: 'account-1',
  code: 'BANK-1',
  name: 'Ziraat',
  type: 'Bank',
  currency: 'TRY',
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};
const draft: SupplierPayment = {
  id: 'payment-1',
  paymentNumber: 'PAY-DRAFT-1',
  expenseId: expense.id,
  expenseNumber: expense.expenseNumber,
  supplierOpeningEntryId: null,
  supplierOpeningNumber: null,
  supplierPartyId: supplier.id,
  supplierDisplayName: supplier.displayName,
  financialAccountId: account.id,
  financialAccountCode: account.code,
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
const page = (items: readonly SupplierPayment[]) => ({
  items,
  page: 1,
  pageSize: 20,
  totalCount: items.length,
  totalPages: 1,
});

describe('SupplierPaymentsListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(listSupplierPayments).mockResolvedValue(page([draft]));
    vi.mocked(listExpenses).mockResolvedValue({
      items: [expense],
      page: 1,
      pageSize: 200,
      totalCount: 1,
      totalPages: 1,
    });
    vi.mocked(listFinancialAccounts).mockResolvedValue({
      items: [account],
      page: 1,
      pageSize: 200,
      totalCount: 1,
      totalPages: 1,
    });
    vi.mocked(listParties).mockImplementation((params) =>
      Promise.resolve({
        items: params.role === 'Supplier' ? [supplier] : [],
        page: 1,
        pageSize: 200,
        totalCount: params.role === 'Supplier' ? 1 : 0,
        totalPages: 1,
      }),
    );
  });

  it('renders the Turkish list, status and lifecycle-specific draft actions', async () => {
    const user = userEvent.setup();
    renderWithProviders(<SupplierPaymentsListPage />, { route: '/payments' });
    expect(await screen.findByRole('heading', { name: 'Tedarikçi Ödemeleri' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Yeni Ödeme' })).toBeInTheDocument();
    await screen.findByText('PAY-DRAFT-1');
    expect(screen.getByText((content) => content.includes('40.000,00'))).toBeInTheDocument();
    expect(screen.getAllByText('Taslak')).toHaveLength(2);
    await user.click(screen.getByRole('button', { name: 'PAY-DRAFT-1 işlemleri' }));
    const menu = screen.getByRole('menu');
    expect(within(menu).getByText('İncele')).toBeInTheDocument();
    expect(within(menu).getByText('Düzenle')).toBeInTheDocument();
    expect(within(menu).getByText('Kesinleştir')).toBeInTheDocument();
    expect(within(menu).queryByText('Ters Çevir')).not.toBeInTheDocument();
  });

  it('passes search and all finance filters to the API', async () => {
    const user = userEvent.setup();
    renderWithProviders(<SupplierPaymentsListPage />, { route: '/payments' });
    await screen.findByText('PAY-DRAFT-1');
    await user.type(screen.getByLabelText('Ara'), 'PAY');
    await user.selectOptions(screen.getByLabelText('Gider'), expense.id);
    await user.selectOptions(screen.getByLabelText('Tedarikçi'), supplier.id);
    await user.selectOptions(screen.getByLabelText('Finansal Hesap'), account.id);
    await user.selectOptions(screen.getByLabelText('Durum'), 'Posted');
    await user.type(screen.getByLabelText('Başlangıç tarihi'), '2026-07-01');
    await user.type(screen.getByLabelText('Bitiş tarihi'), '2026-07-31');
    await waitFor(() =>
      expect(listSupplierPayments).toHaveBeenLastCalledWith(
        expect.objectContaining({
          search: 'PAY',
          expenseId: expense.id,
          supplierPartyId: supplier.id,
          financialAccountId: account.id,
          status: 'Posted',
          fromDate: '2026-07-01',
          toDate: '2026-07-31',
          page: 1,
        }),
      ),
    );
  });

  it('renders loading and empty states', async () => {
    vi.mocked(listSupplierPayments).mockImplementation(() => new Promise(() => undefined));
    const view = renderWithProviders(<SupplierPaymentsListPage />, { route: '/payments' });
    expect(screen.getByRole('status')).toHaveTextContent('Tedarikçi ödemeleri yükleniyor…');
    view.unmount();
    vi.mocked(listSupplierPayments).mockResolvedValue(page([]));
    renderWithProviders(<SupplierPaymentsListPage />, { route: '/payments' });
    expect(await screen.findByText('Ödeme bulunamadı')).toBeInTheDocument();
  });

  it('keeps post confirmation open and shows a Turkish conflict after failure', async () => {
    const user = userEvent.setup();
    vi.mocked(postSupplierPayment).mockRejectedValue(
      new ApiError(
        409,
        'The selected financial account is archived and cannot be used for a payment.',
      ),
    );
    renderWithProviders(<SupplierPaymentsListPage />, { route: '/payments' });
    await user.click(await screen.findByRole('button', { name: 'PAY-DRAFT-1 işlemleri' }));
    await user.click(screen.getByRole('menuitem', { name: 'Kesinleştir' }));
    await user.click(screen.getByRole('button', { name: 'Ödemeyi Kesinleştir' }));
    expect(
      await screen.findByText(
        'Arşivlenmiş finansal hesap bu işlemde kullanılamaz. Aktif bir hesap seçin.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('alertdialog')).toBeInTheDocument();
  });
});
