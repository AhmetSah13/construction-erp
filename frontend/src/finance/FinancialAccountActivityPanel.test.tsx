import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import FinancialAccountActivityPanel from './FinancialAccountActivityPanel';
import {
  getFinancialAccountSummary,
  listFinancialAccountMovements,
  type FinancialAccountMovementList,
  type FinancialAccountSummary,
} from './financeSummariesApi';

vi.mock('./financeSummariesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financeSummariesApi')>()),
  getFinancialAccountSummary: vi.fn(),
  listFinancialAccountMovements: vi.fn(),
}));

const summaryMock = vi.mocked(getFinancialAccountSummary);
const movementsMock = vi.mocked(listFinancialAccountMovements);

const accountId = '0198f2d0-0000-7000-8000-000000000401';

const summary: FinancialAccountSummary = {
  financialAccountId: accountId,
  code: 'BANK-1',
  name: 'Ziraat',
  currency: 'TRY',
  totalInflow: 25_000,
  totalReversedInflow: 5_000,
  totalOutflow: 40_000,
  totalReversedOutflow: 10_000,
  netMovementAmount: -30_000,
  openingBalanceAmount: 50_000,
  derivedSystemBalance: 20_000,
};

const emptyMovements: FinancialAccountMovementList = {
  financialAccountId: accountId,
  currency: 'TRY',
  fromDate: null,
  toDate: null,
  rows: { items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0 },
};

const pagedMovements: FinancialAccountMovementList = {
  financialAccountId: accountId,
  currency: 'TRY',
  fromDate: '2026-07-01',
  toDate: '2026-07-31',
  rows: {
    items: [
      {
        movementId: '0198f2d0-0000-7000-8000-000000000402',
        date: '2026-07-30',
        movementType: 'SupplierPaymentSettlement',
        referenceNumber: 'PAY-1',
        description: 'Partial',
        partyId: null,
        partyDisplayName: null,
        expenseId: '0198f2d0-0000-7000-8000-000000000403',
        expenseNumber: 'EXP-1',
        signedAmount: -40_000,
        inflow: 0,
        reversedInflow: 0,
        outflow: 40_000,
        reversedOutflow: 0,
      },
      {
        movementId: '0198f2d0-0000-7000-8000-000000000404',
        date: '2026-07-31',
        movementType: 'SupplierPaymentSettlementReversal',
        referenceNumber: 'PAY-1-REV',
        description: 'Reverse partial',
        partyId: null,
        partyDisplayName: null,
        expenseId: '0198f2d0-0000-7000-8000-000000000403',
        expenseNumber: 'EXP-1',
        signedAmount: 10_000,
        inflow: 0,
        reversedInflow: 0,
        outflow: 0,
        reversedOutflow: 10_000,
      },
    ],
    page: 1,
    pageSize: 20,
    totalCount: 25,
    totalPages: 2,
  },
};

describe('FinancialAccountActivityPanel', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('renders summary values and the honest net-movement explanation', async () => {
    summaryMock.mockResolvedValue(summary);
    movementsMock.mockResolvedValue(emptyMovements);

    renderWithProviders(<FinancialAccountActivityPanel accountId={accountId} />);

    expect(await screen.findByText('Toplam Giriş')).toBeInTheDocument();
    expect(screen.getByText('Ters Çevrilen Giriş')).toBeInTheDocument();
    expect(screen.getByText('Toplam Çıkış')).toBeInTheDocument();
    expect(screen.getByText('Ters Çevrilen Çıkış')).toBeInTheDocument();
    // Renamed in the onboarding package: the figure excludes the opening balance,
    // and Sistem Bakiyesi is the one that includes it.
    expect(screen.getByText('Net Operasyonel Hareket')).toBeInTheDocument();
    expect(screen.getByText('Açılış Bakiyesi')).toBeInTheDocument();
    expect(screen.getByText('Sistem Bakiyesi')).toBeInTheDocument();
    expect(screen.getByText('₺25.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺5.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺40.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺10.000,00')).toBeInTheDocument();
    // The operational net and the derived balance are distinct figures.
    expect(screen.getByText('-₺30.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺50.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺20.000,00')).toBeInTheDocument();
    expect(
      screen.getByText(/Banka tarafından doğrulanmış veya mutabakat yapılmış bakiye değildir/i),
    ).toBeInTheDocument();
    expect(screen.queryByText(/hesap bakiyesi/i)).not.toBeInTheDocument();
    expect(screen.getByText('Hareket bulunamadı')).toBeInTheDocument();
  });

  it('lists movements with Turkish labels and signed direction text', async () => {
    summaryMock.mockResolvedValue(summary);
    movementsMock.mockResolvedValue(pagedMovements);

    renderWithProviders(<FinancialAccountActivityPanel accountId={accountId} />);

    expect(await screen.findByText('Tedarikçi Ödemesi')).toBeInTheDocument();
    expect(screen.getByText('Tedarikçi Ödemesi Ters Kaydı')).toBeInTheDocument();
    expect(screen.getByText('Çıkış ₺40.000,00')).toBeInTheDocument();
    expect(screen.getByText('Giriş ₺10.000,00')).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Tarih' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Hareket Türü' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Referans' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Açıklama' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Tutar' })).toBeInTheDocument();
  });

  it('does not link PAY references to an expense page when supplierPaymentId is missing', async () => {
    summaryMock.mockResolvedValue(summary);
    movementsMock.mockResolvedValue(pagedMovements);

    renderWithProviders(<FinancialAccountActivityPanel accountId={accountId} />);

    expect(await screen.findByText('PAY-1')).toBeInTheDocument();
    expect(screen.getByText('PAY-1-REV')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'PAY-1' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'PAY-1-REV' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /EXP-/ })).not.toBeInTheDocument();
    expect(
      document.querySelector('a[href="/expenses/0198f2d0-0000-7000-8000-000000000403"]'),
    ).toBeNull();
  });

  it('links payment references to the payment detail when supplierPaymentId is present', async () => {
    const paymentId = '0198f2d0-0000-7000-8000-000000000501';
    const reversalPaymentId = '0198f2d0-0000-7000-8000-000000000502';

    summaryMock.mockResolvedValue(summary);
    movementsMock.mockResolvedValue({
      ...pagedMovements,
      rows: {
        ...pagedMovements.rows,
        items: [
          { ...pagedMovements.rows.items[0]!, supplierPaymentId: paymentId },
          { ...pagedMovements.rows.items[1]!, supplierPaymentId: reversalPaymentId },
        ],
      },
    });

    renderWithProviders(<FinancialAccountActivityPanel accountId={accountId} />);

    expect(await screen.findByRole('link', { name: 'PAY-1' })).toHaveAttribute(
      'href',
      `/payments/${paymentId}`,
    );
    expect(screen.getByRole('link', { name: 'PAY-1-REV' })).toHaveAttribute(
      'href',
      `/payments/${reversalPaymentId}`,
    );
    expect(
      document.querySelector(`a[href="/expenses/${pagedMovements.rows.items[0]!.expenseId}"]`),
    ).toBeNull();
  });

  it('links expense-liability references to the expense detail page', async () => {
    const expenseId = '0198f2d0-0000-7000-8000-000000000601';

    summaryMock.mockResolvedValue(summary);
    movementsMock.mockResolvedValue({
      financialAccountId: accountId,
      currency: 'TRY',
      fromDate: null,
      toDate: null,
      rows: {
        items: [
          {
            movementId: '0198f2d0-0000-7000-8000-000000000602',
            date: '2026-07-30',
            movementType: 'SupplierExpenseLiability',
            referenceNumber: 'EXP-9',
            description: 'Cement',
            partyId: null,
            partyDisplayName: null,
            expenseId,
            expenseNumber: 'EXP-9',
            signedAmount: 0,
            inflow: 0,
            reversedInflow: 0,
            outflow: 0,
            reversedOutflow: 0,
          },
        ],
        page: 1,
        pageSize: 20,
        totalCount: 1,
        totalPages: 1,
      },
    });

    renderWithProviders(<FinancialAccountActivityPanel accountId={accountId} />);

    expect(await screen.findByRole('link', { name: 'EXP-9' })).toHaveAttribute(
      'href',
      `/expenses/${expenseId}`,
    );
  });

  it('labels customer collection movements and links them by authoritative id', async () => {
    const customerCollectionId = '0198f2d0-0000-7000-8000-000000000701';

    summaryMock.mockResolvedValue(summary);
    movementsMock.mockResolvedValue({
      financialAccountId: accountId,
      currency: 'TRY',
      fromDate: null,
      toDate: null,
      rows: {
        items: [
          {
            movementId: '0198f2d0-0000-7000-8000-000000000702',
            date: '2026-07-30',
            movementType: 'CustomerCollectionSettlement',
            referenceNumber: 'COL-1',
            description: 'Ara ödeme tahsilatı',
            partyId: null,
            partyDisplayName: null,
            expenseId: null,
            expenseNumber: null,
            customerCollectionId,
            signedAmount: -40_000,
            inflow: 40_000,
            reversedInflow: 0,
            outflow: 0,
            reversedOutflow: 0,
          },
          {
            movementId: '0198f2d0-0000-7000-8000-000000000703',
            date: '2026-07-31',
            movementType: 'CustomerCollectionSettlementReversal',
            referenceNumber: 'COL-1-REV',
            description: 'Tahsilat ters kaydı',
            partyId: null,
            partyDisplayName: null,
            expenseId: null,
            expenseNumber: null,
            customerCollectionId: null,
            signedAmount: 40_000,
            inflow: 0,
            reversedInflow: 40_000,
            outflow: 0,
            reversedOutflow: 0,
          },
        ],
        page: 1,
        pageSize: 20,
        totalCount: 2,
        totalPages: 1,
      },
    });

    renderWithProviders(<FinancialAccountActivityPanel accountId={accountId} />);

    expect(await screen.findByText('Müşteri Tahsilatı')).toBeInTheDocument();
    expect(screen.getByText('Müşteri Tahsilatı Ters Kaydı')).toBeInTheDocument();
    // Party SignedAmount is negative on the settlement, but the account cash field is inflow.
    expect(screen.getByText('Giriş ₺40.000,00')).toBeInTheDocument();
    expect(screen.getByText('Çıkış ₺40.000,00')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'COL-1' })).toHaveAttribute(
      'href',
      `/customer-collections/${customerCollectionId}`,
    );
    // No authoritative id on the reversal row, so it stays plain text.
    expect(screen.getByText('COL-1-REV')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'COL-1-REV' })).not.toBeInTheDocument();
  });

  it('passes date filters and page changes to the movements API', async () => {
    const user = userEvent.setup();

    summaryMock.mockResolvedValue(summary);
    movementsMock.mockResolvedValue(pagedMovements);

    renderWithProviders(<FinancialAccountActivityPanel accountId={accountId} />);

    await screen.findByText('Tedarikçi Ödemesi');

    await user.type(screen.getByLabelText('Hesap hareketleri başlangıç tarihi'), '2026-07-01');
    await user.type(screen.getByLabelText('Hesap hareketleri bitiş tarihi'), '2026-07-31');

    await waitFor(() => {
      expect(movementsMock).toHaveBeenLastCalledWith(
        accountId,
        expect.objectContaining({
          fromDate: '2026-07-01',
          toDate: '2026-07-31',
          page: 1,
        }),
      );
    });

    await user.click(screen.getByRole('button', { name: 'Sonraki' }));

    await waitFor(() => {
      expect(movementsMock).toHaveBeenLastCalledWith(
        accountId,
        expect.objectContaining({
          page: 2,
        }),
      );
    });
  });

  it('shows loading and error states for summary and movements', async () => {
    summaryMock.mockReturnValue(new Promise(() => undefined));
    movementsMock.mockReturnValue(new Promise(() => undefined));

    renderWithProviders(<FinancialAccountActivityPanel accountId={accountId} />);

    expect(screen.getByText('Hareket özeti yükleniyor…')).toBeInTheDocument();
    expect(screen.getByText('Hesap hareketleri yükleniyor…')).toBeInTheDocument();
  });

  it('displays backend errors for summary and movements', async () => {
    summaryMock.mockRejectedValue(new ApiError(500, 'Summary failed.'));
    movementsMock.mockRejectedValue(new ApiError(500, 'Movements failed.'));

    renderWithProviders(<FinancialAccountActivityPanel accountId={accountId} />);

    expect(await screen.findByText('Summary failed.')).toBeInTheDocument();
    expect(screen.getByText('Movements failed.')).toBeInTheDocument();
  });
});
